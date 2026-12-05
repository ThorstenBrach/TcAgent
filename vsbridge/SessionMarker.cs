// "Previous session ended unexpectedly": every IDE with the bridge keeps a small marker file
// (%LOCALAPPDATA%\TcAgent\bridge\session.<pid>.txt) with its start, the last sign of life (every 10 s) and the last bridge
// command. A clean end (package disposed, process exit) deletes it. A marker whose process is gone was left by an IDE that
// crashed or was killed: the next start writes it to bridge.log, so the log no longer just ends and starts again.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace TcAgentBridge
{
    static class SessionMarker
    {
        static string file;
        static Timer timer;
        static DateTime started, processStart;
        static Func<string> current, last;

        public static void Start(string dir, string version, Action<string> log, Func<string> currentOp, Func<string> lastCommand)
        {
            try
            {
                var me = Process.GetCurrentProcess();
                foreach (var f in Directory.GetFiles(dir, "session.*.txt"))
                {
                    var report = Stale(f, me.Id);
                    if (report == null) continue;
                    log(report);
                    try { File.Delete(f); } catch { }
                }
                file = Path.Combine(dir, $"session.{me.Id}.txt");
                started = DateTime.Now;
                try { processStart = me.StartTime; } catch { processStart = DateTime.MinValue; }
                current = currentOp; last = lastCommand;
                Write(version, me.ProcessName);
                timer = new Timer(_ => Write(version, me.ProcessName), null, 10_000, 10_000);
                AppDomain.CurrentDomain.ProcessExit += (s, e) => End();
            }
            catch (Exception ex) { log("Session marker: " + ex.Message); }
        }

        /// <summary>A clean end of this IDE: the marker goes away.</summary>
        public static void End()
        {
            try { timer?.Dispose(); } catch { }
            timer = null;
            try { if (file != null) File.Delete(file); } catch { }
            file = null;
        }

        static void Write(string version, string process)
        {
            var f = file;
            if (f == null) return;
            try
            {
                var text = $"pid={Process.GetCurrentProcess().Id}\nprocess={process}\nversion={version}\nstarted={started:yyyy-MM-dd HH:mm:ss}\n" +
                           $"processStart={processStart:yyyy-MM-dd HH:mm:ss}\n" +
                           $"alive={DateTime.Now:yyyy-MM-dd HH:mm:ss}\nrunning={current?.Invoke() ?? "-"}\nlast={last?.Invoke() ?? "-"}\n";
                File.WriteAllText(f, text, new UTF8Encoding(false));
            }
            catch { }
        }

        /// <summary>The report for a marker whose IDE is gone (crashed or killed), null for a running one.</summary>
        static string Stale(string path, int myPid)
        {
            var name = Path.GetFileNameWithoutExtension(path);                    // session.<pid>
            if (!int.TryParse(name.Substring(name.IndexOf('.') + 1), out var pid) || pid == myPid) return null;
            var v = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var line in File.ReadAllLines(path))
                {
                    var i = line.IndexOf('=');
                    if (i > 0) v[line.Substring(0, i)] = line.Substring(i + 1);
                }
            }
            catch { return null; }
            if (Running(pid, v.TryGetValue("processStart", out var st) ? st : null)) return null;
            string G(string k) => v.TryGetValue(k, out var x) ? x : "?";
            return $"PREVIOUS SESSION ENDED UNEXPECTEDLY: {G("process")} pid {pid} (bridge {G("version")}, started {G("started")}) - no clean end " +
                   $"(crash or killed). Last sign of life {G("alive")}, bridge command then: {G("running")}, last bridge command: {G("last")}. " +
                   "The exit code and the TcAgent call of that moment are in the TcAgent log (IDE EXIT) and logs\\ide-exits.jsonl.";
        }

        /// <summary>true when the process still runs and is the same one (a pid can be reused by another process).</summary>
        static bool Running(int pid, string startedText)
        {
            try
            {
                using (var p = Process.GetProcessById(pid))
                {
                    if (p.HasExited) return false;
                    if (DateTime.TryParse(startedText, out var st))
                        try { return Math.Abs((p.StartTime - st).TotalSeconds) < 5; } catch { return true; }
                    return true;
                }
            }
            catch { return false; }
        }
    }
}
