// TcAgent Knowledge - tab Modules: plugin packages (.tcap, ADR 0021, internal#60; server: src/PluginPackages.cs).
//
//   Install plugin …   pick a .tcap (or drop it on the tab): the dialog shows the plugin (icon, version, package), the tools
//                      with tile and class badge, the platform knowledge by kind (KnowledgeItemList.cs, shared with Browse and
//                      install), command, files and hash under Details, and what is installed with that id. Only a mouse click on Install installs - like
//                      Approve, no Enter, no keyboard, no UI automation; that click approves exactly this content. "For me" or
//                      "for this project" (a project package is approved by the click). A higher version replaces the installed
//                      one after a backup; the same or a lower version only with the box "replace anyway".
//                      A package with platform knowledge (platforms/<id>/) shows the box "Install knowledge (platform <id>)"
//                      (on by default): the platform goes into the platform folder of the chosen level. A folder in the way
//                      (not of this plugin) or the same platform elsewhere is kept unless "Replace existing platform" - that
//                      box shows only on such a conflict.
//   Uninstall          a plugin of the user or project level moves to %LOCALAPPDATA%\TcAgent\removed\plugins (the platforms it
//                      brought to removed\platforms); plugins of the company or team level can only be switched off.
//   Pack plugin …      the selected plugin folder (or one picked) as <id>-<version>.tcap to pass on.
// A double click on a .tcap file in Windows installs nothing (the extension registers no file type).
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TcAgentBridge
{
    public sealed partial class KnowledgeControl
    {
        const string PackageExt = ".tcap";

        static bool Uninstallable(Dictionary<string, object> p) => p != null && S(p, "level") is "user" or "project";

        void AllowPackageDrop(FrameworkElement page)
        {
            page.AllowDrop = true;
            page.DragOver += (s, e) =>
            {
                e.Effects = PackagesIn(e.Data).Count > 0 ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
            };
            page.Drop += (s, e) =>
            {
                var files = PackagesIn(e.Data);
                e.Handled = true;
                if (files.Count == 0) return;
                // one at a time: every package gets its own dialog
                Dispatcher.BeginInvoke(new Action(() => { foreach (var f in files) InstallPackage(f); }));
            };
        }

        static List<string> PackagesIn(IDataObject data) =>
            (data?.GetDataPresent(DataFormats.FileDrop) == true ? data.GetData(DataFormats.FileDrop) as string[] : null)?
                .Where(f => f.EndsWith(PackageExt, StringComparison.OrdinalIgnoreCase) && File.Exists(f)).ToList() ?? new List<string>();

        void PickPackage()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Install plugin", Filter = $"TcAgent plugin (*{PackageExt})|*{PackageExt}", CheckFileExists = true };
            if (dlg.ShowDialog() == true) InstallPackage(dlg.FileName);
        }

        async void InstallPackage(string file)
        {
            var (ok, output) = await Cli($"plugins inspect {Quote(file)} --json", "Reading the package");
            if (!ok) { Report(false, output, "Install plugin"); return; }
            Dictionary<string, object> d;
            try { d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(Json(output)); }
            catch (Exception ex) { Error("Install plugin: " + ex.Message); return; }
            var choice = InstallDialog(d);
            if (choice == null) return;
            var (level, force, knowledge, replaceKnowledge, knowledgeGit) = choice.Value;
            var (ok2, out2) = await Cli($"plugins install {Quote(file)} --level {level} --yes" + (force ? " --force" : "") +
                                        (knowledge ? "" : " --no-knowledge") + (knowledge && replaceKnowledge ? " --replace-knowledge" : "") + (knowledge && knowledgeGit ? " --knowledge-git" : ""), "Installing");
            // the first line, and what happened to the platforms it brought
            var lines = out2.Trim().Split('\n').Select(x => x.Trim()).ToList();
            var platformLines = lines.Where(x => x.StartsWith("platform ", StringComparison.Ordinal)).ToList();
            if (ok2) Info(lines[0] + (platformLines.Count > 0 ? " · " + string.Join(" · ", platformLines) : "") + " - it runs the next time an AI client starts TcAgent.");
            else Report(false, out2, "Install plugin");
            LoadModules();
            if (ok2) Load();       // skills and workflows that need the plugin change with it
        }

        /// <summary>The install dialog; null = cancelled. Only a mouse click on Install confirms.
        /// Layout (UI_GUIDELINES.md): the plugin as a head (tile, name, version, description, package), then in a scrolled area
        /// the sections Tools (a group per class - read, write, runtime - with its tile, below it the tools) and Knowledge (the kinds of every platform as expanders with
        /// their names, the box "Install knowledge" in the section head), Details collapsed; at the bottom the level, the
        /// security note and the buttons. Colours: the theme of the dialog and the tiles of the icon catalog.</summary>
        (string Level, bool Force, bool Knowledge, bool ReplaceKnowledge, bool KnowledgeGit)? InstallDialog(Dictionary<string, object> d)
        {
            var name = S(d, "name") ?? S(d, "id");
            var tools = d.TryGetValue("tools", out var t) && t is Dictionary<string, object> td ? td : new Dictionary<string, object>();
            var inst = d.TryGetValue("installed", out var io) ? io as Dictionary<string, object> : null;
            var allowed = !(d.TryGetValue("allowed", out var al) && al is bool b && !b);
            var hc = SystemParameters.HighContrast;
            var w = Dialog("Install plugin - " + name, 560, fixedSize: false);
            w.Width = 700;
            w.Height = Math.Max(460, Math.Min(820, SystemParameters.WorkArea.Height - 80));
            w.MinHeight = 440;
            var root = new DockPanel { Margin = new Thickness(14, 12, 14, 10) };

            TextBlock Text(string text, double size = 12, bool bold = false, double opacity = 1, Thickness? margin = null) =>
                new TextBlock { Text = text ?? "", FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, Opacity = opacity,
                                TextWrapping = TextWrapping.Wrap, Margin = margin ?? new Thickness(0) };

            // ------------------------------------------------ head: the plugin
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var tile = Tile(PluginTile(S(d, "icon"), S(d, "iconDark"), S(d, "iconBackground"), false, ThemeBackground(), hc, DpiScaleOf(this), out _), 48);
            tile.Margin = new Thickness(0, 2, 12, 0);
            tile.VerticalAlignment = VerticalAlignment.Top;
            DockPanel.SetDock(tile, Dock.Left);
            head.Children.Add(tile);
            var ht = new StackPanel();
            ht.Children.Add(Text(name, 16, true));
            ht.Children.Add(Text($"Version {S(d, "version") ?? "(none)"} · id {S(d, "id")}", 12, false, 0.75));
            if (S(d, "description") is string desc) ht.Children.Add(Text(desc, 12, false, 1, new Thickness(0, 4, 0, 0)));
            ht.Children.Add(new TextBlock { Text = S(d, "file"), FontSize = 11, Opacity = 0.65, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = S(d, "file"), Margin = new Thickness(0, 4, 0, 0) });
            head.Children.Add(ht);
            DockPanel.SetDock(head, Dock.Top);
            root.Children.Add(head);

            // what is there already, and what the company allows
            bool needsForce = false;
            var state = new StackPanel();
            if (inst != null)
            {
                var iv = S(inst, "version");
                var newer = Newer(S(d, "version"), iv);
                needsForce = newer != true;
                var msg = S(inst, "level") is "company" or "team"
                    ? $"The {S(inst, "level")} level already has this plugin ({iv}) - it wins; the package cannot be installed."
                    : newer == true ? $"Replaces {iv} on the {S(inst, "level")} level - the old folder is kept in %LOCALAPPDATA%\\TcAgent\\removed\\plugins."
                    : $"{iv ?? "A version"} is installed on the {S(inst, "level")} level - this package is not newer.";
                var m = Text((newer == true ? "↻ " : "⚠ ") + msg, 12, false, 1, new Thickness(0, 0, 0, 4));
                if (newer != true) m.Foreground = Orange;
                state.Children.Add(m);
                if (S(inst, "level") is "company" or "team") allowed = false;
            }
            if (S(d, "notAllowed") is string why) { var n = Text("⊘ " + why, 12, false, 1, new Thickness(0, 0, 0, 4)); n.Foreground = Red; state.Children.Add(n); }
            DockPanel.SetDock(state, Dock.Top);
            root.Children.Add(state);

            // ------------------------------------------------ bottom: level, security note, buttons
            var bottom = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            var forMeR = new RadioButton { Content = "For me (all my projects)", IsChecked = S(inst, "level") != "project", GroupName = "tcagent-install-level", Margin = new Thickness(0, 0, 16, 0) };
            var forProjR = new RadioButton { Content = "For this project (.tcagent\\plugins, in Git for the team)", IsChecked = S(inst, "level") == "project", GroupName = "tcagent-install-level",
                                             IsEnabled = LevelOf("project") != null, ToolTip = LevelOf("project") == null ? "Open a solution first" : null };
            var levels = new WrapPanel();
            levels.Children.Add(Text("Install ", 12, true, 1, new Thickness(0, 0, 8, 0)));
            levels.Children.Add(forMeR); levels.Children.Add(forProjR);
            bottom.Children.Add(levels);
            var force = new CheckBox { Content = "Replace anyway (the same or an older version)", Margin = new Thickness(0, 6, 0, 0), Visibility = needsForce ? Visibility.Visible : Visibility.Collapsed };
            bottom.Children.Add(force);
            var note = new DockPanel();
            var noteIcon = new TextBlock { Text = "", FontFamily = GlyphFont, FontSize = 16, Margin = new Thickness(0, 1, 8, 0), VerticalAlignment = VerticalAlignment.Top };
            DockPanel.SetDock(noteIcon, Dock.Left);
            note.Children.Add(noteIcon);
            note.Children.Add(Text("The program runs as you, on this PC, whenever an AI client starts TcAgent. Install only if you trust where the package " +
                                   "comes from. Install approves exactly this content - a changed file needs a new approval. Its calls of TwinCAT go " +
                                   "through TcAgent's checks; what it does on its own (files, network, ADS) TcAgent cannot stop.", 11.5));
            var noteBox = new Border { Child = note, Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 10, 0, 0), CornerRadius = new CornerRadius(3),
                                       BorderThickness = new Thickness(1), Background = hc ? null : InfoBack, BorderBrush = hc ? null : InfoBorder };
            if (hc) noteBox.SetResourceReference(Border.BorderBrushProperty, Microsoft.VisualStudio.PlatformUI.EnvironmentColors.ToolWindowTextBrushKey);
            bottom.Children.Add(noteBox);
            bool installed = false;
            var install = MouseOnlyButton("Install", "Install with a mouse click", () => { installed = true; w.DialogResult = true; });
            void Gate() => install.IsEnabled = allowed && (!needsForce || force.IsChecked == true);
            force.Click += (s, e) => Gate();
            Gate();
            var cancel = new Button { Content = "Cancel", MinWidth = 86, IsCancel = true, IsDefault = true };
            var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
            bar.Children.Add(install); bar.Children.Add(cancel);
            bottom.Children.Add(bar);
            DockPanel.SetDock(bottom, Dock.Bottom);
            root.Children.Add(bottom);

            // ------------------------------------------------ middle (scrolled): tools, knowledge, details
            var body = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };
            var scroll = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            // a click on the arrow of a section focuses its toggle, and the focus scrolls the whole section into view - the button
            // moves away under the mouse and the click does not fold it: no scrolling for the toggle of a section
            body.AddHandler(FrameworkElement.RequestBringIntoViewEvent, new RequestBringIntoViewEventHandler((s, e) =>     // below the scroll viewer: its own handler comes first
            {
                if (e.OriginalSource is System.Windows.Controls.Primitives.ToggleButton t && Ancestor<Expander>(t) is Expander) e.Handled = true;
            }));
            var frame = new Border { Child = scroll, BorderThickness = new Thickness(0, 1, 0, 1), Padding = new Thickness(0, 6, 0, 6) };
            frame.SetResourceReference(Border.BorderBrushProperty, Microsoft.VisualStudio.PlatformUI.EnvironmentColors.ToolWindowBorderBrushKey);
            root.Children.Add(frame);

            // a section head: a title, a quieter count, a rule below; extra = a control at its left (a check box)
            FrameworkElement SectionHead(string title, string count, FrameworkElement extra = null)
            {
                var p = new DockPanel { Margin = new Thickness(0, 8, 0, 4) };
                var line = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
                if (extra != null) line.Children.Add(extra);
                else line.Children.Add(Text(title, 13.5, true));
                if (count != null) line.Children.Add(Text("  " + count, 12, false, 0.65, new Thickness(0, 1, 0, 0)));
                p.Children.Add(line);
                return p;
            }
            // a small tile and a text side by side
            FrameworkElement TileText(TcAgent.KnowledgeIconCatalog.Category c, string text, double size = 18, string tip = null, FrameworkElement right = null)
            {
                var p = new DockPanel { Margin = new Thickness(0, 1, 12, 1), ToolTip = tip };
                var ti = Tile(Cat(c), IconPx(size));     // the icon size of the Overview
                ti.Margin = new Thickness(0, 0, 6, 0);
                DockPanel.SetDock(ti, Dock.Left);
                p.Children.Add(ti);
                if (right != null) { DockPanel.SetDock(right, Dock.Right); p.Children.Add(right); }
                p.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
                return p;
            }
            // Tools: a group per class (read, write, runtime, not declared) that folds like the kinds of the knowledge - the
            // class tile, its name and count in the head, below it the tools one per row (KindItemNames, like the knowledge)
            var order = new[] { "read", "write", "runtime" };
            // plugin.json "tools": { "<tool>": { "class": ..., "description": ... } } - what a tool does (plugins inspect "toolDescriptions")
            var toolDescriptions = d.TryGetValue("toolDescriptions", out var tdo) ? tdo as Dictionary<string, object> : null;
            var toolList = tools.Select(x => (Name: x.Key, Cls: (x.Value?.ToString() ?? "").ToLowerInvariant()))
                                .OrderBy(x => Array.IndexOf(order, x.Cls) is int i && i >= 0 ? i : 9).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList();
            var counts = string.Join(" · ", toolList.GroupBy(x => x.Cls).Select(g => $"{g.Count()} {(g.Key is "read" or "write" or "runtime" ? g.Key : "undeclared")}"));
            // a section that folds like the kinds of the knowledge, in it a group per class - all folded at first (a compact overview; the user opens what to look at)
            var toolRows = new StackPanel { Margin = new Thickness(22, 0, 0, 4) };
            var toolHead = (Panel)SectionHead($"Tools ({toolList.Count})", toolList.Count > 0 ? counts : null);
            toolHead.Margin = new Thickness(0);
            body.Children.Add(new Expander { Header = toolHead, Content = toolRows, IsExpanded = false, Margin = new Thickness(0, 8, 0, 2) });
            if (toolList.Count == 0)
                toolRows.Children.Add(TileText(TcAgent.KnowledgeIconCatalog.Tool(null), "None declared - every tool counts as changing and is confirmed before each call"));
            else
                foreach (var g in toolList.GroupBy(x => x.Cls is "read" or "write" or "runtime" ? x.Cls : "undeclared"))
                {
                    var c = TcAgent.KnowledgeIconCatalog.Tool(g.Key);
                    var label = g.Key switch { "read" => "Read", "write" => "Write", "runtime" => "Runtime", _ => "Not declared" };
                    var names = KindItemNames(g.Select(x => x.Name).ToList(), g.Count(), c, n => S(toolDescriptions, n));
                    var classHead = KindHeader(c, label, g.Count());
                    classHead.ToolTip = c.Description;
                    toolRows.Children.Add(new Expander { Header = classHead, Content = names, IsExpanded = false, Margin = new Thickness(0, 1, 0, 1) });
                }

            // Knowledge: a section like Tools - the box (install it or not) in its head, inside a note box (description, where it
            // goes, a conflict with Replace existing platform) and a group per kind (Skills, Workflows ...) like the classes of the tools
            var platforms = (d.TryGetValue("platforms", out var po) ? po as System.Collections.IEnumerable : null)?.OfType<Dictionary<string, object>>().ToList()
                            ?? new List<Dictionary<string, object>>();
            var total = platforms.Sum(x => int.TryParse(S(x, "files"), out var n) ? n : 0);
            // the box right of the title: the titles Tools and Knowledge start at the same place
            var knowledge = new CheckBox { IsChecked = true, VerticalAlignment = VerticalAlignment.Center, Content = "install", Margin = new Thickness(10, 1, 0, 0),
                                           ToolTip = "Install knowledge - the platform knowledge goes into the platform folder of the chosen level (the Files tab shows it)" };
            System.Windows.Automation.AutomationProperties.SetName(knowledge, "Install knowledge");
            var replaceKnowledge = new CheckBox { Content = "Replace existing platform", Margin = new Thickness(0, 4, 0, 0), Visibility = Visibility.Collapsed };
            // a platform that names its repository: on the user level it can be a clone (Git in the Files tab) - offered only when
            // git is there and the repository answers
            var cloneable = platforms.Where(x => (x.TryGetValue("git", out var go) ? go as Dictionary<string, object> : null) is Dictionary<string, object> g
                                                 && B(g, "available") && B(g, "reachable")).ToList();
            var knowledgeGit = new CheckBox { Margin = new Thickness(0, 4, 0, 0), Visibility = Visibility.Collapsed,
                                              Content = "Set up as Git repository (" + string.Join(", ", cloneable.Select(x => S(x, "repository"))) + ")",
                                              ToolTip = "Clone the repository into the platform folder instead of copying the packaged files - then Fetch, Pull & Merge, Commit and Push work in the Files tab" };
            var targetInfo = new List<(Dictionary<string, object> Pl, TextBlock Info)>();
            var kindsPanel = new StackPanel();
            var conflictMark = new TextBlock { Text = "  ·  ⚠ exists - open to replace", Foreground = Orange, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
            var infoIcon = new TextBlock { FontFamily = GlyphFont, FontSize = 16, Margin = new Thickness(0, 1, 8, 0), VerticalAlignment = VerticalAlignment.Top };
            var infoBox = new Border { Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 2, 0, 6), CornerRadius = new CornerRadius(3), BorderThickness = new Thickness(1) };
            if (platforms.Count > 0)
            {
                // the head: box, title and count, the platform quieter, a conflict in orange
                var knowledgeHead = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
                knowledgeHead.Children.Add(Text($"Knowledge ({total})", 13.5, true));
                knowledgeHead.Children.Add(knowledge);
                knowledgeHead.Children.Add(Text("  ·  platform " + string.Join(", ", platforms.Select(x => S(x, "id"))), 12, false, 0.65, new Thickness(0, 1, 0, 0)));
                knowledgeHead.Children.Add(conflictMark);
                var info = new StackPanel();
                var kinds = new[] { ("skills", "kind:skills", "Skills"), ("workflows", "kind:workflows", "Workflows"), ("rules", "kind:coding-rules", "Coding and risk rules"),
                                    ("knowledge", "kind:knowledge", "Knowledge"), ("prompts", "kind:prompts", "Prompts"), ("lessons", "kind:lessons", "Lessons") };
                foreach (var pl in platforms)
                {
                    if (platforms.Count > 1) info.Children.Add(Text(S(pl, "id"), 12, true, 1, new Thickness(0, 2, 0, 0)));
                    if (S(pl, "description") is string pd) info.Children.Add(Text(pd, 11.5, false, 1, new Thickness(0, 0, 0, 2)));
                    var where = Text("", 11.5, false, 0.85);
                    targetInfo.Add((pl, where));
                    info.Children.Add(where);
                    if (platforms.Count > 1) kindsPanel.Children.Add(Text(S(pl, "id"), 12.5, true, 1, new Thickness(0, 6, 0, 2)));
                    var items = pl.TryGetValue("items", out var ito) ? ito as Dictionary<string, object> : null;
                    // what each item is about (plugins inspect: front matter description, title or first heading)
                    var descriptions = items != null && items.TryGetValue("descriptions", out var dso) ? dso as Dictionary<string, object> : null;
                    foreach (var (key, cat, label) in kinds)
                    {
                        var n = int.TryParse(S(pl, key), out var nn) ? nn : 0;
                        if (n == 0) continue;
                        var names = (items != null && items.TryGetValue(key, out var lo) ? lo as System.Collections.IEnumerable : null)?.OfType<object>().Select(x => x.ToString()).ToList() ?? new List<string>();
                        // the same head as the kind groups of Browse and install, the names like the tools (KnowledgeItemList.cs)
                        var kindDescriptions = descriptions != null && descriptions.TryGetValue(key, out var kdo) ? kdo as Dictionary<string, object> : null;
                        kindsPanel.Children.Add(new Expander { Header = KindHeader(TcAgent.KnowledgeIconCatalog.Find(cat), label, n), Margin = new Thickness(0, 1, 0, 1), IsExpanded = false,
                                                               Content = KindItemNames(names, n, TcAgent.KnowledgeIconCatalog.Find(cat), x => S(kindDescriptions, x)) });
                    }
                }
                info.Children.Add(replaceKnowledge);
                info.Children.Add(knowledgeGit);
                var infoLine = new DockPanel();
                DockPanel.SetDock(infoIcon, Dock.Left);
                infoLine.Children.Add(infoIcon); infoLine.Children.Add(info);
                infoBox.Child = infoLine;
                var section = new StackPanel { Margin = new Thickness(22, 0, 0, 4) };
                section.Children.Add(infoBox);
                section.Children.Add(kindsPanel);
                body.Children.Add(new Expander { Header = knowledgeHead, Content = section, IsExpanded = false, Margin = new Thickness(0, 6, 0, 2) });
            }
            void ShowKnowledge()
            {
                var lv = forProjR.IsChecked == true ? "project" : "user";
                var conflict = false;
                foreach (var (pl, info) in targetInfo)
                {
                    var tg = (pl.TryGetValue("targets", out var to) ? to as Dictionary<string, object> : null)?.TryGetValue(lv, out var t2) == true ? t2 as Dictionary<string, object> : null;
                    var st = S(tg, "state");
                    conflict |= st == "conflict";
                    var where = (tg != null && tg.TryGetValue("elsewhere", out var eo) ? eo as System.Collections.IEnumerable : null)?.OfType<Dictionary<string, object>>().Select(e => $"{S(e, "where")} ({S(e, "folder")})").ToList() ?? new List<string>();
                    var what = st == "update" ? $"replaces the copy of {S(tg, "owner")} {S(tg, "ownerVersion")}"
                             : st == "conflict" ? (!Directory.Exists(S(tg, "folder") ?? "") ? "⚠ also defined in " + string.Join(", ", where)
                                                   : S(tg, "owner") is string ow ? $"⚠ exists, from the plugin {ow}" : "⚠ exists, not from a plugin") + " - kept unless replaced"
                             : "new";
                    info.Text = $"→ {S(tg, "folder")}  ·  {what}";
                    info.Foreground = st == "conflict" ? Orange : null;
                    if (st != "conflict") info.ClearValue(TextBlock.ForegroundProperty);
                }
                var on = knowledge.IsChecked == true;
                kindsPanel.Opacity = on ? 1 : 0.45;
                infoBox.Opacity = on ? 1 : 0.6;
                // the note box: neutral with an info icon, the warning colours with a warning icon on a conflict
                infoIcon.Text = conflict && on ? "\uE7BA" : "\uE946";
                if (hc) { infoBox.Background = null; infoBox.SetResourceReference(Border.BorderBrushProperty, Microsoft.VisualStudio.PlatformUI.EnvironmentColors.ToolWindowTextBrushKey); }
                else if (conflict && on) { infoBox.Background = InfoBack; infoBox.BorderBrush = InfoBorder; }
                else { infoBox.Background = Brushes.Transparent; infoBox.SetResourceReference(Border.BorderBrushProperty, Microsoft.VisualStudio.PlatformUI.EnvironmentColors.ToolWindowBorderBrushKey); }
                conflictMark.Visibility = conflict && on ? Visibility.Visible : Visibility.Collapsed;
                replaceKnowledge.Visibility = conflict && on ? Visibility.Visible : Visibility.Collapsed;
                if (replaceKnowledge.Visibility != Visibility.Visible) replaceKnowledge.IsChecked = false;
                knowledgeGit.Visibility = cloneable.Count > 0 && lv == "user" && on ? Visibility.Visible : Visibility.Collapsed;
                if (knowledgeGit.Visibility != Visibility.Visible) knowledgeGit.IsChecked = false;
            }
            forMeR.Click += (s, e) => ShowKnowledge();
            forProjR.Click += (s, e) => ShowKnowledge();
            knowledge.Click += (s, e) => ShowKnowledge();
            ShowKnowledge();

            // Details (collapsed): command, files, the hash to compare - selectable
            var details = $"Runs:    {S(d, "command")}\nFiles:   {S(d, "files")}" + (B(d, "readme") ? " · README" : "") + (B(d, "license") ? " · LICENSE" : " · no LICENSE") +
                          $"\nsha256:  {S(d, "hash")}";
            body.Children.Add(new Expander
            {
                Header = Text("Details", 13.5, true), Margin = new Thickness(0, 6, 0, 0), IsExpanded = false,
                Content = new TextBox { Text = details, IsReadOnly = true, FontFamily = new FontFamily("Consolas"), FontSize = 12, Padding = new Thickness(4), Margin = new Thickness(0, 4, 0, 0),
                                        TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0), Background = Brushes.Transparent }
            });

            w.Content = root;
            w.Loaded += (s, e) => cancel.Focus();
            w.ShowDialog();
            if (!installed) return null;
            return (forProjR.IsChecked == true ? "project" : "user", needsForce, platforms.Count == 0 || knowledge.IsChecked == true, replaceKnowledge.IsChecked == true, knowledgeGit.IsChecked == true);
        }

        /// <summary>true: a is higher than b; false: not; null: a version is missing or not a number.</summary>
        static bool? Newer(string a, string b)
        {
            if (!Version.TryParse(Numeric(a), out var va)) return null;
            if (!Version.TryParse(Numeric(b), out var vb)) return b == null ? true : (bool?)null;
            return va > vb;
        }

        static string Numeric(string v)
        {
            if (string.IsNullOrEmpty(v)) return null;
            var m = System.Text.RegularExpressions.Regex.Match(v.TrimStart('v', 'V'), @"^\d+(\.\d+){0,3}");
            return !m.Success ? null : m.Value.Contains(".") ? m.Value : m.Value + ".0";
        }

        /// <summary>A button that reacts only to a real mouse click: no focus, no Enter or Space, no Click event (UI automation).</summary>
        internal static Button MouseOnlyButton(string text, string tip, Action clicked)
        {
            var b = new Button { Content = text, MinWidth = 86, Margin = new Thickness(0, 0, 6, 0), Focusable = false, IsTabStop = false, ToolTip = tip };
            bool pressed = false;
            b.PreviewMouseLeftButtonDown += (s, e) => { pressed = true; e.Handled = true; };
            b.PreviewMouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                if (pressed && b.IsMouseOver && b.IsEnabled) clicked();
                pressed = false;
            };
            b.MouseLeave += (s, e) => pressed = false;
            return b;
        }

        void UninstallPlugin()
        {
            var p = SelectedPlugin;
            if (p == null) return;
            if (!Uninstallable(p)) { Hint($"\"{S(p, "name") ?? S(p, "id")}\" is on the {S(p, "level")} level - it can only be switched off here."); return; }
            if (!Confirm("Uninstall plugin", $"Uninstall \"{S(p, "name") ?? S(p, "id")}\" {S(p, "version")} ({(S(p, "level") == "user" ? "for me" : "this project")})?",
                         $"A running plugin is stopped first. The folder moves to %LOCALAPPDATA%\\TcAgent\\removed\\plugins and is deleted there after 90 days; platforms it installed move to removed\\platforms.\n{S(p, "folder")}", "Uninstall", true)) return;
            RunPlugins($"plugins uninstall {Quote(S(p, "id"))} --level {S(p, "level")}", "Uninstalling", null);
        }

        async void PackPlugin()
        {
            var folder = S(SelectedPlugin, "folder");
            if (folder == null)
            {
                var pick = new Microsoft.Win32.OpenFileDialog { Title = "Pack plugin - pick its plugin.json", Filter = "plugin.json|plugin.json", CheckFileExists = true };
                if (pick.ShowDialog() != true) return;
                folder = Path.GetDirectoryName(pick.FileName);
            }
            var save = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Pack plugin", Filter = $"TcAgent plugin (*{PackageExt})|*{PackageExt}", AddExtension = true, DefaultExt = PackageExt,
                FileName = (S(SelectedPlugin, "id") ?? Path.GetFileName(folder)) + (S(SelectedPlugin, "version") is string v ? "-" + v : "") + PackageExt
            };
            if (save.ShowDialog() != true) return;
            var (ok, output) = await Cli($"plugins pack {Quote(folder)} --out {Quote(save.FileName)}", "Packing");
            if (ok) Info(output.Trim().Split('\n')[0].Trim(), "Show in Explorer", () => ShowInExplorer(save.FileName));
            else Report(false, output, "Pack plugin");
        }
    }
}
