// The recognition for the voice input of the web Advisor (TcAgent-internal#671): one "TcAgent.exe stt serve" of its own, one
// request at a time. The sound is only in memory. The process ends by itself when it is not used, and with this server.
// SPDX-License-Identifier: MIT
using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using TcAgentBridge;

namespace TcAgent;

public sealed class DiagStt : IDisposable
{
    /// <summary>The program and its first arguments; a test puts another one here.</summary>
    internal static Func<ProcessStartInfo> Program = () => { var p = new ProcessStartInfo(Environment.ProcessPath!); p.ArgumentList.Add("stt"); p.ArgumentList.Add("serve"); return p; };

    readonly string solution;
    readonly SemaphoreSlim one = new(1, 1);
    readonly object gate = new();
    Process proc;
    bool closed;
    string prompt;

    public DiagStt(string solution) => this.solution = solution;

    static VoiceSettings Settings()
    {
        var f = Path.Combine(KnowledgeLayers.UserRoot, "chat-backends.json");
        try { return DiagVoice.Settings(File.Exists(f) ? File.ReadAllText(f) : null); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return new VoiceSettings(); }
    }

    static string Model(VoiceSettings v) => VoiceCore.UsableModel(v.Model, out _);

    /// <summary>Read again each time: a change in the settings counts without a restart.</summary>
    public static DiagVoice.State Now(bool allowed)
    {
        if (!allowed) return DiagVoice.Of(false, null, null, false);
        var v = Settings();
        return DiagVoice.Of(true, v, SpeechToText.Policy(), SpeechCore.RuntimeInstalled(SpeechCore.RuntimeFolder()) && Model(v) != null);
    }

    public void Load()
    {
        var v = Settings();
        if (DiagVoice.Load(v, Model(v)) is not { } rq || !one.Wait(0)) return;
        try { Ask(rq, TimeSpan.FromMinutes(1)); } finally { one.Release(); }
    }

    public string Text(byte[] pcm)
    {
        var v = Settings();
        VoiceCore.Normalize(pcm);                       // a quiet microphone
        var rq = DiagVoice.Request(v, Model(v), pcm, v.Vocabulary ? prompt ??= Names() : null);
        Array.Clear(pcm);
        if (!one.Wait(TimeSpan.FromSeconds(60))) throw new ArgumentException("another recording is still being recognised");
        try { return Ask(rq, TimeSpan.FromMinutes(2))["text"]?.ToString().Trim() ?? ""; } finally { one.Release(); }
    }

    JsonObject Ask(JsonObject rq, TimeSpan limit)
    {
        Process p;
        lock (gate)
        {
            if (closed) throw new ObjectDisposedException(nameof(DiagStt));
            if (proc == null || proc.HasExited) { proc?.Dispose(); proc = Start(); }
            p = proc;
        }
        try
        {
            p.StandardInput.WriteLine(rq.ToJsonString()); p.StandardInput.Flush();
            var line = p.StandardOutput.ReadLineAsync();
            if (!line.Wait(limit)) throw new IOException($"no answer from the speech recognition within {limit.TotalSeconds:0} s");
            var o = line.Result == null ? throw new IOException("the speech recognition has ended") : JsonNode.Parse(line.Result)!.AsObject();
            return o["error"] is { } e ? throw new ArgumentException(e.ToString()) : o;
        }
        catch (Exception ex) when (ex is IOException or AggregateException or System.Text.Json.JsonException)
        {
            // an answer that comes too late must not become the one of the next recording
            lock (gate) if (proc == p) End();
            throw new ArgumentException(ex.InnerException?.Message ?? ex.Message);
        }
    }

    static Process Start()
    {
        var psi = Program();
        psi.UseShellExecute = false; psi.CreateNoWindow = true;
        psi.RedirectStandardInput = psi.RedirectStandardOutput = psi.RedirectStandardError = true;
        psi.StandardInputEncoding = psi.StandardOutputEncoding = psi.StandardErrorEncoding = new UTF8Encoding(false);
        var p = Process.Start(psi) ?? throw new IOException("the speech recognition could not be started");
        p.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) Log.Info("web Advisor, stt: " + e.Data); };
        p.BeginErrorReadLine();
        return p;
    }

    /// <summary>The names of the PLC objects help the recognition, as in the TcAgent Chat.</summary>
    string Names()
    {
        var names = new List<string>();
        try
        {
            if (solution != null)
                foreach (var f in Directory.EnumerateFiles(solution, "*.plcproj", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 4, IgnoreInaccessible = true }).Take(20))
                    names.AddRange(VoiceCore.ObjectNames(File.ReadAllText(f)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return VoiceCore.Prompt(names.OrderBy(n => n.Equals("MAIN", StringComparison.OrdinalIgnoreCase) ? 0 : 1));
    }

    void End()
    {
        try { proc?.StandardInput.Close(); if (proc is { HasExited: false } && !proc.WaitForExit(500)) proc.Kill(true); } catch (Exception ex) when (ex is IOException or InvalidOperationException) { }
        proc?.Dispose(); proc = null;
    }

    public void Dispose() { lock (gate) { closed = true; End(); } }
}
