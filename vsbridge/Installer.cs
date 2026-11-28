// TcAgentBridge - setup when installed via VSIX (no manual scripts):
//   1. Copy TcAgent.exe from the extension to %LOCALAPPDATA%\TcAgent\app\<version>\ (stable path for the AI clients;
//      the VS extension folder changes with every update)
//   2. Generate the interop assembly for the Automation Interface from the local TwinCAT installation (%LOCALAPPDATA%\TcAgent\lib\)
//      - it is derived from Beckhoff's type library and is therefore not redistributed
//   3. Set up the AI clients (setup-clients.ps1) - the first time only after asking, automatically on updates
// Runs in the background; result in the chat window and in %LOCALAPPDATA%\TcAgent\setup.log.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace TcAgentBridge
{
    static class Installer
    {
        static readonly string Local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TcAgent");
        static readonly string StateFile = Path.Combine(Local, "setup-state.json");
        static readonly string SetupLog = Path.Combine(Local, "setup.log");

        /// <summary>Source folder "tcagent" with TcAgent.exe: in the installed extension itself (VSIX in Visual Studio 2022) or -
        /// for the TwinCAT XAE Shell, whose bridge is installed without the server by install-xaeshell.ps1 - in the VSIX of the
        /// same version that is installed in Visual Studio 2022 (%LOCALAPPDATA%\Microsoft\VisualStudio\17.0_*\Extensions\*).
        /// So a double-click on the VSIX also updates the server for the XAE Shell. Empty for a developer installation.</summary>
        static string Source
        {
            get
            {
                if (source != null) return source;
                var s = FindSource();
                // cache only a hit: a VSIX installed in VS 2022 while the XAE Shell is running is still found later
                if (File.Exists(Path.Combine(s, "TcAgent.exe"))) source = s;
                return s;
            }
        }
        static string source;

        static string FindSource()
        {
            var own = Path.Combine(Path.GetDirectoryName(typeof(Installer).Assembly.Location) ?? "", "tcagent");
            if (File.Exists(Path.Combine(own, "TcAgent.exe"))) return own;
            try
            {
                var vs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "VisualStudio");
                if (!Directory.Exists(vs)) return own;
                foreach (var inst in Directory.GetDirectories(vs, "17.0_*"))
                {
                    var ext = Path.Combine(inst, "Extensions");
                    if (!Directory.Exists(ext)) continue;
                    foreach (var d in Directory.GetDirectories(ext))
                    {
                        var exe = Path.Combine(d, "tcagent", "TcAgent.exe");
                        var manifest = Path.Combine(d, "extension.vsixmanifest");
                        if (!File.Exists(exe) || !File.Exists(manifest)) continue;
                        var m = File.ReadAllText(manifest);
                        if (m.IndexOf("TcAgentBridge", StringComparison.OrdinalIgnoreCase) >= 0 &&
                            m.IndexOf("Version=\"" + BridgePackage.BridgeVersion + "\"", StringComparison.Ordinal) >= 0)
                            return Path.Combine(d, "tcagent");
                    }
                }
            }
            catch { }
            return own;
        }

        /// <summary>Version of the TcAgent.exe the chat and the AI clients start: from settings.json (written by the client
        /// setup, the single source), for older setups from the path app\&lt;version&gt; in mcp-claude.json. null if not set up.</summary>
        public static string RegisteredServerVersion()
        {
            try
            {
                var settings = Path.Combine(Local, "settings.json");
                if (File.Exists(settings))
                {
                    var js = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(settings));
                    if (js != null && js.TryGetValue("server", out var s) && s is Dictionary<string, object> server &&
                        server.TryGetValue("version", out var v) && v is string ver && ver.Length > 0) return ver;
                }
                var f = Path.Combine(Local, "mcp-claude.json");
                if (!File.Exists(f)) return null;
                var m = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(f), @"app[\\/]+([0-9][0-9.]*[0-9])[\\/]+TcAgent\.exe", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                return m.Success ? m.Groups[1].Value : null;
            }
            catch { return null; }
        }

        /// <summary>The registered server (settings.json "server"): version, exe, who registered it and when - null if not set up.</summary>
        public static Dictionary<string, object> RegisteredServer()
        {
            try
            {
                var settings = Path.Combine(Local, "settings.json");
                if (!File.Exists(settings)) return null;
                var js = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(settings));
                return js != null && js.TryGetValue("server", out var s) ? s as Dictionary<string, object> : null;
            }
            catch { return null; }
        }

        static string Field(Dictionary<string, object> d, string k) => d != null && d.TryGetValue(k, out var v) ? v as string : null;

        /// <summary>"0.56.0" -> 0.56.0 (a suffix such as "+abc" or "-dev" is ignored); null if it is not a version.</summary>
        public static Version ParseVersion(string v)
        {
            var m = System.Text.RegularExpressions.Regex.Match(v ?? "", @"^\d+(\.\d+){1,3}");
            return m.Success && Version.TryParse(m.Value, out var r) ? r : null;
        }

        /// <summary>The clients use a newer TcAgent than this extension (its TcAgent.exe still exists): an older extension -
        /// e.g. in the XAE Shell next to an updated Visual Studio 2022 - leaves the registration alone (#419). The text says why.</summary>
        public static string NewerRegistration()
        {
            var srv = RegisteredServer();
            var reg = ParseVersion(Field(srv, "version"));
            var own = ParseVersion(BridgePackage.BridgeVersion);
            var exe = Field(srv, "exe");
            if (reg == null || own == null || reg <= own || string.IsNullOrEmpty(exe) || !File.Exists(exe)) return null;
            var by = Field(srv, "registeredBy");
            var at = Field(srv, "registeredAt");
            return $"The AI clients use TcAgent {Field(srv, "version")}" + (by != null ? $" (registered by {by}{(at != null ? ", " + at : "")})" : "") +
                   $", newer than this extension ({BridgePackage.BridgeVersion} in {IdeName()}) - registration left unchanged. " +
                   "Update the extension in this IDE to the same version.";
        }

        /// <summary>Who ran the last client setup, for the chat's version info: "0.56.0 (Visual Studio extension 0.56.0, 2026-11-23 22:19:51)".</summary>
        public static string RegistrationInfo()
        {
            var srv = RegisteredServer();
            var v = Field(srv, "version");
            if (v == null) return null;
            var by = Field(srv, "registeredBy");
            var at = Field(srv, "registeredAt");
            return v + (by != null || at != null ? $" (registered by {by ?? "?"}{(at != null ? ", " + at : "")})" : "");
        }

        static string IdeName()
        {
            try { return Path.GetFileNameWithoutExtension(Process.GetCurrentProcess().MainModule.FileName) is string n && n.IndexOf("TcXaeShell", StringComparison.OrdinalIgnoreCase) >= 0 ? "TwinCAT XAE Shell" : "Visual Studio"; }
            catch { return "this IDE"; }
        }

        static void AppendSetupLog(string text)
        {
            try { File.AppendAllText(SetupLog, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {text}{Environment.NewLine}"); } catch { }
        }

        public static string AppDir => Path.Combine(Local, "app", BridgePackage.BridgeVersion);
        public static string Exe => Path.Combine(AppDir, "TcAgent.exe");
        public static bool IsVsixInstall => File.Exists(Path.Combine(Source, "TcAgent.exe"));

        /// <summary>On extension startup, on a background thread (it reads the extension folders). On the very first run, asks
        /// on the UI thread whether the AI clients should be set up.</summary>
        public static void OnStartup(Action<string> log, Action<string> notify)
        {
            if (!IsVsixInstall) return;
            var state = LoadState();
            bool consent = state.TryGetValue("consent", out var c) && c is bool b && b;
            bool asked = state.ContainsKey("consent");
            bool newVersion = !(state.TryGetValue("version", out var v) && (v as string) == BridgePackage.BridgeVersion);
            if (!asked)
            {
                var r = System.Windows.Application.Current.Dispatcher.Invoke(() => System.Windows.MessageBox.Show(
                    "TcAgent is installed.\n\nRegister TcAgent in the AI clients installed on this PC now?\n" +
                    "(Claude Desktop/Code, GitHub Copilot in VS and CLI, Gemini CLI, Codex CLI - only those found; " +
                    "every changed config file is backed up first)\n\nYou can do this later with \"Set up clients\" in the TcAgent Chat window.",
                    "Set up TcAgent", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question),
                    System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                consent = r == System.Windows.MessageBoxResult.Yes;
                state["consent"] = consent;
                SaveState(state);
            }
            // an older extension (e.g. the XAE Shell's next to an updated VS 2022) never moves the clients back to its version -
            // but its own app folder is still brought up to date: the extension's windows and menus (TcUnit window, Export /
            // Import ST, Knowledge) run app\<own version>\TcAgent.exe, and a rebuild with the same version number left them on
            // the old program (a newer CLI/MCP registration from the source folder kept every later copy from happening)
            bool newerRegistered = NewerRegistration() is string newer && Logged(newer);
            bool Logged(string text) { log("Installer: " + text); AppendSetupLog(text); return true; }
            if (newVersion && !newerRegistered || !File.Exists(Exe)) Task.Run(() => Run(consent && !newerRegistered, log, notify));
            else if (!StampCurrent())   // same version, rebuilt (developer builds), or a newer registration: only copy the new files
                Task.Run(() =>
                {
                    try { CopyApp(log); }
                    catch (IOException ex)
                    {
                        log("Installer: " + ex);
                        notify("TcAgent could not be updated because TcAgent.exe is still in use by an AI client (e.g. a desktop app). " +
                               "Quit the AI clients, then click \"⋯ > Set up clients\" in the TcAgent Chat window.");
                    }
                    catch (Exception ex) { log("Installer: " + ex); }
                });
        }

        /// <summary>Copy, generate the interop and (with consent) set up the clients. Also via the button in the chat window.</summary>
        public static void Run(bool setupClients, Action<string> log, Action<string> notify)
        {
            try
            {
                if (!IsVsixInstall) { notify("Developer installation: run setup-clients.ps1 from the source folder."); return; }
                // the own app folder first: the extension's windows and menus run it, whatever the clients are registered to
                CopyApp(log);
                if (NewerRegistration() is string newer) { AppendSetupLog(newer); notify("TcAgent: " + newer); return; }
                var interop = EnsureInterop(log);
                if (interop == null) notify("TcAgent: TwinCAT type library not found - is TwinCAT 3 XAE installed? Details: " + SetupLog);
                if (setupClients)
                {
                    var (code, output) = RunSetup();
                    File.WriteAllText(SetupLog, output);
                    var lines = output.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("- ")).ToList();
                    // the script found a newer registration itself (another IDE's extension registered it meanwhile)
                    var unchanged = output.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith("Registration left unchanged"));
                    if (code == 0 && unchanged != null) { notify("TcAgent: " + unchanged); return; }
                    notify(code == 0
                        ? $"TcAgent {BridgePackage.BridgeVersion} registered:\n  " + string.Join("\n  ", lines) + "\nRestart the AI clients you use; quit desktop apps completely (tray icon > Quit)."
                        : $"TcAgent: client setup failed (exit code {code}) - see {SetupLog}");
                }
                var state = LoadState();
                state["version"] = BridgePackage.BridgeVersion;
                SaveState(state);
                CleanupOldVersions(log);
            }
            catch (IOException ex) when (ex.Message.IndexOf("TcAgent.exe", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                // an AI client (Claude Desktop, Copilot ...) still runs the previous TcAgent.exe from this folder
                log("Installer: " + ex);
                notify("TcAgent could not be updated because TcAgent.exe is still in use by an AI client (e.g. a desktop app). " +
                       "Quit the AI clients (desktop apps: tray icon > Quit), then click \"⋯ > Set up clients\" in the TcAgent Chat window.");
            }
            catch (Exception ex) { log("Installer: " + ex); notify("TcAgent setup: " + ex.Message); }
        }

        static void CopyApp(Action<string> log)
        {
            // TcAgent.exe is only the small app host (same size in every build): compare all files of the extension
            // (size + time) so that a rebuild with the same version number is copied as well
            var stamp = SourceStamp();
            var stampFile = Path.Combine(AppDir, ".source-stamp");
            // files set aside by an earlier update: delete them once their process has ended
            if (Directory.Exists(AppDir))
                foreach (var old in Directory.GetFiles(AppDir, "*.old-*", SearchOption.AllDirectories))
                    try { File.Delete(old); } catch { }
            if (File.Exists(Exe) && File.Exists(stampFile) && File.ReadAllText(stampFile) == stamp) return;
            foreach (var f in Directory.GetFiles(Source, "*", SearchOption.AllDirectories))
            {
                var dst = Path.Combine(AppDir, f.Substring(Source.Length).TrimStart('\\'));
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                try { File.Copy(f, dst, true); }
                catch (IOException) when (File.Exists(dst))
                {
                    // an AI client (Claude, the TcAgent Chat ...) runs this TcAgent.exe: a running program can be renamed but
                    // not overwritten - set it aside (it keeps running), copy the new file; the next start deletes the old one
                    var aside = dst + ".old-" + DateTime.Now.ToString("yyyyMMddHHmmss");
                    File.Move(dst, aside);
                    File.Copy(f, dst, true);
                    log("in use, set aside: " + aside);
                }
            }
            try { File.WriteAllText(stampFile, stamp); } catch { }
            log("TcAgent copied to " + AppDir);
        }

        static bool StampCurrent()
        {
            try { var f = Path.Combine(AppDir, ".source-stamp"); return File.Exists(f) && File.ReadAllText(f) == SourceStamp(); }
            catch { return true; }
        }

        static string SourceStamp()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var f in Directory.GetFiles(Source, "*", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                var fi = new FileInfo(f);
                sb.Append(f.Substring(Source.Length)).Append('|').Append(fi.Length).Append('|').Append(fi.LastWriteTimeUtc.Ticks).Append('\n');
            }
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(sb.ToString()))).Replace("-", "");
        }

        static void CleanupOldVersions(Action<string> log)
        {
            var root = Path.Combine(Local, "app");
            foreach (var d in Directory.GetDirectories(root))
            {
                if (string.Equals(Path.GetFileName(d), BridgePackage.BridgeVersion, StringComparison.OrdinalIgnoreCase)) continue;
                // never a newer version than this extension: another IDE's extension installed and registered it (#419)
                if (ParseVersion(Path.GetFileName(d)) is Version dv && ParseVersion(BridgePackage.BridgeVersion) is Version own && dv > own) continue;
                // a client (TcAgent Chat, Claude Desktop ...) may still run TcAgent.exe from there: a recursive delete would remove
                // the not yet loaded DLLs under the running process and break it (every tool then fails with an empty error)
                if (InUse(Path.Combine(d, "TcAgent.exe"))) { log("old version still in use, kept: " + d); continue; }
                try { Directory.Delete(d, true); log("old version removed: " + d); }
                catch { /* still in use by a client - next time */ }
            }
        }

        static bool InUse(string exe)
        {
            if (!File.Exists(exe)) return false;
            try { using (new FileStream(exe, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) return false; }
            catch (IOException) { return true; }
            catch (UnauthorizedAccessException) { return true; }
        }

        static (int, string) RunSetup()
        {
            var script = Path.Combine(AppDir, "setup-clients.ps1");
            var psi = new ProcessStartInfo("powershell.exe",
                $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{script}\" -TcAgentExe \"{Exe}\" -RegisteredBy \"{IdeName()} extension {BridgePackage.BridgeVersion}\"")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                WorkingDirectory = AppDir
            };
            using (var p = Process.Start(psi))
            {
                var outTask = p.StandardOutput.ReadToEndAsync();
                var errTask = p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(120000)) { try { p.Kill(); } catch { } return (-1, "Timeout"); }
                return (p.ExitCode, outTask.Result + (errTask.Result.Length > 0 ? "\n--- Errors ---\n" + errTask.Result : ""));
            }
        }

        // ------------------------------------------------------------------ Interop from the TwinCAT type library
        [DllImport("oleaut32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void LoadTypeLibEx(string file, int regKind, [MarshalAs(UnmanagedType.Interface)] out object typeLib);

        public static string EnsureInterop(Action<string> log)
        {
            var dir = Path.Combine(Local, "lib");
            var file = Path.Combine(dir, "Interop.TCatSysManagerLib.dll");
            if (File.Exists(file)) return file;
            var tlb = FindTlb();
            if (tlb == null) { log("TCatSysManager.tlb not found"); return null; }
            Directory.CreateDirectory(dir);
            LoadTypeLibEx(tlb, 2 /* REGKIND_NONE */, out var typeLib);
            var sink = new Sink(dir, log);
            var ab = new TypeLibConverter().ConvertTypeLibToAssembly(typeLib, file, TypeLibImporterFlags.None, sink, null, null, "TCatSysManagerLib", null);
            ab.Save(Path.GetFileName(file));
            log("Interop generated: " + file + " from " + tlb);
            return file;
        }

        static string FindTlb()
        {
            var roots = new List<string>
            {
                @"C:\Program Files (x86)\Beckhoff\TwinCAT\3.1\Components\Base\TypeLib",
                @"C:\TwinCAT\3.1\Components\Base\TypeLib",
            };
            var tc = Environment.GetEnvironmentVariable("TWINCAT3DIR");
            if (!string.IsNullOrEmpty(tc)) roots.Add(Path.Combine(tc, "Components", "Base", "TypeLib"));
            foreach (var r in roots.Where(Directory.Exists))
            {
                var hit = Directory.GetFiles(r, "TCatSysManager.tlb", SearchOption.AllDirectories)
                    .OrderByDescending(f => Version.TryParse(Path.GetFileName(Path.GetDirectoryName(f)), out var v) ? v : new Version(0, 0))
                    .FirstOrDefault();
                if (hit != null) return hit;
            }
            return null;
        }

        sealed class Sink : ITypeLibImporterNotifySink
        {
            readonly string dir; readonly Action<string> log;
            public Sink(string dir, Action<string> log) { this.dir = dir; this.log = log; }
            public void ReportEvent(ImporterEventKind kind, int code, string msg) { if (kind != ImporterEventKind.NOTIF_TYPECONVERTED) log("TypeLib: " + msg); }
            public Assembly ResolveRef(object typeLib)
            {
                // convert dependent type libraries as well (stdole comes as a PIA from the GAC)
                var name = Marshal.GetTypeLibName((ITypeLib)typeLib);
                var file = Path.Combine(dir, "Interop." + name + ".dll");
                if (File.Exists(file)) return Assembly.LoadFrom(file);
                var ab = new TypeLibConverter().ConvertTypeLibToAssembly(typeLib, file, TypeLibImporterFlags.None, this, null, null, name, null);
                ab.Save(Path.GetFileName(file));
                return ab;
            }
        }

        // ------------------------------------------------------------------ State
        static Dictionary<string, object> LoadState()
        {
            try { if (File.Exists(StateFile)) return new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(StateFile)) ?? new Dictionary<string, object>(); }
            catch { }
            return new Dictionary<string, object>();
        }

        static void SaveState(Dictionary<string, object> s)
        {
            Directory.CreateDirectory(Local);
            File.WriteAllText(StateFile, new JavaScriptSerializer().Serialize(s));
        }
    }
}
