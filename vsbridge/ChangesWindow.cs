// TcAgent Changes - tool window with the diff of every change an agent made and that is not reviewed yet
// (TcAgent-internal#434). Left: a tree of the changed objects in the project structure with the open changes per folder
// (right-click on a folder: accept / reject the whole folder). Right: the selected object(s), in two views:
//   Side by side - like a merge tool: old code left, the agent's code right, rows aligned, ✓ / ✕ per block in the middle,
//                  long unchanged runs folded;
//   Below each other - the diff blocks as a list (old lines red with "-", new lines green with "+", three context lines grey).
// Accept / Reject at each block, at each object, per folder and for everything (Accept all / Reject all).
// Accept keeps the code and marks it reviewed; Reject puts the old code back (refused for lines edited after the agent:
// conflict) and runs tc_check. The same decisions are available directly in the ST editor (ChangeOverlay.cs).
// The window does no TwinCAT work itself - it starts TcAgent.exe (src/CliChanges.cs):
//   changes list --solution <sln> [--history] --full                   the changes (JSON, with whole texts), again when .tcagent\changes changes
//   changes keep --solution <sln> [--path <p>] [--block <id>]          Accept (files only); without path: Accept all
//   changes revert --no-check --attach <pid> [--path <p>] [--block <id>]   Reject through this IDE; without path: Reject all
//   changes check --attach <pid>                                       tc_check once nothing is open any more (Thorsten 2026-12-20:
//                                                                      no check after every single decision - it took seconds each)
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
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using TcAgent;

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
        static readonly Brush AddedBack = Frozen(Color.FromArgb(40, 60, 180, 75));
        static readonly Brush RemovedBack = Frozen(Color.FromArgb(40, 230, 60, 50));
        static readonly Brush AddedBar = Frozen(Color.FromRgb(47, 125, 67));
        static readonly Brush RemovedBar = Frozen(Color.FromRgb(200, 55, 45));
        static readonly Brush ConflictBar = Frozen(Color.FromRgb(220, 130, 20));
        static readonly Brush ConflictBack = Frozen(Color.FromArgb(70, 230, 140, 30));
        static readonly Brush Dim = Frozen(Color.FromRgb(128, 128, 128));
        static readonly FontFamily Mono = new FontFamily("Consolas");
        const double CodeSize = 13, CodeLine = 21;   // like the TwinCAT editor, not squeezed (Thorsten 2026-12-20)

        static readonly Brush FillerBack = Frozen(Color.FromArgb(14, 128, 128, 128));
        static readonly Brush GutterBack = Frozen(Color.FromArgb(18, 128, 128, 128));
        static readonly Brush SelectedBack = Frozen(Color.FromArgb(60, 0x3A, 0x86, 0xD8));

        internal static ChangesControl Instance { get; private set; }
        static bool sideBySide;                                    // view: side by side (merge) or below each other (list)
        readonly StackPanel list = new StackPanel();
        readonly TreeView tree = new TreeView { BorderThickness = new Thickness(0) };
        // "Aktionen": the user's decisions in order, each can be taken back (Thorsten 2026-12-20, tab beside "Struktur")
        readonly StackPanel actionsList = new StackPanel { Margin = new Thickness(0, 2, 0, 2) };
        ScrollViewer actionsScroll;
        TextBlock structureTab, actionsTab, gitTab;
        bool showActions, showGit;
        ScrollViewer gitScroll;
        Chip undoLast;
        List<Dictionary<string, object>> actions = new List<Dictionary<string, object>>();
        // which object is at the top of the code while scrolling: marked in the tree (blue bar + tint), not selected - a selection
        // would filter the code (Thorsten 2026-12-20, variant A)
        readonly List<(FrameworkElement View, string Tag)> contentViews = new List<(FrameworkElement, string)>();
        readonly Dictionary<string, TreeViewItem> treeItems = new Dictionary<string, TreeViewItem>(StringComparer.OrdinalIgnoreCase);
        TreeViewItem inViewItem;
        bool checkNeeded, checking;
        // the heads of objects and blocks with their buttons: kept at the visible right edge while the code scrolls sideways
        // (Thorsten 2026-12-20)
        List<FrameworkElement> pinned = new List<FrameworkElement>();   // while a slot is built: its own list
        // the content is drawn in slots (#641): one per object and per piece of a long diff, filled only when (nearly) in view and
        // kept as long as the data of the object is the same
        List<Slot> slots = new List<Slot>();
        Slot current;                                              // the slot being built: pieces of a long diff go into its Kids
        bool fillQueued;
        readonly RefreshGate gate = new RefreshGate();
        string shownKey;                                           // what Render drew last: the same data again draws nothing
        System.Windows.Shapes.Rectangle inViewBar;
        readonly HashSet<string> closedFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> unfolded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // folded unchanged runs opened by a click
        readonly Chip sideButton, listButton;
        ScrollViewer scroll;
        string selected;                                           // "obj|<group>|<path>", "dir|<group>|<prefix>", "cs|<group>" or null = everything
        // the changesets shown, oldest first: one per question of the TcAgent chat, one per session of other clients (#625)
        readonly Dictionary<string, int> csNo = new Dictionary<string, int>();
        readonly Dictionary<string, int> csOrd = new Dictionary<string, int>();     // every group, oldest first (tree order, cascade)
        readonly HashSet<string> csEarlier = new HashSet<string>();                 // changesets of earlier chats (their number repeats): grey badge
        bool building;
        readonly TextBlock status = new TextBlock { Margin = new Thickness(12, 4, 8, 6), TextWrapping = TextWrapping.Wrap };
        readonly TextBlock counter = new TextBlock { FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 12, 0) };
        readonly CheckBox history = new CheckBox { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        readonly Chip acceptAll, rejectAll;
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
            TaStyle.Part(this);          // the look of all windows of TcAgent (TaStyle.cs, #686)
            SetResourceReference(BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
            SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);

            var bar = new DockPanel { LastChildFill = false, Margin = new Thickness(4, 6, 6, 6) };
            bar.Children.Add(counter);
            acceptAll = Btn("✓ " + T("Accept all", "Alle übernehmen"), T("Accept every open change: the code stays, marked as reviewed", "Alle offenen Änderungen übernehmen: der Code bleibt, als geprüft markiert"),
                            () => Decide(null, null, null, keep: true));
            rejectAll = Btn("✕ " + T("Reject all", "Alle ablehnen"), T("Reject every open change: the old code comes back (not atomic - each object on its own; the checkpoint export stays as safety net)",
                                                                       "Alle offenen Änderungen ablehnen: der alte Code kommt zurück (nicht atomar - Objekt für Objekt; der Checkpoint-Export bleibt als Sicherheitsnetz)"),
                            () => Decide(null, null, null, keep: false));
            bar.Children.Add(acceptAll);
            bar.Children.Add(rejectAll);
            undoLast = Icon("\uE7A7", "↶", T("Undo", "Rückgängig"), () => Back(null, 0));
            undoLast.Margin = new Thickness(3, 1, 3, 1);
            bar.Children.Add(undoLast);
            history.Content = T("Show reviewed", "Geprüfte zeigen");
            history.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            history.Checked += (s, e) => dirty = true; history.Unchecked += (s, e) => dirty = true;
            bar.Children.Add(history);
            var refresh = Icon("\uE72C", "⟳", T("Read again", "Neu laden"), () => dirty = true);
            DockPanel.SetDock(refresh, Dock.Right);
            bar.Children.Add(refresh);
            listButton = Icon("\uE8FD", "☰", T("Below each other", "Untereinander") + "\n" + T("The changes as a list of diff blocks", "Die Änderungen als Liste von Diff-Blöcken"), () => SetView(false));
            sideButton = Icon("\uE89A", "◫", T("Side by side", "Nebeneinander") + "\n" + T("Old code left, new code right, like a merge tool", "Alter Code links, neuer Code rechts, wie beim Mergen"), () => SetView(true));
            DockPanel.SetDock(listButton, Dock.Right); DockPanel.SetDock(sideButton, Dock.Right);
            // one segmented switch: side by side | below each other
            sideButton.CornerRadius = new CornerRadius(6, 0, 0, 6); listButton.CornerRadius = new CornerRadius(0, 6, 6, 0);
            sideButton.Margin = new Thickness(3, 1, 0, 1); listButton.Margin = new Thickness(0, 1, 10, 1);
            bar.Children.Add(listButton); bar.Children.Add(sideButton);
            UpdateViewButtons();

            tree.SetResourceReference(BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
            tree.Padding = new Thickness(2, 6, 2, 6);
            tree.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            tree.SizeChanged += (s, e) => { if (e.WidthChanged) foreach (var t in csTitles) FitTitle(t); };
            tree.SelectedItemChanged += (s, e) =>
            {
                if (building) return;
                selected = (tree.SelectedItem as TreeViewItem)?.Tag as string;
                RenderContent();
                RenderActions();
            };
            scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
            tree.AddHandler(TreeViewItem.ExpandedEvent, new RoutedEventHandler((s, e) => Dispatcher.BeginInvoke(new Action(MarkInView), DispatcherPriority.Loaded)));
            tree.AddHandler(TreeViewItem.CollapsedEvent, new RoutedEventHandler((s, e) => Dispatcher.BeginInvoke(new Action(MarkInView), DispatcherPriority.Loaded)));
            scroll.ScrollChanged += (s, e) => { if (e.HorizontalChange != 0 || e.ViewportWidthChange != 0 || e.ExtentWidthChange != 0) UpdatePins(); };
            scroll.ScrollChanged += (s, e) => { if (e.VerticalChange != 0 || e.ExtentHeightChange != 0 || e.ViewportHeightChange != 0) MarkInView(); };
            scroll.ScrollChanged += (s, e) => { if (e.VerticalChange != 0 || e.ExtentHeightChange != 0 || e.ViewportHeightChange != 0) QueueFill(DispatcherPriority.Loaded); };
            IsVisibleChanged += (s, e) => { if (IsVisible) QueueFill(DispatcherPriority.Loaded); };
            var split = new Grid();
            split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(280), MinWidth = 120 });
            split.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 200 });
            var splitter = new GridSplitter { Width = 4, HorizontalAlignment = HorizontalAlignment.Stretch, ResizeBehavior = GridResizeBehavior.PreviousAndNext };
            splitter.SetResourceReference(BackgroundProperty, EnvironmentColors.ToolWindowBorderBrushKey);
            if (!SystemParameters.HighContrast) splitter.ClearValue(WidthProperty);
            TaStyle.Use(splitter, "Ta.SplitColumns");
            // left: the tabs "Struktur" (the tree) and "Aktionen" (the decisions in order)
            actionsScroll = new ScrollViewer { Content = actionsList, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Visibility = Visibility.Collapsed };
            actionsScroll.SetResourceReference(BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
            var tabs = new WrapPanel { Orientation = Orientation.Horizontal };          // wraps in a narrow pane
            structureTab = LeftTab(T("Structure", "Struktur"), () => ShowActions(false));
            actionsTab = LeftTab(T("Actions", "Aktionen"), () => ShowActions(true));
            gitTab = LeftTab("Git", () => ShowGit());
            tabs.Children.Add(structureTab); tabs.Children.Add(actionsTab); tabs.Children.Add(gitTab);
            gitScroll = new ScrollViewer { Content = GitPreview(), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Visibility = Visibility.Collapsed };
            gitScroll.SetResourceReference(BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
            var tabLine = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Child = tabs };
            tabLine.SetResourceReference(Border.BorderBrushProperty, EnvironmentColors.ToolWindowBorderBrushKey);
            var left = new DockPanel();
            DockPanel.SetDock(tabLine, Dock.Top); left.Children.Add(tabLine);
            var leftBody = new Grid(); leftBody.Children.Add(tree); leftBody.Children.Add(actionsScroll); leftBody.Children.Add(gitScroll);
            left.Children.Add(leftBody);
            var leftCard = TaStyle.Card(left); var codeCard = TaStyle.Card(scroll);
            split.Margin = new Thickness(8, 0, 8, 0);
            Grid.SetColumn(leftCard, 0); Grid.SetColumn(splitter, 1); Grid.SetColumn(codeCard, 2);
            split.Children.Add(leftCard); split.Children.Add(splitter); split.Children.Add(codeCard);
            var root = new DockPanel();
            DockPanel.SetDock(bar, Dock.Top); root.Children.Add(bar);
            DockPanel.SetDock(status, Dock.Bottom); root.Children.Add(status);
            root.Children.Add(split);
            Content = root;
            Instance = this;

            timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(400) };
            timer.Tick += (s, e) => { try { Tick(); } catch (Exception ex) { status.Text = ex.Message; } };
            Loaded += (s, e) => { Instance = this; dirty = true; timer.Start(); };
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
                if (!string.Equals(s, sln, StringComparison.OrdinalIgnoreCase)) { sln = s; dirty = true; groups = new List<Dictionary<string, object>>(); shownKey = null; Render(); }
                Watch();
                // the cost comes when the answer is finished, after its last write below .tcagent\changes (#642)
                var stamp = CostStamp();
                if (stamp != costSeen) { costSeen = stamp; dirty = true; }
            }
            if ((dirty || gate.Due(DateTime.UtcNow)) && !loading && !busy && !string.IsNullOrEmpty(sln)) Load();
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
                FileSystemEventHandler h = (s, e) => { if (!e.FullPath.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) gate.Touch(DateTime.UtcNow); };
                watcher.Changed += h; watcher.Created += h; watcher.Deleted += h; watcher.Renamed += (s, e) => gate.Touch(DateTime.UtcNow);
                watcher.EnableRaisingEvents = true;
            }
            catch (Exception ex) { BridgePackage.Instance?.LogLine("Changes window: watcher " + ex.Message); watchedDir = null; }
        }

        void Load()
        {
            loading = true; dirty = false; gate.Taken();
            var solution = sln; bool hist = history.IsChecked == true;
            System.Threading.Tasks.Task.Run(() =>
            {
                List<Dictionary<string, object>> res = null, acts = null; string error = null, key = null; bool needCheck = false;
                try
                {
                    var (code, output) = RunCli($"changes list --solution \"{solution}\" --full" + (hist ? " --history" : ""), 30000);
                    var root = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(output) as Dictionary<string, object>;
                    if (root != null && root.TryGetValue("groups", out var g) && g is object[] arr) res = arr.OfType<Dictionary<string, object>>().ToList();
                    else error = Str(root, "text") ?? output;
                    acts = Arr(root, "actions");
                    needCheck = root != null && root.TryGetValue("checkNeeded", out var cn) && cn is bool cb && cb;
                    if (res != null)
                    {
                        key = Hash(output);
                        var json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                        foreach (var o in res.SelectMany(x => Arr(x, "objects"))) o[SigKey] = Hash(json.Serialize(o));
                    }
                }
                catch (Exception ex) { error = ex.Message; }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    loading = false;
                    if (solution != sln) return;
                    if (res != null)
                    {
                        // written, but nothing changed that is shown (a second file event of the same write): keep the view
                        key += "|" + hist + "|" + Look() + "|" + CostStamp().Ticks + "|" + DateTime.Today.Ticks;
                        if (key == shownKey && selected?.StartsWith("path|", StringComparison.Ordinal) != true) return;
                        shownKey = key;
                    }
                    if (res != null) { groups = res; actions = acts ?? new List<Dictionary<string, object>>(); checkNeeded = needCheck; Render(); CheckWhenDone(); }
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
        async void Decide(string path, string block, string group, bool keep, string line = null)
        {
            if (busy || string.IsNullOrEmpty(sln)) return;
            if (path == null && !keep &&
                MessageBox.Show(T("Reject ALL open agent changes? The old code comes back, object by object.",
                                  "ALLE offenen Agent-Änderungen ablehnen? Der alte Code kommt zurück, Objekt für Objekt."),
                                "TcAgent Changes", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            busy = true; SetEnabled(false);
            status.Text = keep ? T("Accepting …", "Übernehme …") : T("Rejecting …", "Lehne ab …");
            try
            {
                var sel = (path != null ? $" --path \"{path}\"" : "") + (block != null ? " --block " + block : "") + (group != null ? " --group " + group : "") + (line != null ? " --line " + line : "");
                var args = keep ? $"changes keep --solution \"{sln}\"" + sel
                                : $"changes revert --no-check --attach {Process.GetCurrentProcess().Id}" + sel;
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
            var args = keep ? $"changes keep --solution \"{solution}\"" : $"changes revert --no-check --attach {Process.GetCurrentProcess().Id}";
            var (code, output) = await System.Threading.Tasks.Task.Run(() => RunCli(args, 900000));
            var r = new JavaScriptSerializer().DeserializeObject(output) as Dictionary<string, object>;
            var text = (Str(r, "text") ?? output).Trim();
            if (Str(r, "check") is string check) text += "\n" + FirstLine(check);
            bool failed = code != 0 || (r != null && r.TryGetValue("ok", out var ok) && ok is bool b && !b);
            return (!failed, text);
        }

        /// <summary>Accept / reject every open object below a folder of the tree, object by object.</summary>
        async void DecideFolder(string group, string prefix, bool keep)
        {
            if (busy || string.IsNullOrEmpty(sln)) return;
            var targets = Entries().Where(x => x.Group == group && Int(x.O, "open") > 0 && InFolder(Str(x.O, "path"), prefix)).ToList();
            if (targets.Count == 0) return;
            if (!keep && MessageBox.Show(T($"Reject the open changes of {targets.Count} object(s) in this folder? The old code comes back, object by object.",
                                           $"Die offenen Änderungen von {targets.Count} Objekt(en) in diesem Ordner ablehnen? Der alte Code kommt zurück, Objekt für Objekt."),
                                         "TcAgent Changes", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            busy = true; SetEnabled(false);
            var report = new StringBuilder(); bool failed = false;
            var batch = DateTime.Now.Ticks.ToString();                     // one action in the list for the whole folder
            var folderOpt = $" --folder \"{prefix}\" --batch {batch}";
            try
            {
                foreach (var (o, _) in targets)
                {
                    var path = Str(o, "path");
                    status.Text = (keep ? T("Accepting ", "Übernehme ") : T("Rejecting ", "Lehne ab: ")) + path.Split('^').Last() + " …";
                    var args = (keep ? $"changes keep --solution \"{sln}\" --path \"{path}\" --block all --group {group}"
                                     : $"changes revert --no-check --attach {Process.GetCurrentProcess().Id} --path \"{path}\" --block all --group {group}") + folderOpt;
                    var (code, output) = await System.Threading.Tasks.Task.Run(() => RunCli(args, 180000));
                    var r = new JavaScriptSerializer().DeserializeObject(output) as Dictionary<string, object>;
                    bool bad = code != 0 || (r != null && r.TryGetValue("ok", out var ok) && ok is bool b && !b);
                    failed |= bad;
                    report.AppendLine((bad ? "✕ " : "✓ ") + path.Split('^').Last() + ": " + FirstLine((Str(r, "text") ?? output).Trim()));
                }
                status.Text = report.ToString().Trim();
                if (failed) MessageBox.Show(report.ToString(), "TcAgent Changes", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (Exception ex) { status.Text = ex.Message; MessageBox.Show(ex.Message, "TcAgent Changes", MessageBoxButton.OK, MessageBoxImage.Error); }
            finally { busy = false; dirty = true; SetEnabled(true); }
        }

        /// <summary>Accept / reject a whole changeset. Rejecting an earlier one while a later changeset changed the same objects
        /// rejects the later ones first, after asking (like undo with later actions, #625).</summary>
        async void DecideChangeset(string group, bool keep)
        {
            if (busy || string.IsNullOrEmpty(sln)) return;
            var all = Entries();
            var mine = all.Where(x => x.Group == group).Select(x => (Str(x.O, "path") ?? "").ToLowerInvariant()).ToHashSet();
            int no = csOrd.TryGetValue(group, out var n0) ? n0 : 0;
            var later = keep ? new List<string>() :
                csOrd.Where(p => p.Value > no && all.Any(x => x.Group == p.Key && Int(x.O, "open") > 0 && mine.Contains((Str(x.O, "path") ?? "").ToLowerInvariant())))
                    .OrderByDescending(p => p.Value).Select(p => p.Key).ToList();
            if (!keep)
            {
                var q = later.Count == 0
                    ? T($"Reject changeset {CsLabel(group)}? The old code comes back, object by object.", $"Changeset {CsLabel(group)} ablehnen? Der alte Code kommt zurück, Objekt für Objekt.")
                    : T($"The later changeset(s) {string.Join(", ", later.Select(CsLabel))} changed the same objects. Reject them first, then {CsLabel(group)}?",
                        $"Die späteren Changesets {string.Join(", ", later.Select(CsLabel))} haben dieselben Objekte geändert. Diese zuerst ablehnen, danach {CsLabel(group)}?");
                if (MessageBox.Show(q, "TcAgent Changes", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            }
            busy = true; SetEnabled(false);
            var report = new StringBuilder(); bool failed = false;
            try
            {
                foreach (var g in later.Concat(new[] { group }))
                {
                    status.Text = (keep ? T("Accepting ", "Übernehme ") : T("Rejecting ", "Lehne ab: ")) + CsLabel(g) + " …";
                    var args = keep ? $"changes keep --solution \"{sln}\" --group {g}"
                                    : $"changes revert --no-check --attach {Process.GetCurrentProcess().Id} --group {g}";
                    var (code, output) = await System.Threading.Tasks.Task.Run(() => RunCli(args, 900000));
                    var r = new JavaScriptSerializer().DeserializeObject(output) as Dictionary<string, object>;
                    bool bad = code != 0 || (r != null && r.TryGetValue("ok", out var ok) && ok is bool b && !b);
                    failed |= bad;
                    report.AppendLine((bad ? "✕ " : "✓ ") + CsLabel(g) + ": " + FirstLine((Str(r, "text") ?? output).Trim()));
                    if (bad) break;
                }
                status.Text = report.ToString().Trim();
                if (failed) MessageBox.Show(report.ToString(), "TcAgent Changes", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (Exception ex) { status.Text = ex.Message; MessageBox.Show(ex.Message, "TcAgent Changes", MessageBoxButton.OK, MessageBoxImage.Error); }
            finally { busy = false; dirty = true; SetEnabled(true); }
        }

        void SetEnabled(bool on)
        {
            list.IsEnabled = on; tree.IsEnabled = on; acceptAll.IsEnabled = on; rejectAll.IsEnabled = on; actionsList.IsEnabled = on;
            undoLast.IsEnabled = on && actions.Any(a => !Bool(a, "undone"));
        }

        // ------------------------------------------------------------ actions (the decisions in order, Thorsten 2026-12-20)

        TextBlock LeftTab(string text, Action click)
        {
            var t = new TextBlock { Text = text, Padding = new Thickness(10, 4, 10, 3), Cursor = System.Windows.Input.Cursors.Hand, FontSize = 12.5 };
            t.MouseLeftButtonUp += (s, e) => click();
            return t;
        }

        void ShowActions(bool on)
        {
            showActions = on; showGit = false;
            if (on) RenderActions();                               // not drawn while the tab is hidden
            tree.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
            actionsScroll.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            gitScroll.Visibility = Visibility.Collapsed;
            PaintTabs();
        }

        void ShowGit()
        {
            showActions = false; showGit = true;
            tree.Visibility = Visibility.Collapsed; actionsScroll.Visibility = Visibility.Collapsed; gitScroll.Visibility = Visibility.Visible;
            PaintTabs();
        }

        /// <summary>The tab "Git" for now: what it is going to do (TcAgent-internal#627, Thorsten 2026-12-20: tab with a
        /// "Coming soon" pill only, the function comes after the merge of the change review).</summary>
        UIElement GitPreview()
        {
            var p = new StackPanel { Margin = new Thickness(10, 10, 10, 10) };
            var head = new TextBlock { Text = T("Commit agent changes with Git", "Agent-Änderungen mit Git committen"), FontWeight = FontWeights.SemiBold, FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
            head.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            p.Children.Add(head);
            p.Children.Add(new TextBlock { Text = T("Coming soon. This tab is going to:", "Kommt bald. Dieser Tab soll:"), Foreground = Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) });
            foreach (var line in new[]
            {
                T("list the changesets that are fully decided, to tick one or several", "die fertig entschiedenen Changesets auflisten, eins oder mehrere zum Anhaken"),
                T("stage only their files, then commit - never push", "nur deren Dateien stagen und committen - nie pushen"),
                T("propose the commit message: a draft from the questions at once, worded by the chat agent on request, always editable",
                  "die Commit-Nachricht vorschlagen: sofort ein Entwurf aus den Fragen, auf Wunsch vom Chat-Agent formuliert, immer editierbar"),
                T("show changes made by hand: files the changesets do not explain are marked, hand-only files in a changeset \"By hand\"",
                  "Änderungen von Hand zeigen: Dateien, die die Changesets nicht erklären, werden markiert, reine Hand-Änderungen kommen in ein Changeset „Von Hand“"),
                T("let you move changes between changesets or into new ones (the agent can suggest where they belong)",
                  "Änderungen in andere oder neue Changesets verschieben lassen (der Agent kann vorschlagen, wohin sie gehören)"),
            })
            {
                var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
                var dot = new TextBlock { Text = "•", Margin = new Thickness(2, 0, 6, 0), Foreground = Dim };
                DockPanel.SetDock(dot, Dock.Left); row.Children.Add(dot);
                var t = new TextBlock { Text = line, TextWrapping = TextWrapping.Wrap };
                t.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
                row.Children.Add(t);
                p.Children.Add(row);
            }
            p.Children.Add(new TextBlock { Text = T("Only shown when the solution is in a Git repository.", "Nur, wenn die Solution in einem Git-Repository liegt."), Foreground = Dim, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) });
            return p;
        }

        void PaintTabs()
        {
            var accent = Frozen(IsDark() ? Color.FromRgb(0x37, 0x94, 0xFF) : Color.FromRgb(0x00, 0x78, 0xD4));
            int n = actions.Count(a => !Bool(a, "undone"));
            foreach (var (t, on, text, count) in new[] { (structureTab, !showActions && !showGit, T("Structure", "Struktur"), 0), (actionsTab, showActions, T("Actions", "Aktionen"), n), (gitTab, showGit, "Git", 0) })
            {
                t.Inlines.Clear();
                t.Inlines.Add(new System.Windows.Documents.Run(text));
                if (t == gitTab)
                {
                    // "Coming soon" pill (#627)
                    var pill = new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(5, 0, 5, 1), Margin = new Thickness(5, 0, 0, -2),
                                            Background = Frozen(IsDark() ? Color.FromRgb(0x4A, 0x3F, 0x12) : Color.FromRgb(0xFF, 0xF4, 0xCE)),
                                            Child = new TextBlock { Text = "Coming soon", FontSize = 10, FontWeight = FontWeights.Normal,
                                                                    Foreground = Frozen(IsDark() ? Color.FromRgb(0xF0, 0xD5, 0x8C) : Color.FromRgb(0x8A, 0x60, 0x00)) } };
                    t.Inlines.Add(new System.Windows.Documents.InlineUIContainer(pill) { BaselineAlignment = BaselineAlignment.Center });
                }
                if (count > 0) t.Inlines.Add(new System.Windows.Documents.Run("  " + count) { Foreground = Dim, FontWeight = FontWeights.Normal });
                t.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
                t.Opacity = on ? 1 : 0.75;
                t.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
                // the active tab underlined in the accent blue
                t.TextDecorations = on ? new TextDecorationCollection { new TextDecoration(TextDecorationLocation.Underline, new Pen(accent, 2), 4, TextDecorationUnit.Pixel, TextDecorationUnit.Pixel) } : null;
            }
        }

        void RenderActions()
        {
            actionsList.Children.Clear();
            bool dark = IsDark();
            // a changeset selected in the tree: its actions stay as they are, the others fade (the order stays, #625)
            string filter = selected != null && selected.StartsWith("cs|", StringComparison.Ordinal) ? selected.Substring(3) : null;
            if (filter != null)
            {
                var bar = new DockPanel { Background = Frozen(dark ? Color.FromRgb(0x4A, 0x3F, 0x12) : Color.FromRgb(0xFF, 0xF4, 0xCE)) };
                var clear = new TextBlock { Text = "✕ " + T("Filter off", "Filter aus"), Margin = new Thickness(6, 3, 8, 3), Cursor = System.Windows.Input.Cursors.Hand,
                                            Foreground = Frozen(dark ? Color.FromRgb(0x6C, 0xB6, 0xFF) : Color.FromRgb(0x06, 0x45, 0xAD)) };
                clear.MouseLeftButtonUp += (s, e) => { e.Handled = true; selected = null; Render(); };
                DockPanel.SetDock(clear, Dock.Right); bar.Children.Add(clear);
                var lbl = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 3, 4, 3) };
                var lt = new TextBlock { Text = T("Filtered: ", "Gefiltert: "), VerticalAlignment = VerticalAlignment.Center };
                lt.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
                lbl.Children.Add(lt); lbl.Children.Add(CsLine(filter, 12, false));
                bar.Children.Add(lbl);
                actionsList.Children.Add(bar);
                // nothing decided in this changeset yet: say so, else every faded row looks like a mistake
                if (!actions.Any(a => Lines(a, "groups").Contains(filter)))
                    actionsList.Children.Add(new TextBlock { Text = T("No decisions in this changeset yet.", "In diesem Changeset ist noch nichts entschieden."),
                                                             Foreground = Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10, 6, 10, 6) });
            }
            // the cost of a changeset once, at its newest decision (#642)
            var costs = !showActions ? new Dictionary<string, UsageStats.Usage>()
                : actions.SelectMany(a => Lines(a, "groups")).Distinct().Select(g => (g, c: CostOf(g))).Where(x => x.c != null).ToDictionary(x => x.g, x => x.c);
            var costAt = CostRows.Of(actions.Select(a => ((IEnumerable<string>)Lines(a, "groups"), Bool(a, "undone"))).ToList(), costs.ContainsKey);
            int rowNo = -1;
            if (showActions) foreach (var a in actions)
            {
                rowNo++;
                var actGroups = Lines(a, "groups");
                bool undone = Bool(a, "undone"), keep = Str(a, "action") == "keep";
                var row = new Grid { Background = Brushes.Transparent, Margin = new Thickness(0, 0, 0, 0) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });     // cost
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });     // undo
                var time = new TextBlock { Text = Time(Str(a, "at")), Foreground = Dim, FontSize = 11.5, Margin = new Thickness(8, 5, 2, 5) };
                var sign = new TextBlock { Text = keep ? "✓" : "✕", FontWeight = FontWeights.Bold, Margin = new Thickness(0, 4, 2, 4),
                                           Foreground = keep ? Frozen(dark ? Color.FromRgb(0x6C, 0xCB, 0x5F) : Color.FromRgb(0x10, 0x7C, 0x10))
                                                             : Frozen(dark ? Color.FromRgb(0xF1, 0x70, 0x7A) : Color.FromRgb(0xC4, 0x2B, 0x1C)) };
                var text = new StackPanel { Margin = new Thickness(2, 4, 4, 4) };
                var title = new TextBlock { Text = Describe(a), FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
                title.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
                if (undone) title.TextDecorations = TextDecorations.Strikethrough;
                text.Children.Add(title);
                var sub = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 12 };
                var path = Str(a, "path");
                var scope = Str(a, "scope");
                var where = scope == "all" ? $"{Int(a, "objects")} {T("objects", "Objekte")}"
                          : scope == "changeset" ? $"{Cap(Str(a, "detail"))} · {Int(a, "objects")} {T(Int(a, "objects") == 1 ? "object" : "objects", Int(a, "objects") == 1 ? "Objekt" : "Objekte")}"
                          : ShortName(path);
                var link = new System.Windows.Documents.Run(where) { Foreground = Frozen(dark ? Color.FromRgb(0x6C, 0xB6, 0xFF) : Color.FromRgb(0x06, 0x45, 0xAD)) };
                sub.Inlines.Add(link);
                var detail = scope == "changeset" ? null : DetailText(a);
                if (detail != null) sub.Inlines.Add(new System.Windows.Documents.Run(" · " + detail) { Foreground = Dim });
                if (path != null && scope != "all" && scope != "folder" && scope != "changeset")
                {
                    sub.Cursor = System.Windows.Input.Cursors.Hand;
                    sub.ToolTip = path.Replace("^", " › ");
                    sub.MouseLeftButtonUp += (s, e) => { e.Handled = true; ShowActions(false); Select(path, sideBySide); };
                }
                else sub.ToolTip = string.Join("\n", Lines(a, "paths").Select(x => x.Split('^').Last()));
                text.Children.Add(sub);
                // the changeset of the action: ① ② ... (several for "accept all" over more than one)
                var badge = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 6, 0, 0) };
                foreach (var g in actGroups.Where(csNo.ContainsKey).OrderBy(g => csNo[g]).Take(3))
                {
                    var bd = Badge(csNo[g], dark, csEarlier.Contains(g)); bd.Margin = new Thickness(0, 0, 3, 0);
                    bd.ToolTip = CsLabel(g) + (csEarlier.Contains(g) ? "\n" + T("from an earlier chat", "aus einem früheren Chat") : "")
                                 + (costs.TryGetValue(g, out var gc) ? "\n" + CostText(gc) + (gc.Cost != null && gc.HasTokens ? " · " + Tokens(gc) : "") : "");
                    badge.Children.Add(bd);
                }
                if (badge.Children.Count > 0) badge.Margin = new Thickness(0, 6, 4, 0);
                Grid.SetColumn(time, 0); Grid.SetColumn(badge, 1); Grid.SetColumn(sign, 2); Grid.SetColumn(text, 3);
                row.Children.Add(time); row.Children.Add(badge); row.Children.Add(sign); row.Children.Add(text);
                if (costAt[rowNo].Count > 0)
                {
                    var cost = ActionCost(costAt[rowNo].Select(g => (g, costs[g])).ToList());
                    Grid.SetColumn(cost, 4); row.Children.Add(cost);
                }
                if (undone)
                {
                    row.Opacity = 0.5;
                    var tag = new TextBlock { Text = T("undone", "rückgängig gemacht"), Foreground = Dim, FontSize = 10.5, Margin = new Thickness(4, 6, 8, 0) };
                    Grid.SetColumn(tag, 5); row.Children.Add(tag);
                }
                else
                {
                    int later = Int(a, "later");
                    var id = Str(a, "id");
                    var btn = Mini("↶", T("Undo this action", "Diese Aktion rückgängig machen") + (later > 0 ? "\n" + T($"{later} later action(s) on the same objects go back with it", $"{later} spätere Aktion(en) an denselben Objekten werden mit zurückgenommen") : "")
                                        + (!keep ? "\n" + T("The agent's code comes back into the project", "Der Code des Agents kommt wieder ins Projekt") : ""),
                                   ChipKind.Neutral, () => Back(id, later));
                    btn.Width = 22; btn.Height = 20; btn.Margin = new Thickness(4, 5, 8, 0); btn.VerticalAlignment = VerticalAlignment.Top;
                    btn.Visibility = Visibility.Hidden;
                    Grid.SetColumn(btn, 5); row.Children.Add(btn);
                    var hover = Frozen(dark ? Color.FromRgb(0x2A, 0x36, 0x44) : Color.FromRgb(0xE5, 0xF1, 0xFB));
                    void Update() => row.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        bool on = row.IsMouseOver || btn.IsMouseOver;
                        btn.Visibility = on ? Visibility.Visible : Visibility.Hidden;
                        row.Background = on ? hover : Brushes.Transparent;
                    }), DispatcherPriority.Input);
                    row.MouseEnter += (s, e) => Update(); row.MouseLeave += (s, e) => Update();
                }
                if (filter != null && !actGroups.Contains(filter)) row.Opacity = Math.Min(row.Opacity, 0.38);
                var line = new Border { Child = row, BorderThickness = new Thickness(0, 0, 0, 1) };
                line.SetResourceReference(Border.BorderBrushProperty, EnvironmentColors.ToolWindowBorderBrushKey);
                actionsList.Children.Add(line);
            }
            if (actions.Count == 0)
                actionsList.Children.Add(new TextBlock { Text = T("No decisions yet. Every accept and reject appears here and can be undone.",
                                                                  "Noch keine Entscheidungen. Jedes Übernehmen und Ablehnen erscheint hier und lässt sich rückgängig machen."),
                                                         Foreground = Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10, 8, 10, 8) });
            var lastOpen = actions.FirstOrDefault(a => !Bool(a, "undone"));
            undoLast.IsEnabled = !busy && lastOpen != null;
            undoLast.ToolTip = lastOpen == null ? T("Undo - nothing to undo", "Rückgängig - nichts rückgängig zu machen")
                                                : T("Undo: ", "Rückgängig: ") + Describe(lastOpen) + " · " + (Str(lastOpen, "scope") == "all" ? $"{Int(lastOpen, "objects")} {T("objects", "Objekte")}"
                                                    : Str(lastOpen, "scope") == "changeset" ? Cap(Str(lastOpen, "detail")) : ShortName(Str(lastOpen, "path")));
            PaintTabs();
        }

        /// <summary>The name as the list view shows it: Parent.Name below the project node.</summary>
        static string ShortName(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            var segs = path.Split('^');
            return segs.Length > 3 && !segs[segs.Length - 2].EndsWith("Project", StringComparison.Ordinal) ? segs[segs.Length - 2] + "." + segs.Last() : segs.Last();
        }

        static string Describe(Dictionary<string, object> a)
        {
            bool keep = Str(a, "action") == "keep";
            string verb = keep ? T("accepted", "übernommen") : T("rejected", "abgelehnt");
            switch (Str(a, "scope"))
            {
                case "line": return T("1 line ", "1 Zeile ") + verb;
                case "block": return T("Block ", "Block ") + verb;
                case "folder": return T("Folder ", "Ordner ") + verb + $" ({Int(a, "objects")})";
                case "all": return T("All ", "Alle ") + verb;
                case "changeset": return "Changeset " + verb;
                default: return T("Object ", "Objekt ") + verb;
            }
        }

        static string DetailText(Dictionary<string, object> a)
        {
            var d = Str(a, "detail");
            if (string.IsNullOrEmpty(d)) return Str(a, "scope") == "object" ? T("whole object", "ganzes Objekt") : null;
            if (T("en", "de") == "de")
                d = d.Replace("declaration", "Deklaration").Replace("implementation", "Implementierung").Replace("lines", "Zeilen").Replace("removed", "entfernt");
            return d;
        }

        static string Cap(string t) => string.IsNullOrEmpty(t) ? t : char.ToUpper(t[0]) + t.Substring(1);

        static bool Bool(Dictionary<string, object> d, string k) => d != null && d.TryGetValue(k, out var v) && v is bool b && b;

        /// <summary>One tc_check once the whole changeset is decided (nothing open) and a reject changed code since the last one -
        /// not after every single decision, which took seconds each (Thorsten 2026-12-20).</summary>
        async void CheckWhenDone()
        {
            if (!checkNeeded || checking || busy || string.IsNullOrEmpty(sln)) return;
            if (Entries().Any(x => Int(x.O, "open") > 0)) return;
            checking = true;
            var before = status.Text;
            status.Text = T("All changes decided - checking the project (tc_check) …", "Alle Änderungen bearbeitet - prüfe das Projekt (tc_check) …");
            try
            {
                var (code, output) = await System.Threading.Tasks.Task.Run(() => RunCli($"changes check --attach {Process.GetCurrentProcess().Id}", 600000));
                var r = new JavaScriptSerializer().DeserializeObject(output) as Dictionary<string, object>;
                var text = (Str(r, "text") ?? output).Trim();
                status.Text = T("All changes decided. ", "Alle Änderungen bearbeitet. ") + FirstLine(text);
                checkNeeded = false;
            }
            catch (Exception ex) { status.Text = "tc_check: " + ex.Message; }
            finally { checking = false; }
        }

        /// <summary>Takes a decision back (id null = the newest). Later actions on the same objects go back with it, after asking.</summary>
        async void Back(string id, int later)
        {
            if (busy || string.IsNullOrEmpty(sln)) return;
            if (later > 0 && MessageBox.Show(T($"{later} later action(s) changed the same objects. Undo them too?", $"{later} spätere Aktion(en) haben dieselben Objekte geändert. Diese mit rückgängig machen?"),
                                             "TcAgent Changes", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            busy = true; SetEnabled(false);
            status.Text = T("Undoing …", "Mache rückgängig …");
            try
            {
                var args = $"changes back --no-check --solution \"{sln}\" --attach {Process.GetCurrentProcess().Id}" + (id != null ? " --step " + id : "") + (later > 0 ? " --cascade" : "");
                var (code, output) = await System.Threading.Tasks.Task.Run(() => RunCli(args, 600000));
                var r = new JavaScriptSerializer().DeserializeObject(output) as Dictionary<string, object>;
                var text = (Str(r, "text") ?? output).Trim();
                var check = Str(r, "check");
                bool failed = code != 0 || (r != null && r.TryGetValue("ok", out var ok) && ok is bool b && !b);
                status.Text = text + (check != null ? "\n" + FirstLine(check) : "");
                if (failed) MessageBox.Show(text, "TcAgent Changes", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (Exception ex) { status.Text = ex.Message; MessageBox.Show(ex.Message, "TcAgent Changes", MessageBoxButton.OK, MessageBoxImage.Error); }
            finally { busy = false; dirty = true; SetEnabled(true); }
        }

        /// <summary>Show one object (from the editor overlay's ⇆), optionally in the side-by-side view.</summary>
        internal static void Select(string path, bool sideBySide)
        {
            var c = Instance;
            if (c == null) return;
            if (sideBySide) ChangesControl.sideBySide = true;
            c.UpdateViewButtons();
            var hit = c.Entries().FirstOrDefault(x => string.Equals(Str(x.O, "path"), path, StringComparison.OrdinalIgnoreCase));
            c.selected = hit.O != null ? "obj|" + hit.Group + "|" + path : "path|" + path;   // "path|": not loaded yet, resolved in Render
            c.Render();
        }

        void SetView(bool side) { sideBySide = side; UpdateViewButtons(); RenderContent(); }

        void UpdateViewButtons()
        {
            if (sideButton == null || listButton == null) return;
            foreach (var (b, on) in new[] { (sideButton, sideBySide), (listButton, !sideBySide) })
                b.Selected = on;
        }

        // ------------------------------------------------------------ view

        /// <summary>Every shown object with its group (open ones; with "Show reviewed" also the reviewed ones).</summary>
        List<(Dictionary<string, object> O, string Group)> Entries() =>
            groups.SelectMany(g => Objs(g).Select(o => (o, Str(g, "id")))).ToList();

        void Render()
        {
            var watch = Stopwatch.StartNew();
            var all = Entries();
            csNo.Clear();
            // the number of a changeset = the number of its question in that chat: a new chat starts at 1 again (Thorsten
            // 2026-12-20). Sessions of other clients have no questions and no number.
            csOrd.Clear();
            foreach (var g in groups.OrderBy(g => Str(g, "started"), StringComparer.Ordinal))
            {
                csOrd[Str(g, "id")] = csOrd.Count + 1;
                if (int.TryParse(Str(g, "question"), out var q) && q > 0) csNo[Str(g, "id")] = q;
            }
            // the current chat starts with its question 1: changesets started before it belong to earlier chats and get a grey
            // badge, so a "2" of an earlier chat does not look like the "2" of this one
            csEarlier.Clear();
            var chatStart = csNo.Where(p => p.Value == 1).Select(p => csOrd[p.Key]).DefaultIfEmpty(0).Max();
            foreach (var p in csOrd) if (p.Value < chatStart && csNo.ContainsKey(p.Key)) csEarlier.Add(p.Key);
            int csShown = groups.Select(g => Str(g, "id")).Count(id => all.Any(x => x.Group == id));
            if (selected != null && selected.StartsWith("path|", StringComparison.Ordinal))
            {
                var p = selected.Substring(5);
                var hit = all.FirstOrDefault(x => string.Equals(Str(x.O, "path"), p, StringComparison.OrdinalIgnoreCase));
                if (hit.O != null) selected = "obj|" + hit.Group + "|" + Str(hit.O, "path");
            }
            int open = all.Sum(x => Int(x.O, "open")), objects = all.Count(x => Int(x.O, "open") > 0);
            counter.Text = open == 0 ? T("No open agent changes", "Keine offenen Agent-Änderungen")
                                     : $"{objects} {T(objects == 1 ? "object" : "objects", objects == 1 ? "Objekt" : "Objekte")} · {open} {T(open == 1 ? "open change" : "open changes", open == 1 ? "offene Änderung" : "offene Änderungen")}"
                                       + (csShown > 1 ? $" · {csShown} Changesets" : "");
            acceptAll.Visibility = rejectAll.Visibility = open > 0 ? Visibility.Visible : Visibility.Collapsed;
            // the line of the last check no longer fits once new changes are open
            if (open > 0 && (status.Text ?? "").StartsWith(T("All changes decided", "Alle Änderungen bearbeitet"), StringComparison.Ordinal)) status.Text = "";
            RenderTree(all);
            RenderActions();
            var treeMs = watch.ElapsedMilliseconds;
            RenderContent();
            if (watch.ElapsedMilliseconds > 200)
                BridgePackage.Instance?.LogLine($"Changes window: drawn in {watch.ElapsedMilliseconds} ms (tree and actions {treeMs} ms, {objects} open object(s))");
        }

        // ------------------------------------------------------------ tree (project structure)

        /// <summary>The segments shown in the tree: from the "... Project" node on (or below the PLC/solution node).</summary>
        static string[] TreeSegments(string path)
        {
            var segs = (path ?? "").Split('^');
            int start = Array.FindLastIndex(segs, x => x.EndsWith(" Project", StringComparison.Ordinal) || x.EndsWith("Project", StringComparison.Ordinal));
            start = start >= 0 && start < segs.Length - 1 ? start : Math.Min(1, segs.Length - 1);
            return segs.Skip(start).ToArray();
        }

        static string Prefix(string path, int depth)
        {
            var segs = path.Split('^');
            var shown = TreeSegments(path).Length;
            return string.Join("^", segs.Take(segs.Length - shown + depth));
        }

        static bool InFolder(string path, string prefix) => path != null && path.StartsWith(prefix + "^", StringComparison.OrdinalIgnoreCase);

        /// <summary>The number of a changeset as a small filled circle (the ① character is tiny in the IDE font).</summary>
        static Border Badge(int n, bool dark, bool earlier = false)
        {
            var t = new TextBlock { Text = n.ToString(), FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = Brushes.White,
                                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            return new Border { Child = t, MinWidth = 17, Height = 17, CornerRadius = new CornerRadius(8.5), Padding = new Thickness(4, 0, 4, 0),
                                Background = earlier ? Frozen(dark ? Color.FromRgb(0x5A, 0x5A, 0x5A) : Color.FromRgb(0x9E, 0x9E, 0x9E))
                                                     : Frozen(dark ? Color.FromRgb(0x37, 0x94, 0xFF) : Color.FromRgb(0x00, 0x78, 0xD4)),
                                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
        }

        /// <summary>Badge + title on one line.</summary>
        StackPanel CsLine(string group, double size, bool bold, Brush fore = null)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (csNo.TryGetValue(group, out var n)) p.Children.Add(Badge(n, IsDark(), csEarlier.Contains(group)));
            var t = new TextBlock { Text = CsTitle(group), FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, MaxWidth = 320,
                                    TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, ToolTip = CsTitle(group) };
            if (fore != null) t.Foreground = fore; else t.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            p.Children.Add(t);
            return p;
        }

        Dictionary<string, object> GroupOf(string id) => groups.FirstOrDefault(x => Str(x, "id") == id);

        /// <summary>The name of a changeset: the start of the chat question, else the client (Claude Desktop, ...).</summary>
        string CsTitle(string id)
        {
            var g = GroupOf(id);
            var t = Str(g, "title");
            if (!string.IsNullOrEmpty(t)) return char.ToUpper(t[0]) + t.Substring(1);         // "leg mal ..." -> "Leg mal ..."
            return (Str(g, "client") is string c && c.Length > 0 ? c : T("Agent session", "Agent-Sitzung"));
        }

        /// <summary>Plain text (message boxes, status line): "Changeset 2 «title»".</summary>
        string CsLabel(string id) => "Changeset " + (csNo.TryGetValue(id, out var n) ? n + " " : "") + "«" + CsTitle(id) + "»";

        void RenderTree(List<(Dictionary<string, object> O, string Group)> all)
        {
            building = true;
            try
            {
                tree.Items.Clear();
                treeItems.Clear(); inViewItem = null; inViewBar = null; csTitles.Clear();
                TreeViewItem selItem = null;
                // the changesets as top nodes, the oldest first, each with its own project structure below (Thorsten 2026-12-20, #625)
                foreach (var group in csOrd.OrderBy(p => p.Value).Select(p => p.Key))
                {
                    var mine = all.Where(x => x.Group == group).ToList();
                    if (mine.Count == 0) continue;
                    int csOpen = mine.Sum(x => Int(x.O, "open"));
                    var csKey = "cs|" + group;
                    var cs = new TreeViewItem { Header = ChangesetHeader(group, mine.Count, csOpen), Tag = csKey, IsExpanded = !closedFolders.Contains(csKey) };
                    cs.Expanded += (s, e) => { if (e.OriginalSource == cs) closedFolders.Remove(csKey); };
                    cs.Collapsed += (s, e) => { if (e.OriginalSource == cs) closedFolders.Add(csKey); };
                    var ccm = new ContextMenu();
                    void CsItem(string header, Action act) { var mi = new MenuItem { Header = header }; mi.Click += (o, e) => act(); ccm.Items.Add(mi); }
                    if (csOpen > 0)
                    {
                        CsItem("✓ " + T("Accept changeset", "Changeset übernehmen"), () => DecideChangeset(group, true));
                        CsItem("✕ " + T("Reject changeset", "Changeset ablehnen"), () => DecideChangeset(group, false));
                        cs.ContextMenu = MenuIcons.On(ccm);
                        TreeActions(cs, () => DecideChangeset(group, true), () => DecideChangeset(group, false),
                                    T("Accept every open change of this changeset", "Alle offenen Änderungen dieses Changesets übernehmen"),
                                    T("Reject every open change of this changeset: the old code comes back", "Alle offenen Änderungen dieses Changesets ablehnen: der alte Code kommt zurück"));
                    }
                    if (selected == csKey) selItem = cs;
                    treeItems[csKey] = cs;
                    tree.Items.Add(cs);
                    selItem = RenderStructure(cs.Items, group, mine) ?? selItem;
                }
                if (selItem != null) { selItem.IsSelected = true; selItem.BringIntoView(); }
                else if (selected != null && !selected.StartsWith("path|", StringComparison.Ordinal)) selected = null;
            }
            finally { building = false; }
        }

        readonly List<TextBlock> csTitles = new List<TextBlock>();

        // ---- cost per changeset (#620): the usage records of the last 60 days by question id, read again when a file changed
        static Dictionary<string, UsageStats.Usage> costByQuestion;
        static DateTime costRead;
        DateTime costSeen;

        static DateTime CostStamp()
        {
            try
            {
                var dir = UsageStats.Root;
                return Directory.Exists(dir) ? Directory.GetFiles(dir, "usage-*.jsonl").Select(File.GetLastWriteTimeUtc).DefaultIfEmpty(DateTime.MinValue).Max() : DateTime.MinValue;
            }
            catch { return DateTime.MinValue; }
        }

        static UsageStats.Usage ChangesetCost(string questionId)
        {
            if (string.IsNullOrEmpty(questionId)) return null;
            try
            {
                var newest = CostStamp();
                if (costByQuestion == null || newest > costRead)
                {
                    var map = new Dictionary<string, UsageStats.Usage>(StringComparer.Ordinal);
                    foreach (var u in UsageStats.Read(DateTime.Today.AddDays(-60)))
                        if (!string.IsNullOrEmpty(u.Changeset)) map[u.Changeset] = u;
                    costByQuestion = map; costRead = newest;
                }
                return costByQuestion.TryGetValue(questionId, out var r) ? r : null;
            }
            catch { return null; }
        }

        /// <summary>What the question of a changeset cost; null while its answer runs and for clients that report nothing.</summary>
        UsageStats.Usage CostOf(string group) =>
            ChangesetCost(Str(GroupOf(group), "questionId")) is UsageStats.Usage u && (u.Cost != null || u.HasTokens) ? u : null;

        static string Tokens(UsageStats.Usage u) => UsageStats.Tok(u.Input + (u.Out ?? 0)) + " tokens";
        static string CostText(UsageStats.Usage u) => u.Cost != null ? UsageStats.Money(u.Cost.Value) : Tokens(u);

        static string CostTip(UsageStats.Usage u) =>
            T($"Cost of this question: {UsageStats.Tok(u.Input)} tokens read, {UsageStats.Tok(u.Out ?? 0)} written, {u.ModelEffort}. As the backend reports it " +
              "(Claude Code: API price - with a Pro/Max subscription not what was paid). ⋯ > Usage and cost in the chat has all questions.",
              $"Kosten dieser Frage: {UsageStats.Tok(u.Input)} Tokens gelesen, {UsageStats.Tok(u.Out ?? 0)} geschrieben, {u.ModelEffort}. So wie das Backend sie meldet " +
              "(Claude Code: API-Preis - mit einem Pro/Max-Abo nicht der bezahlte Betrag). ⋯ > Usage and cost im Chat zeigt alle Fragen.");

        /// <summary>Cost and tokens at the right of a decision (#642): of its changeset, or the sum of several ("accept all").</summary>
        UIElement ActionCost(List<(string Group, UsageStats.Usage Cost)> costs)
        {
            bool sum = costs.Count > 1;
            var p = new StackPanel { Margin = new Thickness(4, 5, 2, 4), Background = Brushes.Transparent };
            void Add(string t, double size) => p.Children.Add(new TextBlock { Text = t, FontSize = size, Foreground = Dim, TextAlignment = TextAlignment.Right });
            if (costs.Any(c => c.Cost.Cost != null)) Add((sum ? "Σ " : "") + UsageStats.Money(costs.Sum(c => c.Cost.Cost ?? 0)), 11.5);
            if (costs.Any(c => c.Cost.HasTokens)) Add(UsageStats.Tok(costs.Sum(c => c.Cost.Input + (c.Cost.Out ?? 0))) + " tokens", 10.5);
            p.ToolTip = !sum ? CsLabel(costs[0].Group) + "\n" + CostTip(costs[0].Cost)
                : T("Cost of these changesets:", "Kosten dieser Changesets:") + string.Concat(costs.Select(c => "\n" + CsLabel(c.Group) + ": " + CostText(c.Cost) + (c.Cost.Cost != null && c.Cost.HasTokens ? " · " + Tokens(c.Cost) : "")));
            return p;
        }

        /// <summary>Width of a changeset's question: the tree width minus indent and badge (it wraps to two lines).</summary>
        void FitTitle(TextBlock t) => t.Width = Math.Max(80, (tree.ActualWidth > 0 ? tree.ActualWidth : 300) - 70);

        /// <summary>A changeset node: "① Question …" bold, time and object count dim.</summary>
        UIElement ChangesetHeader(string group, int objects, int open)
        {
            // two lines (Thorsten 2026-12-20): number, "Changeset", time, objects and ✓ / ✕ on top, the question below in up to two lines
            var outer = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(0, 4, 4, 4), Background = Brushes.Transparent };
            var top = new StackPanel { Orientation = Orientation.Horizontal };
            outer.Tag = top;                                                   // TreeActions and the in-view mark use the top line
            if (csNo.TryGetValue(group, out var n)) top.Children.Add(Badge(n, IsDark(), csEarlier.Contains(group)));
            var cs = new TextBlock { Text = "Changeset", FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            if (open == 0) cs.Foreground = Dim; else cs.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            top.Children.Add(cs);
            top.Children.Add(new TextBlock { Text = $" · {Time(Str(GroupOf(group), "started"))} · {objects} {T(objects == 1 ? "object" : "objects", objects == 1 ? "Objekt" : "Objekte")}",
                                             Foreground = Dim, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center });
            // the cost of the question as the usage statistics have it (#620) - known once its answer is finished
            if (CostOf(group) is UsageStats.Usage u)
                top.Children.Add(new TextBlock { Text = " · " + CostText(u), Foreground = Dim, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, ToolTip = CostTip(u) });
            outer.Children.Add(top);
            var q = new TextBlock { Text = CsTitle(group), FontSize = 12.5, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis,
                                    LineHeight = 17, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, MaxHeight = 34,
                                    Margin = new Thickness(23, 1, 0, 0), ToolTip = CsTitle(group) };
            q.Foreground = open == 0 ? Dim : Frozen(IsDark() ? Color.FromRgb(0xBB, 0xBB, 0xBB) : Color.FromRgb(0x44, 0x44, 0x44));
            csTitles.Add(q); FitTitle(q);
            outer.Children.Add(q);
            return outer;
        }

        /// <summary>The project structure of one changeset below its node. Returns the selected entry, if it is here.</summary>
        TreeViewItem RenderStructure(ItemCollection top, string group, List<(Dictionary<string, object> O, string Group)> all)
        {
            var folders = new Dictionary<string, TreeViewItem>(StringComparer.OrdinalIgnoreCase);
            var objectItems = new Dictionary<string, TreeViewItem>(StringComparer.OrdinalIgnoreCase);   // path -> entry
            TreeViewItem selItem = null;
            ItemCollection Parent(string path, int depth)
            {
                if (depth == 0) return top;
                var key = Prefix(path, depth);
                var gkey = group + "|" + key;
                if (folders.TryGetValue(key, out var f)) return f.Items;
                // a changed FB with changed methods: the methods go below the FB's own entry, not below a second "PowerSupplyFB"
                // folder (Thorsten 2026-12-20)
                if (objectItems.TryGetValue(key, out var owner))
                {
                    owner.IsExpanded = !closedFolders.Contains(gkey);
                    owner.Expanded += (s, e) => { if (e.OriginalSource == owner) closedFolders.Remove(gkey); };
                    owner.Collapsed += (s, e) => { if (e.OriginalSource == owner) closedFolders.Add(gkey); };
                    folders[key] = owner;
                    return owner.Items;
                }
                var parent = Parent(path, depth - 1);
                var openCount = all.Where(x => InFolder(Str(x.O, "path"), key)).Sum(x => Int(x.O, "open"));
                f = new TreeViewItem
                {
                    Header = ItemHeader("📁", key.Split('^').Last(), openCount, false, null, key), Tag = "dir|" + gkey,
                    IsExpanded = !closedFolders.Contains(gkey),
                };
                f.Expanded += (s, e) => { if (e.OriginalSource == f) closedFolders.Remove(gkey); };
                f.Collapsed += (s, e) => { if (e.OriginalSource == f) closedFolders.Add(gkey); };
                var cm = new ContextMenu();
                void Item(string header, Action act) { var mi = new MenuItem { Header = header }; mi.Click += (o, e) => act(); cm.Items.Add(mi); }
                Item("✓ " + T("Accept folder", "Ordner übernehmen"), () => DecideFolder(group, key, true));
                Item("✕ " + T("Reject folder", "Ordner ablehnen"), () => DecideFolder(group, key, false));
                f.ContextMenu = MenuIcons.On(cm);
                if (openCount > 0) TreeActions(f, () => DecideFolder(group, key, true), () => DecideFolder(group, key, false),
                                               T("Accept the whole folder", "Ganzen Ordner übernehmen"), T("Reject the whole folder", "Ganzen Ordner ablehnen"));
                if (selected == "dir|" + gkey) selItem = f;
                folders[key] = f;
                treeItems["dir|" + gkey] = f;
                parent.Add(f);
                return f.Items;
            }
            foreach (var (o, _) in all.OrderBy(x => string.Join("^", TreeSegments(Str(x.O, "path"))), StringComparer.OrdinalIgnoreCase))
            {
                var path = Str(o, "path") ?? "";
                var segs = TreeSegments(path);
                var items = Parent(path, segs.Length - 1);
                var tag = "obj|" + group + "|" + path;
                var leaf = new TreeViewItem { Header = ItemHeader(Icon(Str(o, "change")), segs.Last(), Int(o, "open"), true, o, path), Tag = tag, ToolTip = path };
                var cm = new ContextMenu();
                void Item(string header, Action act) { var mi = new MenuItem { Header = header }; mi.Click += (s2, e) => act(); cm.Items.Add(mi); }
                if (Int(o, "open") > 0)
                {
                    Item("✓ " + T("Accept", "Übernehmen"), () => Decide(path, "all", group, keep: true));
                    Item("✕ " + T("Reject", "Ablehnen"), () => Decide(path, "all", group, keep: false));
                    cm.Items.Add(new Separator());
                }
                Item(T("Open in the editor", "Im Editor öffnen"), () => { try { BridgePackage.Instance?.OpenInEditor(path, null, 1); } catch (Exception ex) { status.Text = ex.Message; } });
                leaf.ContextMenu = MenuIcons.On(cm);
                if (Int(o, "open") > 0) TreeActions(leaf, () => Decide(path, "all", group, keep: true), () => Decide(path, "all", group, keep: false),
                                                    T("Accept every open change of this object", "Alle offenen Änderungen dieses Objekts übernehmen"), RejectTip(Str(o, "change")));
                leaf.MouseDoubleClick += (s, e) => { if (e.OriginalSource is DependencyObject) { try { BridgePackage.Instance?.OpenInEditor(path, null, 1); } catch { } e.Handled = true; } };
                if (selected == tag) selItem = leaf;
                treeItems[tag] = leaf;
                if (!objectItems.ContainsKey(path)) objectItems[path] = leaf;
                items.Add(leaf);
            }
            return selItem;
        }

        /// <summary>✓ / ✕ right of a tree entry, shown while the mouse is on it or while it is selected.</summary>
        /// <summary>The panel of a tree entry's header line (a changeset node: its top line).</summary>
        static Panel HeadOf(TreeViewItem i) => i?.Header is Panel h ? (h.Tag as Panel ?? h) : null;

        static void TreeActions(TreeViewItem item, Action keep, Action reject, string keepTip, string rejectTip)
        {
            if (!(item.Header is StackPanel outer)) return;
            var head = outer.Tag as StackPanel ?? outer;                     // a changeset node: the buttons go on its top line
            var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 0, 0), Visibility = Visibility.Hidden, VerticalAlignment = VerticalAlignment.Center, Background = Brushes.Transparent };
            p.Width = 38; p.Height = 17;                                     // the room of the two buttons, made when first needed (#641)
            head.Children.Add(p);
            // hidden again only once the mouse has really left the row (checked a moment later, not on every edge crossed)
            void Update() => head.Dispatcher.BeginInvoke(new Action(() =>
            {
                bool on = item.IsSelected || outer.IsMouseOver || p.IsMouseOver;
                if (on && p.Children.Count == 0) { p.Children.Add(Mini("✓", keepTip, ChipKind.Accept, keep)); p.Children.Add(Mini("✕", rejectTip, ChipKind.Reject, reject)); }
                p.Visibility = on ? Visibility.Visible : Visibility.Hidden;
            }), DispatcherPriority.Input);
            outer.MouseEnter += (s, e) => Update(); outer.MouseLeave += (s, e) => Update();
            item.Selected += (s, e) => { if (e.OriginalSource == item) Update(); };
            item.Unselected += (s, e) => { if (e.OriginalSource == item) Update(); };
        }

        UIElement ItemHeader(string icon, string name, int open, bool leaf, Dictionary<string, object> o, string raw)
        {
            // not squeezed: 13 pt with room above and below, like the code (Thorsten 2026-12-20)
            // transparent background: the whole row is under the mouse, also the gaps on the way to ✓ / ✕ (TreeActions)
            var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 4, 3), Background = Brushes.Transparent };
            TextElement.SetFontSize(p, 13);
            var i = new TextBlock { Text = icon, Width = 20, Foreground = icon == "+" ? AddedBar : icon == "−" ? RemovedBar : null };
            if (i.Foreground == null) i.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            var n = new TextBlock { Text = name };
            n.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            if (leaf && open == 0) n.Foreground = Dim;
            // the icon the object has in the Solution Explorer (read from the IDE at run time), then our change mark
            ImageSource se = null;
            try { se = SolutionIcons.For(raw); } catch { }
            if (se != null)
            {
                p.Children.Add(new Image { Source = se, Width = 16, Height = 16, Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center });
                if (!leaf) i = null;                                                    // folders: the Solution Explorer icon alone
            }
            // with the Solution Explorer icon in front, the change mark goes behind the name, before the counts (Thorsten 2026-12-20)
            bool markBehind = leaf && se != null && i != null;
            if (i != null && !markBehind) { i.Width = 20; p.Children.Add(i); }
            p.Children.Add(n);
            if (markBehind) { i.Width = double.NaN; i.Margin = new Thickness(6, 0, 0, 0); p.Children.Add(i); }
            var count = new TextBlock { Margin = new Thickness(10, 0, 0, 0), FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
            if (leaf && open > 0)
            {
                var change = Str(o, "change");
                if (change == "added") count.Inlines.Add(new System.Windows.Documents.Run(T("new", "neu")) { Foreground = AddedBar });
                else if (change == "deleted") count.Inlines.Add(new System.Windows.Documents.Run(T("deleted", "gelöscht")) { Foreground = RemovedBar });
                else
                {
                    var openBlocks = Arr(o, "blocks").Where(b => (Str(b, "state") ?? "open") is "open" or "conflict").ToList();
                    int minus = openBlocks.Sum(b => Lines(b, "old").Count), plus = openBlocks.Sum(b => Lines(b, "new").Count);
                    if (minus > 0) count.Inlines.Add(new System.Windows.Documents.Run("−" + minus + " ") { Foreground = RemovedBar });
                    if (plus > 0) count.Inlines.Add(new System.Windows.Documents.Run("+" + plus) { Foreground = AddedBar });
                    if (minus == 0 && plus == 0) count.Inlines.Add(new System.Windows.Documents.Run(open.ToString()) { Foreground = AddedBar });
                }
            }
            else if (open > 0) { count.Text = open.ToString(); count.Foreground = AddedBar; }
            if (count.Inlines.Count > 0 || !string.IsNullOrEmpty(count.Text))
            {
                // on a small field in the window colour, so red / green stay readable on the blue of a selected entry
                count.Margin = new Thickness(0);
                var pill = new Border { Child = count, Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(5, 0, 5, 0), CornerRadius = new CornerRadius(7), VerticalAlignment = VerticalAlignment.Center };
                pill.SetResourceReference(Border.BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
                p.Children.Add(pill);
            }
            return p;
        }

        // ------------------------------------------------------------ content

        void RenderContent()
        {
            contentViews.Clear();
            var old = new Dictionary<string, Slot>(StringComparer.OrdinalIgnoreCase);
            foreach (var x in slots) old[x.Key] = x;
            slots = new List<Slot>();
            var content = new List<UIElement>();
            var look = Look() + "|" + sideBySide;
            // side by side: both halves share the width (long lines are cut, the tooltip of the editor has them); list: scrolls sideways
            if (scroll != null) scroll.HorizontalScrollBarVisibility = sideBySide ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
            var all = Entries();
            List<(Dictionary<string, object> O, string Group)> shown;
            if (selected != null && selected.StartsWith("obj|", StringComparison.Ordinal))
                shown = all.Where(x => "obj|" + x.Group + "|" + Str(x.O, "path") == selected).ToList();
            else if (selected != null && selected.StartsWith("dir|", StringComparison.Ordinal))
            {
                var rest = selected.Substring(4); var bar = rest.IndexOf('|');
                string g0 = rest.Substring(0, bar), prefix = rest.Substring(bar + 1);
                shown = all.Where(x => x.Group == g0 && InFolder(Str(x.O, "path"), prefix)).ToList();
            }
            else if (selected != null && selected.StartsWith("cs|", StringComparison.Ordinal))
                shown = all.Where(x => x.Group == selected.Substring(3)).ToList();
            else shown = all;
            // the same order as the tree (project structure), so the in-view mark moves down the tree while scrolling instead of
            // jumping (Thorsten 2026-12-20); a group line where the agent session changes
            shown = shown.OrderBy(x => csOrd.TryGetValue(x.Group, out var n) ? n : 0)
                         .ThenBy(x => string.Join("^", TreeSegments(Str(x.O, "path"))), StringComparer.OrdinalIgnoreCase).ToList();
            string lastGroup = null;
            foreach (var (o, group) in shown)
            {
                if (group != lastGroup && shown.Select(x => x.Group).Distinct().Count() > 1)
                {
                    var g = GroupOf(group);
                    var head = CsLine(group, 12, true);
                    head.Margin = new Thickness(8, 12, 8, 3);
                    head.Children.Add(new TextBlock { Text = "  " + Time(Str(g, "started")), Foreground = Dim, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center });
                    content.Add(head);
                }
                lastGroup = group;
                var path = Str(o, "path") ?? "";
                var key = group + "|" + path;
                var sig = look + "|" + Str(o, SigKey) + "|" + collapsed.Contains(path) + "|" + unfolded.Count(x => x.StartsWith(path + "|", StringComparison.OrdinalIgnoreCase));
                if (old.TryGetValue(key, out var slot)) old.Remove(key);   // each slot once
                if (slot == null || slot.Sig != sig)
                {
                    var (item, id) = (o, group);
                    var fresh = new Slot(key, sig, () => sideBySide ? SideView(item, id) : ObjectView(item, id));
                    // the height it had, so the code does not jump; else a guess from the number of lines
                    if (slot != null && slot.Built && slot.ActualHeight > 0) fresh.MinHeight = slot.ActualHeight;
                    else fresh.MinHeight = GuessHeight(o);
                    slot = fresh;
                }
                slots.Add(slot); content.Add(slot);
                contentViews.Add((slot, "obj|" + group + "|" + Str(o, "path")));
            }
            if (content.Count == 0)
                content.Add(new TextBlock
                {
                    Margin = new Thickness(12), Foreground = Dim, TextWrapping = TextWrapping.Wrap,
                    Text = string.IsNullOrEmpty(sln) ? T("No solution is open.", "Keine Solution geöffnet.")
                         : T("When an agent changes code, the changes appear here as a diff (old / new) to accept or reject.",
                             "Wenn ein Agent Code ändert, erscheinen die Änderungen hier als Diff (alt / neu) zum Übernehmen oder Ablehnen."),
                });
            Place(content);
            Dispatcher.BeginInvoke(new Action(MarkInView), DispatcherPriority.Loaded);
            Dispatcher.BeginInvoke(new Action(UpdatePins), DispatcherPriority.Loaded);
            QueueFill(DispatcherPriority.Loaded);
        }

        // ------------------------------------------------------------ slots: only what changed, only what is in view (#641)

        const string SigKey = "_sig";                              // hash of an object's data, set when the list is read
        const int FillMs = 40;                                     // longest time per turn, then the IDE gets its turn

        /// <summary>A place in the content that builds its view when it comes into sight.</summary>
        sealed class Slot : Decorator
        {
            public readonly string Key, Sig;
            public readonly Func<UIElement> Make;
            public readonly List<Slot> Kids = new List<Slot>();
            public readonly List<FrameworkElement> Pins = new List<FrameworkElement>();
            public bool Built;
            public Slot(string key, string sig, Func<UIElement> make) { Key = key; Sig = sig; Make = make; }
        }

        /// <summary>The look a view was drawn for: the window colour of the theme.</summary>
        string Look() => ((TryFindResource(EnvironmentColors.ToolWindowBackgroundBrushKey) as SolidColorBrush)?.Color ?? Colors.White).ToString();

        static string Hash(string text)
        {
            using (var h = System.Security.Cryptography.SHA256.Create()) return Convert.ToBase64String(h.ComputeHash(Encoding.UTF8.GetBytes(text ?? "")));
        }

        double GuessHeight(Dictionary<string, object> o)
        {
            if (collapsed.Contains(Str(o, "path") ?? "")) return 34;
            double h = 40;
            foreach (var b in Arr(o, "blocks"))
            {
                int minus = Lines(b, "old").Count, plus = Lines(b, "new").Count;
                h += 45 + CodeLine * (sideBySide ? Math.Max(minus, plus) + 6 : minus + plus + Lines(b, "ctxBefore").Count + Lines(b, "ctxAfter").Count);
            }
            return h;
        }

        /// <summary>Puts the views into the list; those already there stay where they are (moving one costs as much as drawing it).</summary>
        void Place(List<UIElement> content)
        {
            var keep = new HashSet<UIElement>(content);
            for (int i = list.Children.Count - 1; i >= 0; i--) if (!keep.Contains(list.Children[i])) list.Children.RemoveAt(i);
            for (int i = 0; i < content.Count; i++)
            {
                if (i < list.Children.Count && list.Children[i] == content[i]) continue;
                list.Children.Remove(content[i]);
                list.Children.Insert(i, content[i]);
            }
        }

        void QueueFill(DispatcherPriority priority)
        {
            if (fillQueued) return;
            fillQueued = true;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                fillQueued = false;
                try { Fill(); } catch (Exception ex) { BridgePackage.Instance?.LogLine("Changes window: " + ex.Message); }
            }), priority);
        }

        /// <summary>Builds the slots in and near the view, the visible ones first, a short while per turn.</summary>
        void Fill()
        {
            if (scroll == null || !IsVisible || scroll.ViewportHeight <= 0) return;
            scroll.UpdateLayout();
            var watch = Stopwatch.StartNew();
            bool any = false;
            while (NextSlot() is Slot s)
            {
                if (any && watch.ElapsedMilliseconds >= FillMs) { QueueFill(DispatcherPriority.Background); break; }
                any = true;
                double height = s.ActualHeight;
                bool above = s.TranslatePoint(new Point(0, 0), scroll).Y + height <= 0;
                Build(s);
                scroll.UpdateLayout();
                // a view above the visible part got another height than guessed: the visible code stays where it is
                if (above && Math.Abs(s.ActualHeight - height) > 0.5) { scroll.ScrollToVerticalOffset(scroll.VerticalOffset + s.ActualHeight - height); scroll.UpdateLayout(); }
            }
            if (!any) return;
            if (watch.ElapsedMilliseconds > 200) BridgePackage.Instance?.LogLine($"Changes window: visible part drawn in {watch.ElapsedMilliseconds} ms");
            MarkInView();
            Dispatcher.BeginInvoke(new Action(UpdatePins), DispatcherPriority.Input);   // after Loaded: only loaded heads have a place
        }

        Slot NextSlot()
        {
            double view = scroll.ViewportHeight, margin = view / 2;
            Slot near = null;
            Slot Find(List<Slot> from)
            {
                foreach (var s in from)
                {
                    if (!s.IsVisible) continue;
                    double top = s.TranslatePoint(new Point(0, 0), scroll).Y, bottom = top + s.ActualHeight;
                    if (bottom < -margin) continue;
                    if (top > view + margin) break;                // in order from top to bottom
                    if (s.Built) { if (Find(s.Kids) is Slot kid) return kid; continue; }
                    if (bottom >= 0 && top <= view) return s;
                    near = near ?? s;
                }
                return null;
            }
            return Find(slots) ?? near;
        }

        void Build(Slot s)
        {
            var (outer, outerPins) = (current, pinned);
            current = s; pinned = s.Pins;
            s.Built = true;                                        // also when it fails: never tried in a loop
            try { s.Child = s.Make(); }
            catch (Exception ex)
            {
                s.Child = new TextBlock { Text = ex.Message, Margin = new Thickness(12), Foreground = Dim, TextWrapping = TextWrapping.Wrap };
                BridgePackage.Instance?.LogLine("Changes window: " + s.Key + ": " + ex.Message);
            }
            finally { current = outer; pinned = outerPins; }
            s.MinHeight = 0; s.MinWidth = 0;
        }

        /// <summary>A long diff in pieces that are built when they come into sight; a short one at once.</summary>
        void AddPieces(Panel to, List<(int Start, int Count)> pieces, Func<int, int, UIElement> make, double width = 0)
        {
            if (pieces.Count == 1 || current == null) { foreach (var (start, count) in pieces) to.Children.Add(make(start, count)); return; }
            foreach (var (start, count) in pieces)
            {
                var s = new Slot("", "", () => make(start, count)) { MinHeight = count * CodeLine, MinWidth = width };
                current.Kids.Add(s); to.Children.Add(s);
            }
        }

        /// <summary>Moves the pinned heads along with the horizontal scroll and makes them as wide as the visible part, so their
        /// buttons stay at the visible right edge.</summary>
        void UpdatePins()
        {
            if (scroll == null) return;
            foreach (var h in slots.SelectMany(x => x.Pins))
            {
                if (!h.IsLoaded) continue;
                if (!(h.RenderTransform is TranslateTransform t)) { t = new TranslateTransform(); h.RenderTransform = t; }
                if (sideBySide) { t.X = 0; h.Width = double.NaN; continue; }
                double x0;
                try { x0 = h.TranslatePoint(new Point(0, 0), list).X - t.X; } catch { continue; }
                t.X = scroll.HorizontalOffset;
                h.HorizontalAlignment = HorizontalAlignment.Left;
                h.Width = Math.Max(120, scroll.ViewportWidth - x0 - 8);
            }
        }

        /// <summary>Marks the tree entry of the object at the top of the code (the first one whose bottom is below the top edge).</summary>
        void MarkInView()
        {
            TreeViewItem hit = null;
            if (contentViews.Count > 1 && scroll != null && scroll.ViewportHeight > 0)
            {
                // the object under a reading line a third down the view (at most 160 px), not the one whose last lines are left at
                // the top edge - with the top edge the FB stayed marked while its method filled the view (Thorsten 2026-12-20)
                double readAt = scroll.VerticalOffset < 1 ? 0 : Math.Min(scroll.ViewportHeight / 3, 160);
                // in the last screen the reading line slides down to the bottom edge, so the last objects get their turn too -
                // fully scrolled down the last one is marked (Thorsten 2026-12-20: the bottom entry was never marked)
                double remaining = scroll.ScrollableHeight - scroll.VerticalOffset;
                if (scroll.VerticalOffset >= 1 && remaining < scroll.ViewportHeight)
                    readAt += (scroll.ViewportHeight - 2 - readAt) * (1 - Math.Max(0, remaining) / scroll.ViewportHeight);
                string last = null;
                foreach (var (view, tag) in contentViews)
                {
                    if (!view.IsVisible) continue;
                    double top;
                    try { top = view.TranslatePoint(new Point(0, 0), scroll).Y; } catch { continue; }
                    last = tag;
                    if (top + view.ActualHeight <= readAt + 1) continue;   // above the reading line
                    break;
                }
                if (last != null) treeItems.TryGetValue(last, out hit);
                // inside a collapsed folder: the outermost collapsed folder gets the mark
                for (var p = hit != null ? ItemsControl.ItemsControlFromItemContainer(hit) as TreeViewItem : null; p != null; p = ItemsControl.ItemsControlFromItemContainer(p) as TreeViewItem)
                    if (!p.IsExpanded) hit = p;
            }
            if (hit == inViewItem) return;
            if (HeadOf(inViewItem) is Panel old)
            {
                old.Background = Brushes.Transparent;
                if (inViewBar != null) old.Children.Remove(inViewBar);
            }
            inViewItem = hit; inViewBar = null;
            if (HeadOf(hit) is Panel head)
            {
                bool dark = IsDark();
                head.Background = Frozen(dark ? Color.FromRgb(0x2A, 0x36, 0x44) : Color.FromRgb(0xE8, 0xF1, 0xFB));
                // a 3 px accent bar at the left edge; its margins make it take no room, so nothing moves
                inViewBar = new System.Windows.Shapes.Rectangle { Width = 3, Fill = Frozen(dark ? Color.FromRgb(0x37, 0x94, 0xFF) : Color.FromRgb(0x00, 0x78, 0xD4)),
                                                                  Margin = new Thickness(-6, -2, 3, -2), RadiusX = 1.5, RadiusY = 1.5, IsHitTestVisible = false };
                head.Children.Insert(0, inViewBar);
                try { hit.BringIntoView(); } catch { }
            }
        }

        // ------------------------------------------------------------ side by side (merge view)

        sealed class Row
        {
            public int? OldNo, NewNo; public string OldText, NewText;
            public Dictionary<string, object> Block; public bool First; public int Span; public int K;   // block rows (K: index in the block)
            public string FoldKey; public int Folded;                                       // a folded run of unchanged lines
        }

        UIElement SideView(Dictionary<string, object> o, string group)
        {
            var path = Str(o, "path") ?? "";
            var kind = Str(o, "kind"); var change = Str(o, "change");
            var box = new StackPanel { Margin = new Thickness(6, 2, 6, 6) };
            box.Children.Add(ObjectHead(o, group));
            if (collapsed.Contains(path)) return Frame(box);
            var blocks = Arr(o, "blocks");
            if (kind != "st" || blocks.Count == 0) { box.Children.Add(Notice(kind, change)); return Frame(box); }
            bool perBlock = change == "changed";
            var before = o.TryGetValue("beforeParts", out var bp) ? bp as Dictionary<string, object> : null;
            var after = o.TryGetValue("afterParts", out var ap) ? ap as Dictionary<string, object> : null;
            foreach (var part in new[] { "decl", "impl" })
            {
                var pb = blocks.Where(b => Str(b, "part") == part).OrderBy(b => Int(b, "oldStart")).ToList();
                if (pb.Count == 0) continue;
                var partName = part == "decl" ? T("Declaration", "Deklaration") : T("Implementation", "Implementierung");
                var rows = AlignRows(SplitLines(Str(before, part)), SplitLines(Str(after, part)), pb, path + "|" + part);
                box.Children.Add(SideGrid(rows, path, group, perBlock, path.Split('^').Last() + " · " + partName));
            }
            return Frame(box);
        }

        static List<string> SplitLines(string text) =>
            text == null ? new List<string>() : text.Replace("\r\n", "\n").Split('\n').ToList();

        /// <summary>Rows of the merge view: unchanged lines side by side (long runs folded), a block as old | new with filler on the shorter side.</summary>
        List<Row> AlignRows(List<string> before, List<string> after, List<Dictionary<string, object>> blocks, string key)
        {
            var rows = new List<Row>();
            int i = 0, j = 0, run = 0;
            void Same(int until, bool atEnd)
            {
                var same = new List<Row>();
                while (i < until && i < before.Count && j < after.Count) { same.Add(new Row { OldNo = i + 1, NewNo = j + 1, OldText = before[i], NewText = after[j] }); i++; j++; }
                var fk = key + "|" + run++;
                bool atStart = rows.Count == 0;
                int keepHead = atStart ? 0 : 3, keepTail = atEnd ? 0 : 3;
                if (same.Count > keepHead + keepTail + 2 && !unfolded.Contains(fk))
                {
                    rows.AddRange(same.Take(keepHead));
                    rows.Add(new Row { FoldKey = fk, Folded = same.Count - keepHead - keepTail });
                    rows.AddRange(same.Skip(same.Count - keepTail));
                }
                else rows.AddRange(same);
            }
            foreach (var b in blocks)
            {
                Same(Int(b, "oldStart") - 1, false);
                var o = Lines(b, "old"); var n = Lines(b, "new");
                int span = Math.Max(1, Math.Max(o.Count, n.Count));
                int on = Int(b, "oldStart"), nn = Int(b, "newStart");
                for (int k = 0; k < span; k++)
                    rows.Add(new Row
                    {
                        Block = b, First = k == 0, Span = span, K = k,
                        OldNo = k < o.Count ? on + k : (int?)null, OldText = k < o.Count ? o[k] : null,
                        NewNo = k < n.Count ? nn + k : (int?)null, NewText = k < n.Count ? n[k] : null,
                    });
                i = on - 1 + o.Count; j = nn - 1 + n.Count;
            }
            Same(int.MaxValue, true);
            return rows;
        }

        // columns of the merge view: number | stripe | old code | middle (✓ ✕) | number | stripe | new code
        const int CNoOld = 0, CBarOld = 1, COld = 2, CMid = 3, CNoNew = 4, CBarNew = 5, CNew = 6;

        UIElement SideGrid(List<Row> rows, string path, string group, bool perBlock, string caption)
        {
            var body = new StackPanel { Margin = new Thickness(4, 4, 0, 6) };
            var g = SideColumns();
            body.Children.Add(g);
            bool dark = IsDark();

            // header: Before | By the agent (now in the project)
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var hOld = PaneHead(T("Before", "Vorher"), new TextBlock { Text = caption, Foreground = Dim, FontSize = 11 });
            var cmp = new TextBlock { Text = "⇆ " + T("open in the VS compare", "im VS-Vergleich öffnen"), Foreground = Dim, FontSize = 11, Cursor = System.Windows.Input.Cursors.Hand,
                                      ToolTip = T("The whole object side by side in the IDE's compare window", "Das ganze Objekt nebeneinander im Vergleichsfenster der IDE") };
            cmp.MouseLeftButtonUp += (s, e) => Compare(path, group);
            cmp.MouseEnter += (s, e) => cmp.TextDecorations = TextDecorations.Underline; cmp.MouseLeave += (s, e) => cmp.TextDecorations = null;
            var hNew = PaneHead(T("By the agent (now in the project)", "Vom Agent (jetzt im Projekt)"), cmp);
            Grid.SetColumn(hOld, CNoOld); Grid.SetColumnSpan(hOld, 3); g.Children.Add(hOld);
            Grid.SetColumn(hNew, CNoNew); Grid.SetColumnSpan(hNew, 3); g.Children.Add(hNew);
            var midHead = new Border { Background = GutterBack }; Grid.SetColumn(midHead, CMid); g.Children.Add(midHead);

            // whether a (* comment *) is open at the start of a row (comments over several lines)
            var openOld = new bool[rows.Count + 1]; var openNew = new bool[rows.Count + 1];
            for (int r = 0; r < rows.Count; r++)
            {
                openOld[r + 1] = rows[r].FoldKey != null ? openOld[r] : DiffPieces.CommentAfter(rows[r].OldText, openOld[r]);
                openNew[r + 1] = rows[r].FoldKey != null ? openNew[r] : DiffPieces.CommentAfter(rows[r].NewText, openNew[r]);
            }
            // a piece never starts next to the ✓ / ✕ of a block (its first rows)
            AddPieces(body, DiffPieces.Cut(rows.Count, r => rows[r].Block == null || rows[r].First || rows[r].K >= 4),
                      (start, count) => SideRows(rows, start, count, path, group, perBlock, dark, openOld[start], openNew[start]));
            var border = new Border { Child = body, BorderThickness = new Thickness(1), Padding = new Thickness(0, 0, 0, 2) };
            border.SetResourceReference(Border.BorderBrushProperty, EnvironmentColors.ToolWindowBorderBrushKey);
            return border;
        }

        static Grid SideColumns()
        {
            var g = new Grid();
            foreach (var w in new[] { new GridLength(38), new GridLength(3), new GridLength(1, GridUnitType.Star), new GridLength(40), new GridLength(38), new GridLength(3), new GridLength(1, GridUnitType.Star) })
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
            return g;
        }

        UIElement SideRows(List<Row> rows, int start, int count, string path, string group, bool perBlock, bool dark, bool inOld, bool inNew)
        {
            var g = SideColumns();
            for (int r = 0; r < count; r++)
            {
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var row = rows[start + r];
                if (row.FoldKey != null)
                {
                    var fk = row.FoldKey;
                    var fold = new Border
                    {
                        Background = FillerBack, Cursor = System.Windows.Input.Cursors.Hand, Padding = new Thickness(6, 1, 6, 1),
                        Child = new TextBlock { Text = "⋯ " + T($"{row.Folded} unchanged lines (click to show)", $"{row.Folded} unveränderte Zeilen (Klick zeigt sie)"), Foreground = Dim, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center },
                    };
                    fold.MouseLeftButtonDown += (s, e) => { unfolded.Add(fk); RenderContent(); };
                    Grid.SetRow(fold, r); Grid.SetColumnSpan(fold, 7); g.Children.Add(fold);
                    continue;
                }
                var state = row.Block != null ? Str(row.Block, "state") ?? "open" : null;
                bool done = state == "kept" || state == "reverted";
                Brush oldBack = row.Block == null ? null : row.OldText != null ? RemovedBack : FillerBack;
                Brush newBack = row.Block == null ? null : row.NewText != null ? (state == "conflict" ? ConflictBack : AddedBack) : FillerBack;
                Brush oldBar = row.Block != null && row.OldText != null ? RemovedBar : null;
                Brush newBar = row.Block != null && row.NewText != null ? (state == "conflict" ? ConflictBar : AddedBar) : null;
                var noOld = NumberCell(g, r, CNoOld, row.OldNo, oldBack, done);
                Fill(g, r, CBarOld, oldBar ?? oldBack, done);
                var codeOld = CodeCell(g, r, COld, row.OldText, oldBack, done, dark, ref inOld);
                var noNew = NumberCell(g, r, CNoNew, row.NewNo, newBack, done);
                Fill(g, r, CBarNew, newBar ?? newBack, done);
                var codeNew = CodeCell(g, r, CNew, row.NewText, newBack, done, dark, ref inNew);
                // one line: ✓ / ✕ in place of its number while the mouse is on it
                if (perBlock && (state == "open") && row.Block != null)
                {
                    var bid = Str(row.Block, "id");
                    if (row.OldText != null) LineActions(g, r, CNoOld, noOld, codeOld, path, bid, group, "-" + row.K, true, row.OldText, row.Block);
                    if (row.NewText != null) LineActions(g, r, CNoNew, noNew, codeNew, path, bid, group, "+" + row.K, false, row.NewText, row.Block);
                }
                if (row.Block != null && row.First)
                {
                    var mid = MiddleButtons(row.Block, path, group, perBlock, state);
                    Grid.SetRow(mid, r); Grid.SetColumn(mid, CMid); Grid.SetRowSpan(mid, Math.Max(1, Math.Min(row.Span, count - r))); g.Children.Add(mid);
                }
            }
            var gutter = new Border { Background = GutterBack };
            Grid.SetRowSpan(gutter, Math.Max(1, count)); Grid.SetColumn(gutter, CMid);
            g.Children.Insert(0, gutter);
            return g;
        }

        static FrameworkElement PaneHead(string title, FrameworkElement right)
        {
            var d = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 0) };
            var t = new TextBlock { Text = title, FontSize = 11.5, Margin = new Thickness(8, 4, 8, 4) };
            t.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            right.Margin = new Thickness(8, 4, 8, 4); right.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(right, Dock.Right); d.Children.Add(right); d.Children.Add(t);
            var b = new Border { Child = d, BorderThickness = new Thickness(0, 0, 0, 1), Background = GutterBack };
            b.SetResourceReference(Border.BorderBrushProperty, EnvironmentColors.ToolWindowBorderBrushKey);
            return b;
        }

        static void Fill(Grid g, int row, int col, Brush back, bool done)
        {
            var b = new Border { Background = back, Opacity = done ? 0.55 : 1 };
            Grid.SetRow(b, row); Grid.SetColumn(b, col); g.Children.Add(b);
        }

        /// <summary>✓ / ✕ for one line of a block, over its line number, shown while the mouse is on the line (TcAgent-internal#434).</summary>
        void LineActions(Grid g, int row, int col, FrameworkElement number, FrameworkElement code, string path, string block, string group, string line, bool old,
                         string text, Dictionary<string, object> b)
        {
            StackPanel p = null;
            void Show(bool on) { p.Visibility = on ? Visibility.Visible : Visibility.Hidden; number.Opacity = on ? 0 : 1; }
            void Hook(FrameworkElement el)
            {
                el.MouseEnter += (s, e) => { Make(); Show(true); };
                el.MouseLeave += (s, e) => el.Dispatcher.BeginInvoke(new Action(() => { if (p != null) Show(number.IsMouseOver || code.IsMouseOver || p.IsMouseOver); }), DispatcherPriority.Input);
            }
            // buttons and menus only for the lines the mouse has been on (#641)
            void Make()
            {
                if (p != null) return;
                number.ContextMenu = LineMenu(path, block, group, line, old, text, b);
                code.ContextMenu = LineMenu(path, block, group, line, old, text, b);
                p = LineButtons(path, block, group, line, old);
                Grid.SetRow(p, row); Grid.SetColumn(p, col); g.Children.Add(p);
                Hook(p);
            }
            Hook(number); Hook(code);
        }

        StackPanel LineButtons(string path, string block, string group, string line, bool old)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Hidden, Background = Brushes.Transparent };
            p.Children.Add(Mini("✓", old ? T("Accept only this line: its removal stays", "Nur diese Zeile übernehmen: sie bleibt entfernt")
                                         : T("Accept only this line", "Nur diese Zeile übernehmen"), ChipKind.Accept, () => Decide(path, block, group, keep: true, line: line)));
            p.Children.Add(Mini("✕", old ? T("Reject only this line: the old line comes back", "Nur diese Zeile ablehnen: die alte Zeile kommt zurück")
                                         : T("Reject only this line: it is taken out again", "Nur diese Zeile ablehnen: sie wird wieder herausgenommen"), ChipKind.Reject, () => Decide(path, block, group, keep: false, line: line)));
            return p;
        }

        /// <summary>Right-click on a changed line: accept / reject only this line, copy it or the block's lines.</summary>
        ContextMenu LineMenu(string path, string block, string group, string line, bool old, string text, Dictionary<string, object> b)
        {
            var cm = new ContextMenu();
            void Item(string header, Action act) { var mi = new MenuItem { Header = header }; mi.Click += (o, e) => act(); cm.Items.Add(mi); }
            Item("✓ " + T("Accept only this line", "Nur diese Zeile übernehmen"), () => Decide(path, block, group, keep: true, line: line));
            Item("✕ " + (old ? T("Reject only this line (the old line comes back)", "Nur diese Zeile ablehnen (die alte Zeile kommt zurück)")
                             : T("Reject only this line (it is taken out)", "Nur diese Zeile ablehnen (sie wird herausgenommen)")), () => Decide(path, block, group, keep: false, line: line));
            cm.Items.Add(new Separator());
            Item(T("Copy this line", "Diese Zeile kopieren"), () => Copy(text ?? ""));
            Item(old ? T("Copy the old lines of the block", "Alte Zeilen des Blocks kopieren") : T("Copy the changed lines of the block", "Geänderte Zeilen des Blocks kopieren"),
                 () => Copy(string.Join(Environment.NewLine, Lines(b, old ? "old" : "new"))));
            return MenuIcons.On(cm);
        }

        void Copy(string text)
        {
            try { Clipboard.SetText(text); status.Text = T("Copied.", "Kopiert."); } catch (Exception ex) { status.Text = ex.Message; }
        }

        static Chip Mini(string text, string tip, ChipKind kind, Action click) =>
            new Chip(text, tip, kind, click) { Width = 17, Height = 17, MinHeight = 0, Margin = new Thickness(1, 0, 1, 0), Padding = new Thickness(0), CornerRadius = new CornerRadius(4) }.Smaller();

        static Border NumberCell(Grid g, int row, int col, int? no, Brush back, bool done)
        {
            var t = new TextBlock { Text = no?.ToString() ?? "", FontFamily = Mono, FontSize = CodeSize, LineHeight = CodeLine, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, TextAlignment = TextAlignment.Right, Padding = new Thickness(0, 0, 8, 0), Foreground = Dim };
            var b = new Border { Background = back, Child = t, Opacity = done ? 0.55 : 1 };
            Grid.SetRow(b, row); Grid.SetColumn(b, col); g.Children.Add(b);
            return b;
        }

        static Border CodeCell(Grid g, int row, int col, string text, Brush back, bool done, bool dark, ref bool inComment)
        {
            var t = new TextBlock { FontFamily = Mono, FontSize = CodeSize, LineHeight = CodeLine, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, Padding = new Thickness(6, 0, 4, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            t.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            if (text != null) Highlight(t, text.Replace("\t", "  "), dark, ref inComment);
            if (!string.IsNullOrEmpty(text) && text.Length > 60) t.ToolTip = text;
            var b = new Border { Background = back ?? Brushes.Transparent, Child = t, Opacity = done ? 0.55 : 1 };
            Grid.SetRow(b, row); Grid.SetColumn(b, col); g.Children.Add(b);
            return b;
        }

        // ------------------------------------------------------------ ST colours (like the TwinCAT editor: keywords blue, comments green)

        static readonly HashSet<string> Keywords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "IF", "THEN", "ELSE", "ELSIF", "END_IF", "CASE", "OF", "END_CASE", "FOR", "TO", "BY", "DO", "END_FOR", "WHILE", "END_WHILE", "REPEAT", "UNTIL",
            "END_REPEAT", "RETURN", "EXIT", "CONTINUE", "AND", "OR", "XOR", "NOT", "MOD", "AND_THEN", "OR_ELSE", "TRUE", "FALSE", "VAR", "VAR_INPUT", "VAR_OUTPUT",
            "VAR_IN_OUT", "VAR_GLOBAL", "VAR_TEMP", "VAR_STAT", "VAR_INST", "VAR_EXTERNAL", "VAR_CONFIG", "CONSTANT", "RETAIN", "PERSISTENT", "END_VAR",
            "FUNCTION_BLOCK", "END_FUNCTION_BLOCK", "FUNCTION", "END_FUNCTION", "PROGRAM", "END_PROGRAM", "METHOD", "END_METHOD", "PROPERTY", "END_PROPERTY",
            "INTERFACE", "END_INTERFACE", "ACTION", "END_ACTION", "EXTENDS", "IMPLEMENTS", "ABSTRACT", "FINAL", "PUBLIC", "PRIVATE", "PROTECTED", "INTERNAL",
            "TYPE", "END_TYPE", "STRUCT", "END_STRUCT", "UNION", "END_UNION", "ARRAY", "POINTER", "REFERENCE", "REF", "ADR", "SIZEOF", "THIS", "SUPER",
            "BOOL", "BYTE", "WORD", "DWORD", "LWORD", "SINT", "USINT", "INT", "UINT", "DINT", "UDINT", "LINT", "ULINT", "REAL", "LREAL", "STRING", "WSTRING",
            "TIME", "LTIME", "DATE", "TOD", "DT", "TIME_OF_DAY", "DATE_AND_TIME", "ANY", "__NEW", "__DELETE", "__QUERYINTERFACE", "__QUERYPOINTER",
        };

        internal static void Highlight(TextBlock t, string line, bool dark, ref bool inComment)
        {
            var kw = Frozen(dark ? Color.FromRgb(86, 156, 214) : Color.FromRgb(0, 0, 230));
            var cm = Frozen(dark ? Color.FromRgb(87, 166, 74) : Color.FromRgb(0, 128, 0));
            var st = Frozen(dark ? Color.FromRgb(214, 157, 133) : Color.FromRgb(163, 21, 21));
            int i = 0, n = line.Length;
            var plain = new StringBuilder();
            void Flush() { if (plain.Length > 0) { t.Inlines.Add(new System.Windows.Documents.Run(plain.ToString())); plain.Clear(); } }
            void Add(string s, Brush b, bool italic = false) { Flush(); t.Inlines.Add(new System.Windows.Documents.Run(s) { Foreground = b, FontStyle = italic ? FontStyles.Italic : FontStyles.Normal }); }
            while (i < n)
            {
                if (inComment)
                {
                    int end = line.IndexOf("*)", i, StringComparison.Ordinal);
                    if (end < 0) { Add(line.Substring(i), cm, true); return; }
                    Add(line.Substring(i, end + 2 - i), cm, true); i = end + 2; inComment = false; continue;
                }
                if (i + 1 < n && line[i] == '/' && line[i + 1] == '/') { Add(line.Substring(i), cm, true); return; }
                if (i + 1 < n && line[i] == '(' && line[i + 1] == '*') { inComment = true; continue; }
                if (line[i] == '\'' || line[i] == '"')
                {
                    char q = line[i]; int end = line.IndexOf(q, i + 1);
                    end = end < 0 ? n - 1 : end;
                    Add(line.Substring(i, end + 1 - i), st); i = end + 1; continue;
                }
                if (char.IsLetter(line[i]) || line[i] == '_')
                {
                    int s0 = i;
                    while (i < n && (char.IsLetterOrDigit(line[i]) || line[i] == '_')) i++;
                    var word = line.Substring(s0, i - s0);
                    bool typed = i < n && line[i] == '#';                      // 16#FF, T#1S: not a keyword
                    if (Keywords.Contains(word) && !typed) Add(word, kw); else plain.Append(word);
                    continue;
                }
                plain.Append(line[i]); i++;
            }
            Flush();
        }

        bool IsDark()
        {
            var c = (TryFindResource(EnvironmentColors.ToolWindowBackgroundBrushKey) as SolidColorBrush)?.Color ?? Colors.White;
            return c.R * 0.299 + c.G * 0.587 + c.B * 0.114 < 128;
        }

        UIElement MiddleButtons(Dictionary<string, object> b, string path, string group, bool perBlock, string state)
        {
            var p = new StackPanel { Orientation = Orientation.Vertical, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 0, 2) };
            if (!perBlock) return p;
            var id = Str(b, "id");
            if (state == "open" || state == "conflict")
            {
                p.Children.Add(Small("✓", T("Accept this change (the code stays)", "Diese Änderung übernehmen (der Code bleibt)"), ChipKind.Accept, () => Decide(path, id, group, keep: true)));
                if (state != "conflict")
                    p.Children.Add(Small("✕", T("Reject this change: the old lines come back", "Diese Änderung ablehnen: die alten Zeilen kommen zurück"), ChipKind.Reject, () => Decide(path, id, group, keep: false)));
                else p.Children.Add(new TextBlock { Text = "⚠", Foreground = Brushes.DarkOrange, ToolTip = T("Changed after the agent - reject refused", "Nach dem Agent geändert - Ablehnen nicht möglich"), Margin = new Thickness(3, 0, 0, 0) });
            }
            else if (state == "reverted")
                p.Children.Add(Small("↷", T("Rejected - put the agent's lines back", "Abgelehnt - die Zeilen des Agents wieder einsetzen"), ChipKind.Neutral, () => Undo(path, id, group)));
            else p.Children.Add(new TextBlock { Text = "✓", Foreground = Dim, ToolTip = StateText(state) });
            return p;
        }

        static Chip Small(string text, string tip, ChipKind kind, Action click) =>
            new Chip(text, tip, kind, click) { Width = 26, Height = 22, Margin = new Thickness(2, 1, 2, 3), Padding = new Thickness(0) };

        UIElement Notice(string kind, string change) => new TextBlock
        {
            Margin = new Thickness(24, 4, 4, 4), Foreground = Dim, TextWrapping = TextWrapping.Wrap,
            Text = kind == "xml" ? T("Configuration changed (XML) - Reject restores the whole object.", "Konfiguration geändert (XML) - Ablehnen stellt das ganze Objekt wieder her.")
                 : kind == "sfc" ? T("Step chain changed - Reject restores the whole chain.", "Schrittkette geändert - Ablehnen stellt die ganze Kette wieder her.")
                 : change == "deleted" ? T("Deleted by the agent - Reject restores it from the backup.", "Vom Agent gelöscht - Ablehnen stellt es aus dem Backup wieder her.")
                 : T("No text difference.", "Kein Textunterschied."),
        };

        // ------------------------------------------------------------ list (below each other)

        UIElement ObjectView(Dictionary<string, object> o, string group)
        {
            var path = Str(o, "path") ?? "";
            var change = Str(o, "change"); var kind = Str(o, "kind");
            var blocks = Arr(o, "blocks");
            bool perBlock = kind == "st" && change == "changed";
            var box = new StackPanel { Margin = new Thickness(6, 2, 6, 6) };
            box.Children.Add(ObjectHead(o, group));
            if (collapsed.Contains(path)) return Frame(box);
            for (int i = 0; i < blocks.Count; i++)
            {
                if (i > 0)   // a line between the blocks of an object
                {
                    var sep = new Border { Height = 1, Margin = new Thickness(22, 10, 0, 4) };
                    sep.SetResourceReference(Border.BackgroundProperty, EnvironmentColors.ToolWindowBorderBrushKey);
                    box.Children.Add(sep);
                }
                box.Children.Add(BlockView(blocks[i], path, group, perBlock));
            }
            if (blocks.Count == 0) box.Children.Add(Notice(kind, change));
            return Frame(box);
        }

        DockPanel ObjectHead(Dictionary<string, object> o, string group)
        {
            var path = Str(o, "path") ?? "";
            var change = Str(o, "change"); var kind = Str(o, "kind");
            var blocks = Arr(o, "blocks");
            bool perBlock = kind == "st" && change == "changed";
            bool isOpen = Int(o, "open") > 0;
            var objectState = Str(o, "objectState");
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
            if (kind == "st" && !sideBySide)   // side by side: "open in the VS compare" sits in the pane header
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
            pinned.Add(head);
            return head;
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
                    bar.Children.Add(Small("✓", T("Accept this change (the code stays)", "Diese Änderung übernehmen (der Code bleibt)"), ChipKind.Accept,
                                           () => Decide(path, Str(b, "id"), group, keep: true)));
                    if (!conflict)
                        bar.Children.Add(Small("✕", T("Reject this change: the old lines come back", "Diese Änderung ablehnen: die alten Zeilen kommen zurück"), ChipKind.Reject,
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
            pinned.Add(head);

            var code = new StackPanel();
            int oldNo = Int(b, "oldStart"), newNo = Int(b, "newStart");
            var ctxBefore = Lines(b, "ctxBefore"); var ctxAfter = Lines(b, "ctxAfter");
            int ctxNo = newNo - ctxBefore.Count;
            bool lines = perBlock && state == "open";
            var bid = Str(b, "id");
            var rows = new List<Func<UIElement>>();
            int longest = 0;
            void Row(int? on, int? nn, string sign, string l, Brush back, string line)
            {
                longest = Math.Max(longest, (l ?? "").Replace("\t", "  ").Length);
                rows.Add(() => line == null ? Line(on, nn, sign, l, back)
                                            : Line(on, nn, sign, l, back, () => LineButtons(path, bid, group, line, sign == "-"), () => LineMenu(path, bid, group, line, sign == "-", l, b)));
            }
            foreach (var l in ctxBefore) Row(null, ctxNo++, " ", l, null, null);
            int k = 0;
            foreach (var l in Lines(b, "old")) { Row(oldNo++, null, "-", l, RemovedBack, lines ? "-" + k : null); k++; }
            k = 0;
            foreach (var l in Lines(b, "new")) { Row(null, newNo++, "+", l, conflict ? ConflictBack : AddedBack, lines ? "+" + k : null); k++; }
            foreach (var l in ctxAfter) Row(null, newNo++, " ", l, null, null);
            AddPieces(code, DiffPieces.Cut(rows.Count), (start, count) =>
            {
                var part1 = new StackPanel();
                for (int r = start; r < start + count; r++) part1.Children.Add(rows[r]());
                return part1;
            }, 100 + longest * CodeSize * 0.55);                   // the width of the longest line, so the scroll bar does not change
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
                    RunCli($"changes undo --no-check --attach {Process.GetCurrentProcess().Id} --path \"{path}\" --block {block} --group {group}", 180000));
                var r = new JavaScriptSerializer().DeserializeObject(output) as Dictionary<string, object>;
                status.Text = (Str(r, "text") ?? output).Trim();
            }
            catch (Exception ex) { status.Text = ex.Message; }
            finally { busy = false; dirty = true; SetEnabled(true); }
        }

        UIElement Line(int? oldNo, int? newNo, string sign, string text, Brush back, Func<StackPanel> actions = null, Func<ContextMenu> menu = null)
        {
            bool dark = IsDark();
            var g = new Grid { Background = back ?? Brushes.Transparent };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            void Cell(int col, string s, bool dim, TextAlignment align = TextAlignment.Left)
            {
                var t = new TextBlock { Text = s, FontFamily = Mono, FontSize = CodeSize, LineHeight = CodeLine, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, TextAlignment = align, Margin = new Thickness(2, 0, 4, 0) };
                if (dim) t.Foreground = Dim; else t.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
                Grid.SetColumn(t, col); g.Children.Add(t);
            }
            Cell(0, oldNo?.ToString() ?? "", true, TextAlignment.Right);
            Cell(1, newNo?.ToString() ?? "", true, TextAlignment.Right);
            Cell(2, sign, back == null);
            // the code in the ST colours, as in the side-by-side view (context lines too)
            var code = new TextBlock { FontFamily = Mono, FontSize = CodeSize, LineHeight = CodeLine, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, Margin = new Thickness(2, 0, 4, 0) };
            code.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            bool inComment = false;
            Highlight(code, (text ?? "").Replace("\t", "  "), dark, ref inComment);
            Grid.SetColumn(code, 3); g.Children.Add(code);
            if (actions != null)
            {
                // ✓ / ✕ for this line over the line numbers while the mouse is on it. Made when the mouse is there for the first
                // time: buttons and menu for every line took most of the drawing time (#641)
                var numbers = g.Children.OfType<TextBlock>().Take(2).ToList();
                StackPanel p = null;
                g.MouseEnter += (s, e) =>
                {
                    if (p == null)
                    {
                        p = actions(); g.ContextMenu = menu?.Invoke();
                        Grid.SetColumn(p, 0); Grid.SetColumnSpan(p, 2); g.Children.Add(p);
                    }
                    p.Visibility = Visibility.Visible; numbers.ForEach(n => n.Opacity = 0);
                };
                g.MouseLeave += (s, e) => { if (p != null) p.Visibility = Visibility.Hidden; numbers.ForEach(n => n.Opacity = 1); };
            }
            return g;
        }

        static UIElement Frame(UIElement child)
        {
            var b = new Border { Child = child, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 2, 0, 4) };
            b.SetResourceReference(Border.BorderBrushProperty, EnvironmentColors.ToolWindowBorderBrushKey);
            return b;
        }

        /// <summary>A flat button like in the mockup: ✓ … green filled, ✕ … red outlined, the rest neutral.</summary>
        static Chip Btn(string text, string tip, Action click) =>
            new Chip(text, tip, text.StartsWith("✓", StringComparison.Ordinal) ? ChipKind.Accept : text.StartsWith("✕", StringComparison.Ordinal) ? ChipKind.Reject : ChipKind.Neutral, click)
            { Margin = new Thickness(3, 1, 3, 1) };

        /// <summary>A chip with a Segoe MDL2 symbol (fallback: a Unicode character) and the text as tooltip.</summary>
        static readonly bool mdl2 = Fonts.SystemFontFamilies.Any(f => f.Source == "Segoe MDL2 Assets");

        static Chip Icon(string glyph, string fallback, string tip, Action click)
        {
            var c = new Chip(mdl2 ? glyph : fallback, tip, ChipKind.Neutral, click) { Margin = new Thickness(3, 1, 3, 1), Padding = new Thickness(8, 2, 8, 2), MinWidth = 30 };
            if (mdl2) c.SetGlyphFont();
            return c;
        }

        internal enum ChipKind { Neutral, Accept, Reject }

        internal sealed class Chip : Border
        {
            // the colours of the inline suggestion buttons (GhostText.cs)
            static readonly Brush AccLight = Frozen(Color.FromRgb(0x10, 0x7C, 0x10)), AccDark = Frozen(Color.FromRgb(0x6C, 0xCB, 0x5F));
            static readonly Brush RejLight = Frozen(Color.FromRgb(0xC4, 0x2B, 0x1C)), RejDark = Frozen(Color.FromRgb(0xF1, 0x70, 0x7A));
            static readonly Brush EdgeLight = Frozen(Color.FromRgb(0xA0, 0xA0, 0xA0)), EdgeDark = Frozen(Color.FromRgb(0x70, 0x70, 0x70)), HoverEdge = Frozen(Color.FromRgb(0x00, 0x78, 0xD7));
            static readonly Brush HoverLight = Frozen(Color.FromRgb(0xE5, 0xF1, 0xFB)), HoverDark = Frozen(Color.FromRgb(0x3E, 0x3E, 0x40));
            static readonly Brush Navy = Frozen(Color.FromRgb(52, 65, 90)), Hover = Frozen(Color.FromArgb(30, 128, 128, 128));
            readonly ChipKind kind;
            readonly TextBlock label;
            readonly System.Windows.Documents.Run glyph;
            bool selected, over;

            public Chip(string text, string tip, ChipKind kind, Action click)
            {
                this.kind = kind;
                label = new TextBlock { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                if (kind == ChipKind.Neutral || text.Length == 0) label.Text = text;
                else
                {
                    // the symbol in its colour, the words in the normal text colour (like the buttons of the inline suggestions)
                    glyph = new System.Windows.Documents.Run(text.Substring(0, 1)) { FontWeight = FontWeights.Bold };
                    label.Inlines.Add(glyph);
                    if (text.Length > 1) label.Inlines.Add(new System.Windows.Documents.Run(text.Substring(1)));
                }
                Child = label; ToolTip = tip;
                CornerRadius = new CornerRadius(6); BorderThickness = new Thickness(1); Padding = new Thickness(10, 2, 10, 2); MinHeight = 24;
                Cursor = System.Windows.Input.Cursors.Hand;
                MouseEnter += (s, e) => { over = true; Paint(); };
                MouseLeave += (s, e) => { over = false; Paint(); };
                MouseLeftButtonUp += (s, e) => { e.Handled = true; if (IsEnabled) click(); };
                IsEnabledChanged += (s, e) => Opacity = IsEnabled ? 1 : 0.5;
                Loaded += (s, e) => Paint();
                Paint();
            }

            public bool Selected { get => selected; set { selected = value; Paint(); } }

            public Chip Smaller() { label.FontSize = 10.5; label.FontWeight = FontWeights.Bold; return this; }

            public void SetGlyphFont() { label.FontFamily = new FontFamily("Segoe MDL2 Assets"); label.FontSize = 13; }

            void Paint()
            {
                // accept / reject like the buttons of the inline suggestions (Thorsten 2026-12-20, variant C): a box in the editor's
                // background, grey edge, the symbol green / red; on hover light blue with a blue edge
                if (kind == ChipKind.Accept || kind == ChipKind.Reject)
                {
                    var bg = (TryFindResource(EnvironmentColors.ToolWindowBackgroundBrushKey) as SolidColorBrush)?.Color ?? Colors.White;
                    bool light = bg.R * 0.299 + bg.G * 0.587 + bg.B * 0.114 > 128;
                    bool acc = kind == ChipKind.Accept;
                    Background = over ? (light ? HoverLight : HoverDark) : new SolidColorBrush(bg);
                    BorderBrush = over ? HoverEdge : light ? EdgeLight : EdgeDark;
                    label.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
                    var c = acc ? (light ? AccLight : AccDark) : (light ? RejLight : RejDark);
                    if (glyph != null) glyph.Foreground = c; else label.Foreground = c;
                    return;
                }
                if (selected) { Background = Navy; BorderBrush = Navy; label.Foreground = Brushes.White; return; }
                SetResourceReference(BorderBrushProperty, EnvironmentColors.ToolWindowBorderBrushKey);
                Background = over ? Hover : Brushes.Transparent;
                label.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            }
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
