// Settings > Web search (TCAGENT_SEARCH, TcAgent-internal#592): none or User-defined (a dummy in
// TcAgent.exe until the user filled it in), further ones from the user's search-services.json, with the API key and a test. The list, the key store and the test are TcAgent.exe search ... - nothing about a provider stands in the extension.
// Below it the JSON of the chosen service: the user edits it there, saved into the user's file at once (search save).
// The choice is saved with the other settings (Save); the key is stored at once, encrypted, and never shown again.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace TcAgentBridge
{
    public sealed partial class BridgePackage
    {
        static FrameworkElement SearchServiceEditor(Window w, string exe, string value, Border preview, Dictionary<string, string> drafts, Action<string> set)
        {
            var german = fmtGerman;
            string L(string en, string de) => german ? de : en;
            var culture = CultureInfo.GetCultureInfo(german ? "de-DE" : "en-US");
            value = (value ?? "").Trim();
            var colon = value.IndexOf(':');
            var id = (colon < 0 ? value : value.Substring(0, colon)).Trim().ToLowerInvariant();
            var address = colon < 0 ? "" : value.Substring(colon + 1).Trim();

            var sp = new StackPanel();
            var box = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
            box.Items.Add(new Choice(L("none - the AI client searches the web itself", "keiner - der KI-Client sucht selbst im Web"), ""));
            box.SelectedIndex = 0;
            var info = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 11, Opacity = 0.8, Margin = new Thickness(0, 4, 0, 0), Text = L("Reading the services …", "Lese die Dienste …") };
            TextBlock Caption(string t) => new TextBlock { Text = t, FontSize = 11, Opacity = 0.65, Margin = new Thickness(0, 5, 0, 1) };
            var addrCaption = Caption(L("Address", "Adresse"));
            var addr = new TextBox { Text = address, Padding = new Thickness(3, 2, 3, 2), ToolTip = "https://search.example.com" };
            var keyCaption = Caption("");
            var key = new PasswordBox { Padding = new Thickness(3, 2, 3, 2) };
            Button Small(string text, string tip) => new Button { Content = text, ToolTip = tip, Padding = new Thickness(8, 1, 8, 1), Margin = new Thickness(6, 0, 0, 0) };
            var saveKey = Small(L("Store key", "Schlüssel speichern"), L("Stores the key at once, encrypted for this Windows user. It is not shown again.", "Speichert den Schlüssel sofort, verschlüsselt für diesen Windows-Benutzer. Er wird nicht wieder angezeigt."));
            var removeKey = Small(L("Remove", "Entfernen"), L("Removes the stored key", "Entfernt den gespeicherten Schlüssel"));
            var keyLine = new DockPanel();
            DockPanel.SetDock(removeKey, Dock.Right); DockPanel.SetDock(saveKey, Dock.Right);
            keyLine.Children.Add(removeKey); keyLine.Children.Add(saveKey); keyLine.Children.Add(key);
            var test = Small(L("Test", "Testen"), L("Makes one real search in the Beckhoff InfoSys - it counts like any other", "Macht eine echte Suche im Beckhoff InfoSys - sie zählt wie jede andere"));
            test.Margin = new Thickness(0, 0, 10, 0);
            var actions = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            var links = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
            actions.Children.Add(test); actions.Children.Add(links);
            var res = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 11, Margin = new Thickness(0, 4, 0, 0), Visibility = Visibility.Collapsed };
            foreach (var x in new UIElement[] { box, info, addrCaption, addr, keyCaption, keyLine, actions, res }) sp.Children.Add(x);

            // ---- the JSON of the chosen service (page Web search only)
            string userFile = "", shown = null;      // shown: the id whose JSON stands in the box
            bool filling = false;
            var json = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap, FontFamily = new FontFamily("Consolas"), FontSize = 12, Padding = new Thickness(4),
                                     VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
            var jsonHead = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            var saveJson = Small(L("Save JSON", "JSON speichern"), L("Checks the JSON and writes it into your file", "Prüft das JSON und schreibt es in deine Datei"));
            var undoJson = Small(L("Undo", "Zurücksetzen"), L("Back to the saved JSON", "Zurück zum gespeicherten JSON"));
            var deleteJson = Small(L("Delete …", "Löschen …"), L("Removes this definition from your file", "Entfernt diese Definition aus deiner Datei"));
            var copyJson = Small(L("Copy", "Kopieren"), null);
            var openFile = Small(L("Open search-services.json", "search-services.json öffnen"), L("Opens your file with own services in Notepad (creates it if there is none)", "Öffnet deine Datei mit eigenen Diensten im Editor (legt sie an, falls es noch keine gibt)"));
            openFile.Click += (s, e) => OwnService();
            if (preview != null)
            {
                var bar = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
                foreach (var b in new[] { saveJson, undoJson, deleteJson, copyJson, openFile }) { b.Margin = new Thickness(0, 0, 6, 0); bar.Children.Add(b); }
                var top = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
                top.Children.Add(jsonHead); top.Children.Add(bar);
                var dp = new DockPanel();
                DockPanel.SetDock(top, Dock.Top); dp.Children.Add(top); dp.Children.Add(json);
                preview.Child = dp;
            }

            var services = new List<Dictionary<string, object>>();
            bool loading = true;
            Dictionary<string, object> Current() => box.SelectedItem is Choice c ? services.FirstOrDefault(s => SStr(s, "id") == c.Value) : null;
            bool Is(Dictionary<string, object> s, string k) => s != null && s.TryGetValue(k, out var v) && v is bool b && b;
            string Value() => !(box.SelectedItem is Choice c) || c.Value.Length == 0 ? "" : Is(Current(), "needsAddress") && addr.Text.Trim().Length > 0 ? c.Value + ":" + addr.Text.Trim() : c.Value;
            string Name(Dictionary<string, object> s) => SStr(s, "name") == "User-defined" ? L("User-defined", "Benutzerdefiniert") : SStr(s, "name");
            int? Num(Dictionary<string, object> s, string k) => int.TryParse(SStr(s, k), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : (int?)null;
            Hyperlink To(string text, Action a) { var l = new Hyperlink(new Run(text)); l.Click += (o, e) => a(); return l; }
            void Open(string url)
            {
                // the address comes from a file: web addresses only
                if (Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme == "https" || u.Scheme == "http"))
                    try { Process.Start(new ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true }); } catch (Exception ex) { Say(false, ex.Message); }
            }
            void Say(bool? ok, string text)
            {
                res.Visibility = Visibility.Visible;
                if (ok == null) res.ClearValue(TextBlock.ForegroundProperty); else res.Foreground = ok.Value ? SetGreen : SetRed;
                res.Text = (ok == null ? "" : ok.Value ? "✓ " : "✗ ") + text;
            }

            void Update()
            {
                var s = Current();
                Visibility V(bool b) => b ? Visibility.Visible : Visibility.Collapsed;
                addrCaption.Visibility = addr.Visibility = V(Is(s, "needsAddress"));
                keyCaption.Visibility = keyLine.Visibility = V(Is(s, "needsKey") && !Is(s, "dummy"));
                test.Visibility = V(s != null && !Is(s, "dummy"));
                var from = SStr(s, "key");
                removeKey.Visibility = V(from == "stored");
                keyCaption.Text = L("API key: ", "API-Schlüssel: ") + (from == "stored" ? L("✓ stored (enter a new one to replace it)", "✓ gespeichert (zum Ersetzen einen neuen eingeben)")
                                : from == "variable" ? L("✓ from the environment variable ", "✓ aus der Umgebungsvariable ") + SStr(s, "keyVar") : L("missing", "fehlt noch"));
                saveKey.IsEnabled = key.Password.Trim().Length > 0;
                info.Text = "";
                if (Is(s, "dummy"))
                    info.Text = preview != null ? L("Not set up yet: enter your search service in the JSON below.", "Noch nicht eingerichtet: Trage deinen Suchdienst unten im JSON ein.")
                                                : L("Not set up yet: enter your search service on the page Web search.", "Noch nicht eingerichtet: Trage deinen Suchdienst auf der Seite „Websuche“ ein.");
                else if (s != null)
                {
                    var free = Num(s, "freePerMonth"); var used = Num(s, "usedThisMonth") ?? 0;
                    info.Text = (free == null ? L($"{used.ToString("N0", culture)} searches this month", $"{used.ToString("N0", culture)} Suchen in diesem Monat")
                                              : L($"{used.ToString("N0", culture)} of {free.Value.ToString("N0", culture)} free searches used this month", $"{used.ToString("N0", culture)} von {free.Value.ToString("N0", culture)} freien Suchen in diesem Monat verbraucht"))
                                + L(" - counted by TcAgent on this PC.", " - gezählt von TcAgent auf diesem PC.")
                                + (free == null ? "" : L(" The number of free searches is the one from the JSON, without guarantee.", " Die Zahl der freien Suchen stammt aus dem JSON, ohne Gewähr."));
                }
                info.Visibility = V(info.Text.Length > 0);
                links.Inlines.Clear();
                void Add(Hyperlink l) { if (links.Inlines.Count > 0) links.Inlines.Add(new Run(" · ")); links.Inlines.Add(l); }
                if (SStr(s, "keyUrl") is string ku) Add(To(L("Get a key", "Schlüssel holen"), () => Open(ku)));
                if (SStr(s, "docs") is string du) Add(To(L("Documentation", "Dokumentation"), () => Open(du)));
                if (preview == null) Add(To(L("Open search-services.json", "search-services.json öffnen"), OwnService));
                ShowJson();
            }

            void ShowJson()
            {
                if (preview == null) return;
                var s = Current(); var sel = (box.SelectedItem as Choice)?.Value ?? "";
                var own = Is(s, "own"); var dummy = Is(s, "dummy");
                var saved = SStr(s, "json") ?? "";
                var draft = drafts.TryGetValue(sel, out var dr) ? dr : null;
                filling = true;
                if (shown != sel || (draft ?? saved) != json.Text) json.Text = draft ?? saved;
                shown = sel; filling = false;
                json.IsReadOnly = s == null || Is(s, "hidden");
                Visibility V(bool b) => b ? Visibility.Visible : Visibility.Collapsed;
                json.Visibility = copyJson.Visibility = V(s != null);
                saveJson.Visibility = V(s != null && !json.IsReadOnly); undoJson.Visibility = V(draft != null); deleteJson.Visibility = V(own);
                saveJson.IsEnabled = draft != null;
                jsonHead.Inlines.Clear();
                if (s == null) { jsonHead.Inlines.Add(new Run(L("No service: the AI client uses its own web search. Choose User-defined to set up a service of your own.", "Kein Dienst: Der KI-Client nutzt seine eigene Websuche. Wähle „Benutzerdefiniert“, um einen eigenen Dienst einzurichten.")) { Foreground = Brushes.Gray }); return; }
                jsonHead.Inlines.Add(new Run("JSON: " + Name(s)) { FontWeight = FontWeights.SemiBold });
                jsonHead.Inlines.Add(new Run(" – " + (dummy ? L("this is an example: enter the address and the fields of your service, then Save JSON. {key} stands for the API key, never write the key itself here.", "das ist ein Beispiel: Adresse und Felder deines Dienstes eintragen, dann „JSON speichern“. {key} steht für den API-Schlüssel, den Schlüssel selbst nie hier eintragen.")
                                                  : userFile)) { Foreground = Brushes.Gray });
                if (draft != null) jsonHead.Inlines.Add(new Run("  ✎ " + L("not saved", "nicht gespeichert")) { Foreground = SetOrange });
            }
            json.TextChanged += (s, e) =>
            {
                if (filling || json.IsReadOnly || shown == null) return;
                var saved = SStr(services.FirstOrDefault(x => SStr(x, "id") == shown), "json") ?? "";
                if (json.Text == saved) drafts.Remove(shown); else drafts[shown] = json.Text;
                ShowJson();
            };
            undoJson.Click += (s, e) => { drafts.Remove(shown); ShowJson(); };
            copyJson.Click += (s, e) => { try { Clipboard.SetText(json.Text); } catch (Exception ex) { Say(false, ex.Message); } };
            saveJson.Click += async (s, e) =>
            {
                var from = shown;
                await Run("search save", json.Text, t => L("JSON saved. Next: store the key, Test, then Save at the bottom.", "JSON gespeichert. Weiter: Schlüssel speichern, Testen, dann unten „Speichern“."),
                          t => { drafts.Remove(from); return t.Trim(); });
            };
            deleteJson.Click += async (s, e) =>
            {
                var del = shown; var c = Current();
                if (MessageBox.Show(w, L($"Delete the definition {Name(c)} from search-services.json?", $"Die Definition {Name(c)} aus der search-services.json löschen?"),
                                    L("Web search", "Websuche"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                await Run("search remove " + del, null, t => L("Definition deleted.", "Definition gelöscht."), t => { drafts.Remove(del); return del; });
            };

            async void OwnService()
            {
                try
                {
                    var file = (await Task.Run(() => FmtRun(exe, "search file", null))).Trim();
                    Process.Start(new ProcessStartInfo(SystemPrograms.Notepad, "\"" + file + "\"") { UseShellExecute = false });
                    Say(null, L("Edit and save the file, then press ⟳ Reload here: ", "Datei bearbeiten und speichern, danach hier ⟳ Neu laden drücken: ") + file);
                }
                catch (Exception ex) { Say(false, Inner(ex)); }
            }

            async Task LoadServices(string select = null)
            {
                loading = true;
                try
                {
                    var listed = await Task.Run(() => FmtRun(exe, "search list --json", null));
                    var d = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(listed);
                    services = SList(d, "services").ToList();
                    // the box has the line ends of Windows, the comparison "changed?" too
                    foreach (var s in services) s["json"] = Crlf(SStr(s, "json"));
                    userFile = SStr(d, "userFile") ?? "";
                    var keep = (box.SelectedItem as Choice)?.Value;
                    var want = select ?? (string.IsNullOrEmpty(keep) ? id : keep);
                    if (select != null && services.All(s => SStr(s, "id") != select)) want = "";      // an own service was deleted
                    while (box.Items.Count > 1) box.Items.RemoveAt(1);
                    foreach (var s in services)
                    {
                        var free = Num(s, "freePerMonth");
                        box.Items.Add(new Choice(Name(s) + (free != null ? L($" ({free.Value.ToString("N0", culture)} free per month)", $" ({free.Value.ToString("N0", culture)} frei pro Monat)") : ""), SStr(s, "id")));
                    }
                    if (want.Length > 0 && services.All(s => SStr(s, "id") != want)) box.Items.Add(new Choice(want + L(" (not known)", " (nicht bekannt)"), want));
                    box.SelectedItem = box.Items.OfType<Choice>().First(c => c.Value == want);
                    if (select != null) { id = want; set(Value().Replace("\"", "")); }
                    Update();
                    if (SStr(d, "error") is string err) Say(false, err);
                }
                catch (Exception ex) { info.Text = ""; Say(false, Inner(ex)); }
                finally { loading = false; }
            }

            string Crlf(string t) => (t ?? "").Replace("\r\n", "\n").Replace("\n", "\r\n");

            // select: what to choose afterwards, from the answer of TcAgent.exe (null: the choice stays)
            async Task Run(string args, string input, Func<string, string> done, Func<string, string> select = null)
            {
                sp.IsEnabled = false; if (preview != null) preview.IsEnabled = false;
                Say(null, L("One moment …", "Einen Moment …"));
                try
                {
                    var text = (await Task.Run(() => FmtRun(exe, args, input))).Trim();
                    key.Clear();
                    await LoadServices(select?.Invoke(text));
                    Say(true, done(text));
                }
                catch (Exception ex) { Say(false, Inner(ex)); }
                finally { sp.IsEnabled = true; if (preview != null) preview.IsEnabled = true; }
            }

            void Edited() { if (loading) return; id = (box.SelectedItem as Choice)?.Value ?? ""; res.Visibility = Visibility.Collapsed; Update(); set(Value().Replace("\"", "")); }
            box.SelectionChanged += (s, e) => { if (!loading) key.Clear(); Edited(); };
            addr.TextChanged += (s, e) => Edited();
            key.PasswordChanged += (s, e) => saveKey.IsEnabled = key.Password.Trim().Length > 0;
            saveKey.Click += async (s, e) =>
            {
                if (!(box.SelectedItem is Choice c)) return;
                await Run("search key " + c.Value, key.Password.Trim() + "\n", t => L("Key stored. Now press Test.", "Schlüssel gespeichert. Jetzt auf Testen drücken."));
            };
            removeKey.Click += async (s, e) => { if (box.SelectedItem is Choice c) await Run("search key " + c.Value + " --remove", null, t => L("Key removed.", "Schlüssel entfernt.")); };
            test.Click += async (s, e) =>
            {
                if (key.Password.Trim().Length > 0) { Say(false, L("Store the key first.", "Erst den Schlüssel speichern.")); return; }
                await Run("search test \"" + Value().Replace("\"", "").TrimEnd('\\') + "\"", null, t => t);
            };
            addrCaption.Visibility = addr.Visibility = keyCaption.Visibility = keyLine.Visibility = test.Visibility = Visibility.Collapsed;
            _ = LoadServices();
            return sp;
        }
    }
}
