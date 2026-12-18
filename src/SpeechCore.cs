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

    /// <summary>%LOCALAPPDATA%\TcAgent\models\whisper - the downloaded models.</summary>
    public static string ModelFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TcAgent", "models", "whisper");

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
