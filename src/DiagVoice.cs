// Voice input of the web Advisor (TcAgent-internal#671): the browser of the person records, TcAgent turns the sound into text
// with what is set for the TcAgent Chat (chat-backends.json "voiceInput": the built-in Whisper or an external service). Windows
// voice typing (Win+H) writes into a window of this PC, so it is not offered here. Pure rules, linked into the unit tests; the
// recognition runs in its own process, DiagStt.cs. SPDX-License-Identifier: MIT
using System.Text.Json;
using System.Text.Json.Nodes;
using TcAgentBridge;

namespace TcAgent;

public static class DiagVoice
{
    public const int MaxSeconds = 120;
    /// <summary>16 kHz, mono, 16 bit - and a second more, a browser does not stop to the millisecond.</summary>
    public const int MaxBytes = (MaxSeconds + 1) * SpeechCore.SampleRate * 2;
    public const string ContentType = "application/octet-stream";

    /// <summary>What the page needs to know. Off = why there is no voice input, null when there is.</summary>
    public sealed record State(string Off, bool Leaves, bool AutoSend);

    internal static VoiceSettings Settings(string backendsJson)
    {
        try { return VoiceSettings.From(JsonNode.Parse(backendsJson ?? "{}")?["voiceInput"] is JsonObject o ? o.ToDictionary(p => p.Key, p => Plain(p.Value)) : null); }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException) { return new VoiceSettings(); }
    }

    static object Plain(JsonNode n) => n is not JsonValue v ? null : v.TryGetValue<bool>(out var b) ? b : v.TryGetValue<int>(out var i) ? i : v.TryGetValue<string>(out var s) ? s : null;

    internal static State Of(bool allowed, VoiceSettings v, SpeechCore.VoicePolicy policy, bool installed)
    {
        State No(string why) => new(why, false, false);
        if (!allowed) return No("switched off for the web Advisor (TcAgent settings, page Web Advisor)");
        if (policy?.Enabled == false) return No($"switched off by the {policy.EnabledBy} (voice.json)");
        if (!v.Enabled) return No("not set up (TcAgent settings, page Voice input)");
        if (v.UsesWindows) return No("Windows voice typing works in the TcAgent Chat only - choose Whisper or a service (TcAgent settings, page Voice input)");
        if (v.UsesApi) return policy?.Api == false ? No($"external services are switched off by the {policy.ApiBy} (voice.json)") : v.ApiUrl.Length == 0 ? No("the address of the service is missing (TcAgent settings, page Voice input)")
            : new State(null, !VoiceCore.IsLocal(v.ApiUrl), v.AutoSend);
        return installed ? new State(null, false, v.AutoSend) : No("the speech recognition is not installed (TcAgent settings, page Voice input)");
    }

    /// <summary>Only our own page sends sound: the header cannot come from a foreign page without asking first. null = accepted.</summary>
    public static string Refusal(string contentType, string requestHeader, long length) =>
        !string.Equals((contentType ?? "").Trim(), ContentType, StringComparison.OrdinalIgnoreCase) ? "only " + ContentType
        : requestHeader != "1" ? $"header {DiagRequests.RequestHeader}: 1 missing"
        : length > MaxBytes ? $"at most {MaxSeconds} s" : null;

    /// <summary>One line for "TcAgent.exe stt serve". Without a language in the settings the recognition finds it out: the language
    /// of the page says little about the one a person speaks.</summary>
    internal static JsonObject Request(VoiceSettings v, string model, byte[] pcm, string prompt)
    {
        var o = Engine(v, model);
        o["op"] = "transcribe"; o["pcm"] = Convert.ToBase64String(pcm); o["language"] = v.Language.Length == 0 ? "auto" : VoiceCore.ResolveLanguage(v.Language, null, null);
        if (v.Vocabulary && !string.IsNullOrEmpty(prompt)) o["prompt"] = prompt;
        return o;
    }

    /// <summary>Loads the model while the person still talks; null for a service.</summary>
    internal static JsonObject Load(VoiceSettings v, string model)
    {
        if (v.UsesApi) return null;
        var o = Engine(v, model); o["op"] = "load"; o["keepMinutes"] = Math.Max(1, v.KeepLoadedMinutes);
        return o;
    }

    static JsonObject Engine(VoiceSettings v, string model) => v.UsesApi
        ? new JsonObject { ["engine"] = "api", ["url"] = v.ApiUrl, ["apiModel"] = v.ApiModel, ["keyVar"] = v.ApiKeyVar }
        : new JsonObject { ["engine"] = "whisper", ["model"] = model, ["gpu"] = v.Gpu, ["keepMinutes"] = v.KeepLoadedMinutes };
}
