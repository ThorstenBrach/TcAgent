// Voice input of the TcAgent Chat (TcAgent-internal#573) - the pure parts, without audio devices, models or network: the
// catalog of the Whisper models offered for download, the WAV and multipart bodies of the OpenAI-compatible endpoint
// POST /v1/audio/transcriptions, the samples Whisper.net takes and the clean-up of a transcription.
// The engines themselves: SpeechToText.cs (TcAgent.exe stt). Linked into the unit tests.
//
// SPDX-License-Identifier: MIT
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace TcAgent;

public static class SpeechCore
{
    /// <summary>The audio TcAgent records and sends: 16 kHz, mono, 16-bit PCM (what Whisper takes without resampling).</summary>
    public const int SampleRate = 16000;

    /// <summary>A Whisper model in the ggml format of whisper.cpp. Sha1 as published in whisper.cpp's models/README.md.</summary>
    public sealed record WhisperModel(string Name, string File, int SizeMb, string Sha1, string En, string De);

    /// <summary>The models the settings offer for download (all multilingual - German and English).</summary>
    public static readonly WhisperModel[] Models =
    {
        new("base", "ggml-base.bin", 142, "465707469ff3a37a2b9b8d8f89f2f99de7299dac",
            "fast, good enough for short commands", "schnell, reicht für kurze Befehle"),
        new("small", "ggml-small.bin", 466, "55356645c2b361a969dfd0ef2c5a50d530afd8d5",
            "recommended: good German and English on a normal laptop", "empfohlen: gutes Deutsch und Englisch auf einem normalen Laptop"),
        new("large-v3-turbo-q5_0", "ggml-large-v3-turbo-q5_0.bin", 547, "e050f7970618a659205450ad97eb95a18d69c9ee",
            "best with technical terms, needs a strong CPU", "am besten bei Fachbegriffen, braucht eine starke CPU"),
    };

    public const string DefaultModel = "small";

    /// <summary>Where the download comes from: the model repository of whisper.cpp.</summary>
    public static string ModelUrl(WhisperModel m) => "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/" + m.File;

    public static WhisperModel FindModel(string name) =>
        Models.FirstOrDefault(m => m.Name.Equals(name ?? "", StringComparison.OrdinalIgnoreCase) || m.File.Equals(name ?? "", StringComparison.OrdinalIgnoreCase));

    /// <summary>%LOCALAPPDATA%\TcAgent\voice - everything voice input installs (runtime and models); "stt remove" deletes it.</summary>
    public static string VoiceRoot =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TcAgent", "voice");

    /// <summary>%LOCALAPPDATA%\TcAgent\voice\models - the downloaded models.</summary>
    public static string ModelFolder => Path.Combine(VoiceRoot, "models");

    // ------------------------------------------------------------------ the Whisper runtime (installed when switched on)
    // The native whisper.cpp libraries are not in the VSIX: switching voice input on installs them from the NuGet packages of
    // Whisper.net (the same version as Whisper.net.dll in TcAgent.exe) - downloaded from nuget.org or taken from an offline
    // folder, checked against the SHA-256 below. Only the four win-x64 libraries of each package are unpacked.

    /// <summary>A NuGet package with native libraries: Sub is where its win-x64 files go below the runtime folder.</summary>
    public sealed record RuntimePackage(string Id, string Sha256, string Sub, bool Gpu = false)
    {
        /// <summary>The libraries of this package that are unpacked (the GPU package has its backend on top).</summary>
        public string[] Libraries => Gpu ? RuntimeLibraries.Append(VulkanLibrary).ToArray() : RuntimeLibraries;
        public string FileName => $"{Id.ToLowerInvariant()}.{RuntimeVersion}.nupkg";
        /// <summary>The folder of its libraries below the runtime folder (the layout Whisper.net's loader searches).</summary>
        public string Folder(string runtimeFolder) => Path.Combine(new[] { runtimeFolder }.Concat(Sub.Split('/')).ToArray());
        public string Url => $"https://api.nuget.org/v3-flatcontainer/{Id.ToLowerInvariant()}/{RuntimeVersion}/{FileName}";
    }

    /// <summary>The version of Whisper.net (TcAgent.csproj) - the runtime must match it.</summary>
    public const string RuntimeVersion = "1.8.1";

    public static readonly RuntimePackage[] RuntimePackages =
    {
        new("Whisper.net.Runtime", "ce839edb02f5ef8967623634b659f8defefa559c6e92c67a1b308f5af0a33821", "runtimes/win-x64"),
        // for CPUs without AVX2/FMA
        new("Whisper.net.Runtime.NoAvx", "17f15160ddd0ea0ff5642957cca6d6d527877c0c78a9c32f23d6fb685a91cebd", "runtimes/noavx/win-x64"),
        // the graphics card through Vulkan (NVIDIA, AMD, Intel - the driver brings Vulkan; no CUDA toolkit needed). Optional:
        // without it, or when the PC has no Vulkan device, the CPU libraries run (#616)
        new("Whisper.net.Runtime.Vulkan", "bdb4eaba49348194c5e8774ff208bb9d056f1ce58e3e8c00a4f8fd1e88f245d1", "runtimes/vulkan/win-x64", Gpu: true),
    };

    /// <summary>The Vulkan backend of whisper.cpp (only in the GPU package).</summary>
    public const string VulkanLibrary = "ggml-vulkan-whisper.dll";

    public static readonly string[] RuntimeLibraries = { "whisper.dll", "ggml-whisper.dll", "ggml-base-whisper.dll", "ggml-cpu-whisper.dll" };

    /// <summary>What "stt install" downloads (the three packages, MB); unpacked about 24 MB stay (21 MB of it the GPU backend).</summary>
    public const int RuntimeDownloadMb = 28;

    /// <summary>%LOCALAPPDATA%\TcAgent\voice\runtime\&lt;version&gt;.</summary>
    public static string RuntimeFolder(string root = null) => Path.Combine(root ?? VoiceRoot, "runtime", RuntimeVersion);

    /// <summary>Where a file of a package goes below the runtime folder (relative), null for every file that is not needed.</summary>
    public static string RuntimeTarget(RuntimePackage p, string entry)
    {
        var e = (entry ?? "").Replace('\\', '/');
        const string prefix = "build/win-x64/";
        if (!e.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
        var name = e.Substring(prefix.Length);
        var lib = p.Libraries.FirstOrDefault(l => l.Equals(name, StringComparison.OrdinalIgnoreCase));
        return lib == null ? null : Path.Combine(p.Sub.Split('/').Append(lib).ToArray());
    }

    /// <summary>All libraries of the CPU packages are in the runtime folder (the GPU package is optional).</summary>
    /// <summary>Moves the unpacked runtime from <paramref name="from"/> into <paramref name="target"/>: a file that is
    /// already there with the same content is left alone (it may be loaded by a running transcription), others are
    /// replaced. A changed file that is in use gives a clear message instead of "Access denied".</summary>
    public static void MergeRuntime(string from, string target)
    {
        foreach (var src in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
        {
            var dst = Path.Combine(target, Path.GetRelativePath(from, src));
            if (File.Exists(dst) && SameContent(src, dst)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            try { File.Move(src, dst, overwrite: true); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                throw new IOException($"{Path.GetFileName(dst)} is in use by a running speech recognition (another Visual Studio or XAE window?) - close it and install again", e);
            }
        }
    }

    static bool SameContent(string a, string b)
    {
        var fa = new FileInfo(a); var fb = new FileInfo(b);
        if (fa.Length != fb.Length) return false;
        using var sa = File.OpenRead(a);
        using var sb = new FileStream(b, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return System.Security.Cryptography.SHA256.HashData(sa).AsSpan().SequenceEqual(System.Security.Cryptography.SHA256.HashData(sb));
    }

    public static bool RuntimeInstalled(string runtimeFolder) =>
        RuntimePackages.Where(p => !p.Gpu).All(p => p.Libraries.All(l => File.Exists(Path.Combine(p.Folder(runtimeFolder), l))));

    /// <summary>The GPU (Vulkan) libraries are in the runtime folder too (installed before 0.63.174: not yet - Install again).</summary>
    public static bool GpuInstalled(string runtimeFolder) =>
        RuntimePackages.Where(p => p.Gpu).All(p => p.Libraries.All(l => File.Exists(Path.Combine(p.Folder(runtimeFolder), l))));

    /// <summary>"keepMinutes" of a request: 0..240 (longer is cut), null when it is not a number.</summary>
    public static int? KeepMinutes(string value) =>
        int.TryParse(value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var m) && m >= 0 ? Math.Min(m, MaxKeepMinutes) : null;

    public const int MaxKeepMinutes = 240;

    /// <summary>Threads for the CPU: about one per physical core (Whisper gains nothing from hyper-threads), 2 to 16.</summary>
    public static int WhisperThreads(int logicalProcessors) => Math.Clamp(logicalProcessors / 2, 2, 16);

    /// <summary>The SHA-256 of a file, lowercase hex.</summary>
    public static string Sha256Of(string file)
    {
        using var f = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(f)).ToLowerInvariant();
    }

    // ------------------------------------------------------------------ what the company or team decides (voice.json)
    // <level>\voice.json on the company (TCAGENT_COMPANY) and team (TCAGENT_TEAM) levels, like updates.json - a value set here
    // locks the setting of the user; the first level that sets it wins (company before team):
    //   { "enabled": false }                    voice input off for everyone (the chat shows no microphone)
    //   { "api": false }                        no external transcription service - the audio stays on the PC
    //   { "source": "\\\\server\\share\\tcagent-voice" }  install the runtime and the models from this folder (offline), not from the internet

    /// <summary>The decisions of the company and team levels; By* names the level that set a value.</summary>
    public sealed class VoicePolicy
    {
        public bool? Enabled, Api;
        public string Source, EnabledBy, ApiBy, SourceBy;
    }

    /// <summary>Reads the voice.json texts of the levels in order (label, json; a broken file counts as not there).</summary>
    public static VoicePolicy Policy(IEnumerable<(string Label, string Json)> levels)
    {
        var p = new VoicePolicy();
        foreach (var (label, json) in levels)
        {
            if (string.IsNullOrWhiteSpace(json)) continue;
            System.Text.Json.Nodes.JsonObject o;
            try { o = System.Text.Json.Nodes.JsonNode.Parse(json) as System.Text.Json.Nodes.JsonObject; }
            catch (System.Text.Json.JsonException) { continue; }
            if (o == null) continue;
            bool? Bool(string k) => o[k] is System.Text.Json.Nodes.JsonValue v && v.TryGetValue<bool>(out var b) ? b : null;
            if (p.Enabled == null && Bool("enabled") is { } en) { p.Enabled = en; p.EnabledBy = label; }
            if (p.Api == null && Bool("api") is { } ap) { p.Api = ap; p.ApiBy = label; }
            if (p.Source == null && o["source"] is System.Text.Json.Nodes.JsonValue sv && sv.TryGetValue<string>(out var src) && !string.IsNullOrWhiteSpace(src))
            { p.Source = src.Trim(); p.SourceBy = label; }
        }
        return p;
    }

    /// <summary>The model file to use: a path as it is, a catalog name in the model folder. Null if there is none.</summary>
    public static string ModelPath(string modelSetting, string folder = null)
    {
        var s = (modelSetting ?? "").Trim().Trim('"');
        if (s.Length == 0) s = DefaultModel;
        if (s.Contains('\\') || s.Contains('/') || s.EndsWith(".bin", StringComparison.OrdinalIgnoreCase))
            return Path.IsPathRooted(s) ? s : Path.Combine(folder ?? ModelFolder, s);
        var m = FindModel(s);
        return m == null ? null : Path.Combine(folder ?? ModelFolder, m.File);
    }

    /// <summary>The SHA-1 of a file, lowercase hex.</summary>
    public static string Sha1Of(string file)
    {
        using var f = File.OpenRead(file);
        return Convert.ToHexString(SHA1.HashData(f)).ToLowerInvariant();
    }

    // ------------------------------------------------------------------ audio
    /// <summary>16-bit PCM (little endian) as the float samples (-1..1) Whisper.net takes.</summary>
    public static float[] Samples(byte[] pcm16)
    {
        var n = (pcm16?.Length ?? 0) / 2;
        var s = new float[n];
        for (int i = 0; i < n; i++) s[i] = (short)(pcm16[2 * i] | pcm16[2 * i + 1] << 8) / 32768f;
        return s;
    }

    /// <summary>16-bit mono PCM wrapped in a WAV header, in memory (for the transcription endpoint; never written to disk).</summary>
    public static byte[] Wav(byte[] pcm16, int sampleRate = SampleRate)
    {
        pcm16 ??= Array.Empty<byte>();
        using var ms = new MemoryStream(44 + pcm16.Length);
        using (var w = new BinaryWriter(ms, Encoding.ASCII, leaveOpen: true))
        {
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + pcm16.Length); w.Write(Encoding.ASCII.GetBytes("WAVE"));
            w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)1); w.Write((short)1);
            w.Write(sampleRate); w.Write(sampleRate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(pcm16.Length); w.Write(pcm16);
        }
        return ms.ToArray();
    }

    /// <summary>Seconds of 16-bit mono PCM.</summary>
    public static double Seconds(byte[] pcm16, int sampleRate = SampleRate) => (pcm16?.Length ?? 0) / 2.0 / sampleRate;

    // ------------------------------------------------------------------ the OpenAI-compatible endpoint
    /// <summary>The address of the transcription endpoint: "http://pc:8000" -> http://pc:8000/v1/audio/transcriptions,
    /// ".../v1" -> .../v1/audio/transcriptions; an address ending in /audio/transcriptions (or another own path with
    /// "transcriptions" in it) stays as it is. Null if it is no http(s) address.</summary>
    public static string TranscriptionsUrl(string baseUrl)
    {
        if (string.IsNullOrWhiteSpace(baseUrl)) return null;
        var url = baseUrl.Trim();
        if (url.Contains("://") && !Regex.IsMatch(url, @"^https?://", RegexOptions.IgnoreCase)) return null;
        if (!Regex.IsMatch(url, @"^https?://", RegexOptions.IgnoreCase)) url = "http://" + url;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || (u.Scheme != "http" && u.Scheme != "https")) return null;
        url = url.TrimEnd('/');
        if (u.AbsolutePath.Contains("transcriptions", StringComparison.OrdinalIgnoreCase)) return url;
        return (u.AbsolutePath == "/" ? url + "/v1" : url) + "/audio/transcriptions";
    }

    /// <summary>The multipart/form-data body of a transcription request: file (WAV), model, and language/prompt when given,
    /// response_format json.</summary>
    public static (byte[] Body, string ContentType) Multipart(byte[] wav, string model, string language, string prompt, string boundary = null)
    {
        boundary ??= "----tcagent" + Guid.NewGuid().ToString("N");
        using var ms = new MemoryStream();
        void Text(string s) { var b = Encoding.UTF8.GetBytes(s); ms.Write(b, 0, b.Length); }
        void Field(string name, string value)
        {
            if (string.IsNullOrEmpty(value)) return;
            Text($"--{boundary}\r\nContent-Disposition: form-data; name=\"{name}\"\r\n\r\n{value}\r\n");
        }
        Text($"--{boundary}\r\nContent-Disposition: form-data; name=\"file\"; filename=\"speech.wav\"\r\nContent-Type: audio/wav\r\n\r\n");
        ms.Write(wav, 0, wav.Length);
        Text("\r\n");
        Field("model", string.IsNullOrWhiteSpace(model) ? "whisper-1" : model.Trim());
        Field("language", language is null or "auto" ? null : language);
        Field("prompt", prompt);
        Field("response_format", "json");
        Text($"--{boundary}--\r\n");
        return (ms.ToArray(), "multipart/form-data; boundary=" + boundary);
    }

    /// <summary>"de-DE" -> "de"; empty or "auto" -> "auto" (Whisper detects the language).</summary>
    public static string Language(string tag)
    {
        var t = (tag ?? "").Trim().ToLowerInvariant();
        if (t.Length == 0 || t == "auto") return "auto";
        var i = t.IndexOfAny(new[] { '-', '_' });
        return i > 0 ? t.Substring(0, i) : t;
    }

    // Whisper writes markers instead of words for silence and noise: [BLANK_AUDIO], (music), [Musik], * Applaus * ...
    static readonly Regex Markers = new(@"\[[^\]]{1,40}\]|\((?:music|musik|applause|applaus|silence|stille|laughs?|lacht|noise|geräusch\w*|inaudible|unverständlich)\)|\*[^*]{1,30}\*",
                                         RegexOptions.IgnoreCase);

    /// <summary>The recognised text without Whisper's markers and with single spaces; empty when nothing was said.</summary>
    public static string CleanText(string text)
    {
        var t = Markers.Replace(text ?? "", " ");
        t = Regex.Replace(t, @"\s+", " ").Trim();
        if (Regex.IsMatch(t, @"^[\p{P}\s]*$")) return "";       // a bare punctuation mark is no dictation
        return t;
    }
}
