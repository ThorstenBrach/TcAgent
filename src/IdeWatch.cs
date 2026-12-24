// Crash diagnostics for the attached IDE (devenv.exe / TcXaeShell.exe).
// When the IDE went away, the log only said "Connection to the IDE lost" - not whether it crashed or was closed, which
// tool ran, how busy the bridge was, or how many handles the IDE held. IdeWatch follows the attached IDE process:
//   - its exit: time, exit code with its meaning (0xC0000005 = access violation = crash), the running or last tool call
//     with its arguments, the bridge events of the last 60 s, the last resource sample and the peak;
//   - every 30 s a resource sample (private memory, handles, GDI and USER objects); a line in the log when a value
//     crosses a warning threshold (WPF crashes with an access violation when the GDI/USER objects run out) and every
//     10 minutes otherwise;
//   - a hint where to switch on crash dumps (WER LocalDumps) when they are off (docs/INSTALLATION.md, Troubleshooting).
// Each exit is also appended to logs\ide-exits.jsonl, and the next tool result tells the agent once.
//
// SPDX-License-Identifier: MIT
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace TcAgent;

public static class IdeWatch
{
    sealed class Sample
    {
        public DateTime Time;
        public long PrivateMb = -1;
        public int Handles = -1, Gdi = -1, User = -1;
        public override string ToString() =>
            $"private {(PrivateMb < 0 ? "?" : PrivateMb + " MB")}, handles {N(Handles)}, GDI objects {N(Gdi)}, USER objects {N(User)}";
        static string N(int v) => v < 0 ? "?" : v.ToString();
    }

    public sealed record ExitInfo(int Pid, string Process, DateTime Time, long? ExitCode, string Meaning, bool Crash, string Tool, string Text);

    static readonly object gate = new();
    static int pid, refusedPid;
    static string processName;
    static DateTime processStart;
    static SafeProcessHandle handle;
    static RegisteredWaitHandle registered;
    static WaitHandle exitEvent;
    static Timer sampler;
    static Sample last, peak;
    static DateTime lastLogged;
    static readonly HashSet<string> warned = new();

    static string runningTool, runningArgs, lastTool, lastArgs;
    static DateTime runningSince, lastEnded;
    static bool lastOk = true;
    static readonly Queue<DateTime> bridgeEvents = new();

    static ExitInfo lastExit;
    static bool exitReported = true;

    // warning thresholds: the per-process limit of GDI and USER objects is 10000 by default; a WPF application that hits it
    // fails in its render thread (MediaContextNotificationWindow, access violation)
    const int GdiWarn = 7000, UserWarn = 7000, HandleWarn = 50_000;

    /// <summary>Follows this IDE process (again, if it is another one than before). Cheap when nothing changed.</summary>
    public static void Watch(int idePid)
    {
        if (idePid <= 0) return;
        lock (gate)
        {
            if (idePid == pid && handle is { IsInvalid: false, IsClosed: false } || idePid == refusedPid) return;
            StopLocked();
            // SYNCHRONIZE for the exit event; an IDE at a higher integrity level (elevated) may refuse it - then the exit code
            // is polled every 5 s with the limited query right alone
            bool polled = false;
            var h = OpenProcess(ProcessQueryLimitedInformation | Synchronize, false, idePid);
            if (h.IsInvalid) { h.Dispose(); h = OpenProcess(ProcessQueryLimitedInformation, false, idePid); polled = true; }
            if (h.IsInvalid)
            {
                h.Dispose(); refusedPid = idePid;
                Log.Info($"IdeWatch: process {idePid} cannot be opened (error {Marshal.GetLastWin32Error()}) - its exit is not followed");
                return;
            }
            // the process has ended already (its id lives on while a handle is open): nothing to follow, and no second exit report
            if (GetExitCodeProcess(h, out var ended) && ended != 259) { h.Dispose(); refusedPid = idePid; return; }
            pid = idePid; handle = h; last = null; peak = null; warned.Clear(); lastLogged = DateTime.MinValue;
            try { using var p = System.Diagnostics.Process.GetProcessById(idePid); processName = p.ProcessName; processStart = p.StartTime; }
            catch { processName = "IDE"; processStart = DateTime.MinValue; }
            int watched = idePid;
            if (!polled)
            {
                exitEvent = new ProcessWait(h.DangerousGetHandle());
                registered = ThreadPool.RegisterWaitForSingleObject(exitEvent, (_, _) => OnExit(watched), null, Timeout.Infinite, true);
                sampler = new Timer(_ => TakeSample(watched), null, 0, 30_000);
            }
            else
            {
                int tick = 0;
                sampler = new Timer(_ =>
                {
                    if (Ended(watched)) { OnExit(watched); return; }
                    if (tick++ % 6 == 0) TakeSample(watched);
                }, null, 0, 5_000);
            }
            Log.Info($"IdeWatch: following {processName} (pid {idePid}{(polled ? ", exit polled" : "")}){DumpHint(processName, onlyWhenOff: true)}");
        }
    }

    /// <summary>A tool call starts (CallTool): the running call is named when the IDE ends meanwhile.</summary>
    public static void ToolStarted(string tool, JsonObject args)
    {
        lock (gate) { runningTool = tool; runningArgs = ArgsText(args); runningSince = DateTime.Now; }
    }

    public static void ToolEnded(string tool, bool ok)
    {
        lock (gate)
        {
            lastTool = tool; lastArgs = runningTool == tool ? runningArgs : null; lastEnded = DateTime.Now; lastOk = ok;
            if (runningTool == tool) runningTool = null;
        }
    }

    /// <summary>An event handed to the bridge in the IDE (e.g. tcunit_event of a test run): counted for the exit report.</summary>
    public static void BridgeEvent()
    {
        lock (gate)
        {
            var now = DateTime.Now;
            bridgeEvents.Enqueue(now);
            while (bridgeEvents.Count > 0 && now - bridgeEvents.Peek() > TimeSpan.FromSeconds(60)) bridgeEvents.Dequeue();
        }
    }

    /// <summary>Once after the IDE ended: a short note for the next tool result (what ended it, where the details are).</summary>
    public static string TakeExitNote()
    {
        lock (gate)
        {
            if (exitReported || lastExit == null || DateTime.Now - lastExit.Time > TimeSpan.FromMinutes(30)) return "";
            exitReported = true;
            return $"\nNOTE: {lastExit.Process} (pid {lastExit.Pid}) ended at {lastExit.Time:HH:mm:ss} with exit code {Code(lastExit.ExitCode)} - {lastExit.Meaning}" +
                   (lastExit.Tool != null ? $"; TcAgent call at that time: {lastExit.Tool}" : "") +
                   (lastExit.Crash ? ". The details are in the TcAgent log and logs\\ide-exits.jsonl - tell the user and attach them to a tc_feedback report; " +
                                     "do not repeat the last call blindly after the IDE is open again."
                                   : ".");
        }
    }

    public static ExitInfo LastExit { get { lock (gate) return lastExit; } }

    static void OnExit(int watched)
    {
        ExitInfo info;
        lock (gate)
        {
            if (watched != pid || handle == null) return;
            long? code = null;
            try { if (GetExitCodeProcess(handle, out var c)) code = c; } catch { }
            var (meaning, crash) = IdeExit.Meaning(code);
            var dump = crash ? NewDump(processName, watched, processStart) : null;
            var now = DateTime.Now;
            while (bridgeEvents.Count > 0 && now - bridgeEvents.Peek() > TimeSpan.FromSeconds(60)) bridgeEvents.Dequeue();
            string tool = runningTool != null ? $"{runningTool}{runningArgs} (running for {(now - runningSince).TotalSeconds:0} s)"
                        : lastTool != null ? $"{lastTool}{lastArgs} ({(lastOk ? "ended" : "failed")} {(now - lastEnded).TotalSeconds:0} s before)" : null;
            var lines = new List<string>
            {
                $"IDE EXIT: {processName} (pid {watched}, running since {processStart:HH:mm:ss}) ended at {now:HH:mm:ss.fff}, exit code {Code(code)} - {meaning}",
                "  TcAgent call: " + (runningTool != null ? "RUNNING " : "last ") + (tool ?? "none"),
                $"  bridge events in the last 60 s: {bridgeEvents.Count}",
                "  last resource sample: " + (last == null ? "none" : $"{last} at {last.Time:HH:mm:ss}"),
                "  peak: " + (peak == null ? "none" : peak.ToString()),
            };
            if (dump != null) lines.Add("  crash dump: " + dump);
            else if (crash) lines.Add("  " + DumpHint(processName, onlyWhenOff: false).Trim());
            foreach (var l in lines) Log.Info(l);
            info = lastExit = new ExitInfo(watched, processName, now, code, meaning, crash, tool, string.Join("\n", lines));
            exitReported = false;
            try
            {
                var rec = new JsonObject
                {
                    ["time"] = now.ToString("o"), ["pid"] = watched, ["process"] = processName, ["started"] = processStart.ToString("o"),
                    ["exitCode"] = Code(code), ["meaning"] = meaning, ["crash"] = crash, ["tool"] = tool, ["running"] = runningTool != null,
                    ["bridgeEvents60s"] = bridgeEvents.Count, ["last"] = last?.ToString(), ["peak"] = peak?.ToString(), ["dump"] = dump, ["tcagent"] = Program.ServerVersion
                };
                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TcAgent", "logs");
                Directory.CreateDirectory(dir);
                SharedFile.Append(Path.Combine(dir, "ide-exits.jsonl"), rec.ToJsonString() + Environment.NewLine);
            }
            catch (Exception ex) { Log.Info("IdeWatch: ide-exits.jsonl not written - " + ex.Message); }
            StopLocked();
        }
    }

    static void TakeSample(int watched)
    {
        try
        {
            lock (gate)
            {
                if (watched != pid || handle == null || handle.IsInvalid || handle.IsClosed) return;
                var s = new Sample { Time = DateTime.Now };
                if (GetProcessMemoryInfo(handle, out var mc, Marshal.SizeOf<ProcessMemoryCounters>())) s.PrivateMb = (long)(mc.PagefileUsage / (1024 * 1024));
                if (GetProcessHandleCount(handle, out var hc)) s.Handles = (int)hc;
                s.Gdi = (int)GetGuiResources(handle, 0);
                s.User = (int)GetGuiResources(handle, 1);
                if (s.Gdi == 0 && s.User == 0) { s.Gdi = -1; s.User = -1; }       // no access (or no windows): unknown, not zero
                last = s;
                peak ??= new Sample();
                peak.PrivateMb = Math.Max(peak.PrivateMb, s.PrivateMb); peak.Handles = Math.Max(peak.Handles, s.Handles);
                peak.Gdi = Math.Max(peak.Gdi, s.Gdi); peak.User = Math.Max(peak.User, s.User);
                var warn = new List<string>();
                if (s.Gdi >= GdiWarn && warned.Add("gdi")) warn.Add($"GDI objects {s.Gdi} (limit 10000)");
                if (s.User >= UserWarn && warned.Add("user")) warn.Add($"USER objects {s.User} (limit 10000)");
                if (s.Handles >= HandleWarn && warned.Add("handles")) warn.Add($"handles {s.Handles}");
                if (warn.Count > 0) Log.Error($"IdeWatch: {processName} (pid {pid}) uses many resources: {string.Join(", ", warn)} - {s}. " +
                                              "The IDE may crash soon; ask the user to save and restart it.");
                else if (DateTime.Now - lastLogged > TimeSpan.FromMinutes(10)) { lastLogged = DateTime.Now; Log.Info($"IdeWatch: {processName} (pid {pid}) {s}"); }
            }
        }
        catch (Exception ex) { Log.Info("IdeWatch sample: " + ex.Message); }
    }

    /// <summary>Polled mode: true once the process has an exit code (STILL_ACTIVE = 259 while it runs).</summary>
    static bool Ended(int watched)
    {
        lock (gate)
        {
            if (watched != pid || handle == null || handle.IsInvalid || handle.IsClosed) return false;
            return GetExitCodeProcess(handle, out var c) && c != 259;
        }
    }

    static void StopLocked()
    {
        try { sampler?.Dispose(); } catch { }
        try { registered?.Unregister(null); } catch { }
        try { exitEvent?.Dispose(); } catch { }
        try { handle?.Dispose(); } catch { }
        sampler = null; registered = null; exitEvent = null; handle = null; pid = 0;
    }

    static string Code(long? code) => code == null ? "?" : $"0x{code.Value:X8}";

    /// <summary>The dump Windows Error Reporting wrote for this process (name.exe.pid.dmp), null when there is none.</summary>
    static string NewDump(string process, int idePid, DateTime since)
    {
        try
        {
            var name = $"{(string.IsNullOrEmpty(process) ? "devenv" : process)}.exe";
            var folders = new List<string> { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CrashDumps") };
            using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\Windows Error Reporting\LocalDumps");
            using var sub = k?.OpenSubKey(name);
            foreach (var key in new[] { k, sub })
                if (key?.GetValue("DumpFolder") is string f && f.Length > 0) folders.Insert(0, Environment.ExpandEnvironmentVariables(f));
            return folders.Select(f => Path.Combine(f, $"{name}.{idePid}.dmp")).FirstOrDefault(f => File.Exists(f) && File.GetLastWriteTime(f) >= since);
        }
        catch (Exception ex) { Log.Info("IdeWatch: crash dump not looked up - " + ex.Message); return null; }
    }

    /// <summary>Where to switch on crash dumps for the IDE (Windows Error Reporting LocalDumps), when they are off.</summary>
    public static string DumpHint(string process, bool onlyWhenOff)
    {
        var exe = (string.IsNullOrEmpty(process) ? "devenv" : process) + ".exe";
        bool on = false;
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\Windows Error Reporting\LocalDumps");
            on = k != null && (k.GetValue("DumpFolder") != null || k.OpenSubKey(exe) != null);
        }
        catch { }
        if (on) return onlyWhenOff ? "" : $" Crash dumps of {exe} are on (WER LocalDumps): look in the dump folder (default %LOCALAPPDATA%\\CrashDumps).";
        return $" - crash dumps of {exe} are off: to get one, create the registry key HKLM\\SOFTWARE\\Microsoft\\Windows\\Windows Error Reporting\\LocalDumps\\{exe} " +
               "(as administrator; DumpType=2 for a full dump, DumpFolder optional) - see docs/INSTALLATION.md, Troubleshooting";
    }

    /// <summary>The arguments of a call, short: key=value for short values, the length for long texts (code, XML).</summary>
    public static string ArgsText(JsonObject a)
    {
        if (a == null || a.Count == 0) return "";
        var parts = new List<string>();
        foreach (var (k, v) in a)
        {
            if (k.Contains("password", StringComparison.OrdinalIgnoreCase) || k.Contains("secret", StringComparison.OrdinalIgnoreCase)) { parts.Add(k + "=***"); continue; }
            var s = v is JsonValue jv ? jv.ToString() : v?.ToJsonString() ?? "null";
            s = s.Replace("\r", " ").Replace("\n", " ");
            parts.Add(s.Length > 80 ? $"{k}=<{s.Length} chars>" : $"{k}={s}");
            if (parts.Count >= 8) { parts.Add("..."); break; }
        }
        return " [" + string.Join(" ", parts) + "]";
    }

    /// <summary>The process handle as a wait handle (signalled when the process ends); the handle stays owned by IdeWatch.</summary>
    sealed class ProcessWait : WaitHandle
    {
        public ProcessWait(IntPtr h) { SafeWaitHandle = new SafeWaitHandle(h, false); }
    }

    // ------------------------------------------------------------------ Win32
    const uint ProcessQueryLimitedInformation = 0x1000, Synchronize = 0x00100000;

    [StructLayout(LayoutKind.Sequential)]
    struct ProcessMemoryCounters
    {
        public uint cb, PageFaultCount;
        public UIntPtr PeakWorkingSetSize, WorkingSetSize, QuotaPeakPagedPoolUsage, QuotaPagedPoolUsage,
                       QuotaPeakNonPagedPoolUsage, QuotaNonPagedPoolUsage, PagefileUsage, PeakPagefileUsage;
    }

    [DllImport("kernel32.dll", SetLastError = true)] static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetExitCodeProcess(SafeProcessHandle h, out uint code);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetProcessHandleCount(SafeProcessHandle h, out uint count);
    [DllImport("user32.dll")] static extern uint GetGuiResources(SafeProcessHandle h, uint flags);
    [DllImport("psapi.dll", SetLastError = true)] static extern bool GetProcessMemoryInfo(SafeProcessHandle h, out ProcessMemoryCounters c, int size);
}
