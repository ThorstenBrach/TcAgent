// Voice input of the TcAgent Chat (TcAgent-internal#573): speech to text in TcAgent.exe, so the native Whisper libraries are
// never loaded into the IDE (devenv.exe / the XAE Shell) and the IDE stays responsive while a model works.
// Voice input is off by default and switched on in the TcAgent settings (Settings > Voice input). The native whisper.cpp
// libraries do not come with TcAgent: switching on installs them (stt install), "Remove" deletes them with the models.
//
//   TcAgent.exe stt status                what is installed, what the company/team decided (voice.json), the models (JSON)
//   TcAgent.exe stt install [--from DIR]  installs the Whisper runtime into %LOCALAPPDATA%\TcAgent\voice\runtime\<version>:
//                                         the NuGet packages of Whisper.net from nuget.org, or from DIR / the "source" of
//                                         voice.json (offline); SHA-256 checked; progress as JSON lines
//   TcAgent.exe stt download <name> [--from DIR]
//                                         a model into %LOCALAPPDATA%\TcAgent\voice\models (from huggingface.co or from DIR /
//                                         "source"), its SHA-1 checked against whisper.cpp's list, renamed from .part at the end
//   TcAgent.exe stt remove                deletes %LOCALAPPDATA%\TcAgent\voice (runtime and models)
//   TcAgent.exe stt serve                 the chat starts it on the first dictation and keeps it while it is open: one JSON
//                                         line per request on stdin, one JSON line per answer on stdout. The model stays
//                                         loaded; after 10 minutes without a request the process ends (and frees the memory).
//   TcAgent.exe stt models                the models (JSON, also in status)
// The downloads go through the proxy of the environment (the chat gives it TCAGENT_PROXY as HTTPS_PROXY, #569).
// <level>\voice.json of the company and team levels (SpeechCore.Policy): "enabled": false refuses install, download and serve;
// "api": false refuses the external service; "source" is the offline folder.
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
using System.IO.Compression;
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
        string folder = null, from = null;
        var rest = new List<string>();
        for (int i = 2; i < args.Length; i++)
        {
            if (args[i] == "--folder" && i + 1 < args.Length) folder = args[++i];
            else if (args[i] == "--from" && i + 1 < args.Length) from = args[++i];
            else if (!args[i].StartsWith("--")) rest.Add(args[i]);
        }
        try
        {
            switch (sub)
            {
                case "serve": return Serve().GetAwaiter().GetResult();
                case "status": Console.WriteLine(StatusJson(folder).ToJsonString()); return 0;
                case "models": Console.WriteLine(ModelsJson(folder).ToJsonString()); return 0;
                case "install": return Install(from).GetAwaiter().GetResult();
                case "download": return Download(rest.FirstOrDefault(), folder, from).GetAwaiter().GetResult();
                case "remove": return Remove();
                default:
                    Console.Error.WriteLine("usage: TcAgent.exe stt status | install [--from DIR] | download <base|small|large-v3-turbo-q5_0> [--from DIR] | remove | serve | models");
                    return 2;
            }
        }
        catch (Exception e)
        {
            Console.WriteLine(new JsonObject { ["error"] = Message(e) }.ToJsonString());
            return 1;
        }
    }

    // ------------------------------------------------------------------ company / team (voice.json)
    public static SpeechCore.VoicePolicy Policy()
    {
        var levels = new List<(string, string)>();
        void Add(string label, string root)
        {
            var f = root == null ? null : Path.Combine(root, "voice.json");
            try { if (f != null && File.Exists(f)) levels.Add((label, File.ReadAllText(f))); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        Add("company", KnowledgeLayers.CompanyRoot);
        foreach (var t in KnowledgeLayers.TeamRoots) Add("team", t);
        return SpeechCore.Policy(levels);
    }

    static void RefuseWhenOff(SpeechCore.VoicePolicy p)
    {
        if (p.Enabled == false) throw new InvalidOperationException($"voice input is switched off by the {p.EnabledBy} (voice.json)");
    }

    // ------------------------------------------------------------------ status, models
    public static JsonObject StatusJson(string folder)
    {
        var p = Policy();
        var rt = SpeechCore.RuntimeFolder();
        var models = ModelsJson(folder);
        return new JsonObject
        {
            ["policy"] = new JsonObject
            {
                ["enabled"] = p.Enabled, ["enabledBy"] = p.EnabledBy, ["api"] = p.Api, ["apiBy"] = p.ApiBy, ["source"] = p.Source, ["sourceBy"] = p.SourceBy
            },
            ["runtime"] = new JsonObject
            {
                ["installed"] = SpeechCore.RuntimeInstalled(rt), ["gpu"] = SpeechCore.GpuInstalled(rt), ["version"] = SpeechCore.RuntimeVersion, ["folder"] = rt,
                ["sizeMb"] = SpeechCore.RuntimeDownloadMb
            },
            ["root"] = SpeechCore.VoiceRoot,
            ["usedMb"] = Directory.Exists(SpeechCore.VoiceRoot)
                ? Math.Round(new DirectoryInfo(SpeechCore.VoiceRoot).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) / 1048576.0) : 0,
            ["folder"] = models["folder"]?.DeepClone(),
            ["models"] = models["models"]?.DeepClone(),
        };
    }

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

    // ------------------------------------------------------------------ install / download / remove
    static HttpClient Downloader()
    {
        var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("TcAgent/" + Program.ServerVersion);
        return http;
    }

    /// <summary>The offline folder: --from, else "source" of voice.json; null = internet.</summary>
    static string SourceFolder(string from, SpeechCore.VoicePolicy p)
    {
        var dir = from ?? p.Source;
        if (dir == null) return null;
        dir = Environment.ExpandEnvironmentVariables(dir.Trim().Trim('"'));
        if (!Directory.Exists(dir)) throw new DirectoryNotFoundException($"the folder {dir} ({(from != null ? "--from" : "source of the " + p.SourceBy + " voice.json")}) is not reachable");
        return dir;
    }

    /// <summary>Copies the file from the offline folder or downloads it, with progress lines and the hash of what arrived.</summary>
    internal static async Task<string> Fetch(string sourceDir, string fileName, string url, string target, HashAlgorithmName algo, long expected, string step)
    {
        using var hash = IncrementalHash.CreateHash(algo);
        long done = 0, lastReport = -1, total = expected;
        Stream src;
        HttpClient http = null;
        HttpResponseMessage rs = null;
        if (sourceDir != null)
        {
            var f = Path.Combine(sourceDir, fileName);
            if (!File.Exists(f)) throw new FileNotFoundException($"{fileName} is not in the folder {sourceDir}", f);
            src = File.OpenRead(f);
            total = new FileInfo(f).Length;
        }
        else
        {
            http = Downloader();
            rs = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
            rs.EnsureSuccessStatusCode();
            total = rs.Content.Headers.ContentLength ?? expected;
            src = await rs.Content.ReadAsStreamAsync();
        }
        try
        {
            await using (src)
            await using (var dst = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
            {
                var buf = new byte[1 << 16];
                int n;
                while ((n = await src.ReadAsync(buf)) > 0)
                {
                    await dst.WriteAsync(buf.AsMemory(0, n));
                    hash.AppendData(buf, 0, n);
                    done += n;
                    var pct = total > 0 ? done * 100 / total : 0;
                    if (pct != lastReport)
                    {
                        lastReport = pct;
                        Console.WriteLine(new JsonObject { ["step"] = step, ["progress"] = Math.Min(100, pct), ["bytes"] = done, ["total"] = total }.ToJsonString());
                    }
                }
            }
        }
        catch { try { File.Delete(target); } catch { } throw; }
        finally { rs?.Dispose(); http?.Dispose(); }
        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }

    static async Task<int> Install(string from)
    {
        var p = Policy();
        RefuseWhenOff(p);
        var source = SourceFolder(from, p);
        var target = SpeechCore.RuntimeFolder();
        var temp = target + ".part";
        if (Directory.Exists(temp)) Directory.Delete(temp, true);
        Directory.CreateDirectory(temp);
        try
        {
            foreach (var pkg in SpeechCore.RuntimePackages)
            {
                var nupkg = Path.Combine(temp, pkg.FileName);
                var sha = await Fetch(source, pkg.FileName, pkg.Url, nupkg, HashAlgorithmName.SHA256, 0, "runtime");
                if (sha != pkg.Sha256)
                    throw new InvalidDataException($"{pkg.FileName} is not the expected package (SHA-256 {sha}, expected {pkg.Sha256}) - nothing was installed");
                using (var zip = ZipFile.OpenRead(nupkg))
                    foreach (var e in zip.Entries)
                        if (SpeechCore.RuntimeTarget(pkg, e.FullName) is { } rel)
                        {
                            var dst = Path.Combine(temp, rel);
                            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                            e.ExtractToFile(dst, true);
                        }
                File.Delete(nupkg);
            }
            if (!SpeechCore.RuntimeInstalled(temp)) throw new InvalidDataException("the packages do not contain the expected win-x64 libraries");
            // merge, do not replace (#616): a running "stt serve" (this or another Visual Studio) has the CPU libraries
            // loaded; files that are already there unchanged stay untouched, so adding the GPU part needs no restart
            SpeechCore.MergeRuntime(temp, target);
            Directory.Delete(temp, true);
        }
        catch
        {
            try { Directory.Delete(temp, true); } catch { }
            throw;
        }
        Console.WriteLine(new JsonObject { ["installed"] = target, ["version"] = SpeechCore.RuntimeVersion, ["from"] = source ?? "nuget.org" }.ToJsonString());
        return 0;
    }

    static async Task<int> Download(string name, string folder, string from)
    {
        var m = SpeechCore.FindModel(name) ?? throw new ArgumentException($"unknown model '{name}' - one of: {string.Join(", ", SpeechCore.Models.Select(x => x.Name))}");
        var p = Policy();
        RefuseWhenOff(p);
        var source = SourceFolder(from, p);
        folder ??= SpeechCore.ModelFolder;
        Directory.CreateDirectory(folder);
        var target = Path.Combine(folder, m.File);
        var part = target + ".part";
        var hash = await Fetch(source, m.File, SpeechCore.ModelUrl(m), part, HashAlgorithmName.SHA1, m.SizeMb * 1024L * 1024L, "model");
        if (hash != m.Sha1)
        {
            File.Delete(part);
            throw new InvalidDataException($"{m.File} is damaged or not the expected model (SHA-1 {hash}, expected {m.Sha1}) - it was deleted");
        }
        File.Move(part, target, overwrite: true);
        Console.WriteLine(new JsonObject { ["file"] = target, ["sha1"] = hash }.ToJsonString());
        return 0;
    }

    static int Remove()
    {
        var root = SpeechCore.VoiceRoot;
        if (Directory.Exists(root))
        {
            try { Directory.Delete(root, true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                throw new IOException($"{root} could not be deleted completely ({e.Message}) - is voice input still working? Close the TcAgent Chat and try again", e);
            }
        }
        Console.WriteLine(new JsonObject { ["removed"] = root }.ToJsonString());
        return 0;
    }

    // ------------------------------------------------------------------ serve
    static WhisperFactory factory;
    static string factoryPath;

    static async Task<int> Serve()
    {
        var stdin = new StreamReader(Console.OpenStandardInput(), new System.Text.UTF8Encoding(false), false, 1 << 20);
        var stdout = new StreamWriter(Console.OpenStandardOutput(), new System.Text.UTF8Encoding(false)) { AutoFlush = true };
        var idle = IdleExit;
        while (true)
        {
            var read = stdin.ReadLineAsync();
            if (await Task.WhenAny(read, Task.Delay(idle)) != read) break;           // idle: free the model (RAM, VRAM)
            var line = await read;
            if (line == null) break;                                                // the chat closed
            if (line.Trim().Length == 0) continue;
            JsonObject answer;
            JsonNode id = null;
            var endAfter = false;
            try
            {
                var rq = JsonNode.Parse(line)?.AsObject() ?? throw new ArgumentException("no request");
                id = rq["id"]?.DeepClone();
                // "keepMinutes": how long the model stays loaded after the last request (the setting of the chat, #616);
                // 0 = free everything right after a transcription (the next dictation loads it again)
                if (SpeechCore.KeepMinutes(rq["keepMinutes"]?.ToString()) is { } keep)
                {
                    idle = keep == 0 ? IdleExit : TimeSpan.FromMinutes(keep);
                    endAfter = keep == 0 && rq["op"]?.ToString() == "transcribe";
                }
                answer = await Handle(rq);
            }
            catch (Exception e) { answer = new JsonObject { ["error"] = Message(e) }; }
            answer["id"] = id;
            await stdout.WriteLineAsync(answer.ToJsonString());
            if (endAfter) break;
        }
        factory?.Dispose();
        return 0;
    }

    internal static string Message(Exception e) => e is AggregateException a && a.InnerException != null ? Message(a.InnerException) : e.Message;

    static async Task<JsonObject> Handle(JsonObject rq)
    {
        var op = rq["op"]?.ToString();
        var sw = Stopwatch.StartNew();
        if (op != "ping") RefuseWhenOff(Policy());            // read for every request: a changed voice.json counts at once
        switch (op)
        {
            case "ping": return new JsonObject { ["ok"] = true, ["version"] = Program.ServerVersion };
            case "load":
                Factory(rq["model"]?.ToString(), Gpu(rq));
                return new JsonObject { ["ok"] = true, ["ms"] = sw.ElapsedMilliseconds, ["runtime"] = RuntimeName() };
            case "transcribe":
                var engineApi = (rq["engine"]?.ToString() ?? "whisper") == "api";
                if (engineApi && Policy() is { Api: false } pol)
                    throw new InvalidOperationException($"external transcription services are switched off by the {pol.ApiBy} (voice.json) - use the built-in Whisper");
                var pcm = Convert.FromBase64String(rq["pcm"]?.ToString() ?? "");
                var language = SpeechCore.Language(rq["language"]?.ToString());
                var prompt = rq["prompt"]?.ToString();
                var text = engineApi
                    ? await ViaApi(pcm, rq["url"]?.ToString(), rq["apiModel"]?.ToString(), rq["keyVar"]?.ToString(), language, prompt)
                    : await ViaWhisper(pcm, rq["model"]?.ToString(), language, prompt, Gpu(rq));
                var seconds = Math.Round(SpeechCore.Seconds(pcm), 1);
                Array.Clear(pcm);
                return new JsonObject { ["text"] = SpeechCore.CleanText(text), ["ms"] = sw.ElapsedMilliseconds, ["seconds"] = seconds, ["runtime"] = engineApi ? "api" : RuntimeName() };
            default: throw new ArgumentException("unknown op " + op);
        }
    }

    // ------------------------------------------------------------------ built-in Whisper (Whisper.net, whisper.cpp)
    /// <summary>"gpu": false in the request keeps Whisper on the CPU (default: the graphics card when it can, #616).</summary>
    static bool Gpu(JsonObject rq) => !(rq["gpu"] is JsonValue v && v.TryGetValue<bool>(out var b) && !b);

    /// <summary>The library whisper.cpp runs with: vulkan (graphics card), cpu, noavx.</summary>
    static string RuntimeName() => factory == null ? null : (RuntimeOptions.LoadedLibrary?.ToString() ?? "").ToLowerInvariant() + (factoryGpu ? "" : " (gpu off)");

    static bool factoryGpu;

    static WhisperFactory Factory(string path, bool gpu = true)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("no Whisper model chosen - Settings > Voice input");
        if (!File.Exists(path)) throw new FileNotFoundException($"the Whisper model {path} is not there - download it in Settings > Voice input", path);
        if (factory != null && string.Equals(factoryPath, path, StringComparison.OrdinalIgnoreCase) && factoryGpu == gpu) return factory;
        factory?.Dispose();
        factory = null;
        // the runtime installed by "stt install" (runtimes\vulkan\win-x64 for the graphics card, runtimes\win-x64, runtimes\noavx\win-x64
        // for CPUs without AVX2): the loader searches below the folder of LibraryPath first, in this order; a library that does not
        // load (no Vulkan driver) is skipped. The library is loaded once per process; gpu=false then only switches the GPU off.
        var rt = SpeechCore.RuntimeFolder();
        if (!SpeechCore.RuntimeInstalled(rt))
            throw new InvalidOperationException("the speech recognition (Whisper runtime) is not installed - Settings > Voice input > Install");
        RuntimeOptions.LibraryPath = Path.Combine(rt, "whisper.dll");
        RuntimeOptions.RuntimeLibraryOrder = gpu && SpeechCore.GpuInstalled(rt)
            ? new List<RuntimeLibrary> { RuntimeLibrary.Vulkan, RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx }
            : new List<RuntimeLibrary> { RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx };
        factory = WhisperFactory.FromPath(path, new WhisperFactoryOptions { UseGpu = gpu });
        factoryPath = path;
        factoryGpu = gpu;
        return factory;
    }

    static async Task<string> ViaWhisper(byte[] pcm, string model, string language, string prompt, bool gpu)
    {
        var f = Factory(model, gpu);
        var b = f.CreateBuilder()
                 .WithLanguage(language)
                 .WithThreads(SpeechCore.WhisperThreads(Environment.ProcessorCount))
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
