// TcAgentBridge - "TcAgent settings": every setting of TcAgent in one window, built from the schema of TcAgent.exe
// (src/SettingsSchema.cs, TcAgent.exe settings --json), and the target systems the agent may write to (src/Targets.cs,
// TcAgent.exe targets). Built after the approved mockup and docs/UI_GUIDELINES.md.
//
//   Tools > TcAgent settings ... · ⋯ > TcAgent settings … in the TcAgent Chat and the Knowledge window
//   left: the pages and a search; right: the page - a list of settings with value and where it comes from, the details of
//   the selected one. Save writes settings.json and the running TcAgent servers read it again (Reload.cs).
//   Target systems: release a target for writing (or reading only), for a time or for good; it takes effect at once.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.VisualStudio.PlatformUI;

namespace TcAgentBridge
{
    /// <summary>An entry of a ComboBox in a themed dialog: text shown, value meant. Not a ComboBoxItem: the themed dialog
    /// style of the IDE shows the selected entry itself in the box, so a ComboBoxItem would sit in two places at once
    /// (box empty, two texts on top of each other in the list, then the IDE ends in Visual.RemoveVisualChild).</summary>
    internal sealed class Choice
    {
        public string Text, Value;
        public Choice(string text, string value) { Text = text; Value = value; }
        public override string ToString() => Text;
    }

    public sealed partial class BridgePackage
    {
        const int CmdSettings = 0x0105;

        static readonly SolidColorBrush SetGreen = B(0x2E, 0x9D, 0x4A), SetOrange = B(0xD0, 0x7A, 0x10), SetRed = B(0xD0, 0x40, 0x40);

        static string SStr(object d, string k) => d is Dictionary<string, object> x && x.TryGetValue(k, out var v) && v != null ? v.ToString() : null;
        static IEnumerable<Dictionary<string, object>> SList(object d, string k) =>
            d is Dictionary<string, object> x && x.TryGetValue(k, out var v) && v is ArrayList a ? a.OfType<Dictionary<string, object>>() : Enumerable.Empty<Dictionary<string, object>>();

        sealed class SettingRow
        {
            public Dictionary<string, object> Def;
            public string Key, Original, Value;
            public FrameworkElement Editor;
            public TextBlock State;
            public bool Changed => (Value ?? "") != (Original ?? "");
        }

        /// <summary>A themed dialog window owned by the given window (or the IDE).</summary>
        static Window SetWindow(string title, double width, double height, Window owner)
        {
            var w = new Window
            {
                Title = title, Icon = AppIcon, Width = width, Height = height, ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = owner == null ? ResizeMode.CanResizeWithGrip : ResizeMode.NoResize
            };
            try { w.Owner = owner ?? Application.Current?.MainWindow; } catch { }
            if (Application.Current != null) ThemedDialogStyleLoader.SetUseDefaultThemedDialogStyles(w, true);
            w.SetResourceReference(Control.BackgroundProperty, ThemedDialogColors.WindowPanelBrushKey);
            w.SetResourceReference(Control.ForegroundProperty, ThemedDialogColors.WindowPanelTextBrushKey);
            TaStyle.Apply(w);
            return w;
        }

        static Button SetButton(string text, string tip, bool primary = false)
        {
            var b = new Button { Content = text, Padding = new Thickness(primary ? 16 : 10, 3, primary ? 16 : 10, 3), Margin = new Thickness(0, 0, 6, 0), ToolTip = tip };
            if (primary) Primary(b);
            return b;
        }

        /// <summary>The main action of a window: filled in the accent color (with high contrast in the highlight color of Windows).</summary>
        static void Primary(Button b)
        {
            TaStyle.Use(b, "Ta.Primary");
            if (!SystemParameters.HighContrast) return;
            b.SetResourceReference(Control.BackgroundProperty, EnvironmentColors.SystemHighlightBrushKey);
            b.SetResourceReference(Control.ForegroundProperty, EnvironmentColors.SystemHighlightTextBrushKey);
        }

        // the split between the list and the details of a settings page (SplitWithDetail): star heights, shared by all pages
        static readonly (double Top, double Bottom) DefaultSettingsSplit = (3, 1);
        static (double Top, double Bottom) settingsSplit = LoadSettingsSplit();
        static string SettingsLayoutFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TcAgent", "bridge", "settings-window.json");

        static (double, double) LoadSettingsSplit()
        {
            try
            {
                if (File.Exists(SettingsLayoutFile) &&
                    new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(File.ReadAllText(SettingsLayoutFile)) is Dictionary<string, object> d &&
                    d.TryGetValue("split", out var v) && v is IEnumerable e && !(v is string))
                {
                    var h = e.Cast<object>().Select(x => Convert.ToDouble(x, System.Globalization.CultureInfo.InvariantCulture)).ToList();
                    if (h.Count == 2 && h.All(x => x > 0 && !double.IsNaN(x) && !double.IsInfinity(x))) return (h[0], h[1]);
                }
            }
            catch { }
            return DefaultSettingsSplit;
        }

        static void SaveSettingsSplit()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(SettingsLayoutFile));
                var d = new Dictionary<string, object> { ["split"] = new[] { Math.Round(settingsSplit.Top, 1), Math.Round(settingsSplit.Bottom, 1) } };
                File.WriteAllText(SettingsLayoutFile, new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(d) + "\n", new System.Text.UTF8Encoding(false));
            }
            catch { }
        }

        static Border SetFrame(UIElement child, Thickness margin, Thickness? padding = null)
        {
            var b = new Border { Child = child, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Margin = margin, Padding = padding ?? new Thickness(14, 10, 14, 10) };
            b.SetResourceReference(Border.BorderBrushProperty, SystemParameters.HighContrast ? (object)EnvironmentColors.ToolWindowBorderBrushKey : "Ta.Line");
            return b;
        }

        // ------------------------------------------------------------------ the window
        /// <summary>Settings > Sounds and Settings > Voice input: pages of the settings window built by the TcAgent Chat
        /// (ChatSoundsDialog.cs, ChatVoiceDialog.cs; #616). They live in the chat (chat-backends.json, its sound player and
        /// recorder): the chat window is created first if it was not open yet, without taking the focus.</summary>
        static bool IsChatPage(string id) => id == "sounds" || id == "voice" || id == "completion";

        SettingsPage ChatSettingsPage(string id, Window owner)
        {
            // inline completion lives in the editor, not in the chat (CompletionPage.cs, #611)
            if (id == "completion") return CompletionSettingsPage(owner);
            if (ChatControl.Instance == null) ShowChat(false);
            if (ChatControl.Instance == null) throw new Exception("the TcAgent Chat could not be opened");
            return id == "sounds" ? ChatControl.Instance.SoundSettingsPage(owner, true, null, null) : ChatControl.Instance.VoiceSettingsPage(owner, true, null);
        }

        internal void ShowSettings(string page = null)
        {
            fmtGerman = UiGerman();
            var exe = TcUnitControl.TcAgentExe();
            if (exe == null) { FormatMessage(T("TcAgent settings: TcAgent.exe was not found - set it up in the TcAgent Chat first.", "TcAgent-Einstellungen: TcAgent.exe wurde nicht gefunden - richte TcAgent zuerst im TcAgent Chat ein."), true); return; }
            var w = SetWindow(T("TcAgent settings", "TcAgent-Einstellungen"), 1160, 780, null);
            w.MinWidth = 760; w.MinHeight = 480;

            // ---- left: search and pages
            var search = new TextBox { Margin = new Thickness(10), Padding = new Thickness(3, 2, 3, 2), ToolTip = T("Search settings by name, variable or description (Ctrl+F)", "Einstellungen nach Name, Variable oder Beschreibung suchen (Strg+F)") };
            var hint = new TextBlock { Text = T("Search settings (Ctrl+F)", "Einstellungen suchen (Strg+F)"), Opacity = 0.65, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(22, 0, 0, 0) };
            var pages = new ListBox { BorderThickness = new Thickness(0), Background = Brushes.Transparent, Margin = new Thickness(10, 0, 10, 10) };
            var left = new DockPanel { Width = 220 };
            var sg = new Grid(); sg.Children.Add(search); sg.Children.Add(hint);
            DockPanel.SetDock(sg, Dock.Top); left.Children.Add(sg); left.Children.Add(pages);
            left.SetResourceReference(Panel.BackgroundProperty, SystemParameters.HighContrast ? (object)EnvironmentColors.ToolWindowBackgroundBrushKey : "Ta.Side");
            var lineKey = SystemParameters.HighContrast ? (object)EnvironmentColors.ToolWindowBorderBrushKey : "Ta.Line";
            var sep = new Border { Width = 1 }; sep.SetResourceReference(Border.BackgroundProperty, lineKey);

            // ---- right: the page
            var content = new ContentControl { Margin = new Thickness(22, 14, 16, 8), Focusable = false };

            // ---- bottom: buttons and status line
            var note = new TextBlock { Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap,
                                       Text = T("Saved settings take effect at once in every running TcAgent server.", "Gespeicherte Einstellungen wirken sofort in allen laufenden TcAgent-Servern.") };
            var undo = SetButton(T("Discard", "Verwerfen"), T("Back to the values as they apply now", "Zurück zu den Werten, wie sie jetzt gelten"));
            var save = SetButton(T("Save", "Speichern"), T("Writes the changed settings into settings.json; the running servers read them again", "Schreibt die geänderten Einstellungen in settings.json; die laufenden Server lesen sie neu"), true);
            var close = SetButton(T("Close", "Schließen"), null); close.IsCancel = true; close.Margin = new Thickness(0);
            save.IsEnabled = undo.IsEnabled = false;
            var reload = SetButton(T("⟳ Reload", "⟳ Neu laden"), T("Every running TcAgent reads settings.json, the target systems, the mode, modules.json and the plugins again, and the chat its backends - for files changed outside this window, no restart (F5)",
                                                                     "Alle laufenden TcAgent-Server lesen settings.json, Zielsysteme, Modus, modules.json und Plugins neu, der Chat seine Backends - für Dateien, die außerhalb dieses Fensters geändert wurden, ohne Neustart (F5)"));
            reload.Margin = new Thickness(0, 0, 12, 0);
            var bar = new DockPanel { Margin = new Thickness(12, 8, 12, 8), LastChildFill = true };
            DockPanel.SetDock(reload, Dock.Left); bar.Children.Add(reload);
            foreach (var x in new UIElement[] { close, save, undo }) { DockPanel.SetDock(x, Dock.Right); bar.Children.Add(x); }
            bar.Children.Add(note);
            var barLine = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Child = bar };
            barLine.SetResourceReference(Border.BorderBrushProperty, lineKey);
            var statusLeft = new TextBlock { Text = T("Reading the settings …", "Lese die Einstellungen …"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            var statusRight = new TextBlock { Opacity = 0.75, VerticalAlignment = VerticalAlignment.Center };
            var progress = new ProgressBar { Height = 2, IsIndeterminate = true, BorderThickness = new Thickness(0) };
            var status = new DockPanel();
            var si = new DockPanel { Margin = new Thickness(12, 3, 12, 3) };
            DockPanel.SetDock(statusRight, Dock.Right); si.Children.Add(statusRight); si.Children.Add(statusLeft);
            DockPanel.SetDock(progress, Dock.Top); status.Children.Add(progress); status.Children.Add(si);
            statusLeft.Opacity = statusRight.Opacity = 0.75;

            var main = new DockPanel();
            DockPanel.SetDock(left, Dock.Left); main.Children.Add(left);
            DockPanel.SetDock(sep, Dock.Left); main.Children.Add(sep);
            main.Children.Add(content);
            var root = new DockPanel();
            DockPanel.SetDock(status, Dock.Bottom); root.Children.Add(status);
            DockPanel.SetDock(barLine, Dock.Bottom); root.Children.Add(barLine);
            root.Children.Add(main);
            w.Content = root;
            w.PreviewKeyDown += (s, e) => { if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { search.Focus(); search.SelectAll(); e.Handled = true; } };
            close.Click += (s, e) => w.Close();

            // ---- state
            var rows = new List<SettingRow>();
            Border searchPreview = null;                                 // page Web search: the JSON of the service (SearchServiceEditor.cs)
            var searchDrafts = new Dictionary<string, string>();         // ... edited there and not saved yet, by id
            Dictionary<string, object> schema = null, targets = null;
            string current = page ?? "general";
            bool busy = false;
            var chatPages = new Dictionary<string, SettingsPage>();     // Sounds, Voice input: built once, kept while the window is open
            List<string> DirtyChatPages() => chatPages.Where(kv => kv.Value.Dirty()).Select(kv => kv.Key).ToList();
            void DropChatPages() { foreach (var p in chatPages.Values) p.Closed(); chatPages.Clear(); }
            bool AnyChanged() => rows.Any(r => r.Changed) || DirtyChatPages().Count > 0;

            void Changed()
            {
                var n = rows.Count(r => r.Changed) + DirtyChatPages().Count;
                save.IsEnabled = undo.IsEnabled = n > 0 && !busy;
                foreach (var r in rows) ShowState(r);
                if (n > 0) statusLeft.Text = fmtGerman ? $"{n} Einstellung{(n == 1 ? "" : "en")} geändert - nicht gespeichert" : $"{n} setting{(n == 1 ? "" : "s")} changed - not saved";
            }

            void ShowState(SettingRow r)
            {
                if (r.State == null) return;
                var from = SStr(r.Def, "from");
                if (r.Changed) { r.State.Text = T("✎ changed, not saved", "✎ geändert, nicht gespeichert"); r.State.Foreground = SetOrange; r.State.Opacity = 1; return; }
                if (from == "outside")
                {
                    r.State.Text = "⚠ " + (fmtGerman ? "von außen gesetzt" : "set from outside") + ": " + OutsideName(SStr(r.Def, "outsideFrom"));
                    r.State.Foreground = SetOrange; r.State.Opacity = 1; return;
                }
                r.State.ClearValue(TextBlock.ForegroundProperty);
                r.State.Opacity = 0.65;
                r.State.Text = from == "saved" ? T("saved (user)", "gespeichert (Benutzer)") : T("default", "Standard");
            }

            string OutsideName(string f) => !fmtGerman || f == null ? f : f.Replace("MCP configuration", "MCP-Konfiguration").Replace("Windows environment variable", "Windows-Umgebungsvariable");

            string Label(Dictionary<string, object> d) => (fmtGerman ? SStr(d, "labelDe") : null) ?? SStr(d, "label");
            string Desc(Dictionary<string, object> d) => (fmtGerman ? SStr(d, "descriptionDe") : null) ?? SStr(d, "description");

            /// <summary>Plain words for a value of a choice or switch.</summary>
            string ValueWord(Dictionary<string, object> d, string v)
            {
                var vals = d.TryGetValue("values", out var a) && a is ArrayList al ? al.Cast<object>().Select(x => x?.ToString() ?? "").ToList() : new List<string>();
                var labels = SList(d, "valueLabels").ToList();
                var i = vals.FindIndex(x => x.Equals(v ?? "", StringComparison.OrdinalIgnoreCase));
                return i >= 0 && i < labels.Count ? (fmtGerman ? SStr(labels[i], "de") : SStr(labels[i], "en")) : v;
            }

            // ---- an editor for one setting
            FrameworkElement Editor(SettingRow r)
            {
                if (r.Key == "TCAGENT_PROXY") return ProxyEditor(r);
                if (r.Key == "TCAGENT_WEB_DOC_FOLDER") return DocFolderEditor(r);
                if (r.Key == "TCAGENT_WEB_LANGUAGES") return LanguagesEditor(r);
                if (r.Key == "TCAGENT_WEB_LANGUAGE") return StartLanguageEditor(r);
                if (r.Key == "TCAGENT_SEARCH") return SearchServiceEditor(w, exe, r.Value, search.Text.Trim().Length == 0 ? searchPreview : null, searchDrafts, v => { r.Value = v.Length == 0 && string.IsNullOrEmpty(r.Original) ? r.Original : v; Changed(); });
                var d = r.Def;
                var type = SStr(d, "type");
                if (type == "choice" || type == "onoff")
                {
                    var box = new ComboBox { MinWidth = 200, HorizontalAlignment = HorizontalAlignment.Left };
                    var vals = d["values"] is ArrayList al ? al.Cast<object>().Select(x => x?.ToString() ?? "").ToList() : new List<string>();
                    foreach (var v in vals) box.Items.Add(new Choice(ValueWord(d, v), v));
                    var cur = string.IsNullOrEmpty(r.Value) ? SStr(d, "default") ?? "" : r.Value;
                    box.SelectedItem = box.Items.OfType<Choice>().FirstOrDefault(i => i.Value.Equals(cur, StringComparison.OrdinalIgnoreCase)) ?? box.Items.OfType<Choice>().FirstOrDefault();
                    box.SelectionChanged += (s, e) =>
                    {
                        if (!(box.SelectedItem is Choice c)) return;
                        var v = c.Value;
                        r.Value = v.Equals(SStr(d, "default") ?? "", StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(r.Original) ? r.Original : v;
                        Changed();
                    };
                    return box;
                }
                var tb = new TextBox { Text = r.Value ?? "", MinWidth = 260, Padding = new Thickness(3, 2, 3, 2) };
                var ph = new TextBlock { Text = string.IsNullOrEmpty(SStr(d, "default")) ? T("not set", "nicht gesetzt") : SStr(d, "default"), Opacity = 0.6, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
                ph.Visibility = tb.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                var err = new TextBlock { Foreground = SetRed, FontSize = 11, Visibility = Visibility.Collapsed };
                tb.TextChanged += (s, e) =>
                {
                    ph.Visibility = tb.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                    var t = tb.Text.Trim();
                    string bad = type == "number" && t.Length > 0 && !(int.TryParse(t, out var n) && n >= 0) ? T("a whole number, 0 or more", "eine ganze Zahl, 0 oder größer")
                               : t.Contains("\"") ? T("no quotes", "keine Anführungszeichen") : null;
                    err.Text = bad ?? ""; err.Visibility = bad == null ? Visibility.Collapsed : Visibility.Visible;
                    r.Value = bad == null ? t : r.Original;
                    Changed();
                };
                var g = new Grid(); g.Children.Add(tb); g.Children.Add(ph);
                var sp = new StackPanel();
                var line = new DockPanel();
                if (type == "path" || type == "paths")
                {
                    tb.MinWidth = 0;                       // shares the line with the buttons
                    var browse = new Button { Content = T("Browse …", "Durchsuchen …"), Padding = new Thickness(8, 1, 8, 1), Margin = new Thickness(6, 0, 0, 0) };
                    browse.Click += (s, e) =>
                    {
                        if (r.Key == "TCAGENT_AUDIT")      // a file, not a folder
                        {
                            var fd = new Microsoft.Win32.SaveFileDialog { FileName = "audit.jsonl", Filter = "JSON Lines|*.jsonl", OverwritePrompt = false };
                            if (fd.ShowDialog(w) == true) tb.Text = fd.FileName;
                            return;
                        }
                        if (r.Key == "TCAGENT_WEB_CSS")
                        {
                            var od = new Microsoft.Win32.OpenFileDialog { Filter = "CSS|*.css", CheckFileExists = true };
                            if (od.ShowDialog(w) == true) tb.Text = od.FileName;
                            return;
                        }
                        // the picker opens at the folder in the box (for a list: its last entry)
                        var startFolder = tb.Text.Split(';').Select(x => x.Trim()).LastOrDefault(x => x.Length > 0);
                        var pickedFolder = FolderPicker.Choose(w, Label(d), startFolder);
                        if (pickedFolder != null)
                            tb.Text = type == "paths" && tb.Text.Trim().Length > 0 ? tb.Text.Trim().TrimEnd(';') + ";" + pickedFolder : pickedFolder;
                    };
                    if (r.Key == "TCAGENT_WEB_CSS")
                    {
                        var note = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 11, Margin = new Thickness(0, 4, 0, 0), Visibility = Visibility.Collapsed };
                        var edit = new Button { Content = T("Edit", "Bearbeiten"), Padding = new Thickness(8, 1, 8, 1), Margin = new Thickness(6, 0, 0, 0),
                                                ToolTip = T("Opens the file in the IDE. When there is none yet, it is created with the colours of the built-in look.", "Öffnet die Datei in der IDE. Gibt es noch keine, wird sie mit den Farben des eingebauten Aussehens angelegt.") };
                        edit.Click += async (s, e) =>
                        {
                            edit.IsEnabled = false;
                            try { note.Text = await EditWebCss(exe, tb); }
                            catch (Exception ex) { note.Text = Inner(ex); }
                            finally { edit.IsEnabled = true; note.Visibility = Visibility.Visible; }
                        };
                        DockPanel.SetDock(edit, Dock.Right); line.Children.Add(edit);
                        sp.Children.Add(note);
                    }
                    DockPanel.SetDock(browse, Dock.Right); line.Children.Add(browse);
                }
                line.Children.Add(g);
                sp.Children.Insert(0, line); sp.Children.Insert(1, err);
                return sp;
            }

            // ---- the languages of the web Advisor (#666): a tick = can be chosen on the page; any language can be added
            string LangName(string code)
            {
                var name = fmtGerman ? TcAgent.DiagLang.German(code) : TcAgent.DiagLang.English(code);
                var own = TcAgent.DiagLang.Own(code);
                return own == name ? name : name + " - " + own;
            }

            string LanguagesNow()
            {
                var r = rows.FirstOrDefault(x => x.Key == "TCAGENT_WEB_LANGUAGES");
                var v = r?.Value ?? ChatControl.TcSetting("TCAGENT_WEB_LANGUAGES");
                return string.IsNullOrWhiteSpace(v) ? "de, en" : v;
            }

            FrameworkElement LanguagesEditor(SettingRow r)
            {
                var standard = SStr(r.Def, "default") ?? "de, en";
                var all = TcAgent.DiagLang.Entries(string.IsNullOrWhiteSpace(r.Value) ? standard : r.Value, out _);
                var sp = new StackPanel();
                var list = new StackPanel();
                var add = new ComboBox { MinWidth = 260, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0) };
                sp.Children.Add(list); sp.Children.Add(add);
                bool filling = false;
                void Take()
                {
                    var v = string.Join(", ", all.Select(l => (l.On ? "" : "-") + l.Code));
                    r.Value = v == standard && string.IsNullOrEmpty(r.Original) ? r.Original : v;
                    Fill(); Changed();
                }
                void Fill()
                {
                    filling = true;
                    list.Children.Clear();
                    foreach (var l in all.ToList())
                    {
                        var line = new DockPanel { MaxWidth = 340, HorizontalAlignment = HorizontalAlignment.Left, LastChildFill = true, MinWidth = 260 };
                        var cb = new CheckBox { Content = LangName(l.Code), IsChecked = l.On, Margin = new Thickness(0, 3, 0, 3), VerticalAlignment = VerticalAlignment.Center,
                                                IsEnabled = !l.On || all.Count(x => x.On) > 1,        // one always stays
                                                ToolTip = T("Can be chosen on the page", "Auf der Seite wählbar") };
                        cb.SetResourceReference(Control.ForegroundProperty, ThemedDialogColors.WindowPanelTextBrushKey);
                        cb.Click += (s, e) => { all[all.FindIndex(x => x.Code == l.Code)] = (l.Code, cb.IsChecked == true); Take(); };
                        if (l.Code != "de" && l.Code != "en")
                        {
                            var del = new Button { Content = "✕", Padding = new Thickness(6, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, IsEnabled = cb.IsEnabled,
                                                   ToolTip = T("Remove from the list; texts that were translated already are kept", "Aus der Liste nehmen; schon übersetzte Texte bleiben erhalten") };
                            del.Click += (s, e) => { all.RemoveAll(x => x.Code == l.Code); Take(); };
                            DockPanel.SetDock(del, Dock.Right); line.Children.Add(del);
                        }
                        line.Children.Add(cb);
                        list.Children.Add(line);
                    }
                    add.Items.Clear();
                    add.Items.Add(new Choice(T("+ Add a language …", "+ Sprache hinzufügen …"), ""));
                    foreach (var n in TcAgent.DiagLang.Names.Where(n => all.All(l => l.Code != n.Code)).OrderBy(n => LangName(n.Code), StringComparer.CurrentCultureIgnoreCase))
                        add.Items.Add(new Choice(LangName(n.Code), n.Code));
                    add.SelectedIndex = 0;
                    filling = false;
                }
                add.SelectionChanged += (s, e) =>
                {
                    if (filling || !(add.SelectedItem is Choice c) || c.Value.Length == 0) return;
                    // not while the box is still closing its list
                    add.Dispatcher.BeginInvoke(new Action(() => { if (all.All(l => l.Code != c.Value)) { all.Add((c.Value, true)); Take(); } }));
                };
                Fill();
                return sp;
            }

            FrameworkElement StartLanguageEditor(SettingRow r)
            {
                var box = new ComboBox { MinWidth = 260, HorizontalAlignment = HorizontalAlignment.Left };
                bool filling = false;
                void Fill()
                {
                    filling = true;
                    var cur = (r.Value ?? "").Trim().ToLowerInvariant();
                    box.Items.Clear();
                    box.Items.Add(new Choice(T("as the TcAgent Chat", "wie der TcAgent Chat"), ""));
                    var on = TcAgent.DiagLang.Read(LanguagesNow(), out _);
                    if (cur.Length > 0 && !on.Contains(cur)) on.Add(cur);
                    foreach (var l in on) box.Items.Add(new Choice(LangName(l), l));
                    box.SelectedItem = box.Items.OfType<Choice>().First(i => i.Value == cur);
                    filling = false;
                }
                box.DropDownOpened += (s, e) => Fill();                // the list above may have changed meanwhile
                box.SelectionChanged += (s, e) =>
                {
                    if (filling || !(box.SelectedItem is Choice c)) return;
                    r.Value = c.Value.Length == 0 && string.IsNullOrEmpty(r.Original) ? r.Original : c.Value;
                    Changed();
                };
                Fill();
                return box;
            }

            // ---- TCAGENT_PROXY: a choice (inherit / Windows proxy / none / own address), the address box only for the last,
            //      and Test with the value as chosen, not yet saved (ChatProxy.cs, #569)
            FrameworkElement DocFolderEditor(SettingRow r)
            {
                var places = new[]
                {
                    new Choice(T("folder of TcAgent, one per project", "Ordner von TcAgent, je Projekt einer"), ""),
                    new Choice(T("with the PLC project (.tcagent\\knowledge)", "beim SPS-Projekt (.tcagent\\knowledge)"), "project"),
                    new Choice(T("this folder:", "dieser Ordner:"), "folder"),
                };
                var v = (r.Value ?? "").Trim();
                var place = v.Length == 0 ? "" : v.Equals("project", StringComparison.OrdinalIgnoreCase) ? "project" : "folder";
                var box = new ComboBox { MinWidth = 260, HorizontalAlignment = HorizontalAlignment.Left };
                foreach (var p in places) box.Items.Add(p);
                box.SelectedItem = places.First(p => p.Value == place);
                var tb = new TextBox { Text = place == "folder" ? v : "", MinWidth = 260, Padding = new Thickness(3, 2, 3, 2) };
                var browse = new Button { Content = T("Browse …", "Durchsuchen …"), Padding = new Thickness(8, 1, 8, 1), Margin = new Thickness(6, 0, 0, 0) };
                var err = new TextBlock { Foreground = SetRed, FontSize = 11, Visibility = Visibility.Collapsed };
                var line = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
                DockPanel.SetDock(browse, Dock.Right); line.Children.Add(browse); line.Children.Add(tb);
                void Update()
                {
                    var own = box.SelectedItem is Choice c && c.Value == "folder";
                    var val = own ? tb.Text.Trim() : (box.SelectedItem as Choice)?.Value ?? "";
                    // the server refuses a relative folder, %...% is allowed
                    var bad = own && (val.Contains("\"") || !(val.StartsWith("%") || val.StartsWith(@"\\") || val.Length > 2 && val[1] == ':' && val[2] == '\\'));
                    line.Visibility = own ? Visibility.Visible : Visibility.Collapsed;
                    err.Text = bad ? T("a full path, e.g. D:\\Plants\\Documents", "ein vollständiger Pfad, z. B. D:\\Anlagen\\Dokumente") : "";
                    err.Visibility = bad ? Visibility.Visible : Visibility.Collapsed;
                    r.Value = bad || val.Length == 0 && string.IsNullOrEmpty(r.Original) ? r.Original : val;
                    Changed();
                }
                box.SelectionChanged += (s, e) => { Update(); if (line.Visibility == Visibility.Visible) tb.Focus(); };
                tb.TextChanged += (s, e) => Update();
                browse.Click += (s, e) =>
                {
                    var picked = FolderPicker.Choose(w, T("Where documents are kept", "Ablage der Dokumente"), System.IO.Directory.Exists(tb.Text.Trim()) ? tb.Text.Trim() : null);
                    if (picked != null) tb.Text = picked;
                };
                line.Visibility = place == "folder" ? Visibility.Visible : Visibility.Collapsed;
                var sp = new StackPanel(); sp.Children.Add(box); sp.Children.Add(line); sp.Children.Add(err);
                return sp;
            }

            FrameworkElement ProxyEditor(SettingRow r)
            {
                var modes = new[]
                {
                    new Choice(T("as the IDE has it (unchanged)", "wie in der IDE (unverändert)"), ""),
                    new Choice(T("Windows proxy (Internet options)", "Windows-Proxy (Internetoptionen)"), "system"),
                    new Choice(T("no proxy", "kein Proxy"), "none"),
                    new Choice(T("this address:", "diese Adresse:"), "address"),
                };
                var v = (r.Value ?? "").Trim();
                var mode = v.Length == 0 ? "" : v.Equals("system", StringComparison.OrdinalIgnoreCase) ? "system"
                         : v.Equals("none", StringComparison.OrdinalIgnoreCase) || v.Equals("direct", StringComparison.OrdinalIgnoreCase) ? "none" : "address";
                var box = new ComboBox { MinWidth = 230, HorizontalAlignment = HorizontalAlignment.Left };
                foreach (var m in modes) box.Items.Add(m);
                box.SelectedItem = modes.First(m => m.Value == mode);
                var tb = new TextBox { Text = mode == "address" ? v : "", MinWidth = 220, Padding = new Thickness(3, 2, 3, 2), Margin = new Thickness(6, 0, 0, 0),
                                       ToolTip = "http://proxy.example.com:8080" };
                var test = new Button { Content = T("Test", "Testen"), Padding = new Thickness(8, 1, 8, 1), Margin = new Thickness(6, 0, 0, 0),
                                        ToolTip = T("Connects to api.github.com through the proxy a chat client would get with this choice", "Verbindet über den Proxy, den ein Chat-Client mit dieser Auswahl bekäme, zu api.github.com") };
                var res = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 11, Margin = new Thickness(0, 4, 0, 0), Visibility = Visibility.Collapsed };
                string Value() => box.SelectedItem is Choice c ? (c.Value == "address" ? tb.Text.Trim() : c.Value) : "";
                void Update()
                {
                    var addr = box.SelectedItem is Choice c && c.Value == "address";
                    tb.Visibility = addr ? Visibility.Visible : Visibility.Collapsed;
                    var val = Value();
                    r.Value = val.Contains("\"") ? r.Original : (val.Length == 0 && string.IsNullOrEmpty(r.Original) ? r.Original : val);
                    res.Visibility = Visibility.Collapsed;
                    Changed();
                }
                box.SelectionChanged += (s, e) => { Update(); if (box.SelectedItem is Choice c && c.Value == "address") tb.Focus(); };
                tb.TextChanged += (s, e) => Update();
                tb.Visibility = mode == "address" ? Visibility.Visible : Visibility.Collapsed;
                test.Click += async (s, e) =>
                {
                    test.IsEnabled = false;
                    res.Visibility = Visibility.Visible; res.Foreground = SystemColors.GrayTextBrush; res.Text = T("Testing …", "Teste …");
                    try
                    {
                        var noProxy = rows.FirstOrDefault(x => x.Key == "TCAGENT_NO_PROXY")?.Value;
                        var (ok, text) = await ChatProxy.Test(Value(), noProxy);
                        res.Foreground = ok ? SetGreen : SetRed;
                        res.Text = (ok ? "✓ " : "✗ ") + text;
                    }
                    catch (Exception ex) { res.Foreground = SetRed; res.Text = "✗ " + ex.Message; }
                    finally { test.IsEnabled = true; }
                };
                // the value column is narrow: choice and Test in one line, the address box in a line of its own below
                var line = new DockPanel();
                DockPanel.SetDock(test, Dock.Right); line.Children.Add(test);
                box.HorizontalAlignment = HorizontalAlignment.Stretch; box.MinWidth = 0;
                line.Children.Add(box);
                tb.Margin = new Thickness(0, 4, 0, 0); tb.MinWidth = 0;
                var ph = new TextBlock { Text = "http://proxy.example.com:8080", Opacity = 0.6, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 4, 0, 0) };
                var tbGrid = new Grid(); tbGrid.Children.Add(tb); tbGrid.Children.Add(ph);
                void Placeholder() { ph.Visibility = tb.Visibility == Visibility.Visible && tb.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; }
                tb.TextChanged += (s, e) => Placeholder();
                tb.IsVisibleChanged += (s, e) => Placeholder();
                Placeholder();
                var sp = new StackPanel();
                sp.Children.Add(line); sp.Children.Add(tbGrid); sp.Children.Add(res);
                return sp;
            }

            // ---- the details of a setting
            UIElement Detail(SettingRow r)
            {
                var d = r.Def;
                var sp = new StackPanel();
                var h = new TextBlock { TextWrapping = TextWrapping.Wrap };
                h.Inlines.Add(new Run(Label(d)) { FontWeight = FontWeights.SemiBold, FontSize = 14 });
                sp.Children.Add(h);
                var grid = new Grid { Margin = new Thickness(0, 6, 0, 0) };
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });
                grid.ColumnDefinitions.Add(new ColumnDefinition());
                void Fact(string k, string v, bool mono = false)
                {
                    if (string.IsNullOrEmpty(v)) return;
                    grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    var a = new TextBlock { Text = k, Opacity = 0.65, Margin = new Thickness(0, 1, 8, 1) };
                    var b = new TextBlock { Text = v, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 1) };
                    if (mono) b.FontFamily = new FontFamily("Consolas");
                    Grid.SetRow(a, grid.RowDefinitions.Count - 1); Grid.SetRow(b, grid.RowDefinitions.Count - 1); Grid.SetColumn(b, 1);
                    grid.Children.Add(a); grid.Children.Add(b);
                }
                Fact(T("What it does", "Was es tut"), Desc(d));
                var def = SStr(d, "default");
                Fact(T("Default", "Standard"), string.IsNullOrEmpty(def) ? T("not set", "nicht gesetzt") : ValueWord(d, def));
                var eff = SStr(d, "effective");
                Fact(T("Applies now", "Wirkt jetzt"), (string.IsNullOrEmpty(eff) ? T("not set", "nicht gesetzt") : ValueWord(d, eff)) +
                     (SStr(d, "from") == "outside" ? " - " + T("set from outside, wins over this window", "von außen gesetzt, gewinnt gegen dieses Fenster") + ": " + OutsideName(SStr(d, "outsideFrom")) : ""));
                Fact(T("Variable", "Variable"), SStr(d, "key"), true);
                Fact(T("Restart needed", "Neustart nötig"), SStr(d, "restart") == "True"
                    ? T("yes - takes effect when the AI client starts TcAgent again", "ja - wirkt, wenn der KI-Client TcAgent neu startet")
                    : T("no - read again at once", "nein - wird sofort neu geladen"));
                sp.Children.Add(grid);
                return sp;
            }

            // ---- a page of settings from the schema
            UIElement SettingsList(IEnumerable<SettingRow> list, Border detail)
            {
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 180 });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.3, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                void Head(string t, int c)
                {
                    var b = new Border { Padding = new Thickness(10, 2, 6, 6), Margin = new Thickness(0, 0, 0, 4), BorderThickness = new Thickness(0, 0, 0, 1), Child = new TextBlock { Text = t, Opacity = 0.7 } };
                    b.SetResourceReference(Border.BorderBrushProperty, lineKey);
                    Grid.SetColumn(b, c); g.Children.Add(b);
                }
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Head(T("Setting", "Einstellung"), 0); Head(T("Value", "Wert"), 1); Head(T("From", "Woher"), 2);
                Border selected = null;
                foreach (var r in list)
                {
                    g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    var i = g.RowDefinitions.Count - 1;
                    var back = new Border { Background = Brushes.Transparent, CornerRadius = new CornerRadius(6) };
                    Grid.SetRow(back, i); Grid.SetColumnSpan(back, 3); g.Children.Add(back);
                    var name = new TextBlock { Text = Label(r.Def), Margin = new Thickness(10, 6, 6, 6), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, ToolTip = SStr(r.Def, "key") };
                    r.Editor = Editor(r);
                    r.Editor.Margin = new Thickness(10, 4, 6, 4);
                    r.Editor.VerticalAlignment = VerticalAlignment.Center;
                    r.State = new TextBlock { Margin = new Thickness(10, 6, 6, 6), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
                    Grid.SetRow(name, i); Grid.SetRow(r.Editor, i); Grid.SetColumn(r.Editor, 1); Grid.SetRow(r.State, i); Grid.SetColumn(r.State, 2);
                    g.Children.Add(name); g.Children.Add(r.Editor); g.Children.Add(r.State);
                    ShowState(r);
                    void Select() { if (selected != null) selected.Background = Brushes.Transparent; selected = back; if (SystemParameters.HighContrast) back.Background = new SolidColorBrush(Color.FromArgb(0x40, 0x3B, 0x6F, 0xD8)); else back.SetResourceReference(Border.BackgroundProperty, "Ta.Select"); detail.Child = Detail(r); }
                    foreach (var el in new FrameworkElement[] { name, r.State, back }) el.MouseLeftButtonDown += (s, e) => Select();
                    r.Editor.GotKeyboardFocus += (s, e) => Select();
                    r.Editor.PreviewMouseDown += (s, e) => Select();
                    if (selected == null) Select();
                }
                return SetFrame(g, new Thickness(0), new Thickness(8));
            }

            UIElement Heading(string title, string text)
            {
                var h = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) };
                h.Inlines.Add(new Run(title) { FontWeight = FontWeights.SemiBold, FontSize = 18 });
                if (!string.IsNullOrEmpty(text)) h.Inlines.Add(new Run("   " + text) { Foreground = Brushes.Gray });
                return h;
            }

            string PageTitle(string id) => SList(schema, "pages").Where(p => SStr(p, "id") == id).Select(p => fmtGerman ? SStr(p, "de") : SStr(p, "en")).FirstOrDefault() ?? id;
            string PageText(string id) => id switch
            {
                "general" => T("what the agent may do and where it writes down what it did", "was der Agent darf und wo er festhält, was er getan hat"),
                "gates" => T("when the agent stops and asks you", "wann der Agent anhält und dich fragt"),
                "knowledge" => T("where the agent's rules and knowledge come from", "woher Regeln und Wissen des Agenten kommen"),
                "search" => T("the service tc_docs asks, only for the web sites of the reference sources", "der Dienst, den tc_docs fragt, nur für die Webseiten der Referenzquellen"),
                "localmodel" => T("the model server of the chat backend 'Local model' (OpenCode)", "der Modellserver des Chat-Backends „Local model“ (OpenCode)"),
                "webadvisor" => T("the diagnosis page in the browser for the open project - it only reads", "die Diagnoseseite im Browser zum offenen Projekt - sie liest nur"),
                "proxy" => T("how the AI clients the TcAgent Chat starts reach the internet", "wie die KI-Clients, die der TcAgent Chat startet, ins Internet kommen"),
                "advanced" => T("for finding problems - normally not needed", "zur Fehlersuche - normalerweise nicht nötig"),
                "sounds" => T("notices of the TcAgent Chat, the answer language and the voice", "Hinweise des TcAgent Chats, die Antwortsprache und die Stimme"),
                "voice" => T("dictation into the input box of the TcAgent Chat", "Diktat ins Eingabefeld des TcAgent Chats"),
                "completion" => T("AI suggestions while typing in the ST editor", "KI-Vorschläge beim Tippen im ST-Editor"),
                _ => null
            };
            string ChatPageTitle(string id) => id == "sounds" ? T("Sounds", "Sounds") : id == "completion" ? T("Inline completion", "Inline-Ergänzung") : T("Voice input", "Spracheingabe");

            // ---- show a page (or the search result)
            void Show()
            {
                var q = search.Text.Trim();
                hint.Visibility = q.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                var panel = new DockPanel();
                var detail = SetFrame(null, new Thickness(0, 8, 0, 0));
                if (q.Length > 0)
                {
                    var hits = rows.Where(r => (Label(r.Def) + " " + r.Key + " " + Desc(r.Def)).IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                    var head = Heading(fmtGerman ? $"Suche: {hits.Count} Treffer" : $"Search: {hits.Count} found", null);
                    DockPanel.SetDock(head, Dock.Top); panel.Children.Add(head);
                    if (hits.Count == 0) panel.Children.Add(new TextBlock { Text = T("No setting matches - try another word or clear the search (✕ Esc).", "Keine Einstellung passt - versuche ein anderes Wort oder leere die Suche (Esc)."), Opacity = 0.7, TextWrapping = TextWrapping.Wrap });
                    else panel.Children.Add(SplitWithDetail(new ScrollViewer { Content = SettingsList(hits, detail), VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, detail));
                    content.Content = panel;
                    return;
                }
                if (current == "targets") { content.Content = TargetsPage(); return; }
                if (IsChatPage(current))
                {
                    // the page of the chat, under the heading like the other pages; it scrolls by itself (#616)
                    var head = Heading(ChatPageTitle(current), PageText(current));
                    DockPanel.SetDock(head, Dock.Top); panel.Children.Add(head);
                    try
                    {
                        if (!chatPages.TryGetValue(current, out var cp))
                        {
                            cp = ChatSettingsPage(current, w);
                            cp.Changed = Changed;
                            chatPages[current] = cp;
                        }
                        if (cp.View.Parent is Panel old) old.Children.Remove(cp.View);
                        panel.Children.Add(cp.View);
                    }
                    catch (Exception ex)
                    {
                        Log(ChatPageTitle(current) + ": " + Inner(ex));
                        panel.Children.Add(new TextBlock { Text = T("This page could not be shown: ", "Diese Seite konnte nicht angezeigt werden: ") + Inner(ex), TextWrapping = TextWrapping.Wrap, Foreground = SetRed });
                    }
                    content.Content = panel;
                    return;
                }
                var mine = rows.Where(r => SStr(r.Def, "page") == current).ToList();
                var top = Heading(PageTitle(current), PageText(current));
                DockPanel.SetDock(top, Dock.Top); panel.Children.Add(top);
                if (current == "general" || current == "knowledge")
                {
                    var links = new TextBlock { Margin = new Thickness(0, 0, 0, 6), HorizontalAlignment = HorizontalAlignment.Right };
                    links.Inlines.Add(Link(T("Export …", "Exportieren …"), Export)); links.Inlines.Add(new Run(" · ")); links.Inlines.Add(Link(T("Import …", "Importieren …"), Import));
                    DockPanel.SetDock(links, Dock.Top); panel.Children.Add(links);
                }
                if (current == "webadvisor")
                {
                    var line = WebAdvisorStatusLine();
                    DockPanel.SetDock(line, Dock.Top); panel.Children.Add(line);
                }
                if (current == "search")
                {
                    // the setting above, below it the JSON of the chosen service - it takes the rest of the page
                    searchPreview = SetFrame(null, new Thickness(0, 8, 0, 0));
                    var up = SettingsList(mine, SetFrame(null, new Thickness(0)));
                    DockPanel.SetDock(up, Dock.Top); panel.Children.Add(up);
                    panel.Children.Add(searchPreview);
                    content.Content = panel;
                    return;
                }
                panel.Children.Add(SplitWithDetail(new ScrollViewer { Content = SettingsList(mine, detail), VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, detail));
                content.Content = panel;
            }

            // ---- list above, details below, a splitter between them: its position is shared by all pages and kept in
            //      %LOCALAPPDATA%\TcAgent\bridge\settings-window.json (double-click: the default split)
            UIElement SplitWithDetail(UIElement list, Border detail)
            {
                detail.Margin = new Thickness(0);
                var g = new Grid();
                var top = new RowDefinition { Height = new GridLength(settingsSplit.Top, GridUnitType.Star), MinHeight = 60 };
                var bottom = new RowDefinition { Height = new GridLength(settingsSplit.Bottom, GridUnitType.Star), MinHeight = 50 };
                g.RowDefinitions.Add(top);
                g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(9) });
                g.RowDefinitions.Add(bottom);
                var sp = new GridSplitter { Height = 9, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
                                            ResizeDirection = GridResizeDirection.Rows, Background = Brushes.Transparent, Cursor = Cursors.SizeNS,
                                            ToolTip = T("Drag to change the heights - double-click: the default split", "Ziehen ändert die Höhen - Doppelklick: die Standard-Aufteilung") };
                // a short grip between the two cards
                var mark = new Border { Height = 3, Width = 36, CornerRadius = new CornerRadius(1.5), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
                mark.SetResourceReference(Border.BackgroundProperty, lineKey);
                // the frame around the scroll viewer, so that it stays whole while the details scroll
                detail.BorderThickness = detail.Padding = new Thickness(0);
                var scroll = SetFrame(new ScrollViewer { Content = detail, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, detail.Margin, new Thickness(14, 10, 6, 10));
                detail.Margin = new Thickness(0, 0, 8, 0);
                Grid.SetRow(list, 0); Grid.SetRow(mark, 1); Grid.SetRow(sp, 1); Grid.SetRow(scroll, 2);
                g.Children.Add(list); g.Children.Add(mark); g.Children.Add(sp); g.Children.Add(scroll);
                sp.DragCompleted += (o, e) => { settingsSplit = (top.ActualHeight, bottom.ActualHeight); SaveSettingsSplit(); };
                sp.MouseDoubleClick += (o, e) =>
                {
                    settingsSplit = DefaultSettingsSplit;
                    top.Height = new GridLength(settingsSplit.Top, GridUnitType.Star); bottom.Height = new GridLength(settingsSplit.Bottom, GridUnitType.Star);
                    SaveSettingsSplit(); e.Handled = true;
                };
                return g;
            }

            Hyperlink Link(string text, Action a) { var l = new Hyperlink(new Run(text)); l.Click += (s, e) => a(); return l; }

            // ---- target systems
            UIElement TargetsPage()
            {
                var panel = new DockPanel();
                var top = Heading(PageTitle("targets"), T("where the agent may write (activate, start/stop the PLC, write over ADS). It may read every target. A change takes effect at once.",
                                                         "wohin der Agent schreiben darf (aktivieren, PLC starten/stoppen, über ADS schreiben). Lesen darf er jedes Ziel. Eine Änderung wirkt sofort."));
                DockPanel.SetDock(top, Dock.Top); panel.Children.Add(top);
                var list = SList(targets, "targets").ToList();
                // user mode runtimes found on this PC and not released yet
                foreach (var um in SList(targets, "userModeRuntimes").Where(u => !list.Any(t => SStr(t, "netId") == SStr(u, "netId"))).Take(2))
                {
                    var info = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
                    info.Inlines.Add(new Run("ℹ  " + T("A user mode runtime runs on this PC: ", "Auf diesem PC gibt es die Usermode-Runtime ")));
                    info.Inlines.Add(new Run(SStr(um, "name")) { FontWeight = FontWeights.SemiBold });
                    info.Inlines.Add(new Run($" ({SStr(um, "netId")}) – " + T("it has its own AMS Net ID and is not released yet.  ", "sie hat eine eigene AMS Net ID und ist noch nicht freigegeben.  ")));
                    var u = um;
                    info.Inlines.Add(Link(T("Release …", "Freigeben …"), () => EditTarget(SStr(u, "netId"), SStr(u, "name"), true, "1h")));
                    var bar = new Border { Child = info, CornerRadius = new CornerRadius(6), Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(0, 0, 0, 10), BorderThickness = new Thickness(1),
                                           Background = new SolidColorBrush(Color.FromArgb(0x30, 0x3B, 0x8F, 0xE8)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x80, 0x3B, 0x8F, 0xE8)) };
                    DockPanel.SetDock(bar, Dock.Top); panel.Children.Add(bar);
                }
                // toolbar: one action list = the context menu
                Dictionary<string, object> sel = null;
                var add = SetButton(T("+ New target …", "+ Neues Ziel …"), T("Release a target system for writing or reading", "Ein Zielsystem zum Schreiben oder Lesen freigeben"), true);
                var extend = SetButton(T("⏱ Extend ▾", "⏱ Verlängern ▾"), T("Release the selected target for more time", "Das gewählte Ziel länger freigeben"));
                var edit = SetButton(T("Edit …", "Bearbeiten …"), T("Name, right and time of the selected target (Enter)", "Name, Recht und Dauer des gewählten Ziels (Enter)"));
                var del = SetButton(T("Delete …", "Löschen …"), T("Remove the selected target - the agent may then only read it (Del)", "Das gewählte Ziel entfernen - der Agent darf es dann nur noch lesen (Entf)"));
                var fromRoutes = SetButton(T("From routes …", "Aus Routen übernehmen …"), T("Take over targets from the ADS routes of TwinCAT on this PC", "Ziele aus den ADS-Routen von TwinCAT auf diesem PC übernehmen"));
                var newRoutes = SList(targets, "routes").Where(rt => !list.Any(t => SStr(t, "netId") == SStr(rt, "netId"))).ToList();
                fromRoutes.IsEnabled = newRoutes.Count > 0;
                if (newRoutes.Count == 0) fromRoutes.ToolTip = T("Every ADS route of this PC is in the list already (or there is none)", "Alle ADS-Routen dieses PCs stehen schon in der Liste (oder es gibt keine)");
                var tb = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
                foreach (var b in new[] { add, fromRoutes, extend, edit, del }) tb.Children.Add(b);
                DockPanel.SetDock(tb, Dock.Top); panel.Children.Add(tb);
                add.Click += (s, e) => EditTarget("", "", true, "1h");
                fromRoutes.Click += (s, e) => ImportRoutes(newRoutes);
                List<MenuItem> ExtendItems()
                {
                    var l = new List<MenuItem>();
                    foreach (var (k, en, de) in new[] { ("1h", "for 1 hour", "um 1 Stunde"), ("4h", "for 4 hours", "um 4 Stunden"), ("today", "until the end of today", "bis heute Abend"), ("forever", "for good", "dauerhaft") })
                    {
                        var mi = new MenuItem { Header = T(en, de) };
                        var key = k;
                        mi.Click += (s, e) => { if (sel != null) SaveTarget(SStr(sel, "netId"), SStr(sel, "name"), true, key); };
                        l.Add(mi);
                    }
                    return l;
                }
                ContextMenu ExtendMenu() { var m = new ContextMenu(); foreach (var i in ExtendItems()) m.Items.Add(i); return m; }
                extend.Click += (s, e) => { var m = ExtendMenu(); m.PlacementTarget = extend; m.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom; m.IsOpen = true; };
                edit.Click += (s, e) => { if (sel != null) EditTarget(SStr(sel, "netId"), SStr(sel, "name"), SStr(sel, "access") != "read", SStr(sel, "until") == null ? "forever" : "1h"); };
                del.Click += (s, e) => { if (sel != null) DeleteTarget(SStr(sel, "netId"), SStr(sel, "name")); };

                // the list
                var lv = new ListView { BorderThickness = new Thickness(1), MinHeight = 120 };
                lv.SetResourceReference(Control.BorderBrushProperty, lineKey);
                if (SystemParameters.HighContrast) lv.SetResourceReference(Control.BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey); else { lv.Background = Brushes.Transparent; lv.BorderThickness = new Thickness(0); }
                var rowStyle = new Style(typeof(ListViewItem));
                rowStyle.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension(EnvironmentColors.ToolWindowTextBrushKey)));
                TcUnitControl.ThemedSelection(rowStyle, true);
                lv.ItemContainerStyle = w.TryFindResource("Ta.Row") as Style ?? rowStyle;
                KnowledgeControl.WithHeaderRow(lv);                    // the themed dialog styles leave the column headers out (#601)
                var gv = new GridView();
                var header = new Style(typeof(GridViewColumnHeader));
                header.Setters.Add(new Setter(Control.TemplateProperty, TcUnitControl.HeaderTemplate()));
                header.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension(EnvironmentColors.ToolWindowBackgroundBrushKey)));
                header.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension(EnvironmentColors.ToolWindowTextBrushKey)));
                gv.ColumnHeaderContainerStyle = w.TryFindResource("Ta.ColumnHead") as Style ?? header;
                GridViewColumn Col(string h, double wd, Func<Dictionary<string, object>, string> text, Func<Dictionary<string, object>, Brush> color = null, bool mono = false)
                {
                    var f = new FrameworkElementFactory(typeof(TextBlock));
                    f.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("[" + h + "]"));
                    if (mono) f.SetValue(TextBlock.FontFamilyProperty, new FontFamily("Consolas"));
                    if (color != null) f.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding("[" + h + "#c]"));
                    return new GridViewColumn { Header = h, Width = wd, CellTemplate = new DataTemplate { VisualTree = f } };
                }
                string State(Dictionary<string, object> t) => SStr(t, "state") switch
                {
                    "expired" => T("⊘ expired", "⊘ abgelaufen"), "expires" => T("⏱ runs out", "⏱ läuft ab"), "read" => T("○ read only", "○ nur lesen"), _ => T("✓ released", "✓ freigegeben")
                };
                Brush StateColor(Dictionary<string, object> t) => SStr(t, "state") switch { "expired" => Brushes.Gray, "expires" => SetOrange, "read" => Brushes.Gray, _ => SetGreen };
                string Until(Dictionary<string, object> t)
                {
                    if (!DateTime.TryParse(SStr(t, "until"), out var u)) return SStr(t, "access") == "read" ? "—" : T("for good", "dauerhaft");
                    var left = u - DateTime.Now;
                    var when = u.Date == DateTime.Today ? T("today", "heute") + " " + u.ToString("HH:mm") : u.ToString("dd.MM. HH:mm");
                    return left.TotalSeconds <= 0 ? when : when + (left.TotalHours < 24 ? (fmtGerman ? $" (noch {(int)left.TotalHours} h {left.Minutes:00} min)" : $" ({(int)left.TotalHours} h {left.Minutes:00} min left)") : "");
                }
                var cState = T("Status", "Status"); var cName = T("Name", "Name"); var cId = "AMS Net ID"; var cMay = T("May", "Darf"); var cUntil = T("Until", "Bis"); var cFrom = T("From", "Woher");
                gv.Columns.Add(Col(cState, 105, State, StateColor)); gv.Columns.Add(Col(cName, 170, null)); gv.Columns.Add(Col(cId, 125, null, null, true));
                gv.Columns.Add(Col(cMay, 80, null)); gv.Columns.Add(Col(cUntil, 180, null)); gv.Columns.Add(Col(cFrom, 140, null));
                lv.View = gv;
                var items = new List<Dictionary<string, object>>();
                var mayWrite = T("write", "schreiben"); var mayRead = T("read only", "nur lesen");
                // this PC and what the configuration allows - not changeable here
                var conf = SStr(targets, "configured") ?? "local";
                var confFrom = SStr(targets, "configuredFrom") == "outside" ? T("🔒 MCP configuration", "🔒 MCP-Konfiguration") : SStr(targets, "configuredFrom") == "saved" ? T("setting", "Einstellung") : T("default", "Standard");
                foreach (var c in conf.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()))
                    items.Add(new Dictionary<string, object> { [cState] = T("✓ released", "✓ freigegeben"), [cState + "#c"] = SetGreen, [cName] = c.Equals("local", StringComparison.OrdinalIgnoreCase) ? T("This PC", "Dieser PC") : T("(no name)", "(ohne Namen)"),
                                                                [cId] = c, [cMay] = mayWrite, [cUntil] = T("for good", "dauerhaft"), [cFrom] = confFrom, ["#fixed"] = true });
                foreach (var t in list)
                    items.Add(new Dictionary<string, object> { [cState] = State(t), [cState + "#c"] = StateColor(t), [cName] = string.IsNullOrEmpty(SStr(t, "name")) ? T("(no name)", "(ohne Namen)") : SStr(t, "name"),
                                                                [cId] = SStr(t, "netId"), [cMay] = SStr(t, "access") == "read" ? mayRead : mayWrite, [cUntil] = Until(t), [cFrom] = T("this window", "dieses Fenster"), ["#t"] = t });
                lv.ItemsSource = items;
                var detail = SetFrame(null, new Thickness(0, 8, 0, 0));
                var upper = new DockPanel();          // list and the setting below it - above the splitter, the details below

                // the setting TCAGENT_ALLOW_TARGETS below the list
                var allowRow = rows.FirstOrDefault(r => r.Key == "TCAGENT_ALLOW_TARGETS");
                if (allowRow != null)
                {
                    var allowDetail = SetFrame(null, new Thickness(0)); allowDetail.Visibility = Visibility.Collapsed;
                    var sl = SettingsList(new[] { allowRow }, allowDetail);
                    var wrap = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
                    wrap.Children.Add(new TextBlock { Text = T("For pipelines and MCP configurations:", "Für Pipelines und MCP-Konfigurationen:"), Opacity = 0.7, Margin = new Thickness(0, 0, 0, 4) });
                    wrap.Children.Add(sl);
                    DockPanel.SetDock(wrap, Dock.Bottom); upper.Children.Add(wrap);
                }
                upper.Children.Add(SetFrame(lv, new Thickness(0), new Thickness(8)));
                panel.Children.Add(SplitWithDetail(upper, detail));

                void Update()
                {
                    var it = lv.SelectedItem as Dictionary<string, object>;
                    sel = it != null && it.TryGetValue("#t", out var t) ? (Dictionary<string, object>)t : null;
                    extend.IsEnabled = edit.IsEnabled = del.IsEnabled = sel != null;
                    if (it == null) { detail.Child = new TextBlock { Text = T("Select a target to see its details.", "Wähle ein Ziel, um seine Details zu sehen."), Opacity = 0.6 }; return; }
                    var sp = new StackPanel();
                    var h = new TextBlock { TextWrapping = TextWrapping.Wrap };
                    h.Inlines.Add(new Run((string)it[cName]) { FontWeight = FontWeights.SemiBold, FontSize = 14 });
                    h.Inlines.Add(new Run("   " + it[cState]) { Foreground = (Brush)it[cState + "#c"] });
                    sp.Children.Add(h);
                    var facts = new List<(string, string)> { ("AMS Net ID", (string)it[cId]), (T("The agent may", "Der Agent darf"), (string)it[cMay] + ((string)it[cMay] == mayRead ? "" : T(" and read", " und lesen"))) };
                    if (sel != null)
                    {
                        if (DateTime.TryParse(SStr(sel, "added"), out var a)) facts.Add((T("Released", "Freigegeben"), a.ToString("dd.MM.yyyy HH:mm") + (SStr(sel, "by") is { } by && by.Length > 0 ? " – " + (by == "settings window" ? T("settings window", "Einstellungsfenster") : by) : "")));
                        facts.Add((T("Until", "Bis"), (string)it[cUntil]));
                        if (SStr(sel, "access") != "read") facts.Add((T("Afterwards", "Danach"), T("read only - the entry stays as 'expired' until you delete it", "nur noch lesen - der Eintrag bleibt als „abgelaufen“ stehen, bis du ihn löschst")));
                    }
                    else facts.Add((T("Where", "Wo"), T("TCAGENT_ALLOW_TARGETS (default local = this PC) - change it in the setting 'Allowed by configuration' or in the MCP configuration of the client", "TCAGENT_ALLOW_TARGETS (Standard local = dieser PC) - ändern in der Einstellung „Freigabe per Konfiguration“ oder in der MCP-Konfiguration des Clients")));
                    var grid = new Grid { Margin = new Thickness(0, 6, 0, 0) };
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) }); grid.ColumnDefinitions.Add(new ColumnDefinition());
                    foreach (var (k, v) in facts)
                    {
                        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                        var ka = new TextBlock { Text = k, Opacity = 0.65, Margin = new Thickness(0, 1, 8, 1) };
                        var vb = new TextBlock { Text = v, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 1) };
                        Grid.SetRow(ka, grid.RowDefinitions.Count - 1); Grid.SetRow(vb, grid.RowDefinitions.Count - 1); Grid.SetColumn(vb, 1);
                        grid.Children.Add(ka); grid.Children.Add(vb);
                    }
                    sp.Children.Add(grid);
                    detail.Child = sp;
                }
                lv.SelectionChanged += (s, e) => Update();
                lv.MouseDoubleClick += (s, e) => { if (edit.IsEnabled) edit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); };
                lv.KeyDown += (s, e) =>
                {
                    if (e.Key == Key.Delete && del.IsEnabled) { del.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); e.Handled = true; }
                    else if (e.Key == Key.Enter && edit.IsEnabled) { edit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); e.Handled = true; }
                };
                // context menu = the toolbar
                var cm = new ContextMenu();
                foreach (var (b, label) in new[] { (add, T("New target …", "Neues Ziel …")), (edit, T("Edit …", "Bearbeiten …")), (del, T("Delete …", "Löschen …")) })
                {
                    var mi = new MenuItem { Header = label }; var bb = b;
                    mi.Click += (s, e) => bb.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    cm.Items.Add(mi);
                }
                var ext = new MenuItem { Header = T("Extend", "Verlängern") };
                foreach (var m in ExtendItems()) ext.Items.Add(m);
                cm.Items.Insert(1, ext);
                cm.Opened += (s, e) => { foreach (var o in cm.Items.OfType<MenuItem>().Skip(1)) o.IsEnabled = sel != null; };
                lv.ContextMenu = cm;
                var count = list.Count(t => SStr(t, "state") is "write" or "expires");
                statusRight.Text = fmtGerman ? $"{items.Count} Ziel{(items.Count == 1 ? "" : "e")} · {items.Count(i => i.ContainsKey("#fixed")) + count} dürfen schreiben · {list.Count(t => SStr(t, "state") == "expired")} abgelaufen"
                                             : $"{items.Count} target{(items.Count == 1 ? "" : "s")} · {items.Count(i => i.ContainsKey("#fixed")) + count} may write · {list.Count(t => SStr(t, "state") == "expired")} expired";
                Update();
                if (items.Count > 0) lv.SelectedIndex = Math.Min(items.Count - 1, items.Count(i => i.ContainsKey("#fixed")));
                return panel;
            }

            // ---- target dialog: name, AMS Net ID (checked while typing), right, how long
            void EditTarget(string netId, string name, bool write, string until)
            {
                var d = SetWindow(string.IsNullOrEmpty(netId) || !SList(targets, "targets").Any(t => SStr(t, "netId") == netId) ? T("New target system", "Neues Zielsystem") : T("Edit target system", "Zielsystem bearbeiten"), 620, 330, w);
                var g = new Grid { Margin = new Thickness(14, 12, 14, 0) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) }); g.ColumnDefinitions.Add(new ColumnDefinition());
                int r = 0;
                void Row(string label, UIElement el) { g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); var l = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 8, 4) }; Grid.SetRow(l, r); Grid.SetRow(el, r); Grid.SetColumn(el, 1); g.Children.Add(l); g.Children.Add(el); r++; }
                var nameBox = new TextBox { Text = name ?? "", Padding = new Thickness(3, 2, 3, 2), Margin = new Thickness(0, 4, 0, 4) };
                var idBox = new TextBox { Text = netId ?? "", Padding = new Thickness(3, 2, 3, 2), Margin = new Thickness(0, 4, 0, 4), FontFamily = new FontFamily("Consolas"), IsReadOnly = !string.IsNullOrEmpty(netId) && SList(targets, "targets").Any(t => SStr(t, "netId") == netId) };
                var idErr = new TextBlock { Foreground = SetRed, FontSize = 11, TextWrapping = TextWrapping.Wrap };
                var rw = new RadioButton { Content = T("read and write", "lesen und schreiben"), IsChecked = write, Margin = new Thickness(0, 0, 14, 0) };
                var ro = new RadioButton { Content = T("read only", "nur lesen"), IsChecked = !write };
                var mayPanel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 4) }; mayPanel.Children.Add(rw); mayPanel.Children.Add(ro);
                var forTime = new RadioButton { Content = T("for", "für"), IsChecked = until != "forever" && until != "date", VerticalAlignment = VerticalAlignment.Center, GroupName = "until" };
                var dur = new ComboBox { Margin = new Thickness(4, 0, 14, 0), MinWidth = 110 };
                foreach (var (k, en, de) in new[] { ("30m", "30 minutes", "30 Minuten"), ("1h", "1 hour", "1 Stunde"), ("4h", "4 hours", "4 Stunden"), ("today", "today", "heute"), ("7d", "7 days", "7 Tage") })
                    dur.Items.Add(new Choice(T(en, de), k));
                dur.SelectedIndex = Math.Max(0, dur.Items.OfType<Choice>().ToList().FindIndex(i => i.Value == until));
                if (dur.SelectedIndex < 0) dur.SelectedIndex = 1;
                var untilDate = new RadioButton { Content = T("until", "bis"), VerticalAlignment = VerticalAlignment.Center, GroupName = "until" };
                var dateBox = new TextBox { Text = DateTime.Now.AddHours(3).ToString("dd.MM.yyyy HH:mm"), Width = 120, Margin = new Thickness(4, 0, 14, 0), Padding = new Thickness(3, 1, 3, 1) };
                var forever = new RadioButton { Content = T("for good", "dauerhaft"), IsChecked = until == "forever", VerticalAlignment = VerticalAlignment.Center, GroupName = "until" };
                var howLong = new WrapPanel { Margin = new Thickness(0, 4, 0, 4) };
                foreach (var x in new UIElement[] { forTime, dur, untilDate, dateBox, forever }) howLong.Children.Add(x);
                var dateErr = new TextBlock { Foreground = SetRed, FontSize = 11 };
                Row(T("Name", "Name"), nameBox);
                Row("AMS Net ID", idBox);
                Row("", idErr);
                Row(T("The agent may", "Der Agent darf"), mayPanel);
                Row(T("How long", "Wie lange"), howLong);
                Row("", dateErr);
                var note2 = new TextBlock { TextWrapping = TextWrapping.Wrap, Opacity = 0.65, FontSize = 11, Margin = new Thickness(0, 6, 0, 0),
                                            Text = T("Expired means: read only again. Only you can release targets - the agent itself cannot.", "Abgelaufen heißt: wieder nur lesen. Nur du kannst Ziele freigeben - der Agent selbst nicht.") };
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); Grid.SetRow(note2, r); Grid.SetColumnSpan(note2, 2); g.Children.Add(note2);
                var ok = SetButton("OK", null, true); ok.IsDefault = true;
                var cancel = SetButton(T("Cancel", "Abbrechen"), null); cancel.IsCancel = true; cancel.Margin = new Thickness(0);
                var bb = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(14, 10, 14, 12) };
                bb.Children.Add(ok); bb.Children.Add(cancel);
                var dp = new DockPanel(); DockPanel.SetDock(bb, Dock.Bottom); dp.Children.Add(bb); dp.Children.Add(g);
                d.Content = dp;
                DateTime? date = null;
                void Validate()
                {
                    var id = idBox.Text.Trim();
                    var parts = id.Split('.');
                    bool idOk = parts.Length == 6 && parts.All(p => int.TryParse(p, out var n) && n >= 0 && n <= 255 && p.Length > 0 && p.Length <= 3);
                    idErr.Text = idOk || id.Length == 0 ? "" : T("Six numbers from 0 to 255, e.g. 5.80.123.4.1.1", "Sechs Zahlen von 0 bis 255, z. B. 5.80.123.4.1.1");
                    date = null; dateErr.Text = "";
                    if (untilDate.IsChecked == true)
                    {
                        if (DateTime.TryParse(dateBox.Text, out var dt) && dt > DateTime.Now) date = dt;
                        else dateErr.Text = T("A date and time in the future, e.g. ", "Ein Datum mit Uhrzeit in der Zukunft, z. B. ") + DateTime.Now.AddHours(3).ToString("dd.MM.yyyy HH:mm");
                    }
                    dur.IsEnabled = forTime.IsChecked == true; dateBox.IsEnabled = untilDate.IsChecked == true;
                    var timed = ro.IsChecked != true;
                    foreach (var x in new Control[] { forTime, dur, untilDate, dateBox, forever }) x.IsEnabled = timed && (x != dur || forTime.IsChecked == true) && (x != dateBox || untilDate.IsChecked == true);
                    ok.IsEnabled = idOk && (untilDate.IsChecked != true || date != null || !timed);
                }
                foreach (var tbx in new[] { idBox, dateBox, nameBox }) tbx.TextChanged += (s, e) => Validate();
                foreach (var rb in new[] { rw, ro, forTime, untilDate, forever }) rb.Checked += (s, e) => Validate();
                Validate();
                d.Loaded += (s, e) => { (idBox.IsReadOnly ? nameBox : string.IsNullOrEmpty(idBox.Text) ? idBox : nameBox).Focus(); };
                ok.Click += (s, e) => { d.DialogResult = true; };
                if (d.ShowDialog() != true) return;
                var how = ro.IsChecked == true ? "forever" : forever.IsChecked == true ? "forever" : untilDate.IsChecked == true ? date.Value.ToString("s") : ((Choice)dur.SelectedItem).Value;
                SaveTarget(idBox.Text.Trim(), nameBox.Text.Trim(), rw.IsChecked == true, how);
            }

            // ---- take over ADS routes: tick the routes, choose the right and how long (read only is the safe default)
            async void ImportRoutes(List<Dictionary<string, object>> routes)
            {
                var d = SetWindow(T("Take over from the ADS routes", "Aus den ADS-Routen übernehmen"), 620, 420, w);
                var head = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(14, 12, 14, 8),
                                           Text = T("The routes of the TwinCAT router on this PC that are not in the list yet. Tick the ones to take over.",
                                                    "Die Routen des TwinCAT-Routers auf diesem PC, die noch nicht in der Liste stehen. Hake an, welche du übernehmen willst.") };
                var boxes = new List<(CheckBox Box, Dictionary<string, object> Route)>();
                var sp = new StackPanel { Margin = new Thickness(14, 0, 14, 0) };
                foreach (var rt in routes)
                {
                    var cb = new CheckBox { Margin = new Thickness(0, 3, 0, 3) };
                    var tx = new TextBlock();
                    tx.Inlines.Add(new Run(SStr(rt, "name")) { FontWeight = FontWeights.SemiBold });
                    tx.Inlines.Add(new Run("   " + SStr(rt, "netId")) { FontFamily = new FontFamily("Consolas") });
                    var extra = string.Join(" · ", new[] { SStr(rt, "address"), string.IsNullOrEmpty(SStr(rt, "runtime")) ? null : T("route of ", "Route von ") + SStr(rt, "runtime") }.Where(x => !string.IsNullOrEmpty(x)));
                    if (extra.Length > 0) tx.Inlines.Add(new Run("   " + extra) { Foreground = Brushes.Gray });
                    cb.Content = tx;
                    boxes.Add((cb, rt));
                    sp.Children.Add(cb);
                }
                var all = new TextBlock { Margin = new Thickness(14, 4, 14, 0) };
                all.Inlines.Add(Link(T("Select all", "Alle auswählen"), () => boxes.ForEach(b => b.Box.IsChecked = true)));
                all.Inlines.Add(new Run(" · "));
                all.Inlines.Add(Link(T("Select none", "Keine auswählen"), () => boxes.ForEach(b => b.Box.IsChecked = false)));
                var ro = new RadioButton { Content = T("read only", "nur lesen"), IsChecked = true, Margin = new Thickness(0, 0, 14, 0) };
                var rw = new RadioButton { Content = T("read and write for", "lesen und schreiben für"), VerticalAlignment = VerticalAlignment.Center };
                var dur = new ComboBox { Margin = new Thickness(4, 0, 0, 0), MinWidth = 110, IsEnabled = false };
                foreach (var (k, en, de) in new[] { ("1h", "1 hour", "1 Stunde"), ("4h", "4 hours", "4 Stunden"), ("today", "today", "heute"), ("forever", "for good", "dauerhaft") })
                    dur.Items.Add(new Choice(T(en, de), k));
                dur.SelectedIndex = 0;
                rw.Checked += (s, e) => dur.IsEnabled = true; ro.Checked += (s, e) => dur.IsEnabled = false;
                var may = new WrapPanel { Margin = new Thickness(14, 10, 14, 0) };
                may.Children.Add(new TextBlock { Text = T("The agent may: ", "Der Agent darf: "), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
                foreach (var x in new UIElement[] { ro, rw, dur }) may.Children.Add(x);
                var ok = SetButton(T("Take over", "Übernehmen"), null, true); ok.IsDefault = true; ok.IsEnabled = false;
                var cancel = SetButton(T("Cancel", "Abbrechen"), null); cancel.IsCancel = true; cancel.Margin = new Thickness(0);
                foreach (var b in boxes) { b.Box.Checked += (s, e) => ok.IsEnabled = true; b.Box.Unchecked += (s, e) => ok.IsEnabled = boxes.Any(x => x.Box.IsChecked == true); }
                var bb = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(14, 10, 14, 12) };
                bb.Children.Add(ok); bb.Children.Add(cancel);
                var dp = new DockPanel();
                foreach (var x in new UIElement[] { head, all }) { DockPanel.SetDock(x, Dock.Top); }
                DockPanel.SetDock(bb, Dock.Bottom); DockPanel.SetDock(may, Dock.Bottom);
                dp.Children.Add(head); dp.Children.Add(bb); dp.Children.Add(may); dp.Children.Add(all);
                dp.Children.Add(new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 6, 0, 0) });
                d.Content = dp;
                ok.Click += (s, e) => d.DialogResult = true;
                if (d.ShowDialog() != true) return;
                var chosen = boxes.Where(b => b.Box.IsChecked == true).Select(b => b.Route).ToList();
                var write = rw.IsChecked == true;
                var until = write ? ((Choice)dur.SelectedItem).Value : "forever";
                busy = true; progress.Visibility = Visibility.Visible;
                try
                {
                    foreach (var rt in chosen)
                    {
                        var a = $"targets add {SStr(rt, "netId")} --name \"{(SStr(rt, "name") ?? "").Replace("\"", "")}\" --access {(write ? "write" : "read")} --until {until} --by \"settings window (ADS route)\"";
                        await Task.Run(() => FmtRun(exe, a, null));
                    }
                    await Load();
                    statusLeft.Text = fmtGerman ? $"{chosen.Count} Route{(chosen.Count == 1 ? "" : "n")} übernommen - {(write ? "lesen und schreiben" : "nur lesen")}"
                                                : $"{chosen.Count} route{(chosen.Count == 1 ? "" : "s")} taken over - {(write ? "read and write" : "read only")}";
                }
                catch (Exception ex) { MessageBox.Show(w, Inner(ex), T("TcAgent settings", "TcAgent-Einstellungen"), MessageBoxButton.OK, MessageBoxImage.Error); }
                finally { busy = false; progress.Visibility = Visibility.Collapsed; Changed(); }
            }

            async void SaveTarget(string netId, string name, bool write, string until)
            {
                var args = $"targets add {netId} --name \"{(name ?? "").Replace("\"", "")}\" --access {(write ? "write" : "read")} --until {until} --by \"settings window\"";
                await RunCli(args, T("Released: ", "Freigegeben: ") + (string.IsNullOrEmpty(name) ? netId : name) + " – " + T("takes effect at once", "wirkt sofort"));
            }

            async void DeleteTarget(string netId, string name)
            {
                var label = string.IsNullOrEmpty(name) ? netId : $"{name} ({netId})";
                if (MessageBox.Show(w, fmtGerman ? $"{label} aus der Liste löschen?\n\nDer Agent darf das Ziel danach nur noch lesen." : $"Delete {label} from the list?\n\nThe agent may then only read this target.",
                                    T("Delete target system", "Zielsystem löschen"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                await RunCli($"targets remove {netId}", T("Deleted: ", "Gelöscht: ") + label);
            }

            /// <summary>A change through TcAgent.exe, then everything read again.</summary>
            async Task RunCli(string args, string done)
            {
                busy = true; progress.Visibility = Visibility.Visible;
                try
                {
                    await Task.Run(() => FmtRun(exe, args, null));
                    await Load();
                    statusLeft.Text = done;
                }
                catch (Exception ex) { MessageBox.Show(w, Inner(ex), T("TcAgent settings", "TcAgent-Einstellungen"), MessageBoxButton.OK, MessageBoxImage.Error); }
                finally { busy = false; progress.Visibility = Visibility.Collapsed; Changed(); }
            }

            void Export()
            {
                var dlg = new Microsoft.Win32.SaveFileDialog { FileName = "tcagent-settings.json", Filter = "JSON|*.json" };
                if (dlg.ShowDialog(w) != true) return;
                _ = RunCli($"settings --export \"{dlg.FileName}\"", T("Exported to ", "Exportiert nach ") + dlg.FileName);
            }

            void Import()
            {
                var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "JSON|*.json" };
                if (dlg.ShowDialog(w) != true) return;
                if (MessageBox.Show(w, T("Take over the settings of this file? Values it does not name stay as they are.", "Die Einstellungen dieser Datei übernehmen? Werte, die sie nicht nennt, bleiben, wie sie sind."),
                                    T("Import settings", "Einstellungen importieren"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                _ = RunCli($"settings --import \"{dlg.FileName}\"", T("Imported and read again: ", "Importiert und neu geladen: ") + Path.GetFileName(dlg.FileName));
            }

            // ---- read schema, values and targets
            async Task Load()
            {
                var sTask = Task.Run(() => FmtJson(FmtRun(exe, "settings --json", null)));
                var tTask = Task.Run(() => FmtJson(FmtRun(exe, "targets --json", null)));
                schema = await sTask; targets = await tTask;
                rows.Clear();
                foreach (var d in SList(schema, "settings"))
                    rows.Add(new SettingRow { Def = d, Key = SStr(d, "key"), Original = SStr(d, "saved") ?? "", Value = SStr(d, "saved") ?? "" });
                // the pages, with a badge on target systems for a user mode runtime that is not released
                var keep = current;
                pages.Items.Clear();
                var umOpen = SList(targets, "userModeRuntimes").Count(u => !SList(targets, "targets").Any(t => SStr(t, "netId") == SStr(u, "netId")));
                foreach (var p in SList(schema, "pages"))
                {
                    var id = SStr(p, "id");
                    var dp = new DockPanel();
                    if (id == "targets" && umOpen > 0)
                    {
                        var badge = new Border { CornerRadius = new CornerRadius(8), Background = SetOrange, Padding = new Thickness(6, 0, 6, 0), ToolTip = T("A user mode runtime on this PC is not released", "Eine Usermode-Runtime auf diesem PC ist nicht freigegeben"),
                                                 Child = new TextBlock { Text = umOpen.ToString(), Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, FontSize = 11 } };
                        DockPanel.SetDock(badge, Dock.Right); dp.Children.Add(badge);
                    }
                    dp.Children.Add(new TextBlock { Text = fmtGerman ? SStr(p, "de") : SStr(p, "en") });
                    pages.Items.Add(new ListBoxItem { Content = dp, Tag = id, HorizontalContentAlignment = HorizontalAlignment.Stretch });
                }
                foreach (var id in new[] { "sounds", "voice", "completion" })
                    pages.Items.Add(new ListBoxItem { Content = new TextBlock { Text = ChatPageTitle(id), Margin = new Thickness(0) }, Tag = id, ToolTip = PageText(id) });
                // the formatter keeps its own window (many rules with a live preview)
                pages.Items.Add(new ListBoxItem { Content = new TextBlock { Text = T("Formatter ›", "Formatierer ›"), Margin = new Thickness(0) }, Tag = "formatter", ToolTip = T("Opens the formatter settings", "Öffnet die Formatierer-Einstellungen") });
                current = keep;
                pages.SelectedItem = pages.Items.OfType<ListBoxItem>().FirstOrDefault(i => (string)i.Tag == current) ?? pages.Items[0];
                var outside = rows.Count(r => SStr(r.Def, "from") == "outside");
                if (current != "targets" && !IsChatPage(current))
                    statusRight.Text = fmtGerman ? $"{rows.Count} Einstellungen · {outside} von außen gesetzt" : $"{rows.Count} settings · {outside} set from outside";
                Show();
            }

            pages.SelectionChanged += (s, e) =>
            {
                if (!(pages.SelectedItem is ListBoxItem it)) return;
                var id = (string)it.Tag;
                if (id == "formatter")
                {
                    pages.SelectedItem = pages.Items.OfType<ListBoxItem>().FirstOrDefault(i => (string)i.Tag == current);
                    try { ShowFormatSettings(); } catch (Exception ex) { Log("Formatter settings: " + Inner(ex)); }
                    return;
                }
                if (id == current && content.Content != null) return;
                current = id;
                if (search.Text.Length > 0) search.Text = "";
                if (IsChatPage(current)) statusRight.Text = "";
                else if (current != "targets") statusRight.Text = fmtGerman ? $"{rows.Count} Einstellungen · {rows.Count(r => SStr(r.Def, "from") == "outside")} von außen gesetzt" : $"{rows.Count} settings · {rows.Count(r => SStr(r.Def, "from") == "outside")} set from outside";
                Show();
            };
            search.TextChanged += (s, e) => Show();
            search.KeyDown += (s, e) => { if (e.Key == Key.Escape && search.Text.Length > 0) { search.Text = ""; e.Handled = true; } };

            reload.Click += async (s, e) =>
            {
                if (busy) return;
                if ((AnyChanged() || searchDrafts.Count > 0) && MessageBox.Show(w, T("Reload discards the changes that are not saved. Go on?", "Neu laden verwirft die nicht gespeicherten Änderungen. Weiter?"), T("TcAgent settings", "TcAgent-Einstellungen"),
                                                                 MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                busy = true; reload.IsEnabled = false; progress.Visibility = Visibility.Visible;
                statusLeft.Text = T("Reading the settings again …", "Lese die Einstellungen neu …");
                try
                {
                    ChatControl.Instance?.ReloadChatSettings();
                    searchDrafts.Clear();
                    DropChatPages();                                     // built again from the settings just read
                    content.Content = null;
                    var lines = await ChatControl.ReloadServers();
                    await Load();
                    statusLeft.Text = lines.Count == 0
                        ? T("Read again. No TcAgent server is running - the next question starts one with these settings.", "Neu geladen. Kein TcAgent-Server läuft gerade - die nächste Frage startet einen mit diesen Einstellungen.")
                        : T("Read again - ", "Neu geladen - ") + string.Join(" · ", lines);
                    statusLeft.ToolTip = string.Join("\n", lines);
                }
                catch (Exception ex) { MessageBox.Show(w, Inner(ex), T("TcAgent settings", "TcAgent-Einstellungen"), MessageBoxButton.OK, MessageBoxImage.Error); }
                finally { busy = false; reload.IsEnabled = true; progress.Visibility = Visibility.Collapsed; Changed(); }
            };
            w.PreviewKeyDown += (s, e) => { if (e.Key == Key.F5) { reload.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); e.Handled = true; } };
            undo.Click += (s, e) =>
            {
                foreach (var r in rows) r.Value = r.Original;
                foreach (var id in DirtyChatPages()) chatPages[id].Discard();
                Show(); Changed(); statusLeft.Text = T("Changes discarded", "Änderungen verworfen");
            };
            save.Click += async (s, e) =>
            {
                var changed = rows.Where(r => r.Changed).ToList();
                var dirtyPages = DirtyChatPages();
                if (changed.Count == 0 && dirtyPages.Count == 0) return;
                // the safety settings once more in plain words
                var risky = changed.Where(r => r.Key == "TCAGENT_CONFIRM" && r.Value == "off" || r.Key == "TCAGENT_ACTIVATE_GATE" && r.Value == "0" || r.Key == "TCAGENT_ALLOW_TARGETS" && r.Value.Length > 0
                                                 || r.Key == "TCAGENT_TCPKG_ALLOW_USER_WRITABLE" && r.Value == "1").ToList();
                if (risky.Count > 0 && MessageBox.Show(w, T("You change safety settings:", "Du änderst Sicherheits-Einstellungen:") + "\n\n" + string.Join("\n", risky.Select(r => "• " + Label(r.Def) + ": " + ValueWord(r.Def, r.Value))) +
                                                         "\n\n" + T("The agent then acts with fewer questions. Save?", "Der Agent handelt dann mit weniger Rückfragen. Speichern?"),
                                                         T("TcAgent settings", "TcAgent-Einstellungen"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                // the pages of the chat (Sounds, Voice input) write chat-backends.json themselves; a value that is not valid
                // stops the save and shows its page
                foreach (var id in dirtyPages)
                {
                    var err = chatPages[id].Save();
                    if (err == null) continue;
                    if (current != id) pages.SelectedItem = pages.Items.OfType<ListBoxItem>().FirstOrDefault(i => (string)i.Tag == id);
                    statusLeft.Text = ChatPageTitle(id) + ": " + err;
                    Changed();
                    return;
                }
                if (changed.Count == 0)
                {
                    Changed();
                    statusLeft.Text = T("Saved - ", "Gespeichert - ") + string.Join(", ", dirtyPages.Select(ChatPageTitle));
                    return;
                }
                var args = "settings " + string.Join(" ", changed.Select(r => $"--set \"{r.Key}={r.Value}\""));
                var outsideWins = changed.Where(r => SStr(r.Def, "from") == "outside").ToList();
                await RunCli(args, (fmtGerman ? $"Gespeichert - {changed.Count} Einstellung{(changed.Count == 1 ? "" : "en")}, die laufenden TcAgent-Server lesen neu"
                                              : $"Saved - {changed.Count} setting{(changed.Count == 1 ? "" : "s")}, the running TcAgent servers read them again") +
                                   (outsideWins.Count > 0 ? T(" (set from outside still wins: ", " (von außen gesetzt gewinnt weiter: ") + string.Join(", ", outsideWins.Select(r => Label(r.Def))) + ")" : "") +
                                   (changed.Any(r => SStr(r.Def, "restart") == "True") ? T(" - some need a restart of the AI client", " - manche brauchen einen Neustart des KI-Clients") : ""));
            };
            w.Closing += (s, e) =>
            {
                if ((AnyChanged() || searchDrafts.Count > 0) && MessageBox.Show(w, T("Close without saving the changes?", "Ohne Speichern der Änderungen schließen?"), T("TcAgent settings", "TcAgent-Einstellungen"),
                                                                 MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) e.Cancel = true;
            };
            w.Loaded += async (s, e) =>
            {
                try { await Load(); statusLeft.Text = T("Ready", "Bereit"); }
                catch (Exception ex)
                {
                    FormatMessage(T("TcAgent settings: the settings could not be read.", "TcAgent-Einstellungen: Die Einstellungen konnten nicht gelesen werden.") + "\n\n" + Inner(ex) + "\n\n" +
                                  T("TcAgent 0.54 or newer is needed.", "TcAgent 0.54 oder neuer wird gebraucht."), true);
                    w.Close(); return;
                }
                finally { progress.Visibility = Visibility.Collapsed; }
            };
            w.Closed += (s, e) => DropChatPages();
            w.ShowDialog();
        }
    }
}
