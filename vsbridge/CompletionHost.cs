// Inline completion in the ST editor (TcAgent-internal#587, #611): its settings and the built-in model server.
//
// %LOCALAPPDATA%\TcAgent\bridge\inline-completion.json (written by Settings > Inline completion, CompletionPage.cs):
//   enabled           false (default): no suggestions, no server, nothing installed
//   engine            "builtin" (default): llama.cpp's llama-server on this PC, installed by TcAgent.exe complete install
//                     | "api": an own OpenAI-compatible server (/v1/completions with prompt + suffix), local or in the network
//   model             0.5b | 1.5b (default) | 3b | 7b - a model of the download list - or the path of an own .gguf file
//   gpu               true (default): the graphics card (Vulkan) when there is one, else the CPU
//   keepLoadedMinutes 30 (default): the server ends after that many minutes without a suggestion and frees the memory;
//                     0 = it runs as long as the IDE
//   apiUrl, apiModel, apiKeyVar   the own server: address, model name, the NAME of the environment variable with the key
//   trigger           "auto" (default): after a typing pause | "hotkey": only on the hotkey
//   pauseMs           300 (default): the typing pause
//   hotkey            "Alt+OemPeriod" (default, Alt+.): asks for a suggestion, or another one while one is shown
//
// The server: started by the IDE on the first key in an ST editor (the model loads in 1-5 s), on 127.0.0.1 with a free port
// and a key of this start, in a job object so it ends with the IDE. TcAgent.exe never loads a model.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace TcAgentBridge
{
    internal sealed class CompletionSettings
    {
        public bool Enabled;
        public string Engine = "builtin";
        public string Model = DefaultModel;
        public bool Gpu = true;
        public int KeepLoadedMinutes = 30;
        public string ApiUrl = "", ApiModel = "", ApiKeyVar = "";
        public string Trigger = "auto";
        public int PauseMs = 300;
        public string Hotkey = "Alt+OemPeriod";
        /// <summary>Buttons (accept, another, dismiss) left of a suggestion box; off = only Tab/click/Esc.</summary>
        public bool Buttons = true;
        /// <summary>From how many lines a suggestion gets the buttons (and so always the box).</summary>
        public int ButtonsFromLines = 3;
        /// <summary>The project's types (structures, FB interfaces, enums, globals) as extra context, #612.</summary>
        public bool ProjectTypes = true;
        /// <summary>caret: at the caret, a box right of the code only when code is below | column: always in one column right of the code.</summary>
        public string Layout = "caret";
        /// <summary>syntax: the editor's syntax colours on a green tint | green: one green colour | grey: grey like VS Code.</summary>
        public string Look = "syntax";
        internal const string DefaultModel = "1.5b";
        internal const int MaxKeepLoadedMinutes = 240;

        public bool UsesApi => Engine == "api";
        public CompletionSettings Clone() => (CompletionSettings)MemberwiseClone();

        static string File => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TcAgent", "bridge", "inline-completion.json");

        static CompletionSettings current;
        static DateTime currentStamp;

        /// <summary>The saved settings (read again when the file changed).</summary>
        internal static CompletionSettings Current
        {
            get
            {
                DateTime stamp = DateTime.MinValue;
                try { if (System.IO.File.Exists(File)) stamp = System.IO.File.GetLastWriteTimeUtc(File); } catch { }
                if (current == null || stamp != currentStamp)
                {
                    current = Load();
                    currentStamp = stamp;
                }
                return current;
            }
        }

        static CompletionSettings Load()
        {
            try
            {
                if (System.IO.File.Exists(File) && new JavaScriptSerializer().DeserializeObject(System.IO.File.ReadAllText(File)) is Dictionary<string, object> d) return From(d);
            }
            catch { }
            return new CompletionSettings();
        }

        public static CompletionSettings From(IDictionary<string, object> d)
        {
            var v = new CompletionSettings();
            if (d == null) return v;
            string S(string k, string def) => d.TryGetValue(k, out var x) && x is string s ? s.Trim() : def;
            bool B(string k, bool def) => d.TryGetValue(k, out var x) && x is bool b ? b : def;
            int I(string k, int def, int min, int max) => d.TryGetValue(k, out var x) && int.TryParse(Convert.ToString(x, CultureInfo.InvariantCulture), out var n) ? Math.Max(min, Math.Min(max, n)) : def;
            v.Enabled = B("enabled", false);
            v.Engine = S("engine", "builtin").ToLowerInvariant() == "api" ? "api" : "builtin";
            v.Model = S("model", DefaultModel); if (v.Model.Length == 0) v.Model = DefaultModel;
            v.Gpu = B("gpu", true);
            v.KeepLoadedMinutes = I("keepLoadedMinutes", 30, 0, MaxKeepLoadedMinutes);
            v.ApiUrl = S("apiUrl", ""); v.ApiModel = S("apiModel", ""); v.ApiKeyVar = S("apiKeyVar", "");
            v.Trigger = S("trigger", "auto").ToLowerInvariant() == "hotkey" ? "hotkey" : "auto";
            v.PauseMs = I("pauseMs", 300, 100, 3000);
            v.Hotkey = S("hotkey", "Alt+OemPeriod"); if (v.Hotkey.Length == 0) v.Hotkey = "Alt+OemPeriod";
            v.Buttons = B("buttons", true);
            v.ButtonsFromLines = I("buttonsFromLines", 3, 1, 20);
            v.ProjectTypes = B("projectTypes", true);
            v.Layout = S("layout", "caret").ToLowerInvariant() == "column" ? "column" : "caret";
            var look = S("look", "syntax").ToLowerInvariant(); v.Look = look == "green" || look == "grey" ? look : "syntax";
            return v;
        }

        public Dictionary<string, object> ToJson() => new Dictionary<string, object>
        {
            ["enabled"] = Enabled, ["engine"] = Engine, ["model"] = Model, ["gpu"] = Gpu, ["keepLoadedMinutes"] = KeepLoadedMinutes,
            ["apiUrl"] = ApiUrl, ["apiModel"] = ApiModel, ["apiKeyVar"] = ApiKeyVar, ["trigger"] = Trigger, ["pauseMs"] = PauseMs, ["hotkey"] = Hotkey,
            ["buttons"] = Buttons, ["buttonsFromLines"] = ButtonsFromLines, ["projectTypes"] = ProjectTypes, ["layout"] = Layout, ["look"] = Look,
        };

        /// <summary>Writes the settings; null when saved, else the reason.</summary>
        internal static string Save(CompletionSettings s)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(File));
                System.IO.File.WriteAllText(File, new JavaScriptSerializer().Serialize(s.ToJson()) + "\n", new UTF8Encoding(false));
                current = s.Clone(); currentStamp = System.IO.File.GetLastWriteTimeUtc(File);
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }
    }

    /// <summary>The built-in llama-server: one per IDE process, started on demand, ended after the idle time and with the IDE.</summary>
    internal static class CompletionHost
    {
        internal static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TcAgent", "completion");
        internal static string ModelFolder => Path.Combine(Root, "models");

        static readonly object gate = new object();
        static Process server;
        static string serverKey, serverUrl, serverModel;
        static bool serverGpu, ready;
        static DateTime lastUse;
        static Timer idleTimer;
        static IntPtr job;
        internal static Action<string> Log = _ => { };

        /// <summary>The newest llama-server.exe installed by TcAgent.exe complete install (any build), null if none.</summary>
        internal static string ServerExe()
        {
            try
            {
                var dir = Path.Combine(Root, "server");
                if (!Directory.Exists(dir)) return null;
                return Directory.GetDirectories(dir).Where(d => !d.EndsWith(".part", StringComparison.OrdinalIgnoreCase))
                    .Select(d => Path.Combine(d, "llama-server.exe")).Where(System.IO.File.Exists).OrderByDescending(f => f, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
            }
            catch { return null; }
        }

        /// <summary>The model file of a setting: a path as it is, a model of the download list in the model folder (the same
        /// rule as CompletionCore.ModelPath in TcAgent.exe).</summary>
        internal static string ModelPath(string setting)
        {
            var s = (setting ?? "").Trim().Trim('"');
            if (s.Length == 0) s = CompletionSettings.DefaultModel;
            if (s.IndexOf('\\') >= 0 || s.IndexOf('/') >= 0 || s.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase))
                return Path.IsPathRooted(s) ? s : Path.Combine(ModelFolder, s);
            if (!System.Text.RegularExpressions.Regex.IsMatch(s, @"^[0-9.]+b$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) return null;
            return Path.Combine(ModelFolder, "qwen2.5-coder-" + s.ToLowerInvariant() + "-q8_0.gguf");
        }

        internal static bool Running { get { lock (gate) return server != null && !server.HasExited; } }

        /// <summary>The address and key of a server that is ready for the settings; starts one when there is none (the
        /// caller gets null until the model is loaded). why: what is missing, for the log.</summary>
        internal static (string Url, string Key) Ready(CompletionSettings cfg, out string why)
        {
            why = null;
            var model = ModelPath(cfg.Model);
            lock (gate)
            {
                lastUse = DateTime.UtcNow;
                if (server != null && !server.HasExited && (serverModel != model || serverGpu != cfg.Gpu)) StopLocked("settings changed");
                if (server != null && !server.HasExited) { if (ready) return (serverUrl, serverKey); why = "the model server is still loading"; return (null, null); }
                var exe = ServerExe();
                if (exe == null) { why = "the model server is not installed (Settings > Inline completion > Install)"; return (null, null); }
                if (model == null || !System.IO.File.Exists(model)) { why = "the model " + cfg.Model + " is not installed (Settings > Inline completion > Install)"; return (null, null); }
                StartLocked(exe, model, cfg);
                why = "the model server starts";
                return (null, null);
            }
        }

        static void StartLocked(string exe, string model, CompletionSettings cfg)
        {
            var port = FreePort();
            var key = Guid.NewGuid().ToString("N");
            var threads = Math.Max(2, Math.Min(8, Environment.ProcessorCount / 2));
            var args = $"-m \"{model}\" --host 127.0.0.1 --port {port} -c 8192 -np 1 --cache-reuse 256 --no-webui -t {threads} --api-key {key} " +
                       (cfg.Gpu ? "-ngl all -fa auto" : "--device none -ngl 0");
            var psi = new ProcessStartInfo(exe, args)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                WorkingDirectory = Path.GetDirectoryName(exe),
            };
            var p = Process.Start(psi);
            try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }   // the IDE and a TwinCAT runtime on this PC come first
            AddToJob(p);
            var tail = new Queue<string>();
            DataReceivedEventHandler keep = (s, e) => { if (e.Data == null) return; lock (tail) { tail.Enqueue(e.Data); while (tail.Count > 30) tail.Dequeue(); } };
            p.OutputDataReceived += keep; p.ErrorDataReceived += keep;
            p.BeginOutputReadLine(); p.BeginErrorReadLine();
            server = p; serverKey = key; serverUrl = "http://127.0.0.1:" + port; serverModel = model; serverGpu = cfg.Gpu; ready = false;
            Log($"model server started: {Path.GetFileName(model)}, {(cfg.Gpu ? "graphics card if there is one" : "CPU")}, port {port}, pid {p.Id}");
            var sw = Stopwatch.StartNew();
            var url = serverUrl;
            Task.Run(async () =>
            {
                while (sw.Elapsed < TimeSpan.FromSeconds(120))
                {
                    if (p.HasExited)
                    {
                        string last; lock (tail) last = string.Join(" | ", tail.Skip(Math.Max(0, tail.Count - 6)));
                        Log($"model server ended while loading (exit {p.ExitCode}): {last}");
                        return;
                    }
                    try
                    {
                        var rq = (HttpWebRequest)WebRequest.Create(url + "/health");
                        rq.Proxy = null; rq.Timeout = 1000;
                        using (var rs = (HttpWebResponse)rq.GetResponse())
                            if (rs.StatusCode == HttpStatusCode.OK)
                            {
                                // warm up: the first answer on the graphics card builds its shaders (seconds); without this the
                                // first questions of the user wait behind it and time out
                                var warm = Stopwatch.StartNew();
                                try { WarmUp(url, key); Log($"model server warmed up in {warm.ElapsedMilliseconds} ms"); }
                                catch (Exception ex) { Log($"model server warm-up failed after {warm.ElapsedMilliseconds} ms: {ex.Message}"); }
                                lock (gate) if (server == p) ready = true;
                                string devices; lock (tail) devices = string.Join(" | ", tail.Where(l => l.IndexOf("Vulkan", StringComparison.OrdinalIgnoreCase) >= 0 || l.IndexOf("offload", StringComparison.OrdinalIgnoreCase) >= 0).Take(4));
                                Log($"model server ready after {sw.ElapsedMilliseconds} ms" + (devices.Length > 0 ? ": " + devices : ""));
                                return;
                            }
                    }
                    catch { }
                    await Task.Delay(250);
                }
                Log("model server did not get ready within 120 s");
            });
            if (idleTimer == null) idleTimer = new Timer(_ => Idle(), null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
        }

        static void WarmUp(string url, string key)
        {
            var rq = (HttpWebRequest)WebRequest.Create(url + "/infill");
            rq.Method = "POST"; rq.ContentType = "application/json"; rq.Timeout = 120000; rq.ReadWriteTimeout = 120000; rq.Proxy = null;
            rq.Headers["Authorization"] = "Bearer " + key;
            var body = Encoding.UTF8.GetBytes("{\"input_prefix\":\"PROGRAM Main\\nVAR\\n  counter : INT;\\nEND_VAR\\ncounter := \",\"input_suffix\":\"\\n\",\"n_predict\":4,\"cache_prompt\":false}");
            using (var st = rq.GetRequestStream()) st.Write(body, 0, body.Length);
            using (var rs = rq.GetResponse()) { }
        }

        static void Idle()
        {
            var keep = CompletionSettings.Current.KeepLoadedMinutes;
            lock (gate)
            {
                if (server == null || server.HasExited || keep == 0) return;
                if (DateTime.UtcNow - lastUse > TimeSpan.FromMinutes(keep)) StopLocked($"{keep} min without a suggestion");
            }
        }

        internal static void Stop(string why) { lock (gate) StopLocked(why); }

        static void StopLocked(string why)
        {
            if (server == null) return;
            try { if (!server.HasExited) server.Kill(); } catch { }
            try { server.Dispose(); } catch { }
            server = null; ready = false;
            Log("model server stopped: " + why);
        }

        static int FreePort()
        {
            var l = new TcpListener(IPAddress.Loopback, 0);
            l.Start();
            try { return ((IPEndPoint)l.LocalEndpoint).Port; } finally { l.Stop(); }
        }

        // ------------------------------------------------------------ the job object: the server ends with the IDE
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr attrs, string name);
        [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr job, int cls, ref JOBOBJECT_EXTENDED_LIMIT_INFORMATION info, int size);
        [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
        [StructLayout(LayoutKind.Sequential)] struct JOBOBJECT_BASIC_LIMIT_INFORMATION { public long PerProcessUserTimeLimit, PerJobUserTimeLimit; public uint LimitFlags; public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize; public uint ActiveProcessLimit; public UIntPtr Affinity; public uint PriorityClass, SchedulingClass; }
        [StructLayout(LayoutKind.Sequential)] struct IO_COUNTERS { public ulong a, b, c, d, e, f; }
        [StructLayout(LayoutKind.Sequential)] struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION { public JOBOBJECT_BASIC_LIMIT_INFORMATION Basic; public IO_COUNTERS Io; public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed; }

        static void AddToJob(Process p)
        {
            try
            {
                if (job == IntPtr.Zero)
                {
                    job = CreateJobObject(IntPtr.Zero, null);
                    var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
                    info.Basic.LimitFlags = 0x2000;                    // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
                    SetInformationJobObject(job, 9 /* ExtendedLimitInformation */, ref info, Marshal.SizeOf(typeof(JOBOBJECT_EXTENDED_LIMIT_INFORMATION)));
                }
                AssignProcessToJobObject(job, p.Handle);
            }
            catch (Exception ex) { Log("job object: " + ex.Message); }
        }

        // ------------------------------------------------------------ status of TcAgent.exe complete
        internal sealed class Status
        {
            public bool Read, ServerInstalled;
            public bool? PolicyEnabled, PolicyApi;
            public string EnabledBy, ApiBy, Source;
            public int ServerMb = 30, UsedMb;
            public List<ModelInfo> Models = new List<ModelInfo>();
        }

        internal sealed class ModelInfo
        {
            public string Name, File, En, De; public int SizeMb; public bool Installed, Recommended;
        }

        /// <summary>TcAgent.exe complete status (empty when TcAgent.exe is not there or too old).</summary>
        internal static Status LoadStatus()
        {
            var st = new Status();
            try
            {
                var js = ChatControl.SttJson("complete status");
                if (js == null || js.ContainsKey("error")) return st;
                st.Read = true;
                if (js.TryGetValue("policy", out var po) && po is Dictionary<string, object> p)
                {
                    st.PolicyEnabled = p.TryGetValue("enabled", out var e) && e is bool be ? be : (bool?)null;
                    st.PolicyApi = p.TryGetValue("api", out var a) && a is bool ba ? ba : (bool?)null;
                    st.EnabledBy = p.TryGetValue("enabledBy", out var eb) ? eb as string : null;
                    st.ApiBy = p.TryGetValue("apiBy", out var ab) ? ab as string : null;
                    st.Source = p.TryGetValue("source", out var so) ? so as string : null;
                }
                if (js.TryGetValue("server", out var sv) && sv is Dictionary<string, object> s)
                {
                    st.ServerInstalled = s.TryGetValue("installed", out var i) && i is bool bi && bi;
                    if (s.TryGetValue("sizeMb", out var mb)) st.ServerMb = Convert.ToInt32(mb, CultureInfo.InvariantCulture);
                }
                if (js.TryGetValue("usedMb", out var u)) st.UsedMb = Convert.ToInt32(u, CultureInfo.InvariantCulture);
                if (js.TryGetValue("models", out var ms) && ms is System.Collections.ArrayList arr)
                    foreach (var m in arr.OfType<Dictionary<string, object>>())
                        st.Models.Add(new ModelInfo
                        {
                            Name = m["name"] as string, File = m["file"] as string, En = m["en"] as string, De = m["de"] as string,
                            SizeMb = Convert.ToInt32(m["sizeMb"], CultureInfo.InvariantCulture), Installed = m["installed"] is bool b && b,
                            Recommended = m["default"] is bool d && d,
                        });
            }
            catch (Exception ex) { Log("status: " + ex.Message); }
            return st;
        }
    }
}
