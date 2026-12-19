// Inline completion in the ST editor (TcAgent-internal#587, #611): installs and removes the built-in model server. Nothing
// of it ships in the VSIX: switching inline completion on in the TcAgent settings (Settings > Inline completion) installs
// llama.cpp's llama-server and the chosen model; "Uninstall" deletes both. The editor starts the server itself
// (vsbridge/CompletionHost.cs) - TcAgent.exe never loads a model.
//
//   TcAgent.exe complete status                what is installed, what the company/team decided (completion.json), the models (JSON)
//   TcAgent.exe complete install [--from DIR]  llama-server (pinned llama.cpp build, Vulkan + CPU) into
//                                              %LOCALAPPDATA%\TcAgent\completion\server\<build>, from github.com or from DIR /
//                                              the "source" of completion.json (offline); SHA-256 checked; progress as JSON lines
//   TcAgent.exe complete download <name> [--from DIR]
//                                              a model (0.5b, 1.5b, 3b, 7b) into %LOCALAPPDATA%\TcAgent\completion\models from
//                                              huggingface.co or DIR, SHA-256 checked, renamed from .part at the end
//   TcAgent.exe complete remove                deletes %LOCALAPPDATA%\TcAgent\completion (server and models)
// The downloads go through the proxy of the environment (HTTPS_PROXY of the TcAgent proxy setting, #569).
// <level>\completion.json on the company and team levels, like voice.json (SpeechCore.Policy):
//   { "enabled": false }   inline completion off for everyone (install, download refused; the settings page shows it locked)
//   { "api": false }       no own endpoint - only the built-in server on this PC
//   { "source": "\\\\server\\share\\tcagent-completion" }   install server and models from this folder, not from the internet
//
// SPDX-License-Identifier: MIT
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace TcAgent;

public static class CodeCompletion
{
    public static int RunCli(string[] args)
    {
        Console.OutputEncoding = new System.Text.UTF8Encoding(false);
        var sub = args.Length > 1 ? args[1].ToLowerInvariant() : "help";
        string from = null;
        var rest = new List<string>();
        for (int i = 2; i < args.Length; i++)
        {
            if (args[i] == "--from" && i + 1 < args.Length) from = args[++i];
            else if (!args[i].StartsWith("--")) rest.Add(args[i]);
        }
        try
        {
            switch (sub)
            {
                case "status": Console.WriteLine(StatusJson().ToJsonString()); return 0;
                case "install": return Install(from).GetAwaiter().GetResult();
                case "download": return Download(rest.FirstOrDefault(), from).GetAwaiter().GetResult();
                case "remove": return Remove();
                default:
                    Console.Error.WriteLine("usage: TcAgent.exe complete status | install [--from DIR] | download <0.5b|1.5b|3b|7b> [--from DIR] | remove");
                    return 2;
            }
        }
        catch (Exception e)
        {
            Console.WriteLine(new JsonObject { ["error"] = SpeechToText.Message(e) }.ToJsonString());
            return 1;
        }
    }

    // ------------------------------------------------------------------ company / team (completion.json)
    public static SpeechCore.VoicePolicy Policy()
    {
        var levels = new List<(string, string)>();
        void Add(string label, string root)
        {
            var f = root == null ? null : Path.Combine(root, "completion.json");
            try { if (f != null && File.Exists(f)) levels.Add((label, File.ReadAllText(f))); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        Add("company", KnowledgeLayers.CompanyRoot);
        foreach (var t in KnowledgeLayers.TeamRoots) Add("team", t);
        return SpeechCore.Policy(levels);
    }

    static void RefuseWhenOff(SpeechCore.VoicePolicy p)
    {
        if (p.Enabled == false) throw new InvalidOperationException($"inline completion is switched off by the {p.EnabledBy} (completion.json)");
    }

    public static JsonObject StatusJson()
    {
        var p = Policy();
        var models = new JsonArray();
        foreach (var m in CompletionCore.Models)
        {
            var f = Path.Combine(CompletionCore.ModelFolder(), m.File);
            models.Add(new JsonObject
            {
                ["name"] = m.Name, ["file"] = f, ["sizeMb"] = m.SizeMb, ["installed"] = File.Exists(f), ["en"] = m.En, ["de"] = m.De,
                ["default"] = m.Name == CompletionCore.DefaultModel, ["url"] = CompletionCore.ModelUrl(m)
            });
        }
        var root = CompletionCore.Root;
        return new JsonObject
        {
            ["policy"] = new JsonObject
            {
                ["enabled"] = p.Enabled, ["enabledBy"] = p.EnabledBy, ["api"] = p.Api, ["apiBy"] = p.ApiBy, ["source"] = p.Source, ["sourceBy"] = p.SourceBy
            },
            ["server"] = new JsonObject
            {
                ["installed"] = CompletionCore.ServerInstalled(), ["build"] = CompletionCore.ServerBuild, ["folder"] = CompletionCore.ServerFolder(),
                ["exe"] = Path.Combine(CompletionCore.ServerFolder(), CompletionCore.ServerExe), ["sizeMb"] = CompletionCore.ServerDownloadMb
            },
            ["root"] = root,
            ["usedMb"] = Directory.Exists(root) ? Math.Round(new DirectoryInfo(root).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) / 1048576.0) : 0,
            ["folder"] = CompletionCore.ModelFolder(),
            ["models"] = models,
        };
    }

    /// <summary>The offline folder: --from, else "source" of completion.json; null = internet.</summary>
    static string SourceFolder(string from, SpeechCore.VoicePolicy p)
    {
        var dir = from ?? p.Source;
        if (dir == null) return null;
        dir = Environment.ExpandEnvironmentVariables(dir.Trim().Trim('"'));
        if (!Directory.Exists(dir)) throw new DirectoryNotFoundException($"the folder {dir} ({(from != null ? "--from" : "source of the " + p.SourceBy + " completion.json")}) is not reachable");
        return dir;
    }

    static async Task<int> Install(string from)
    {
        var p = Policy();
        RefuseWhenOff(p);
        var source = SourceFolder(from, p);
        var target = CompletionCore.ServerFolder();
        var temp = target + ".part";
        if (Directory.Exists(temp)) Directory.Delete(temp, true);
        Directory.CreateDirectory(temp);
        try
        {
            var zipFile = Path.Combine(temp, CompletionCore.ServerZip);
            var sha = await SpeechToText.Fetch(source, CompletionCore.ServerZip, CompletionCore.ServerUrl, zipFile, HashAlgorithmName.SHA256,
                                               CompletionCore.ServerDownloadMb * 1048576L, "server");
            if (sha != CompletionCore.ServerSha256)
                throw new InvalidDataException($"{CompletionCore.ServerZip} is not the expected archive (SHA-256 {sha}, expected {CompletionCore.ServerSha256}) - nothing was installed");
            using (var zip = ZipFile.OpenRead(zipFile))
                foreach (var e in zip.Entries)
                    if (CompletionCore.ServerTarget(e.FullName) is { } rel)
                        e.ExtractToFile(Path.Combine(temp, rel), true);
            File.Delete(zipFile);
            if (!CompletionCore.ServerInstalled(temp)) throw new InvalidDataException("the archive does not contain llama-server.exe and its libraries");
            if (Directory.Exists(target))
            {
                try { Directory.Delete(target, true); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    throw new IOException("the model server is running (another Visual Studio or XAE window?) - close it and install again", e);
                }
            }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            Directory.Move(temp, target);
        }
        catch
        {
            try { Directory.Delete(temp, true); } catch { }
            throw;
        }
        Console.WriteLine(new JsonObject { ["installed"] = target, ["build"] = CompletionCore.ServerBuild, ["from"] = source ?? "github.com" }.ToJsonString());
        return 0;
    }

    static async Task<int> Download(string name, string from)
    {
        var m = CompletionCore.FindModel(name) ?? throw new ArgumentException($"unknown model '{name}' - one of: {string.Join(", ", CompletionCore.Models.Select(x => x.Name))}");
        var p = Policy();
        RefuseWhenOff(p);
        var source = SourceFolder(from, p);
        var folder = CompletionCore.ModelFolder();
        Directory.CreateDirectory(folder);
        var target = Path.Combine(folder, m.File);
        var part = target + ".part";
        var hash = await SpeechToText.Fetch(source, m.File, CompletionCore.ModelUrl(m), part, HashAlgorithmName.SHA256, m.Bytes, "model");
        if (hash != m.Sha256)
        {
            File.Delete(part);
            throw new InvalidDataException($"{m.File} is damaged or not the expected model (SHA-256 {hash}, expected {m.Sha256}) - it was deleted");
        }
        File.Move(part, target, overwrite: true);
        Console.WriteLine(new JsonObject { ["file"] = target, ["sha256"] = hash }.ToJsonString());
        return 0;
    }

    static int Remove()
    {
        var root = CompletionCore.Root;
        if (Directory.Exists(root))
        {
            try { Directory.Delete(root, true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                throw new IOException($"{root} could not be deleted completely ({e.Message}) - is the model server still running? Switch inline completion off, wait a moment and try again", e);
            }
        }
        Console.WriteLine(new JsonObject { ["removed"] = root }.ToJsonString());
        return 0;
    }
}
