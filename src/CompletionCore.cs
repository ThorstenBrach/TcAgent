// Inline completion in the ST editor (TcAgent-internal#587, #611) - the pure parts, without network or processes: the
// models offered for download, the llama.cpp server build that is installed, the folders, the files of the server
// archive that are kept, the command line of llama-server and the body of an /infill request.
// The commands: CodeCompletion.cs (TcAgent.exe complete). The editor side: vsbridge/GhostText.cs, vsbridge/CompletionHost.cs.
// Linked into the unit tests.
//
// SPDX-License-Identifier: MIT
using System.Globalization;
using System.Text.Json.Nodes;

namespace TcAgent;

public static class CompletionCore
{
    /// <summary>A code model in the GGUF format of llama.cpp. Base models (not Instruct): they are trained to fill the gap
    /// between the code before and after the caret (fill-in-the-middle). Sha256 = the LFS object id of the file on
    /// huggingface.co (checked after the download).</summary>
    public sealed record CodeModel(string Name, string Repo, string File, long Bytes, string Sha256, string En, string De)
    {
        public int SizeMb => (int)Math.Round(Bytes / 1048576.0);
    }

    /// <summary>The models the settings offer: Qwen2.5-Coder base, Q8_0 (Apache-2.0), the builds of ggml-org that llama.vim
    /// and llama.vscode use.</summary>
    public static readonly CodeModel[] Models =
    {
        new("0.5b", "ggml-org/Qwen2.5-Coder-0.5B-Q8_0-GGUF", "qwen2.5-coder-0.5b-q8_0.gguf", 531068128,
            "d0f8cd6c49bab52a0abdbe47948518b1f4d9b1a8a2a6825099cea31cea10ac56",
            "very fast, for PCs without a graphics card and little memory", "sehr schnell, für PCs ohne Grafikkarte und mit wenig Speicher"),
        new("1.5b", "ggml-org/Qwen2.5-Coder-1.5B-Q8_0-GGUF", "qwen2.5-coder-1.5b-q8_0.gguf", 1646573056,
            "29871c94d15727a6e243f79a37113d4ae625a6215b5e800bf41a23af2da32832",
            "recommended: fast on every PC, good suggestions", "empfohlen: schnell auf jedem PC, gute Vorschläge"),
        new("3b", "ggml-org/Qwen2.5-Coder-3B-Q8_0-GGUF", "qwen2.5-coder-3b-q8_0.gguf", 3285476160,
            "a522a906e299ed34db738b9626b2cd0da9e446c14674468a22fc2eae3dbd344d",
            "better suggestions, for a graphics card with 6 GB or more", "bessere Vorschläge, für eine Grafikkarte ab 6 GB"),
        new("7b", "ggml-org/Qwen2.5-Coder-7B-Q8_0-GGUF", "qwen2.5-coder-7b-q8_0.gguf", 8098525600,
            "0ef48dc94a3c551a6736ac2601de38413dc9aa9318534b16e8baee08290a4aaf",
            "best suggestions, for a graphics card with 12 GB or more", "die besten Vorschläge, für eine Grafikkarte ab 12 GB"),
    };

    public const string DefaultModel = "1.5b";

    public static CodeModel FindModel(string name) =>
        Models.FirstOrDefault(m => m.Name.Equals((name ?? "").Trim(), StringComparison.OrdinalIgnoreCase) || m.File.Equals((name ?? "").Trim(), StringComparison.OrdinalIgnoreCase));

    public static string ModelUrl(CodeModel m) => $"https://huggingface.co/{m.Repo}/resolve/main/{m.File}";

    // ------------------------------------------------------------------ the server (llama.cpp, MIT)
    // The Windows build with Vulkan: it runs on NVIDIA, AMD and Intel graphics cards (the driver brings Vulkan, no CUDA) and
    // has the CPU backends for every CPU too, so one archive covers both. Pinned: the build and its SHA-256.

    public const string ServerBuild = "b13518";
    public const string ServerZip = "llama-" + ServerBuild + "-bin-win-vulkan-x64.zip";
    public const string ServerSha256 = "db7f8f98651c43368f80e482c94f58dab7c65ccbfd6474dbc3726a519421f869";
    public const int ServerDownloadMb = 30;
    public static string ServerUrl => $"https://github.com/ggml-org/llama.cpp/releases/download/{ServerBuild}/{ServerZip}";

    /// <summary>%LOCALAPPDATA%\TcAgent\completion - everything inline completion installs; "complete remove" deletes it.</summary>
    public static string Root =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TcAgent", "completion");

    public static string ModelFolder(string root = null) => Path.Combine(root ?? Root, "models");

    /// <summary>%LOCALAPPDATA%\TcAgent\completion\server\&lt;build&gt;.</summary>
    public static string ServerFolder(string root = null) => Path.Combine(root ?? Root, "server", ServerBuild);

    public const string ServerExe = "llama-server.exe";

    /// <summary>The entries of the archive that are kept: llama-server.exe, the libraries and the licence texts; the other
    /// tools of llama.cpp (cli, bench, quantize ...) are left out. Null for an entry that is not kept.</summary>
    public static string ServerTarget(string entry)
    {
        var e = (entry ?? "").Replace('\\', '/');
        if (e.EndsWith("/")) return null;
        var name = e.Substring(e.LastIndexOf('/') + 1);
        if (name.Length == 0 || e.Contains("..")) return null;
        if (name.Equals(ServerExe, StringComparison.OrdinalIgnoreCase)) return name;
        if (name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) return name;
        if (name.StartsWith("LICENSE", StringComparison.OrdinalIgnoreCase)) return name;
        return null;
    }

    public static bool ServerInstalled(string folder = null)
    {
        var f = folder ?? ServerFolder();
        return File.Exists(Path.Combine(f, ServerExe)) && File.Exists(Path.Combine(f, "llama.dll")) && File.Exists(Path.Combine(f, "ggml-vulkan.dll"));
    }

    /// <summary>The model file of a setting: a catalog name in the model folder, a path as it is. Null when there is none.</summary>
    public static string ModelPath(string setting, string folder = null)
    {
        var s = (setting ?? "").Trim().Trim('"');
        if (s.Length == 0) s = DefaultModel;
        if (s.Contains('\\') || s.Contains('/') || s.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase))
            return Path.IsPathRooted(s) ? s : Path.Combine(folder ?? ModelFolder(), s);
        var m = FindModel(s);
        return m == null ? null : Path.Combine(folder ?? ModelFolder(), m.File);
    }

    /// <summary>Threads for the CPU: half of the logical processors (about the physical cores), 2 to 8 - the editor and a
    /// TwinCAT runtime on the same PC keep the rest.</summary>
    public static int Threads(int logicalProcessors) => Math.Clamp(logicalProcessors / 2, 2, 8);

    /// <summary>The command line of llama-server: localhost only, a key of this start, one slot, prompt cache reuse,
    /// no web UI. gpu false: everything on the CPU.</summary>
    public static string ServerArguments(string modelPath, int port, string apiKey, bool gpu, int threads, int contextSize = 8192)
    {
        var a = new List<string>
        {
            "-m", Quote(modelPath), "--host", "127.0.0.1", "--port", port.ToString(CultureInfo.InvariantCulture),
            "-c", contextSize.ToString(CultureInfo.InvariantCulture), "-np", "1", "--cache-reuse", "256", "--no-webui",
            "-t", threads.ToString(CultureInfo.InvariantCulture),
        };
        if (!string.IsNullOrEmpty(apiKey)) { a.Add("--api-key"); a.Add(apiKey); }
        if (gpu) { a.Add("-ngl"); a.Add("all"); a.Add("-fa"); a.Add("auto"); }
        else { a.Add("--device"); a.Add("none"); a.Add("-ngl"); a.Add("0"); }
        return string.Join(" ", a);
    }

    static string Quote(string s) => s.Contains(' ') || s.Contains('"') ? "\"" + s.Replace("\"", "\\\"") + "\"" : s;

    /// <summary>The body of POST /infill: the code before and after the caret, extra pieces of context (declarations,
    /// signatures) before them, at most nPredict tokens, ended by a time limit once a line is complete.</summary>
    public static JsonObject InfillBody(string prefix, string suffix, IEnumerable<(string Name, string Text)> extra, int nPredict, double temperature, int timeLimitMs = 500)
    {
        var ex = new JsonArray();
        foreach (var (name, text) in extra ?? Enumerable.Empty<(string, string)>())
            if (!string.IsNullOrWhiteSpace(text)) ex.Add(new JsonObject { ["filename"] = name, ["text"] = text });
        return new JsonObject
        {
            ["input_prefix"] = prefix ?? "", ["input_suffix"] = suffix ?? "", ["input_extra"] = ex,
            ["n_predict"] = nPredict, ["temperature"] = temperature, ["top_k"] = 40, ["top_p"] = 0.95,
            ["t_max_predict_ms"] = timeLimitMs, ["cache_prompt"] = true, ["stream"] = false, ["samplers"] = new JsonArray("top_k", "top_p", "infill"),
        };
    }

    /// <summary>"keepLoadedMinutes": 0..240, null when it is not a number.</summary>
    public static int? KeepMinutes(string value) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var m) && m >= 0 ? Math.Min(m, 240) : null;
}
