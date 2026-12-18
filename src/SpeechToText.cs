// Voice input of the TcAgent Chat (TcAgent-internal#573): speech to text in TcAgent.exe, so the native Whisper libraries are
// never loaded into the IDE (devenv.exe / the XAE Shell) and the IDE stays responsive while a model works.
//
//   TcAgent.exe stt serve                 the chat starts it on the first dictation and keeps it while it is open: one JSON
//                                         line per request on stdin, one JSON line per answer on stdout. The model stays
//                                         loaded; after 10 minutes without a request the process ends (and frees the memory).
//   TcAgent.exe stt models [--folder F]   the models offered for download and which of them are there (JSON)
//   TcAgent.exe stt download <name> [--folder F]
//                                         downloads a model into %LOCALAPPDATA%\TcAgent\models\whisper (progress as JSON lines),
//                                         checks its SHA-1 against whisper.cpp's list, then renames it from .part
//
// Requests of "stt serve" (one line each):
//   {"id":1,"op":"load","model":"<path>"}                                              load the model ahead (while the person talks)
//   {"id":2,"op":"transcribe","engine":"whisper","model":"<path>","language":"de","prompt":"...","pcm":"<base64>"}
//   {"id":3,"op":"transcribe","engine":"api","url":"http://127.0.0.1:8080","apiModel":"whisper-1","keyVar":"MY_KEY",
//    "language":"de","prompt":"...","pcm":"<base64>"}
// Answers: {"id":2,"text":"...","ms":840,"seconds":4.2} or {"id":2,"error":"..."}.
// pcm: 16 kHz mono 16-bit PCM. The audio exists only in memory and in the request - nothing is written to disk.
// engine api: the OpenAI-compatible POST /v1/audio/transcriptions (whisper.cpp whisper-server, Speaches, LocalAI, a cloud
// service). The key is read from the environment variable named in keyVar - it is never in a file. The proxy comes from the
// environment the chat gives the process (HTTPS_PROXY/NO_PROXY of TCAGENT_PROXY, #569); localhost goes direct.
//
// SPDX-License-Identifier: MIT
using System.Diagnostics;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Whisper.net;
using Whisper.net.LibraryLoader;

namespace TcAgent;

public static class SpeechToText
{
    static readonly TimeSpan IdleExit = TimeSpan.FromMinutes(10);

    public static int RunCli(string[] args)
    {
        Console.OutputEncoding = new System.Text.UTF8Encoding(false);
        var sub = args.Length > 1 ? args[1].ToLowerInvariant() : "help";
        string folder = null;
        for (int i = 2; i < args.Length - 1; i++) if (args[i] == "--folder") folder = args[i + 1];
        try
        {
            switch (sub)
            {
                case "serve": return Serve().GetAwaiter().GetResult();
                case "models": Console.WriteLine(ModelsJson(folder).ToJsonString()); return 0;
                case "download":
                    var name = args.Skip(2).FirstOrDefault(a => !a.StartsWith("--") && a != folder);
                    return Download(name, folder).GetAwaiter().GetResult();
                default:
                    Console.Error.WriteLine("usage: TcAgent.exe stt serve | models [--folder F] | download <base|small|large-v3-turbo-q5_0> [--folder F]");
                    return 2;
            }
        }
        catch (Exception e)
        {
            Console.WriteLine(new JsonObject { ["error"] = e.Message }.ToJsonString());
            return 1;
        }
    }

    // ------------------------------------------------------------------ models
    public static JsonObject ModelsJson(string folder)
    {
        folder ??= SpeechCore.ModelFolder;
        var arr = new JsonArray();
        foreach (var m in SpeechCore.Models)
        {
            var f = Path.Combine(folder, m.File);
            arr.Add(new JsonObject
            {
                ["name"] = m.Name, ["file"] = f, ["sizeMb"] = m.SizeMb, ["installed"] = File.Exists(f),
                ["en"] = m.En, ["de"] = m.De, ["default"] = m.Name == SpeechCore.DefaultModel, ["url"] = SpeechCore.ModelUrl(m)
            });
        }
        return new JsonObject { ["folder"] = folder, ["models"] = arr };
    }

    static async Task<int> Download(string name, string folder)
    {
        var m = SpeechCore.FindModel(name) ?? throw new ArgumentException($"unknown model '{name}' - one of: {string.Join(", ", SpeechCore.Models.Select(x => x.Name))}");
        folder ??= SpeechCore.ModelFolder;
        Directory.CreateDirectory(folder);
        var target = Path.Combine(folder, m.File);
        var part = target + ".part";
        using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("TcAgent/" + Program.ServerVersion);
        using var rs = await http.GetAsync(SpeechCore.ModelUrl(m), HttpCompletionOption.ResponseHeadersRead);
        rs.EnsureSuccessStatusCode();
        var total = rs.Content.Headers.ContentLength ?? m.SizeMb * 1024L * 1024L;
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
        long done = 0, lastReport = -1;
        await using (var src = await rs.Content.ReadAsStreamAsync())
        await using (var dst = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
        {
            var buf = new byte[1 << 16];
            int n;
            while ((n = await src.ReadAsync(buf)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, n));
                sha.AppendData(buf, 0, n);
                done += n;
                var pct = total > 0 ? done * 100 / total : 0;
                if (pct != lastReport)
                {
                    lastReport = pct;
                    Console.WriteLine(new JsonObject { ["progress"] = Math.Min(100, pct), ["bytes"] = done, ["total"] = total }.ToJsonString());
                }
            }
        }
        var hash = Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
        if (hash != m.Sha1)
        {
            File.Delete(part);
            throw new InvalidDataException($"the download of {m.File} is damaged (SHA-1 {hash}, expected {m.Sha1}) - it was deleted, try again");
        }
        File.Move(part, target, overwrite: true);
        Console.WriteLine(new JsonObject { ["file"] = target, ["sha1"] = hash }.ToJsonString());
        return 0;
    }

    // ------------------------------------------------------------------ serve
    static WhisperFactory factory;
    static string factoryPath;

    static async Task<int> Serve()
    {
        var stdin = new StreamReader(Console.OpenStandardInput(), new System.Text.UTF8Encoding(false), false, 1 << 20);
        var stdout = new StreamWriter(Console.OpenStandardOutput(), new System.Text.UTF8Encoding(false)) { AutoFlush = true };
        while (true)
        {
            var read = stdin.ReadLineAsync();
            if (await Task.WhenAny(read, Task.Delay(IdleExit)) != read) break;       // idle: free the model
            var line = await read;
            if (line == null) break;                                                // the chat closed
            if (line.Trim().Length == 0) continue;
            JsonObject answer;
            JsonNode id = null;
            try
            {
                var rq = JsonNode.Parse(line)?.AsObject() ?? throw new ArgumentException("no request");
                id = rq["id"]?.DeepClone();
                answer = await Handle(rq);
            }
            catch (Exception e) { answer = new JsonObject { ["error"] = Message(e) }; }
            answer["id"] = id;
            await stdout.WriteLineAsync(answer.ToJsonString());
        }
        factory?.Dispose();
        return 0;
    }

    static string Message(Exception e) => e is AggregateException a && a.InnerException != null ? Message(a.InnerException) : e.Message;

    static async Task<JsonObject> Handle(JsonObject rq)
    {
        var op = rq["op"]?.ToString();
        var sw = Stopwatch.StartNew();
        switch (op)
        {
            case "ping": return new JsonObject { ["ok"] = true, ["version"] = Program.ServerVersion };
            case "load":
                Factory(rq["model"]?.ToString());
                return new JsonObject { ["ok"] = true, ["ms"] = sw.ElapsedMilliseconds };
            case "transcribe":
                var pcm = Convert.FromBase64String(rq["pcm"]?.ToString() ?? "");
                var language = SpeechCore.Language(rq["language"]?.ToString());
                var prompt = rq["prompt"]?.ToString();
                var text = (rq["engine"]?.ToString() ?? "whisper") == "api"
                    ? await ViaApi(pcm, rq["url"]?.ToString(), rq["apiModel"]?.ToString(), rq["keyVar"]?.ToString(), language, prompt)
                    : await ViaWhisper(pcm, rq["model"]?.ToString(), language, prompt);
                Array.Clear(pcm);
                return new JsonObject { ["text"] = SpeechCore.CleanText(text), ["ms"] = sw.ElapsedMilliseconds, ["seconds"] = Math.Round(SpeechCore.Seconds(pcm), 1) };
            default: throw new ArgumentException("unknown op " + op);
        }
    }

    // ------------------------------------------------------------------ built-in Whisper (Whisper.net, whisper.cpp)
    static WhisperFactory Factory(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("no Whisper model chosen - Settings > Voice input");
        if (!File.Exists(path)) throw new FileNotFoundException($"the Whisper model {path} is not there - download it in Settings > Voice input", path);
        if (factory != null && string.Equals(factoryPath, path, StringComparison.OrdinalIgnoreCase)) return factory;
        factory?.Dispose();
        factory = null;
        // only the CPU runtimes ship (runtimes\win-x64, runtimes\noavx\win-x64 for CPUs without AVX2 next to TcAgent.exe):
        // no search for CUDA or Vulkan libraries
        RuntimeOptions.RuntimeLibraryOrder = new List<RuntimeLibrary> { RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx };
        factory = WhisperFactory.FromPath(path);
        factoryPath = path;
        return factory;
    }

    static async Task<string> ViaWhisper(byte[] pcm, string model, string language, string prompt)
    {
        var f = Factory(model);
        var b = f.CreateBuilder()
                 .WithLanguage(language)
                 .WithThreads(Math.Clamp(Environment.ProcessorCount - 1, 1, 8))
                 .WithNoContext();
        if (!string.IsNullOrWhiteSpace(prompt)) b = b.WithPrompt(prompt);
        await using var p = b.Build();
        var parts = new List<string>();
        await foreach (var seg in p.ProcessAsync(SpeechCore.Samples(pcm))) parts.Add(seg.Text);
        return string.Join(" ", parts);
    }

    // ------------------------------------------------------------------ external service, OpenAI-compatible
    static readonly HttpClient api = new() { Timeout = TimeSpan.FromSeconds(60) };

    static async Task<string> ViaApi(byte[] pcm, string url, string model, string keyVar, string language, string prompt)
    {
        var endpoint = SpeechCore.TranscriptionsUrl(url) ?? throw new ArgumentException("no address of the transcription service - Settings > Voice input");
        var (body, type) = SpeechCore.Multipart(SpeechCore.Wav(pcm), model, language, prompt);
        using var rq = new HttpRequestMessage(HttpMethod.Post, endpoint) { Content = new ByteArrayContent(body) };
        rq.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(type);
        if (!string.IsNullOrWhiteSpace(keyVar))
        {
            var key = Environment.GetEnvironmentVariable(keyVar.Trim(), EnvironmentVariableTarget.Process)
                      ?? Environment.GetEnvironmentVariable(keyVar.Trim(), EnvironmentVariableTarget.User);
            if (string.IsNullOrEmpty(key)) throw new ArgumentException($"the environment variable {keyVar} with the key is not set");
            rq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        }
        using var rs = await api.SendAsync(rq);
        var text = await rs.Content.ReadAsStringAsync();
        Array.Clear(body);
        if (!rs.IsSuccessStatusCode)
            throw new HttpRequestException($"{endpoint} answered {(int)rs.StatusCode}: {Short(text)}");
        try
        {
            using var doc = JsonDocument.Parse(text);
            if (doc.RootElement.TryGetProperty("text", out var t)) return t.GetString();
        }
        catch (JsonException) { }
        return text;      // response_format text, or a server that ignores it
    }

    static string Short(string s) { s = (s ?? "").Replace('\n', ' ').Trim(); return s.Length > 300 ? s.Substring(0, 300) + " …" : s; }
}
