// TcAgent Changes - tool window with the diff of every change an agent made and that is not reviewed yet
// (TcAgent-internal#434): per changed object the blocks as a diff block (old lines red with "-", new lines green with "+",
// three context lines grey), Accept / Reject at each block, at each object and for everything (Accept all / Reject all).
// Accept keeps the code and marks it reviewed; Reject puts the old code back (refused for lines edited after the agent:
// conflict) and runs tc_check. The same decisions are available directly in the ST editor (ChangeOverlay.cs).
// The window does no TwinCAT work itself - it starts TcAgent.exe (src/CliChanges.cs):
//   changes list --solution <sln> [--history]                          the changes (JSON), again when .tcagent\changes changes
//   changes keep --solution <sln> [--path <p>] [--block <id>]          Accept (files only); without path: Accept all
//   changes revert --attach <pid> [--path <p>] [--block <id>]          Reject through this IDE + tc_check; without path: Reject all
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace TcAgentBridge
{
    [Guid("a7c41e2b-6d58-4f93-8b2a-1e5d9c3f7a64")]
    public sealed class ChangesPane : ToolWindowPane
    {
        public ChangesPane() : base(null)
        {
            Caption = "TcAgent Changes";
            ChatPane.SetIcon(this, ChatPane.CatalogImages, 572);     // KnownImageIds.CompareFiles
            Content = new ChangesControl();
        }
    }

    public sealed partial class BridgePackage
    {
        IVsWindowFrame changesFrame;
        const int CmdChanges = 0x0130;   // cmdidChanges in TcAgentBridge.vsct

        internal void ShowChanges(bool activate)
        {
            if (changesFrame != null && (activate ? changesFrame.Show() : changesFrame.ShowNoActivate()) == 0) return;
            try
            {
                var w = FindToolWindow(typeof(ChangesPane), 0, true);
                if (w?.Frame is IVsWindowFrame f) { changesFrame = f; Microsoft.VisualStudio.ErrorHandler.ThrowOnFailure(activate ? f.Show() : f.ShowNoActivate()); return; }
            }
            catch (Exception ex) { Log("FindToolWindow (Changes): " + Inner(ex) + " - creating window directly"); }
            var shell = (IVsUIShell)GetService(typeof(SVsUIShell)) ?? throw new Exception("SVsUIShell not available");
            var pane = new ChangesPane();
            Guid empty = Guid.Empty, persist = typeof(ChangesPane).GUID, auto = Guid.Empty;
            Microsoft.VisualStudio.ErrorHandler.ThrowOnFailure(shell.CreateToolWindow(
                (uint)__VSCREATETOOLWIN.CTW_fInitNew, 0, pane, ref empty, ref persist, ref auto, null, "TcAgent Changes", null, out var frame));
            changesFrame = frame;
            Microsoft.VisualStudio.ErrorHandler.ThrowOnFailure(activate ? frame.Show() : frame.ShowNoActivate());
            Log("Changes window created (IVsUIShell)");
        }

        void AddChangesCommand(OleMenuCommandService mcs) =>
            mcs.AddCommand(new System.ComponentModel.Design.MenuCommand((s, e) =>
            {
                try { ShowChanges(true); } catch (Exception ex) { Log("Changes window: " + Inner(ex)); }
            }, new System.ComponentModel.Design.CommandID(CommandSet, CmdChanges)));
    }

    public sealed class ChangesControl : UserControl
    {
        static readonly Brush AddedBack = Frozen(Color.FromArgb(70, 60, 180, 75));
        static readonly Brush RemovedBack = Frozen(Color.FromArgb(70, 220, 60, 50));
        static readonly Brush ConflictBack = Frozen(Color.FromArgb(70, 230, 140, 30));
        static readonly Brush Dim = Frozen(Color.FromRgb(128, 128, 128));
        static readonly FontFamily Mono = new FontFamily("Consolas");

        readonly StackPanel list = new StackPanel();
        readonly TextBlock status = new TextBlock { Margin = new Thickness(8, 4, 8, 4), TextWrapping = TextWrapping.Wrap };
        readonly TextBlock counter = new TextBlock { FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 12, 0) };
        readonly CheckBox history = new CheckBox { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        readonly Button acceptAll, rejectAll;
        readonly DispatcherTimer timer;
        readonly HashSet<string> collapsed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string sln, watchedDir;
        FileSystemWatcher watcher;
        volatile bool dirty = true;
        bool loading, busy;
        DateTime nextSolutionCheck;
        List<Dictionary<string, object>> groups = new List<Dictionary<string, object>>();

        public ChangesControl()
        {
            SetResourceReference(BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
            SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);

            var bar = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 4, 0, 4) };
            bar.Children.Add(counter);
            acceptAll = Btn("✓ " + T("Accept all", "Alle übernehmen"), T("Accept every open change: the code stays, marked as reviewed", "Alle offenen Änderungen übernehmen: der Code bleibt, als geprüft markiert"),
                            () => Decide(null, null, null, keep: true));
            rejectAll = Btn("✕ " + T("Reject all", "Alle ablehnen"), T("Reject every open change: the old code comes back (not atomic - each object on its own; the checkpoint export stays as safety net)",
                                                                       "Alle offenen Änderungen ablehnen: der alte Code kommt zurück (nicht atomar - Objekt für Objekt; der Checkpoint-Export bleibt als Sicherheitsnetz)"),
                            () => Decide(null, null, null, keep: false));
            bar.Children.Add(acceptAll);
            bar.Children.Add(rejectAll);
            history.Content = T("Show reviewed", "Geprüfte zeigen");
            history.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            history.Checked += (s, e) => dirty = true; history.Unchecked += (s, e) => dirty = true;
            bar.Children.Add(history);
            var refresh = Btn("⟳", T("Read again", "Neu laden"), () => dirty = true);
            DockPanel.SetDock(refresh, Dock.Right);
            bar.Children.Add(refresh);

            var scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
            var root = new DockPanel();
            DockPanel.SetDock(bar, Dock.Top); root.Children.Add(bar);
            var sep = new Border { Height = 1 }; sep.SetResourceReference(Border.BackgroundProperty, EnvironmentColors.ToolWindowBorderBrushKey);
            DockPanel.SetDock(sep, Dock.Top); root.Children.Add(sep);
            DockPanel.SetDock(status, Dock.Bottom); root.Children.Add(status);
            root.Children.Add(scroll);
            Content = root;

            timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(400) };
            timer.Tick += (s, e) => { try { Tick(); } catch (Exception ex) { status.Text = ex.Message; } };
            Loaded += (s, e) => { dirty = true; timer.Start(); };
            Unloaded += (s, e) => timer.Stop();
            Render();
        }

        // ------------------------------------------------------------ data

        void Tick()
        {
            if (DateTime.Now >= nextSolutionCheck)
            {
                nextSolutionCheck = DateTime.Now.AddSeconds(2);
                var s = TcUnitControl.SolutionPath();
                if (!string.Equals(s, sln, StringComparison.OrdinalIgnoreCase)) { sln = s; dirty = true; groups = new List<Dictionary<string, object>>(); Render(); }
                Watch();
            }
            if (dirty && !loading && !busy && !string.IsNullOrEmpty(sln)) Load();
        }

        void Watch()
        {
            var dir = string.IsNullOrEmpty(sln) ? null : Path.Combine(Path.GetDirectoryName(sln) ?? "", ".tcagent", "changes");
            if (dir == watchedDir && (watcher != null || dir == null)) return;
            watcher?.Dispose(); watcher = null; watchedDir = dir;
            if (dir == null) return;
            try
            {
                Directory.CreateDirectory(dir);
                watcher = new FileSystemWatcher(dir) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.DirectoryName };
                FileSystemEventHandler h = (s, e) => { if (!e.FullPath.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) dirty = true; };
                watcher.Changed += h; watcher.Created += h; watcher.Deleted += h; watcher.Renamed += (s, e) => dirty = true;
                watcher.EnableRaisingEvents = true;
            }
            catch (Exception ex) { BridgePackage.Instance?.LogLine("Changes window: watcher " + ex.Message); watchedDir = null; }
        }

        void Load()
        {
            loading = true; dirty = false;
            var solution = sln; bool hist = history.IsChecked == true;
            System.Threading.Tasks.Task.Run(() =>
            {
                List<Dictionary<string, object>> res = null; string error = null;
                try
                {
                    var (code, output) = RunCli($"changes list --solution \"{solution}\"" + (hist ? " --history" : ""), 20000);
                    var root = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(output) as Dictionary<string, object>;
                    if (root != null && root.TryGetValue("groups", out var g) && g is object[] arr) res = arr.OfType<Dictionary<string, object>>().ToList();
                    else error = Str(root, "text") ?? output;
                }
                catch (Exception ex) { error = ex.Message; }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    loading = false;
                    if (solution != sln) return;
                    if (res != null) { groups = res; Render(); }
                    if (error != null) status.Text = error;
                }));
            });
        }

        static (int code, string output) RunCli(string args, int timeoutMs)
        {
            var exe = TcUnitControl.TcAgentExe() ?? throw new Exception("TcAgent.exe not found");
            var psi = new ProcessStartInfo(exe, args)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
                StandardOutputEncoding = Encoding.UTF8,
            };
            using (var p = Process.Start(psi))
            {
                p.StandardInput.Close();
                var outTask = p.StandardOutput.ReadToEndAsync();
                p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } throw new Exception("TcAgent.exe " + args.Split(' ')[0] + " did not answer"); }
                return (p.ExitCode, outTask.Result);
            }
        }

        // ------------------------------------------------------------ actions

        /// <summary>Accept (keep) or reject (revert) one block, one object (block "all") or everything (path null).</summary>
        async void Decide(string path, string block, string group, bool keep)
        {
            if (busy || string.IsNullOrEmpty(sln)) return;
            if (path == null && !keep &&
                MessageBox.Show(T("Reject ALL open agent changes? The old code comes back, object by object.",
                                  "ALLE offenen Agent-Änderungen ablehnen? Der alte Code kommt zurück, Objekt für Objekt."),
                                "TcAgent Changes", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            busy = true; SetEnabled(false);
            status.Text = keep ? T("Accepting …", "Übernehme …") : T("Rejecting … (tc_check runs afterwards)", "Lehne ab … (danach läuft tc_check)");
            try
            {
                var sel = (path != null ? $" --path \"{path}\"" : "") + (block != null ? " --block " + block : "") + (group != null ? " --group " + group : "");
                var args = keep ? $"changes keep --solution \"{sln}\"" + sel
                                : $"changes revert --attach {Process.GetCurrentProcess().Id}" + sel;
                var (code, output) = await System.Threading.Tasks.Task.Run(() => RunCli(args, path == null ? 900000 : 180000));
                var r = new JavaScriptSerializer().DeserializeObject(output) as Dictionary<string, object>;
                var text = Str(r, "text") ?? output;
                var check = Str(r, "check");
                bool failed = code != 0 || (r != null && r.TryGetValue("ok", out var ok) && ok is bool b && !b);
                status.Text = text.Trim() + (check != null ? "\n" + FirstLine(check) : "");
                if (failed) MessageBox.Show(text, "TcAgent Changes", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (Exception ex) { status.Text = ex.Message; MessageBox.Show(ex.Message, "TcAgent Changes", MessageBoxButton.OK, MessageBoxImage.Error); }
            finally { busy = false; dirty = true; SetEnabled(true); }
        }

        /// <summary>Accept all / Reject all without the window (chat bar). Returns (ok, text).</summary>
        internal static async System.Threading.Tasks.Task<(bool Ok, string Text)> DecideAll(string solution, bool keep)
        {
            var args = keep ? $"changes keep --solution \"{solution}\"" : $"changes revert --attach {Process.GetCurrentProcess().Id}";
            var (code, output) = await System.Threading.Tasks.Task.Run(() => RunCli(args, 900000));
            var r = new JavaScriptSerializer().DeserializeObject(output) as Dictionary<string, object>;
            var text = (Str(r, "text") ?? output).Trim();
            if (Str(r, "check") is string check) text += "\n" + FirstLine(check);
            bool failed = code != 0 || (r != null && r.TryGetValue("ok", out var ok) && ok is bool b && !b);
            return (!failed, text);
        }

        void SetEnabled(bool on) { list.IsEnabled = on; acceptAll.IsEnabled = on; rejectAll.IsEnabled = on; }

        // ------------------------------------------------------------ view

        void Render()
        {
            list.Children.Clear();
            int open = 0, objects = 0;
            foreach (var g in groups)
            {
                var objs = Objs(g);
                if (objs.Count == 0) continue;
                var head = new TextBlock
                {
                    Text = $"{Str(g, "client")} · {T("since", "seit")} {Time(Str(g, "started"))}",
                    Foreground = Dim, Margin = new Thickness(8, 10, 8, 2), FontSize = 11,
                };
                list.Children.Add(head);
                foreach (var o in objs) { list.Children.Add(ObjectView(o, Str(g, "id"))); open += Int(o, "open"); objects++; }
            }
            counter.Text = open == 0 ? T("No open agent changes", "Keine offenen Agent-Änderungen")
                                     : $"{open} {T(open == 1 ? "open change" : "open changes", open == 1 ? "offene Änderung" : "offene Änderungen")} · {objects} {T(objects == 1 ? "object" : "objects", objects == 1 ? "Objekt" : "Objekte")}";
            acceptAll.Visibility = rejectAll.Visibility = open > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (list.Children.Count == 0)
                list.Children.Add(new TextBlock
                {
                    Margin = new Thickness(12), Foreground = Dim, TextWrapping = TextWrapping.Wrap,
                    Text = string.IsNullOrEmpty(sln) ? T("No solution is open.", "Keine Solution geöffnet.")
                         : T("When an agent changes code, the changes appear here as a diff (old / new) to accept or reject.",
                             "Wenn ein Agent Code ändert, erscheinen die Änderungen hier als Diff (alt / neu) zum Übernehmen oder Ablehnen."),
                });
        }

        UIElement ObjectView(Dictionary<string, object> o, string group)
        {
            var path = Str(o, "path") ?? "";
            var change = Str(o, "change"); var kind = Str(o, "kind");
            var blocks = Arr(o, "blocks");
            bool perBlock = kind == "st" && change == "changed";
            bool isOpen = Int(o, "open") > 0;
            var objectState = Str(o, "objectState");

            var box = new StackPanel { Margin = new Thickness(6, 2, 6, 6) };
            var head = new DockPanel { LastChildFill = true };
            var toggle = new Button
            {
                Content = collapsed.Contains(path) ? "▸" : "▾", Width = 20, Padding = new Thickness(0), BorderThickness = new Thickness(0), Background = Brushes.Transparent,
                Cursor = System.Windows.Input.Cursors.Hand, VerticalAlignment = VerticalAlignment.Center,
            };
            toggle.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            toggle.Click += (s, e) => { if (!collapsed.Remove(path)) collapsed.Add(path); Render(); };
            DockPanel.SetDock(toggle, Dock.Left); head.Children.Add(toggle);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            if (kind == "st")
                buttons.Children.Add(Btn("⇆ " + T("Compare", "Vergleichen"), T("Open the whole object side by side in the IDE's compare window: before the agent / now",
                                                                              "Das ganze Objekt nebeneinander im Vergleichsfenster der IDE: vor dem Agent / jetzt"),
                                         () => Compare(path, group)));
            if (isOpen)
            {
                buttons.Children.Add(Btn("✓ " + T("Accept", "Übernehmen"), T("Accept every open change of this object", "Alle offenen Änderungen dieses Objekts übernehmen"),
                                         () => Decide(path, "all", group, keep: true)));
                buttons.Children.Add(Btn("✕ " + T("Reject", "Ablehnen"), RejectTip(change), () => Decide(path, "all", group, keep: false)));
            }
            else buttons.Children.Add(new TextBlock { Text = StateText(perBlock ? Summary(blocks) : objectState), Foreground = Dim, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 6, 0) });
            DockPanel.SetDock(buttons, Dock.Right); head.Children.Add(buttons);

            var title = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            var segs = path.Split('^');
            var name = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(segs.Length >= 2 && !segs[segs.Length - 2].EndsWith("Project", StringComparison.Ordinal) && segs.Length > 3 ? segs[segs.Length - 2] + "." + segs.Last() : segs.Last()))
            { ToolTip = T("Open in the editor", "Im Editor öffnen") + "\n" + path };
            name.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, EnvironmentColors.ControlLinkTextBrushKey);
            name.Click += (s, e) => { try { BridgePackage.Instance?.OpenInEditor(path, null, 1); } catch (Exception ex) { status.Text = ex.Message; } };
            title.Inlines.Add(new System.Windows.Documents.Run(Icon(change) + " ") { FontWeight = FontWeights.SemiBold });
            title.Inlines.Add(new System.Windows.Documents.Bold(name));
            title.Inlines.Add(new System.Windows.Documents.Run("  " + ChangeText(change, kind) + (Str(o, "summary") is string sm ? " · " + sm : "")) { Foreground = Dim });
            head.Children.Add(title);
            box.Children.Add(head);

            if (collapsed.Contains(path)) return Frame(box);
            foreach (var b in blocks) box.Children.Add(BlockView(b, path, group, perBlock));
            if (blocks.Count == 0)
                box.Children.Add(new TextBlock
                {
                    Margin = new Thickness(24, 4, 4, 4), Foreground = Dim, TextWrapping = TextWrapping.Wrap,
                    Text = kind == "xml" ? T("Configuration changed (XML) - Reject restores the whole object.", "Konfiguration geändert (XML) - Ablehnen stellt das ganze Objekt wieder her.")
                         : kind == "sfc" ? T("Step chain changed - Reject restores the whole chain.", "Schrittkette geändert - Ablehnen stellt die ganze Kette wieder her.")
                         : change == "deleted" ? T("Deleted by the agent - Reject restores it from the backup.", "Vom Agent gelöscht - Ablehnen stellt es aus dem Backup wieder her.")
                         : T("No text difference.", "Kein Textunterschied."),
                });
            return Frame(box);
        }

        UIElement BlockView(Dictionary<string, object> b, string path, string group, bool perBlock)
        {
            var state = Str(b, "state") ?? "open";
            bool conflict = state == "conflict";
            var panel = new StackPanel { Margin = new Thickness(22, 4, 0, 4) };

            var head = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 2) };
            if (perBlock)
            {
                var bar = new StackPanel { Orientation = Orientation.Horizontal };
                if (state == "open" || conflict)
                {
                    bar.Children.Add(Btn("✓ " + T("Accept", "Übernehmen"), T("Accept this change (the code stays)", "Diese Änderung übernehmen (der Code bleibt)"),
                                         () => Decide(path, Str(b, "id"), group, keep: true)));
                    if (!conflict)
                        bar.Children.Add(Btn("✕ " + T("Reject", "Ablehnen"), T("Reject this change: the old lines come back", "Diese Änderung ablehnen: die alten Zeilen kommen zurück"),
                                             () => Decide(path, Str(b, "id"), group, keep: false)));
                }
                else bar.Children.Add(new TextBlock { Text = StateText(state), Foreground = Dim, Margin = new Thickness(6, 0, 6, 0) });
                if (state == "reverted")
                    bar.Children.Add(Btn("↷ " + T("Apply again", "Wieder einspielen"), T("Put the agent's lines back in", "Die Zeilen des Agents wieder einsetzen"), () => Undo(path, Str(b, "id"), group)));
                DockPanel.SetDock(bar, Dock.Right); head.Children.Add(bar);
            }
            var part = Str(b, "part") == "decl" ? T("Declaration", "Deklaration") : T("Implementation", "Implementierung");
            head.Children.Add(new TextBlock
            {
                Text = $"{part} · {T("line", "Zeile")} {Int(b, "newStart")}" + (conflict ? "  ⚠ " + T("changed after the agent - reject refused", "nach dem Agent geändert - Ablehnen nicht möglich") : ""),
                Foreground = conflict ? Brushes.DarkOrange : Dim, VerticalAlignment = VerticalAlignment.Center, FontSize = 11,
            });
            panel.Children.Add(head);

            var code = new StackPanel();
            int oldNo = Int(b, "oldStart"), newNo = Int(b, "newStart");
            var ctxBefore = Lines(b, "ctxBefore"); var ctxAfter = Lines(b, "ctxAfter");
            int ctxNo = newNo - ctxBefore.Count;
            foreach (var l in ctxBefore) code.Children.Add(Line(null, ctxNo++, " ", l, null));
            foreach (var l in Lines(b, "old")) code.Children.Add(Line(oldNo++, null, "-", l, RemovedBack));
            foreach (var l in Lines(b, "new")) code.Children.Add(Line(null, newNo++, "+", l, conflict ? ConflictBack : AddedBack));
            foreach (var l in ctxAfter) code.Children.Add(Line(null, newNo++, " ", l, null));
            var border = new Border { Child = code, BorderThickness = new Thickness(1), Padding = new Thickness(0, 2, 0, 2) };
            border.SetResourceReference(Border.BorderBrushProperty, EnvironmentColors.ToolWindowBorderBrushKey);
            if (state == "kept" || state == "reverted") border.Opacity = 0.55;
            panel.Children.Add(border);
            return panel;
        }

        /// <summary>The IDE's compare window (as for the diff link in the chat): the object before the agent left, the agent's version right.</summary>
        void Compare(string path, string group) => OpenCompare(sln, path, group, t => status.Text = t);

        /// <summary>Also used by the editor overlay (ChangeOverlay.cs).</summary>
        internal static async void OpenCompare(string solution, string path, string group, Action<string> report)
        {
            var status = new StatusSink(report);
            try
            {
                var (code, output) = await System.Threading.Tasks.Task.Run(() => RunCli($"changes diff --solution \"{solution}\" --path \"{path}\" --group {group}", 20000));
                var r = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(output) as Dictionary<string, object>;
                if (r == null || !r.ContainsKey("path")) { status.Text = Str(r, "text") ?? output; return; }
                var dir = Path.Combine(Path.GetTempPath(), "tcagent-diff");
                Directory.CreateDirectory(dir);
                var name = path.Split('^').Last();
                var stamp = DateTime.Now.ToString("HHmmssfff");
                var left = Path.Combine(dir, $"{stamp}-{name}-before.st"); var right = Path.Combine(dir, $"{stamp}-{name}-agent.st");
                File.WriteAllText(left, Str(r, "beforeText") ?? "", Encoding.UTF8); File.WriteAllText(right, Str(r, "afterText") ?? "", Encoding.UTF8);
                var diff = Package.GetGlobalService(typeof(SVsDifferenceService)) as IVsDifferenceService;
                if (diff == null) { status.Text = T("No compare window in this IDE - the files are in ", "Kein Vergleichsfenster in dieser IDE - die Dateien liegen in ") + dir; return; }
                var caption = "TcAgent Changes: " + name;
                diff.OpenComparisonWindow2(left, right, caption, path, T("Before the agent", "Vor dem Agent"), T("Written by the agent", "Vom Agent geschrieben"), caption, null,
                                           (uint)(__VSDIFFSERVICEOPTIONS.VSDIFFOPT_LeftFileIsTemporary | __VSDIFFSERVICEOPTIONS.VSDIFFOPT_RightFileIsTemporary));
            }
            catch (Exception ex) { status.Text = T("Compare: ", "Vergleichen: ") + ex.Message; }
        }

        sealed class StatusSink
        {
            readonly Action<string> report;
            public StatusSink(Action<string> r) { report = r; }
            public string Text { set { try { report?.Invoke(value); } catch { } } }
        }

        async void Undo(string path, string block, string group)
        {
            if (busy) return;
            busy = true; SetEnabled(false);
            try
            {
                var (code, output) = await System.Threading.Tasks.Task.Run(() =>
                    RunCli($"changes undo --attach {Process.GetCurrentProcess().Id} --path \"{path}\" --block {block} --group {group}", 180000));
                var r = new JavaScriptSerializer().DeserializeObject(output) as Dictionary<string, object>;
                status.Text = (Str(r, "text") ?? output).Trim();
            }
            catch (Exception ex) { status.Text = ex.Message; }
            finally { busy = false; dirty = true; SetEnabled(true); }
        }

        static UIElement Line(int? oldNo, int? newNo, string sign, string text, Brush back)
        {
            var g = new Grid { Background = back };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            void Cell(int col, string s, bool dim, TextAlignment align = TextAlignment.Left)
            {
                var t = new TextBlock { Text = s, FontFamily = Mono, FontSize = 12, TextAlignment = align, Margin = new Thickness(2, 0, 4, 0) };
                if (dim) t.Foreground = Dim; else t.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
                Grid.SetColumn(t, col); g.Children.Add(t);
            }
            Cell(0, oldNo?.ToString() ?? "", true, TextAlignment.Right);
            Cell(1, newNo?.ToString() ?? "", true, TextAlignment.Right);
            Cell(2, sign, back == null);
            Cell(3, (text ?? "").Replace("\t", "  "), back == null);
            return g;
        }

        static UIElement Frame(UIElement child)
        {
            var b = new Border { Child = child, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 2, 0, 4) };
            b.SetResourceReference(Border.BorderBrushProperty, EnvironmentColors.ToolWindowBorderBrushKey);
            return b;
        }

        static Button Btn(string text, string tip, Action click)
        {
            var b = new Button { Content = text, ToolTip = tip, Margin = new Thickness(3, 1, 3, 1), Padding = new Thickness(8, 1, 8, 1), MinHeight = 22 };
            b.SetResourceReference(BackgroundProperty, EnvironmentColors.ToolWindowButtonInactiveBrushKey);
            b.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            b.SetResourceReference(BorderBrushProperty, EnvironmentColors.ToolWindowBorderBrushKey);
            b.Click += (s, e) => click();
            return b;
        }

        // ------------------------------------------------------------ helpers

        List<Dictionary<string, object>> Objs(Dictionary<string, object> g) =>
            g != null && g.TryGetValue("objects", out var v) && v is object[] a
                ? a.OfType<Dictionary<string, object>>().Where(o => history.IsChecked == true || Int(o, "open") > 0).ToList()
                : new List<Dictionary<string, object>>();

        static List<Dictionary<string, object>> Arr(Dictionary<string, object> d, string k) =>
            d != null && d.TryGetValue(k, out var v) && v is object[] a ? a.OfType<Dictionary<string, object>>().ToList() : new List<Dictionary<string, object>>();
        static List<string> Lines(Dictionary<string, object> d, string k) =>
            d != null && d.TryGetValue(k, out var v) && v is object[] a ? a.Select(x => x?.ToString() ?? "").ToList() : new List<string>();
        static string Str(Dictionary<string, object> d, string k) => d != null && d.TryGetValue(k, out var v) && v != null ? v.ToString() : null;
        static int Int(Dictionary<string, object> d, string k) => d != null && d.TryGetValue(k, out var v) && v is int i ? i : 0;
        static string FirstLine(string s) { var i = s.IndexOf('\n'); return i < 0 ? s : s.Substring(0, i); }
        static string Time(string iso) => DateTime.TryParse(iso, out var t) ? (t.Date == DateTime.Today ? t.ToString("HH:mm") : t.ToString("dd.MM. HH:mm")) : iso;
        static Brush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

        static string Icon(string change) => change == "added" ? "+" : change == "deleted" ? "−" : "✎";
        static string ChangeText(string change, string kind) =>
            change == "added" ? T("new", "neu") : change == "deleted" ? T("deleted", "gelöscht") : T("changed", "geändert") + (kind == "st" ? "" : " (" + kind + ")");
        static string RejectTip(string change) =>
            change == "added" ? T("Reject: the new object is deleted again", "Ablehnen: das neue Objekt wird wieder gelöscht")
          : change == "deleted" ? T("Reject: the deleted object is restored from the backup", "Ablehnen: das gelöschte Objekt wird aus dem Backup wiederhergestellt")
          : T("Reject every open change of this object: the old code comes back", "Alle offenen Änderungen dieses Objekts ablehnen: der alte Code kommt zurück");
        static string Summary(List<Dictionary<string, object>> blocks) =>
            blocks.All(b => Str(b, "state") == "kept") ? "kept" : blocks.All(b => Str(b, "state") == "reverted") ? "reverted" : "mixed";
        static string StateText(string state) =>
            state == "kept" ? "✓ " + T("accepted", "übernommen") : state == "reverted" ? "✕ " + T("rejected", "abgelehnt")
          : state == "mixed" ? "✓✕ " + T("partly accepted", "teilweise übernommen") : state == "conflict" ? "⚠ " + T("conflict", "Konflikt") : state ?? "";
        static string T(string en, string de) => System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de" ? de : en;
    }
}
