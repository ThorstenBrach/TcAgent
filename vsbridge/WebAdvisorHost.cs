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
        const int CmdWebAdvisor = 0x0131;   // cmdidWebAdvisor in TcAgentBridge.vsct
        static readonly string[] webKeys = { "TCAGENT_WEB_PORT", "TCAGENT_WEB_TARGET", "TCAGENT_WEB_PLC_PORT", "TCAGENT_WEB_LANGUAGE", "TCAGENT_WEB_CHAT", "TCAGENT_WEB_PAGE_EDIT", "TCAGENT_WEB_FRAME_ANCESTORS" };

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
            // never on the UI thread: a cold start can wait for seconds (the virus scanner)
            System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    var p = new Process { StartInfo = psi };
                    p.OutputDataReceived += (s, e) => { };
                    p.ErrorDataReceived += (s, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) { lock (webErrors) webErrors.Add(e.Data.Trim()); Log("Web Advisor: " + e.Data.Trim()); } };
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
            try { if (!p.HasExited) Process.Start(new ProcessStartInfo("taskkill", $"/T /F /PID {p.Id}") { CreateNoWindow = true, UseShellExecute = false }); } catch { }
        }

        /// <summary>One line for the settings page: does it run, and if not, why.</summary>
        internal string WebAdvisorState()
        {
            if (!WebAllowed) return T("Switched off.", "Ausgeschaltet.");
            if (WebRunning) return T("Runs on ", "Läuft auf ") + WebUrl;
            string error; lock (webErrors) error = webErrors.LastOrDefault();
            if (error != null) return T("Did not start: ", "Nicht gestartet: ") + error;
            return string.IsNullOrEmpty(TcUnitControl.SolutionPath()) ? T("Starts as soon as a project is open.", "Startet, sobald ein Projekt offen ist.") : T("Starts in a few seconds.", "Startet in wenigen Sekunden.");
        }

        /// <summary>Tools > Web Advisor and the menu of the chat: the page in the browser, or what is missing for it.</summary>
        internal void OpenWebAdvisor()
        {
            fmtGerman = UiGerman();
            if (!WebAllowed) { ShowSettings("webadvisor"); return; }
            if (WebRunning) { Process.Start(new ProcessStartInfo(WebUrl) { UseShellExecute = true }); return; }
            FormatMessage("Web Advisor: " + WebAdvisorState(), true);
        }

        void AddWebAdvisorCommand(OleMenuCommandService mcs) =>
            mcs.AddCommand(new System.ComponentModel.Design.MenuCommand((s, e) =>
            {
                try { OpenWebAdvisor(); } catch (Exception ex) { Log("Web Advisor: " + Inner(ex)); }
            }, new System.ComponentModel.Design.CommandID(CommandSet, CmdWebAdvisor)));
    }
}
