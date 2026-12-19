// TcAgent settings > Inline completion (TcAgent-internal#587, #611): AI suggestions while typing in the ST editor, built
// like the page Voice input (ChatVoiceDialog.cs): off by default; either the built-in model server (llama.cpp's
// llama-server and a code model, installed when switched on - nothing of it ships in the VSIX - "Uninstall" deletes both)
// or an own OpenAI-compatible server, local or in the network. Writes inline-completion.json (CompletionHost.cs) on Save.
// completion.json of the company/team can lock the switch, forbid the own server or name the offline folder.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace TcAgentBridge
{
    public sealed partial class BridgePackage
    {
        internal SettingsPage CompletionSettingsPage(Window owner)
        {
            var page = new SettingsPage();
            var german = UiText.UiLanguage(ChatSounds.Language) == "de";
            string T(string en, string de) => german ? de : en;
            CompletionSettings saved = null;
            Func<CompletionSettings> current = null;
            Func<bool> locked = () => false;
            Action stop = null;
            var builds = 0;
            string Signature(CompletionSettings c, bool lockedNow) => string.Join("\u0001", lockedNow ? "" : c.Enabled.ToString(), c.Engine, c.Model, c.Gpu, c.KeepLoadedMinutes,
                                                                                    c.ApiUrl, c.ApiModel, c.ApiKeyVar, c.Trigger, c.PauseMs, c.Hotkey, c.Buttons, c.ButtonsFromLines, c.ProjectTypes, c.Layout, c.Look);

            void Build()
            {
                var v = CompletionSettings.Current.Clone();
                var build = ++builds;
                var body = new StackPanel { Margin = new Thickness(14, 10, 14, 6) };
                void Heading(string text) => body.Children.Add(new TextBlock { Text = text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 4) });
                TextBlock Hint(string text) => new TextBlock { Text = text, Opacity = 0.7, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
                FrameworkElement Labeled(string label, FrameworkElement editor)
                {
                    var g = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                    var l = new TextBlock { Text = label, Width = 150, VerticalAlignment = VerticalAlignment.Center };
                    DockPanel.SetDock(l, Dock.Left);
                    g.Children.Add(l); g.Children.Add(editor);
                    return g;
                }
                Hyperlink Link(string text, Action click) { var h = new Hyperlink(new Run(text)); h.Click += (s, e) => click(); return h; }

                // ------------------------------------------------------------ on/off
                var enabled = new CheckBox { Content = T("Suggest code while typing in the ST editor", "Beim Tippen im ST-Editor Code vorschlagen"), IsChecked = v.Enabled, FontWeight = FontWeights.SemiBold };
                body.Children.Add(enabled);
                var lockedHint = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0), Visibility = Visibility.Collapsed };
                body.Children.Add(lockedHint);
                body.Children.Add(Hint(T("A small code model suggests how the line or block goes on. Tab or a click takes the suggestion, Esc or typing on drops it.",
                                         "Ein kleines Code-Modell schlägt vor, wie die Zeile oder der Block weitergeht. Tab oder ein Klick übernimmt den Vorschlag, Esc oder Weitertippen verwirft ihn.")));

                // ------------------------------------------------------------ engine
                Heading(T("Model", "Modell"));
                var rbBuiltin = new RadioButton { Content = T("Built-in (on this PC, offline)", "Integriert (auf diesem PC, offline)"), GroupName = "cengine", IsChecked = !v.UsesApi, Margin = new Thickness(0, 2, 0, 2) };
                var rbApi = new RadioButton { Content = T("Own server (OpenAI-compatible, local or in the network)", "Eigener Server (OpenAI-kompatibel, lokal oder im Netz)"), GroupName = "cengine", IsChecked = v.UsesApi, Margin = new Thickness(0, 2, 0, 2) };
                body.Children.Add(rbBuiltin);

                var builtinPanel = new StackPanel { Margin = new Thickness(20, 2, 0, 6) };
                var serverText = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) };
                var modelBox = new ComboBox { MinWidth = 300 };
                var ownFile = new TextBox { Padding = new Thickness(2) };
                var browse = new Button { Content = T("Browse …", "Durchsuchen …"), Padding = new Thickness(8, 1, 8, 1), Margin = new Thickness(6, 0, 0, 0) };
                var ownRow = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
                DockPanel.SetDock(browse, Dock.Right); ownRow.Children.Add(browse); ownRow.Children.Add(ownFile);
                var gpuOn = new CheckBox { Content = T("Use the graphics card (much faster; the CPU when there is none)", "Grafikkarte nutzen (viel schneller; ohne Grafikkarte die CPU)"), IsChecked = v.Gpu, Margin = new Thickness(0, 4, 0, 2) };
                var keepBox = new TextBox { Text = v.KeepLoadedMinutes.ToString(CultureInfo.InvariantCulture), Width = 44, Margin = new Thickness(6, 0, 6, 0), HorizontalContentAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                var keepRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2),
                                               ToolTip = T("After that time without a suggestion the model server ends and frees the memory; the next suggestion starts it again (1-5 s). 0 = as long as the IDE runs.",
                                                           "Nach dieser Zeit ohne Vorschlag endet der Modell-Server und gibt den Speicher frei; der nächste Vorschlag startet ihn wieder (1-5 s). 0 = solange die IDE läuft.") };
                keepRow.Children.Add(new TextBlock { Text = T("Keep the model loaded for", "Modell geladen lassen für"), VerticalAlignment = VerticalAlignment.Center });
                keepRow.Children.Add(keepBox);
                keepRow.Children.Add(new TextBlock { Text = T("minutes after the last suggestion", "Minuten nach dem letzten Vorschlag"), VerticalAlignment = VerticalAlignment.Center });
                var install = new Button { Content = T("Install", "Installieren"), Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(0, 0, 8, 0) };
                var uninstall = new Button { Content = T("Uninstall", "Deinstallieren"), Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(0, 0, 8, 0),
                                             ToolTip = T("Deletes the model server and all models of inline completion", "Löscht den Modell-Server und alle Modelle der Inline-Ergänzung") };
                var progress = new ProgressBar { Height = 6, Width = 220, Minimum = 0, Maximum = 100, Margin = new Thickness(0, 0, 8, 0), Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center };
                var installText = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Opacity = 0.8, TextWrapping = TextWrapping.Wrap };
                var dlRow = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
                dlRow.Children.Add(install); dlRow.Children.Add(uninstall); dlRow.Children.Add(progress); dlRow.Children.Add(installText);
                var links = new TextBlock { Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap };
                var fromLink = Link(T("Install from a folder …", "Aus einem Ordner installieren …"), () => { });
                links.Inlines.Add(Link(T("Open the folder", "Ordner öffnen"), () => { try { Directory.CreateDirectory(CompletionHost.Root); Process.Start("explorer.exe", "\"" + CompletionHost.Root + "\""); } catch { } }));
                links.Inlines.Add(new Run("   ·   "));
                links.Inlines.Add(fromLink);
                builtinPanel.Children.Add(serverText);
                builtinPanel.Children.Add(Labeled(T("Code model", "Code-Modell"), modelBox));
                builtinPanel.Children.Add(ownRow);
                builtinPanel.Children.Add(gpuOn);
                builtinPanel.Children.Add(keepRow);
                builtinPanel.Children.Add(dlRow);
                builtinPanel.Children.Add(Hint(T("llama.cpp (MIT) and Qwen2.5-Coder (Apache-2.0) are downloaded from github.com and huggingface.co and checked against fixed checksums. Nothing leaves this PC while you type.",
                                                 "llama.cpp (MIT) und Qwen2.5-Coder (Apache-2.0) werden von github.com und huggingface.co geladen und gegen feste Prüfsummen geprüft. Beim Tippen verlässt nichts diesen PC.")));
                builtinPanel.Children.Add(links);
                body.Children.Add(builtinPanel);

                body.Children.Add(rbApi);
                var apiPanel = new StackPanel { Margin = new Thickness(20, 2, 0, 6) };
                var apiUrl = new TextBox { Text = v.ApiUrl, Padding = new Thickness(2) };
                var apiModel = new TextBox { Text = v.ApiModel, Padding = new Thickness(2) };
                var apiKey = new TextBox { Text = v.ApiKeyVar, Padding = new Thickness(2) };
                apiPanel.Children.Add(Labeled(T("Address", "Adresse"), apiUrl));
                apiPanel.Children.Add(Labeled(T("Model name", "Modellname"), apiModel));
                apiPanel.Children.Add(Labeled(T("Key: variable name", "Schlüssel: Variablenname"), apiKey));
                apiPanel.Children.Add(Hint(T("e.g. http://127.0.0.1:1234 (LM Studio), http://127.0.0.1:8080 (llama-server) or a server in the network. It needs /v1/completions with prompt and suffix (fill in the middle) - a code model, not a chat model. The key stays in the named Windows environment variable.",
                                             "z. B. http://127.0.0.1:1234 (LM Studio), http://127.0.0.1:8080 (llama-server) oder ein Server im Netz. Er braucht /v1/completions mit prompt und suffix (Lückenfüllen) - ein Code-Modell, kein Chat-Modell. Der Schlüssel bleibt in der genannten Windows-Umgebungsvariable.")));
                body.Children.Add(apiPanel);

                // ------------------------------------------------------------ when
                Heading(T("When", "Wann"));
                var rbAuto = new RadioButton { Content = T("After a short typing pause", "Nach einer kurzen Tipp-Pause"), GroupName = "ctrigger", IsChecked = v.Trigger != "hotkey", Margin = new Thickness(0, 2, 0, 2) };
                var rbKey = new RadioButton { Content = T("Only on the hotkey", "Nur auf Tastenkürzel"), GroupName = "ctrigger", IsChecked = v.Trigger == "hotkey", Margin = new Thickness(0, 2, 0, 2) };
                var pauseBox = new TextBox { Text = v.PauseMs.ToString(CultureInfo.InvariantCulture), Width = 50, Margin = new Thickness(6, 0, 6, 0), HorizontalContentAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                var pauseRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 0, 0, 2) };
                pauseRow.Children.Add(new TextBlock { Text = T("Pause", "Pause"), VerticalAlignment = VerticalAlignment.Center });
                pauseRow.Children.Add(pauseBox);
                pauseRow.Children.Add(new TextBlock { Text = "ms", VerticalAlignment = VerticalAlignment.Center });
                var hotkeyBox = new TextBox { Text = v.Hotkey, Padding = new Thickness(2), Width = 160, HorizontalAlignment = HorizontalAlignment.Left };
                body.Children.Add(rbAuto); body.Children.Add(pauseRow); body.Children.Add(rbKey);
                body.Children.Add(Labeled(T("Hotkey", "Tastenkürzel"), hotkeyBox));
                body.Children.Add(Hint(T("The hotkey (default Alt+OemPeriod = Alt+.) asks for a suggestion at once, and for another one while a suggestion is shown.",
                                         "Das Tastenkürzel (Standard Alt+OemPeriod = Alt+.) fragt sofort nach einem Vorschlag, und nach einem anderen, solange einer angezeigt wird.")));

                // ------------------------------------------------------------ context
                Heading(T("Context", "Kontext"));
                var typesOn = new CheckBox { Content = T("Give the model the project's types (structures, function block interfaces, enums, global variables)", "Dem Modell die Typen des Projekts mitgeben (Strukturen, FB-Schnittstellen, Enums, globale Variablen)"), IsChecked = v.ProjectTypes, Margin = new Thickness(0, 2, 0, 2) };
                body.Children.Add(typesOn);
                body.Children.Add(Hint(T("Only the types the object at the cursor uses, with their sub-structures, from the saved object files of the PLC project. A suggestion with a member its type does not have is dropped. Library types are not included yet.",
                                         "Nur die Typen, die das Objekt am Cursor benutzt, mit ihren Unterstrukturen, aus den gespeicherten Objektdateien des SPS-Projekts. Ein Vorschlag mit einem Element, das es im Typ nicht gibt, wird verworfen. Typen aus Bibliotheken sind noch nicht dabei.")));

                // ------------------------------------------------------------ display
                Heading(T("Display", "Anzeige"));
                var rbCaret = new RadioButton { Content = T("At the cursor - longer blocks in a box right of the code when code is below", "Am Cursor - längere Blöcke in einem Kasten rechts neben dem Code, wenn darunter Code steht"), GroupName = "clayout", IsChecked = v.Layout != "column", Margin = new Thickness(0, 2, 0, 2) };
                var rbColumn = new RadioButton { Content = T("Always in a column right of the code, like a second table column", "Immer in einer Spalte rechts neben dem Code, wie eine zweite Tabellenspalte"), GroupName = "clayout", IsChecked = v.Layout == "column", Margin = new Thickness(0, 2, 0, 6) };
                body.Children.Add(rbCaret); body.Children.Add(rbColumn);
                var lookBox = new ComboBox { Width = 320, HorizontalAlignment = HorizontalAlignment.Left };
                foreach (var (tag, en, de) in new[] { ("syntax", "Green background, the editor's syntax colours", "Grüner Hintergrund, Syntaxfarben des Editors"),
                                                       ("green", "Green, one colour", "Grün, einfarbig"),
                                                       ("grey", "Grey, like VS Code", "Grau, wie in VS Code") })
                {
                    var item = new ComboBoxItem { Content = T(en, de), Tag = tag };
                    lookBox.Items.Add(item);
                    if (tag == v.Look) lookBox.SelectedItem = item;
                }
                body.Children.Add(Labeled(T("Look", "Aussehen"), lookBox));
                var buttonsOn = new CheckBox { Content = T("Buttons beside longer suggestions (accept, another, dismiss)", "Buttons neben längeren Vorschlägen (übernehmen, anderer, verwerfen)"), IsChecked = v.Buttons, Margin = new Thickness(0, 2, 0, 2) };
                var fromBox = new TextBox { Text = v.ButtonsFromLines.ToString(CultureInfo.InvariantCulture), Width = 40, Margin = new Thickness(6, 0, 6, 0), HorizontalContentAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                var fromRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 0, 0, 2) };
                fromRow.Children.Add(new TextBlock { Text = T("from", "ab"), VerticalAlignment = VerticalAlignment.Center });
                fromRow.Children.Add(fromBox);
                fromRow.Children.Add(new TextBlock { Text = T("lines", "Zeilen"), VerticalAlignment = VerticalAlignment.Center });
                buttonsOn.Checked += (s, e) => fromBox.IsEnabled = true; buttonsOn.Unchecked += (s, e) => fromBox.IsEnabled = false; fromBox.IsEnabled = v.Buttons;
                body.Children.Add(buttonsOn); body.Children.Add(fromRow);
                body.Children.Add(Hint(T("A suggestion with buttons is always shown in a box, with the buttons at a fixed place left of it. Without buttons: Tab or a click accepts, Esc dismisses, the hotkey asks for another one.",
                                         "Ein Vorschlag mit Buttons steht immer in einem Kasten, die Buttons fest links davon. Ohne Buttons: Tab oder Klick übernimmt, Esc verwirft, das Tastenkürzel holt einen anderen.")));

                // ------------------------------------------------------------ status of TcAgent.exe complete
                var st = new CompletionHost.Status();
                const string OwnTag = "*own";
                void FillModels(string select)
                {
                    modelBox.Items.Clear();
                    var list = st.Models.Count > 0 ? st.Models : new List<CompletionHost.ModelInfo> { new CompletionHost.ModelInfo { Name = CompletionSettings.DefaultModel } };
                    foreach (var m in list)
                        modelBox.Items.Add(new ComboBoxItem
                        {
                            Tag = m.Name,
                            Content = m.SizeMb == 0 ? m.Name : $"{m.Name} · {m.SizeMb:N0} MB · {(german ? m.De : m.En)}" + (m.Installed ? "  ✓ " + T("installed", "installiert") : ""),
                        });
                    modelBox.Items.Add(new ComboBoxItem { Tag = OwnTag, Content = T("Own model file (.gguf) …", "Eigene Modelldatei (.gguf) …") });
                    var known = list.Any(m => string.Equals(m.Name, select, StringComparison.OrdinalIgnoreCase));
                    modelBox.SelectedItem = modelBox.Items.Cast<ComboBoxItem>().FirstOrDefault(i => known ? string.Equals(i.Tag as string, select, StringComparison.OrdinalIgnoreCase) : (string)i.Tag == OwnTag);
                    if (!known) ownFile.Text = select;
                }
                CompletionHost.ModelInfo Chosen() => st.Models.FirstOrDefault(m => modelBox.SelectedItem is ComboBoxItem i && string.Equals(i.Tag as string, m.Name, StringComparison.OrdinalIgnoreCase));
                bool Own() => modelBox.SelectedItem is ComboBoxItem i && (string)i.Tag == OwnTag;
                Process running = null;
                bool Busy() => running != null;
                void UpdateRow()
                {
                    ownRow.Visibility = Own() ? Visibility.Visible : Visibility.Collapsed;
                    var m = Chosen();
                    var needServer = st.Read && !st.ServerInstalled;
                    var needModel = m != null && !m.Installed;
                    serverText.Text = !st.Read ? T("TcAgent.exe could not be asked what is installed (TcAgent.exe too old?).", "TcAgent.exe konnte nicht gefragt werden, was installiert ist (TcAgent.exe zu alt?).")
                                    : st.ServerInstalled ? T("Model server installed.", "Modell-Server installiert.")
                                    : T($"The model server is not installed yet ({st.ServerMb} MB).", $"Der Modell-Server ist noch nicht installiert ({st.ServerMb} MB).");
                    install.Visibility = needServer || needModel || Busy() ? Visibility.Visible : Visibility.Collapsed;
                    if (!Busy())
                    {
                        install.Content = T("Install", "Installieren");
                        var mb = (needServer ? st.ServerMb : 0) + (needModel ? m.SizeMb : 0);
                        installText.Text = needServer || needModel ? T($"{mb:N0} MB to download", $"{mb:N0} MB zum Herunterladen")
                                         : Own() && ownFile.Text.Trim().Length > 0 && !File.Exists(ownFile.Text.Trim()) ? T("The file does not exist.", "Die Datei gibt es nicht.") : "";
                    }
                    uninstall.Visibility = (st.ServerInstalled || st.Models.Any(x => x.Installed)) && !Busy() ? Visibility.Visible : Visibility.Collapsed;
                    fromLink.IsEnabled = !Busy() && st.PolicyEnabled != false;
                }
                modelBox.SelectionChanged += (s, e) => UpdateRow();
                ownFile.TextChanged += (s, e) => UpdateRow();
                browse.Click += (s, e) =>
                {
                    var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "GGUF (*.gguf)|*.gguf|*.*|*.*" };
                    if (dlg.ShowDialog(owner) == true) ownFile.Text = dlg.FileName;
                };
                void ApplyPolicy()
                {
                    if (st.PolicyEnabled != null)
                    {
                        enabled.IsChecked = st.PolicyEnabled; enabled.IsEnabled = false;
                        lockedHint.Text = st.PolicyEnabled == true ? T($"Switched on by the {st.EnabledBy} (completion.json).", $"Eingeschaltet durch die Vorgabe der Ebene {st.EnabledBy} (completion.json).")
                                                                   : T($"Switched off by the {st.EnabledBy} (completion.json).", $"Ausgeschaltet durch die Vorgabe der Ebene {st.EnabledBy} (completion.json).");
                        lockedHint.Visibility = Visibility.Visible;
                    }
                    if (st.PolicyApi == false)
                    {
                        rbApi.IsEnabled = false;
                        rbApi.Content = T("Own server – not allowed by the ", "Eigener Server – nicht erlaubt durch die Ebene ") + st.ApiBy;
                        if (rbApi.IsChecked == true) rbBuiltin.IsChecked = true;
                    }
                }
                void Reload(string select)
                {
                    Task.Run(() => CompletionHost.LoadStatus()).ContinueWith(t =>
                    {
                        if (build != builds) return;
                        var wasDirty = page.Dirty();
                        st = t.Result;
                        FillModels(Own() ? ownFile.Text.Trim() : (Chosen()?.Name ?? select)); ApplyPolicy(); UpdateRow();
                        if (!wasDirty && current != null) saved = current();
                        page.Changed?.Invoke();
                    }, TaskScheduler.FromCurrentSynchronizationContext());
                }
                FillModels(v.Model);
                Reload(v.Model);

                async Task<string> RunStep(string arguments, string label)
                {
                    var exe = TcUnitControl.TcAgentExe();
                    if (exe == null) return T("TcAgent.exe was not found.", "TcAgent.exe wurde nicht gefunden.");
                    var psi = new ProcessStartInfo(exe, arguments) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = System.Text.Encoding.UTF8 };
                    ChatProxy.Apply(psi);
                    progress.Value = 0; progress.Visibility = Visibility.Visible;
                    installText.Text = label;
                    string error = null; var ok = false;
                    try
                    {
                        running = Process.Start(psi);
                        var p = running;
                        UpdateRow();
                        install.Content = T("Cancel", "Abbrechen");
                        await Task.Run(() =>
                        {
                            string line;
                            while ((line = p.StandardOutput.ReadLine()) != null)
                            {
                                Dictionary<string, object> js;
                                try { js = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(line); } catch { continue; }
                                if (js == null) continue;
                                if (js.TryGetValue("progress", out var pr)) { var val = Convert.ToDouble(pr, CultureInfo.InvariantCulture); progress.Dispatcher.BeginInvoke(new Action(() => progress.Value = val)); }
                                if (js.TryGetValue("error", out var er)) error = Convert.ToString(er);
                                if (js.ContainsKey("file") || js.ContainsKey("installed")) ok = true;
                            }
                            p.WaitForExit();
                        });
                    }
                    catch (Exception ex) { error = ex.Message; }
                    running = null;
                    progress.Visibility = Visibility.Collapsed;
                    return ok ? null : error ?? T("Cancelled.", "Abgebrochen.");
                }

                var cancelled = false;
                async Task Install(string from)
                {
                    if (Busy()) return;
                    cancelled = false;
                    var src = from != null ? " --from \"" + from + "\"" : "";
                    string error = null;
                    if (!st.ServerInstalled)
                    {
                        CompletionHost.Stop("install");
                        error = await RunStep("complete install" + src, T($"Installing the model server ({st.ServerMb} MB) …", $"Installiere den Modell-Server ({st.ServerMb} MB) …"));
                        if (error == null) st.ServerInstalled = true;
                    }
                    var m = Chosen();
                    if (error == null && !cancelled && m != null && !m.Installed)
                    {
                        error = await RunStep("complete download " + m.Name + src, T($"Downloading the model ({m.SizeMb:N0} MB) …", $"Lade das Modell ({m.SizeMb:N0} MB) …"));
                        if (error == null) { m.Installed = true; FillModels(m.Name); }
                    }
                    UpdateRow();
                    installText.Text = error == null ? T("Ready. Save, then type in an ST editor.", "Fertig. Speichern, dann im ST-Editor tippen.") : T("Failed: ", "Fehlgeschlagen: ") + error;
                }
                install.Click += async (s, e) =>
                {
                    if (Busy()) { cancelled = true; try { running.Kill(); } catch { } return; }
                    await Install(null);
                };
                fromLink.Click += async (s, e) =>
                {
                    if (Busy()) return;
                    var picked = FolderPicker.Choose(owner, T("Install from a folder", "Aus einem Ordner installieren"));
                    if (picked != null) await Install(picked);
                };
                uninstall.Click += async (s, e) =>
                {
                    if (Busy()) return;
                    if (MessageBox.Show(owner, T($"Delete the model server and all models of inline completion ({st.UsedMb:N0} MB)? Inline completion is switched off.",
                                                 $"Den Modell-Server und alle Modelle der Inline-Ergänzung löschen ({st.UsedMb:N0} MB)? Die Inline-Ergänzung wird ausgeschaltet."),
                                        T("Inline completion", "Inline-Ergänzung"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                    CompletionHost.Stop("uninstall");
                    await Task.Delay(500);                                   // the process lets go of its files
                    var js = await Task.Run(() => { try { return ChatControl.SttJson("complete remove", 60000); } catch (Exception ex) { return new Dictionary<string, object> { ["error"] = ex.Message }; } });
                    installText.Text = js != null && js.TryGetValue("error", out var er) ? T("Failed: ", "Fehlgeschlagen: ") + er : T("Deleted.", "Gelöscht.");
                    if (st.PolicyEnabled == null)
                    {
                        enabled.IsChecked = false;
                        var off = CompletionSettings.Current.Clone(); off.Enabled = false; CompletionSettings.Save(off);
                        if (saved != null) saved.Enabled = false;
                    }
                    Reload(v.Model);
                };
                enabled.Checked += async (s, e) =>
                {
                    if (rbBuiltin.IsChecked == true && st.Read && (!st.ServerInstalled || (Chosen() != null && !Chosen().Installed))) await Install(null);
                };
                stop = () => { try { running?.Kill(); } catch { } };

                void UpdateEngine()
                {
                    builtinPanel.IsEnabled = rbBuiltin.IsChecked == true;
                    apiPanel.IsEnabled = rbApi.IsChecked == true;
                    builtinPanel.Opacity = builtinPanel.IsEnabled ? 1 : 0.5;
                    apiPanel.Opacity = apiPanel.IsEnabled ? 1 : 0.5;
                }
                rbBuiltin.Checked += (s, e) => UpdateEngine(); rbApi.Checked += (s, e) => UpdateEngine();
                UpdateEngine();
                void UpdateTrigger() { pauseRow.IsEnabled = rbAuto.IsChecked == true; pauseRow.Opacity = pauseRow.IsEnabled ? 1 : 0.5; }
                rbAuto.Checked += (s, e) => UpdateTrigger(); rbKey.Checked += (s, e) => UpdateTrigger();
                UpdateTrigger();

                CompletionSettings Current()
                {
                    var c = v.Clone();
                    c.Enabled = enabled.IsChecked == true;
                    c.Engine = rbApi.IsChecked == true ? "api" : "builtin";
                    c.Model = Own() ? (ownFile.Text.Trim().Length > 0 ? ownFile.Text.Trim() : c.Model) : (Chosen()?.Name ?? (modelBox.SelectedItem as ComboBoxItem)?.Tag as string ?? c.Model);
                    c.Gpu = gpuOn.IsChecked == true;
                    c.KeepLoadedMinutes = int.TryParse(keepBox.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var keep) ? Math.Min(CompletionSettings.MaxKeepLoadedMinutes, keep) : v.KeepLoadedMinutes;
                    c.ApiUrl = apiUrl.Text.Trim(); c.ApiModel = apiModel.Text.Trim(); c.ApiKeyVar = apiKey.Text.Trim();
                    c.Trigger = rbKey.IsChecked == true ? "hotkey" : "auto";
                    c.PauseMs = int.TryParse(pauseBox.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var pm) ? Math.Max(100, Math.Min(3000, pm)) : v.PauseMs;
                    c.Hotkey = hotkeyBox.Text.Trim().Length > 0 ? hotkeyBox.Text.Trim() : "Alt+OemPeriod";
                    c.Buttons = buttonsOn.IsChecked == true;
                    c.ProjectTypes = typesOn.IsChecked == true;
                    c.Layout = rbColumn.IsChecked == true ? "column" : "caret";
                    c.Look = (lookBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "syntax";
                    c.ButtonsFromLines = int.TryParse(fromBox.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var fl) ? Math.Max(1, Math.Min(20, fl)) : v.ButtonsFromLines;
                    return c;
                }
                current = Current;
                locked = () => !enabled.IsEnabled;
                saved = Current();
                page.View.Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            }

            Build();
            page.Dirty = () => current != null && saved != null && Signature(current(), locked()) != Signature(saved, locked());
            page.Save = () =>
            {
                var c = current();
                if (c.UsesApi && c.Enabled && c.ApiUrl.Length == 0) return T("the own server needs an address", "der eigene Server braucht eine Adresse");
                if (saved != null && (saved.Gpu != c.Gpu || saved.Model != c.Model || saved.Engine != c.Engine || !c.Enabled)) CompletionHost.Stop("settings changed");
                var err = CompletionSettings.Save(c);
                if (err != null) return err;
                saved = c;
                ghostText?.SettingsChanged();
                return null;
            };
            page.Discard = () => { stop?.Invoke(); Build(); };
            page.Closed = () => stop?.Invoke();
            return page;
        }
    }
}
