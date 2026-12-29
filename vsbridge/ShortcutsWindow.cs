// TcAgentBridge - "Keyboard shortcuts": every TcAgent function with its key, in one window (TcAgent-internal#618).
//
//   ⌨ at the right end of the last line of the TcAgent Chat (next to Knowledge and Settings)
//   Groups: code editor, inline completion, whole IDE, chat input, @ references, prepared prompts, popups, chat cards and
//   paths, the TcAgent windows.
//   The keys shown are the ones in effect: askHotkey, formatHotkey, conditionHotkey, scopeHotkey and scopeClick from
//   chat-backends.json ("off" = switched off), the hotkey of the inline completion (off while it is switched off) and the
//   key Visual Studio has bound to Tools.TcAgentDictation now.
//   Search (Ctrl+F, Esc clears), double-click or ▶ runs a function that has a command, "Copy as text", Esc closes.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.VisualStudio.PlatformUI;

namespace TcAgentBridge
{
    public sealed partial class BridgePackage
    {
        /// <summary>One line of the overview: the function, its keys (several alternatives with " / "), where the key is changed,
        /// and what runs it from the list (null: only in its place, e.g. a key of the chat input).</summary>
        sealed class ShortcutLine
        {
            public string Group, Function, Keys, Change;
            public bool Off;
            public Action Run;
        }

        Window shortcutsWindow;

        /// <summary>The key set in chat-backends.json under <paramref name="setting"/>, or the default; "off" or empty = switched off.</summary>
        static (string Keys, bool Off) HotkeySetting(string setting, string fallback)
        {
            var v = ChatSetting(setting) as string;
            if (v == null) return (fallback, false);
            v = v.Trim();
            return v.Length == 0 || v.Equals("off", StringComparison.OrdinalIgnoreCase) ? (fallback, true) : (v, false);
        }

        /// <summary>The key Visual Studio has bound to a command now ("Global::Ctrl+Shift+Alt+M" -> "Ctrl+Shift+Alt+M"), several
        /// with " / "; null if none is bound or the command is not known.</summary>
        static string VsBinding(string command)
        {
            try
            {
                var dte = Microsoft.VisualStudio.Shell.Package.GetGlobalService(typeof(EnvDTE.DTE)) as EnvDTE.DTE;
                if (!(dte?.Commands.Item(command, -1)?.Bindings is object[] b) || b.Length == 0) return null;
                var keys = b.OfType<string>().Select(x => { var i = x.IndexOf("::", StringComparison.Ordinal); return i >= 0 ? x.Substring(i + 2) : x; })
                            .Where(x => x.Length > 0).Distinct().ToList();
                return keys.Count == 0 ? null : string.Join(" / ", keys);
            }
            catch { return null; }
        }

        /// <summary>The hotkey of the inline completion as the user reads it: "Alt+OemPeriod" -> "Alt+.".</summary>
        static string CompletionKeyText(string hotkey) => hotkey.Replace("OemPeriod", ".").Replace("Oemcomma", ",");

        /// <summary>Back to the code editor the user came from, then run <paramref name="a"/> there (functions at the cursor).</summary>
        void InEditor(Action a, string name)
        {
            ReturnToEditor();
            ui?.BeginInvoke(new Action(() => { try { a(); } catch (Exception ex) { Log(name + ": " + Inner(ex)); } }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }

        List<ShortcutLine> ShortcutLines()
        {
            var lines = new List<ShortcutLine>();
            string group = null;
            void G(string en, string de) => group = T(en, de);
            void L(string fEn, string fDe, string keys, string change = null, Action run = null, bool off = false) =>
                lines.Add(new ShortcutLine { Group = group, Function = T(fEn, fDe), Keys = keys, Change = change, Run = run, Off = off });
            const string json = "chat-backends.json";

            var ask = HotkeySetting("askHotkey", "Ctrl+Shift+Q");
            var fmt = HotkeySetting("formatHotkey", "Ctrl+Alt+F");
            var cond = HotkeySetting("conditionHotkey", "Ctrl+Alt+B");
            var scope = HotkeySetting("scopeHotkey", "Ctrl+Alt+T");
            var click = HotkeySetting("scopeClick", "Alt");
            var dictate = VsBinding("Tools.TcAgentDictation");

            G("Code editor (TwinCAT)", "Code-Editor (TwinCAT)");
            L("Ask the agent right in the code (inline question)", "Den Agenten direkt im Code fragen (Inline-Frage)", ask.Keys, "\"askHotkey\" in " + json, off: ask.Off);
            L("Format the ST code of the editor", "ST-Code des Editors formatieren", fmt.Keys, "\"formatHotkey\" in " + json,
              () => InEditor(() => FormatFromEditor(), "Format"), fmt.Off);
            L("Condition at the cursor as a logic diagram (Inline-Logic-View)", "Bedingung am Cursor als Logikplan (Inline-Logic-View)", cond.Keys, "\"conditionHotkey\" in " + json,
              () => InEditor(ShowConditionFromEditor, "Condition"), cond.Off);
            L("History of the variable at the cursor (Inline-Scope)", "Verlauf der Variable am Cursor (Inline-Scope)", scope.Keys, "\"scopeHotkey\" in " + json,
              () => InEditor(ShowScopeFromEditor, "Scope"), scope.Off);
            L("Inline-Scope of a variable by mouse", "Inline-Scope einer Variable per Maus", click.Keys + T("+click", "+Klick"), "\"scopeClick\" in " + json + " (Alt, Ctrl+Alt, off)", off: click.Off);
            L("Take back formatting or a rewritten condition", "Formatieren oder umgeformte Bedingung zurücknehmen", "Ctrl+Z");
            L("Format when saving (if \"Format when saving\" is on)", "Beim Speichern formatieren (wenn \"Beim Speichern formatieren\" an ist)", "Ctrl+S / Ctrl+Shift+S",
              T("Formatter settings: editor.format-on-save", "Formatierer-Einstellungen: editor.format-on-save"));

            // inline completion in the ST editor (#587, #611): its own settings file, off by default
            var completion = CompletionSettings.Current;
            var inlineOff = !completion.Enabled;
            var inlinePage = T("Settings > Inline completion", "Einstellungen > Inline-Ergänzung");
            G("Inline completion (ST editor)", "Inline-Ergänzung (ST-Editor)");
            L("Ask for a suggestion, or for another one while one is shown", "Vorschlag anfordern, oder einen anderen, solange einer angezeigt wird", CompletionKeyText(completion.Hotkey), inlinePage, off: inlineOff);
            L("Accept the suggestion", "Vorschlag übernehmen", T("Tab / Click", "Tab / Klick"), off: inlineOff);
            L("Accept only the next word", "Nur das nächste Wort übernehmen", "Ctrl+→", off: inlineOff);
            L("Dismiss the suggestion", "Vorschlag verwerfen", "Esc", off: inlineOff);
            L("Switch the inline completion on or off, change its hotkey", "Inline-Ergänzung ein- oder ausschalten, Taste ändern", inlinePage, null, () => ShowSettings("completion"));

            G("Anywhere in the IDE", "Überall in der IDE");
            L("Dictate into the TcAgent Chat (start / stop)", "In den TcAgent Chat diktieren (Start / Stopp)", dictate ?? T("no key", "keine Taste"),
              T("Tools > Options > Environment > Keyboard: Tools.TcAgentDictation", "Extras > Optionen > Umgebung > Tastatur: Tools.TcAgentDictation"),
              () => { ShowChat(); ChatControl.Instance?.ToggleDictation(); }, dictate == null);
            L("Open the TcAgent Chat", "TcAgent Chat öffnen", T("View > Other Windows > TcAgent Chat", "Ansicht > Weitere Fenster > TcAgent Chat"), null, () => ShowChat());

            G("Chat input", "Chat-Eingabe");
            L("Send", "Senden", "Enter");
            L("Add to the running answer (Claude Code) or to the queue", "In die laufende Antwort einwerfen (Claude Code) oder in die Warteschlange", "Enter");
            L("New line", "Neue Zeile", "Shift+Enter");
            L("Prepared prompts", "Vorbereitete Prompts", "/");
            L("Earlier prompts", "Frühere Prompts", "↑ / ↓");
            L("Stop the answer (while the agent works)", "Antwort stoppen (während der Agent arbeitet)", "Esc");
            L("Back to the code editor", "Zurück zum Code-Editor", "Esc");
            L("Paste files and screenshots as attachments", "Dateien und Screenshots als Anhang einfügen", "Ctrl+V");
            L("Conversations: open / rename / delete", "Unterhaltungen: öffnen / umbenennen / löschen", "Enter / F2 / Del");
            L("Microphone: start / stop, talk while held, cancel", "Mikrofon: Start / Stopp, sprechen solange gedrückt, abbrechen", T("Click / hold / Esc", "Klick / gedrückt halten / Esc"));
            L("Microphone list and voice input settings", "Mikrofonliste und Einstellungen der Spracheingabe", T("Right click on the microphone", "Rechtsklick auf das Mikrofon"));

            G("@ references in the chat input", "@-Erwähnungen in der Chat-Eingabe");
            L("Mention an element of the Solution Explorer: click it there or type its name", "Element des Projektmappen-Explorers erwähnen: dort anklicken oder Namen tippen", "@");
            L("List: choose / insert / close", "Liste: auswählen / einfügen / schließen", "↑ ↓ / Enter / Tab / Esc");
            L("@Name: show in the Solution Explorer / open in the editor", "@Name: im Projektmappen-Explorer zeigen / im Editor öffnen", T("Click / Ctrl+click", "Klick / Ctrl+Klick"));
            L("@Name: copy the raw path, remove", "@Name: Rohpfad kopieren, entfernen", T("Right click", "Rechtsklick"));
            L("@Name: remove the whole name", "@Name: ganzen Namen entfernen", "Backspace / Del");

            G("Prepared prompts (list after /)", "Vorbereitete Prompts (Liste nach /)");
            L("Choose", "Auswählen", "↑ / ↓");
            L("Insert into the input", "In die Eingabe übernehmen", "Enter / Tab");
            L("Insert and send", "Übernehmen und senden", "Ctrl+Enter");
            L("Close the list", "Liste schließen", "Esc");

            G("Inline question, popups and cards", "Inline-Frage, Popups und Karten");
            L("Inline question: send / new line / cancel", "Inline-Frage: senden / neue Zeile / abbrechen", "Enter / Shift+Enter / Esc");
            L("Close the Inline-Logic-View, the Inline-Scope or the condition window", "Inline-Logic-View, Inline-Scope oder Bedingungsfenster schließen", "Esc");
            L("Confirmation card in the chat: answer No", "Bestätigungskarte im Chat: mit Nein antworten", "Esc");

            G("Paths in the chat", "Pfade im Chat");
            L("Tree path: show in the Solution Explorer / open in the editor", "Baumpfad: im Projektmappen-Explorer zeigen / im Editor öffnen", T("Click / Ctrl+click", "Klick / Ctrl+Klick"));
            L("Tree path: copy the raw path (^)", "Baumpfad: Rohpfad (^) kopieren", T("Ctrl+C / right click", "Ctrl+C / Rechtsklick"));
            L("Tree path: move between the segments, activate", "Baumpfad: zwischen den Abschnitten wechseln, aktivieren", "Tab / ← → / Enter / Space");
            L("File path: show in Explorer / open / copy", "Dateipfad: im Explorer zeigen / öffnen / kopieren", T("Click / Ctrl+click / right click", "Klick / Ctrl+Klick / Rechtsklick"));

            G("TcAgent windows", "TcAgent-Fenster");
            L("Knowledge: search / refresh", "Knowledge: suchen / aktualisieren", "Ctrl+F / F5", null, () => ShowKnowledge(true));
            L("Knowledge: open / delete / rename (Files) / copy path", "Knowledge: öffnen / löschen / umbenennen (Dateien) / Pfad kopieren", "Enter / Del / F2 / Ctrl+C");
            L("Knowledge, Modules: switch on or off", "Knowledge, Module: ein- oder ausschalten", "Space");
            L("Search boxes: clear", "Suchfelder: leeren", "Esc");
            L("TcUnit Tests: search / refresh", "TcUnit Tests: suchen / aktualisieren", "Ctrl+F / F5", null, () => ShowTcUnit(true));
            L("TcUnit Tests: tick a test / open it", "TcUnit Tests: Test anhaken / öffnen", "Space / Enter");
            L("Settings: search / reload", "Einstellungen: suchen / neu laden", "Ctrl+F / F5", null, () => ShowSettings());
            L("Formatter settings: search", "Formatierer-Einstellungen: suchen", "Ctrl+F", null, ShowFormatSettings);
            L("Keyboard shortcuts (this window): search / close", "Tastenkürzel (dieses Fenster): suchen / schließen", "Ctrl+F / Esc");
            return lines;
        }

        /// <summary>The keys as the user reads them: German names of the modifier keys when TcAgent speaks German.</summary>
        static string KeyText(string keys) =>
            !fmtGerman ? keys : keys.Replace("Ctrl", "Strg").Replace("Shift", "Umschalt").Replace("Space", "Leertaste").Replace("Del", "Entf").Replace("Enter", "Eingabe");

        /// <summary>The keys as small key caps: "Ctrl+Shift+Q / Esc" -> [Ctrl]+[Shift]+[Q] / [Esc]; words between keys stay text.</summary>
        static FrameworkElement KeyCaps(string keys, bool off)
        {
            var p = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            foreach (var (alt, i) in keys.Split(new[] { " / " }, StringSplitOptions.None).Select((a, i) => (a, i)))
            {
                if (i > 0) p.Children.Add(new TextBlock { Text = " / ", Opacity = 0.6, VerticalAlignment = VerticalAlignment.Center });
                var parts = alt.Length > 1 ? alt.Split('+') : new[] { alt };
                // a menu path or a sentence ("Right click on the microphone") is text, not a key
                if (alt.Contains(">") || (parts.Length == 1 && alt.Trim().Contains(' ')))
                {
                    p.Children.Add(new TextBlock { Text = KeyText(alt), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
                    continue;
                }
                for (int k = 0; k < parts.Length; k++)
                {
                    if (k > 0) p.Children.Add(new TextBlock { Text = "+", Opacity = 0.6, Margin = new Thickness(2, 0, 2, 0), VerticalAlignment = VerticalAlignment.Center });
                    var t = parts[k].Trim();
                    if (t.Length == 0) t = "+";
                    // a mouse action ("click", "Klick", "hold", "gedrückt halten") or a word ("no key") is text, not a key
                    var lw = t.ToLowerInvariant();
                    if (char.IsLower(t[0]) || lw.Contains("click") || lw.Contains("klick") || lw.Contains("hold") || lw.Contains("halten")) { p.Children.Add(new TextBlock { Text = KeyText(t), VerticalAlignment = VerticalAlignment.Center }); continue; }
                    var cap = new Border
                    {
                        BorderThickness = new Thickness(1, 1, 1, 2), CornerRadius = new CornerRadius(3), Padding = new Thickness(5, 0, 5, 1), Margin = new Thickness(0, 1, 0, 1),
                        Child = new TextBlock { Text = KeyText(t), FontFamily = new FontFamily("Segoe UI"), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center }
                    };
                    cap.SetResourceReference(Border.BorderBrushProperty, EnvironmentColors.ToolWindowBorderBrushKey);
                    p.Children.Add(cap);
                }
            }
            if (off) { p.Opacity = 0.45; p.Children.Add(new TextBlock { Text = "  " + T("(off)", "(aus)"), FontStyle = FontStyles.Italic, VerticalAlignment = VerticalAlignment.Center }); }
            return p;
        }

        /// <summary>The window "Keyboard shortcuts" (⌨ in the chat): one at a time, a second click brings it to the front.</summary>
        internal void ShowShortcuts()
        {
            if (shortcutsWindow != null) { shortcutsWindow.Activate(); return; }
            fmtGerman = UiGerman();
            var lines = ShortcutLines();
            var w = SetWindow(T("TcAgent keyboard shortcuts", "TcAgent-Tastenkürzel"), 820, 680, null);
            w.MinWidth = 560; w.MinHeight = 360;
            shortcutsWindow = w;
            w.Closed += (s, e) => shortcutsWindow = null;

            var search = new TextBox { Padding = new Thickness(3, 2, 3, 2), ToolTip = T("Search function or key (Ctrl+F, Esc clears)", "Funktion oder Taste suchen (Strg+F, Esc leert)") };
            var hint = new TextBlock { Text = T("Search function or key (Ctrl+F)", "Funktion oder Taste suchen (Strg+F)"), Opacity = 0.55, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            var sg = new Grid { Margin = new Thickness(12, 10, 12, 6) }; sg.Children.Add(search); sg.Children.Add(hint);
            search.TextChanged += (s, e) => hint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

            var list = new StackPanel { Margin = new Thickness(12, 0, 12, 8) };
            var scroller = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list };
            var empty = new TextBlock { Text = T("Nothing found.", "Nichts gefunden."), Opacity = 0.6, Margin = new Thickness(12, 6, 12, 6), Visibility = Visibility.Collapsed };
            var rowBrush = new SolidColorBrush(Color.FromArgb(0x18, 0x80, 0x80, 0x80)); rowBrush.Freeze();

            void Fill()
            {
                list.Children.Clear();
                var words = search.Text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                bool Match(ShortcutLine l)
                {
                    var hay = l.Group + " " + l.Function + " " + l.Keys + " " + KeyText(l.Keys) + " " + l.Change;
                    return words.All(x => hay.IndexOf(x, StringComparison.OrdinalIgnoreCase) >= 0);
                }
                var shown = lines.Where(Match).ToList();
                foreach (var g in shown.GroupBy(l => l.Group))
                {
                    var head = new TextBlock { Text = g.Key, FontWeight = FontWeights.SemiBold, FontSize = 13.5, Margin = new Thickness(0, list.Children.Count == 0 ? 2 : 14, 0, 4) };
                    list.Children.Add(head);
                    foreach (var l in g)
                    {
                        var row = new Grid { Margin = new Thickness(0, 0, 0, 1), Background = Brushes.Transparent, MinHeight = 26 };
                        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) });
                        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
                        var fn = new TextBlock { Text = l.Function, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 3, 10, 3) };
                        if (l.Off) fn.Opacity = 0.55;
                        var keys = KeyCaps(l.Keys, l.Off); keys.Margin = new Thickness(0, 2, 6, 2);
                        Grid.SetColumn(keys, 1);
                        row.Children.Add(fn); row.Children.Add(keys);
                        var tip = l.Function + "\n" + KeyText(l.Keys) + (l.Off ? "  " + T("(switched off)", "(ausgeschaltet)") : "");
                        if (l.Change != null) tip += "\n" + T("Change: ", "Ändern: ") + l.Change;
                        if (l.Run != null)
                        {
                            var run = new Button { Content = new TextBlock { Text = "\uE768", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 11 }, Template = TcUnitControl.FlatButton,
                                                   Focusable = false, Padding = new Thickness(5, 2, 5, 2), VerticalAlignment = VerticalAlignment.Center,
                                                   ToolTip = T("Run (double-click on the line does the same)", "Ausführen (Doppelklick auf die Zeile ebenso)") };
                            run.SetResourceReference(Control.ForegroundProperty, ThemedDialogColors.WindowPanelTextBrushKey);
                            var a = l.Run;
                            void Go() { try { a(); } catch (Exception ex) { Log("Shortcuts: " + Inner(ex)); } }
                            run.Click += (s, e) => Go();
                            row.MouseLeftButtonDown += (s, e) => { if (e.ClickCount == 2) { e.Handled = true; Go(); } };
                            Grid.SetColumn(run, 2);
                            row.Children.Add(run);
                            tip += "\n" + T("Double-click or ▶ runs it.", "Doppelklick oder ▶ führt es aus.");
                        }
                        row.ToolTip = tip;
                        row.MouseEnter += (s, e) => row.Background = rowBrush;
                        row.MouseLeave += (s, e) => row.Background = Brushes.Transparent;
                        list.Children.Add(row);
                    }
                }
                empty.Visibility = shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            }
            search.TextChanged += (s, e) => Fill();
            Fill();

            // ---- bottom: note, Copy as text, Close
            var note = new TextBlock { Opacity = 0.7, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
                                       Text = T("The keys shown are the ones in effect now. Hover a line to see where its key is changed.",
                                                "Gezeigt sind die Tasten, die jetzt gelten. Fahre über eine Zeile, um zu sehen, wo ihre Taste geändert wird.") };
            var copy = SetButton(T("Copy as text", "Als Text kopieren"), T("All shortcuts as plain text into the clipboard", "Alle Tastenkürzel als Text in die Zwischenablage"));
            var close = SetButton(T("Close", "Schließen"), "Esc", true); close.IsCancel = true; close.Margin = new Thickness(0);
            copy.Click += (s, e) =>
            {
                var sb = new StringBuilder(T("TcAgent keyboard shortcuts", "TcAgent-Tastenkürzel")).AppendLine();
                foreach (var g in lines.GroupBy(l => l.Group))
                {
                    sb.AppendLine().AppendLine(g.Key);
                    foreach (var l in g) sb.AppendLine("  " + KeyText(l.Keys) + (l.Off ? " " + T("(off)", "(aus)") : "") + "\t" + l.Function + (l.Change != null ? "  [" + l.Change + "]" : ""));
                }
                try { Clipboard.SetText(sb.ToString()); copy.Content = "✓ " + T("Copied", "Kopiert"); } catch (Exception ex) { Log("Shortcuts copy: " + ex.Message); }
            };
            close.Click += (s, e) => w.Close();
            var bar = new DockPanel { Margin = new Thickness(12, 8, 12, 8) };
            foreach (var x in new UIElement[] { close, copy }) { DockPanel.SetDock(x, Dock.Right); bar.Children.Add(x); }
            bar.Children.Add(note);
            var barLine = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Child = bar };
            barLine.SetResourceReference(Border.BorderBrushProperty, EnvironmentColors.ToolWindowBorderBrushKey);

            var root = new DockPanel();
            DockPanel.SetDock(sg, Dock.Top); root.Children.Add(sg);
            DockPanel.SetDock(barLine, Dock.Bottom); root.Children.Add(barLine);
            DockPanel.SetDock(empty, Dock.Top); root.Children.Add(empty);
            root.Children.Add(scroller);
            w.Content = root;
            w.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { search.Focus(); search.SelectAll(); e.Handled = true; }
                else if (e.Key == Key.Escape && search.IsKeyboardFocused && search.Text.Length > 0) { search.Clear(); e.Handled = true; }
            };
            w.Loaded += (s, e) => search.Focus();
            w.Show();
        }
    }
}
