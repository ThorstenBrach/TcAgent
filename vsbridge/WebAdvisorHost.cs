// The web Advisor of the open project (TcAgent.exe serve, docs/WEB_ADVISOR.md, TcAgent-internal#654): when the settings allow it
// (TCAGENT_WEB = 1, default off), the IDE starts it with the project that is open and ends it with the project or the IDE.
//
// A look every three seconds compares what should run with what runs. So a changed setting, another project and a server that
// ended by itself are all the same case. What the server does - port, chat, target - it reads from the settings itself. When the
// IDE is killed, the server notices it (--parent) and ends too.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Threading;
using Microsoft.VisualStudio.Shell;

namespace TcAgentBridge
{
    public sealed partial class BridgePackage
    {
        const int CmdWebAdvisor = 0x0131, CmdIoQrCodes = 0x0121;   // cmdidWebAdvisor, cmdidIoQrCodes in TcAgentBridge.vsct
        static readonly string[] webKeys = { "TCAGENT_WEB_PORT", "TCAGENT_WEB_TARGET", "TCAGENT_WEB_PLC_PORT", "TCAGENT_WEB_LANGUAGE", "TCAGENT_WEB_LANGUAGES", "TCAGENT_WEB_CHAT", "TCAGENT_WEB_DOCS", "TCAGENT_WEB_DOC_FOLDER", "TCAGENT_WEB_VOICE", "TCAGENT_WEB_PHONE", "TCAGENT_WEB_PHONE_ADDRESS", "TCAGENT_WEB_PHONE_PORT", "TCAGENT_PROXY", "TCAGENT_NO_PROXY", "TCAGENT_WEB_CODE", "TCAGENT_WEB_CSS", "TCAGENT_WEB_PAGE_EDIT", "TCAGENT_WEB_FRAME_ANCESTORS" };

        DispatcherTimer webTimer;
        Process webProcess;
        string webRuns;                     // project and settings the running (or ended) server was started with
        DateTime webStarted;
        readonly List<string> webErrors = new List<string>();

        internal static bool WebAllowed => ChatControl.TcSetting("TCAGENT_WEB") == "1";
        static string WebUrl => "http://localhost:" + (int.TryParse(ChatControl.TcSetting("TCAGENT_WEB_PORT"), out var p) && p > 0 && p < 65536 ? p : 8851) + "/";
        bool WebRunning { get { try { return webProcess != null && !webProcess.HasExited; } catch { return false; } } }

        void StartWebAdvisor()
        {
            webTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(3) };
            webTimer.Tick += (s, e) => { try { WebAdvisorLook(); } catch (Exception ex) { Log("Web Advisor: " + Inner(ex)); webTimer.Interval = TimeSpan.FromMinutes(1); } };
            webTimer.Start();
        }

        void WebAdvisorLook()
        {
            if (stop) return;
            var solution = WebAllowed ? TcUnitControl.SolutionPath() : null;
            if (string.IsNullOrEmpty(solution)) { StopWebAdvisor(); webRuns = null; return; }
            var wanted = solution + "|" + string.Join("|", webKeys.Select(ChatControl.TcSetting));
            if (wanted == webRuns && (WebRunning || DateTime.Now - webStarted < TimeSpan.FromMinutes(1))) return;
            StopWebAdvisor();
            var exe = TcUnitControl.TcAgentExe();
            if (exe == null) return;
            webRuns = wanted; webStarted = DateTime.Now;
            lock (webErrors) webErrors.Clear();
            var psi = new ProcessStartInfo(exe, "serve --solution \"" + solution + "\" --parent " + Process.GetCurrentProcess().Id)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = new UTF8Encoding(false), StandardErrorEncoding = new UTF8Encoding(false)
            };
            ChatProxy.Apply(psi);          // its chat and a transcription service are reached like those of the TcAgent Chat
            // never on the UI thread: a cold start can wait for seconds (the virus scanner)
            System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    var p = new Process { StartInfo = psi };
                    p.OutputDataReceived += (s, e) => { };
                    p.ErrorDataReceived += (s, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) { if (!e.Data.StartsWith("[tcagent ")) lock (webErrors) webErrors.Add(e.Data.Trim()); Log("Web Advisor: " + e.Data.Trim()); } };
                    p.Start();
                    p.BeginOutputReadLine(); p.BeginErrorReadLine();
                    if (stop || webRuns != wanted) { EndTree(p); return; }     // another project meanwhile
                    webProcess = p;
                    Log("Web Advisor started for " + Path.GetFileName(solution) + " (pid " + p.Id + ")");
                }
                catch (Exception ex) { lock (webErrors) webErrors.Add(ex.Message); Log("Web Advisor: " + ex.Message); }
            });
        }

        void StopWebAdvisor()
        {
            var p = webProcess; webProcess = null;
            if (p != null) EndTree(p);
        }

        // the server with its chats (Claude Code and their TcAgent)
        static void EndTree(Process p)
        {
            try { if (!p.HasExited) Process.Start(new ProcessStartInfo(SystemPrograms.TaskKill, $"/T /F /PID {p.Id}") { CreateNoWindow = true, UseShellExecute = false }); } catch { }
        }

        /// <summary>One line for the settings page: does it run, and if not, why.</summary>
        internal string WebAdvisorState()
        {
            if (!WebAllowed) return T("Switched off.", "Ausgeschaltet.");
            if (WebRunning) return T("Runs on ", "Läuft auf ") + WebUrl;
            if (WebError() is string error) return T("Did not start: ", "Nicht gestartet: ") + error;
            return string.IsNullOrEmpty(TcUnitControl.SolutionPath()) ? T("Starts as soon as a project is open.", "Startet, sobald ein Projekt offen ist.") : T("Starts in a few seconds.", "Startet in wenigen Sekunden.");
        }

        /// <summary>The state on top of the settings page: a coloured dot, the text and what can be done; looked at every second while it is shown.</summary>
        System.Windows.FrameworkElement WebAdvisorStatusLine()
        {
            var dot = new System.Windows.Shapes.Ellipse { Width = 10, Height = 10, Margin = new System.Windows.Thickness(0, 0, 8, 0), VerticalAlignment = System.Windows.VerticalAlignment.Center };
            var text = new System.Windows.Controls.TextBlock { TextWrapping = System.Windows.TextWrapping.Wrap, VerticalAlignment = System.Windows.VerticalAlignment.Center, FontWeight = System.Windows.FontWeights.SemiBold };
            System.Windows.Controls.TextBlock Action(string label, Action act)
            {
                var link = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(label));
                link.Click += (s, e) => { try { act(); } catch (Exception ex) { Log("Web Advisor: " + Inner(ex)); } };
                return new System.Windows.Controls.TextBlock(link) { Margin = new System.Windows.Thickness(16, 0, 0, 0), VerticalAlignment = System.Windows.VerticalAlignment.Center };
            }
            var open = Action(T("Open in the browser", "Im Browser öffnen"), OpenWebAdvisor);
            var restart = Action(T("Restart", "Neu starten"), RestartWebAdvisor);
            var row = new System.Windows.Controls.DockPanel { Margin = new System.Windows.Thickness(0, 0, 0, 10), LastChildFill = true };
            System.Windows.Controls.DockPanel.SetDock(restart, System.Windows.Controls.Dock.Right);
            System.Windows.Controls.DockPanel.SetDock(open, System.Windows.Controls.Dock.Right);
            row.Children.Add(restart); row.Children.Add(open); row.Children.Add(dot); row.Children.Add(text);
            void Look()
            {
                var failed = WebAllowed && !WebRunning && WebError() != null;
                text.Text = WebAdvisorState();
                dot.Fill = !WebAllowed ? System.Windows.Media.Brushes.Gray : WebRunning ? System.Windows.Media.Brushes.SeaGreen : failed ? System.Windows.Media.Brushes.Firebrick : System.Windows.Media.Brushes.DarkOrange;
                open.Visibility = WebRunning ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
                restart.Visibility = WebRunning || failed ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
            }
            Look();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (s, e) => { try { Look(); } catch { } };
            row.Loaded += (s, e) => timer.Start();
            row.Unloaded += (s, e) => timer.Stop();
            return row;
        }

        /// <summary>The CSS file of the web Advisor in the editor of the IDE, a new one when there is none; the text says what comes next.</summary>
        static async System.Threading.Tasks.Task<string> EditWebCss(string exe, System.Windows.Controls.TextBox box)
        {
            var typed = Environment.ExpandEnvironmentVariables(box.Text.Trim());
            var file = typed.Length > 0 ? typed : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TcAgent", "web-advisor", "own.css");
            if (!file.EndsWith(".css", StringComparison.OrdinalIgnoreCase)) return T("Name a file that ends with .css.", "Bitte eine Datei angeben, die auf .css endet.");
            if (!File.Exists(file)) await System.Threading.Tasks.Task.Run(() => FmtRun(exe, "serve --new-css \"" + file + "\"", null));
            if (!File.Exists(file)) return T("Could not be created: ", "Ließ sich nicht anlegen: ") + file;
            if (typed.Length == 0) box.Text = file;
            (Package.GetGlobalService(typeof(EnvDTE.DTE)) as EnvDTE.DTE)?.ItemOperations.OpenFile(file);
            return T("Opened in the IDE. Save the settings and close this window, then edit it: an open page follows each time you save the file.",
                     "In der IDE geöffnet. Einstellungen speichern und dieses Fenster schließen, dann bearbeiten: Eine offene Seite folgt bei jedem Speichern der Datei.");
        }

        string WebError() { lock (webErrors) return webErrors.LastOrDefault(); }

        void RestartWebAdvisor()
        {
            StopWebAdvisor();
            webRuns = null;         // the next look, within three seconds, starts it
            lock (webErrors) webErrors.Clear();
        }

        /// <summary>Tools > Web Advisor and the menu of the chat: the page in the browser, or what is missing for it.</summary>
        internal void OpenWebAdvisor()
        {
            fmtGerman = UiGerman();
            if (!WebAllowed) { ShowSettings("webadvisor"); return; }
            if (WebRunning) { Process.Start(new ProcessStartInfo(WebUrl) { UseShellExecute = true }); return; }
            FormatMessage("Web Advisor: " + WebAdvisorState(), true);
        }

        /// <summary>The menu of an I/O device or terminal: the page with the QR codes, everything below the node is selected there (#652).</summary>
        void OpenIoQrCodes()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            fmtGerman = UiGerman();
            var phones = ChatControl.TcSetting("TCAGENT_WEB_PHONE");
            if (!WebAllowed || phones != "view" && phones != "chat")
            {
                SetStatus(T("TcAgent: the QR codes need the web Advisor and Connect a phone. Switch both on here.", "TcAgent: Die QR-Codes brauchen den Web Advisor und „Handy verbinden“. Beides hier einschalten."));
                ShowSettings("webadvisor"); return;
            }
            var nodes = SelectedPaths().Select(x => x.Path).Where(p => p.StartsWith("TIID^", StringComparison.Ordinal)).Take(20).ToList();
            if (!WebRunning) { FormatMessage("Web Advisor: " + WebAdvisorState(), true); return; }
            Process.Start(new ProcessStartInfo(WebUrl + "io?" + string.Join("&", nodes.Select(p => "pick=" + Uri.EscapeDataString(p.Substring(5))))) { UseShellExecute = true });
        }

        void AddWebAdvisorCommand(OleMenuCommandService mcs)
        {
            mcs.AddCommand(new System.ComponentModel.Design.MenuCommand((s, e) =>
            {
                try { OpenIoQrCodes(); } catch (Exception ex) { Log("QR codes for the I/Os: " + Inner(ex)); SetStatus("TcAgent: " + Inner(ex)); }
            }, new System.ComponentModel.Design.CommandID(CommandSet, CmdIoQrCodes)));
            mcs.AddCommand(new System.ComponentModel.Design.MenuCommand((s, e) =>
            {
                try { OpenWebAdvisor(); } catch (Exception ex) { Log("Web Advisor: " + Inner(ex)); }
            }, new System.ComponentModel.Design.CommandID(CommandSet, CmdWebAdvisor)));
        }
    }
}
