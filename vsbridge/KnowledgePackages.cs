// TcAgent Knowledge - tab Modules: plugin packages (.tcap, ADR 0021, internal#60; server: src/PluginPackages.cs).
//
//   Install plugin …   pick a .tcap (or drop it on the tab): the dialog shows name, version, origin, command, the tools with
//                      their class, the hash and what is installed with that id. Only a mouse click on Install installs - like
//                      Approve, no Enter, no keyboard, no UI automation; that click approves exactly this content. "For me" or
//                      "for this project" (a project package is approved by the click). A higher version replaces the installed
//                      one after a backup; the same or a lower version only with the box "replace anyway".
//   Uninstall          a plugin of the user or project level moves to %LOCALAPPDATA%\TcAgent\removed\plugins; plugins of the
//                      company or team level can only be switched off.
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
            var (level, force) = choice.Value;
            var (ok2, out2) = await Cli($"plugins install {Quote(file)} --level {level} --yes" + (force ? " --force" : ""), "Installing");
            if (ok2) Info(out2.Trim().Split('\n')[0].Trim() + " - it runs the next time an AI client starts TcAgent.");
            else Report(false, out2, "Install plugin");
            LoadModules();
            if (ok2) Load();       // skills and workflows that need the plugin change with it
        }

        /// <summary>The install dialog; null = cancelled. Only a mouse click on Install confirms.</summary>
        (string Level, bool Force)? InstallDialog(Dictionary<string, object> d)
        {
            var name = S(d, "name") ?? S(d, "id");
            var tools = d.TryGetValue("tools", out var t) && t is Dictionary<string, object> td ? td : new Dictionary<string, object>();
            var inst = d.TryGetValue("installed", out var io) ? io as Dictionary<string, object> : null;
            var allowed = !(d.TryGetValue("allowed", out var al) && al is bool b && !b);
            var w = Dialog("Install plugin - " + name, 580);
            var sp = new StackPanel { Margin = new Thickness(14, 10, 14, 12), MaxWidth = 740 };
            var q = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
            q.Inlines.Add(new System.Windows.Documents.Run("⚠ ") { Foreground = Orange, FontWeight = FontWeights.SemiBold });
            q.Inlines.Add(new System.Windows.Documents.Run($"Install the plugin \"{name}\" {S(d, "version")}?"));
            sp.Children.Add(q);
            var text = $"Package: {S(d, "file")}\nId:      {S(d, "id")}\nVersion: {S(d, "version") ?? "(none)"}\n" +
                       (S(d, "description") is string desc ? $"About:   {desc}\n" : "") +
                       $"Runs:    {S(d, "command")}\nTools:   " +
                       (tools.Count == 0 ? "none declared - every tool counts as changing and is confirmed before each call" : string.Join(", ", tools.Select(x => $"{x.Key} ({x.Value})"))) +
                       $"\nFiles:   {S(d, "files")}" + (B(d, "readme") ? " · README" : "") + (B(d, "license") ? " · LICENSE" : " · no LICENSE") +
                       $"\nsha256:  {S(d, "hash")}";
            sp.Children.Add(new TextBox { Text = text, IsReadOnly = true, FontFamily = new FontFamily("Consolas"), FontSize = 12, Padding = new Thickness(4), TextWrapping = TextWrapping.Wrap });
            // what is there already
            bool needsForce = false;
            if (inst != null)
            {
                var iv = S(inst, "version");
                var newer = Newer(S(d, "version"), iv);
                needsForce = newer != true;
                var msg = S(inst, "level") is "company" or "team"
                    ? $"The {S(inst, "level")} level already has this plugin ({iv}) - it wins; the package cannot be installed."
                    : newer == true ? $"Replaces {iv} on the {S(inst, "level")} level - the old folder is kept in %LOCALAPPDATA%\\TcAgent\\removed\\plugins."
                    : $"{iv ?? "A version"} is installed on the {S(inst, "level")} level - this package is not newer.";
                sp.Children.Add(new TextBlock { Text = msg, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), Foreground = newer == true ? null : Orange });
                if (S(inst, "level") is "company" or "team") allowed = false;
            }
            if (S(d, "notAllowed") is string why) sp.Children.Add(new TextBlock { Text = "⊘ " + why, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), Foreground = Red });
            var forMeR = new RadioButton { Content = "for me (all my projects)", IsChecked = S(inst, "level") != "project", GroupName = "tcagent-install-level", Margin = new Thickness(0, 8, 12, 0) };
            var forProjR = new RadioButton { Content = "for this project (.tcagent\\plugins, in Git for the team)", IsChecked = S(inst, "level") == "project", GroupName = "tcagent-install-level", Margin = new Thickness(0, 8, 0, 0),
                                             IsEnabled = LevelOf("project") != null, ToolTip = LevelOf("project") == null ? "Open a solution first" : null };
            var levels = new WrapPanel();
            levels.Children.Add(forMeR); levels.Children.Add(forProjR);
            sp.Children.Add(levels);
            var force = new CheckBox { Content = "Replace anyway (the same or an older version)", Margin = new Thickness(0, 6, 0, 0), Visibility = needsForce ? Visibility.Visible : Visibility.Collapsed };
            sp.Children.Add(force);
            sp.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0),
                                            Text = "The program runs as you, on this PC, whenever an AI client starts TcAgent. Install only if you trust where the package " +
                                                   "comes from. Install approves exactly this content - a changed file needs a new approval. Its calls of TwinCAT go " +
                                                   "through TcAgent's checks; what it does on its own (files, network, ADS) TcAgent cannot stop." });
            bool installed = false;
            var install = MouseOnlyButton("Install", "Install with a mouse click", () => { installed = true; w.DialogResult = true; });
            void Gate() => install.IsEnabled = allowed && (!needsForce || force.IsChecked == true);
            force.Click += (s, e) => Gate();
            Gate();
            var cancel = new Button { Content = "Cancel", MinWidth = 86, IsCancel = true, IsDefault = true };
            var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            bar.Children.Add(install); bar.Children.Add(cancel);
            sp.Children.Add(bar);
            w.Content = sp;
            w.Loaded += (s, e) => cancel.Focus();
            w.ShowDialog();
            if (!installed) return null;
            return (forProjR.IsChecked == true ? "project" : "user", needsForce);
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
                         $"A running plugin is stopped first. The folder moves to %LOCALAPPDATA%\\TcAgent\\removed\\plugins and is deleted there after 90 days.\n{S(p, "folder")}", "Uninstall", true)) return;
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
