// TcAgent Chat - the dialog "Voice input" (TcAgent-internal#573): right click on the microphone button, ... > Voice input,
// TcAgent settings > Voice input. Writes chat-backends.json "voiceInput" (VoiceCore.cs) on OK.
//   on/off         voice input is off by default; nothing is recorded until it is switched on
//   engine         built-in Whisper (offline, on this PC) or an external service with the OpenAI-compatible API
//   Whisper        the model: a download from the list (TcAgent.exe stt models / download, SHA-1 checked) or an own ggml file
//   service        address, model name, the NAME of an environment variable with the key (the key is never stored);
//                  an address that is not on this PC shows that the audio leaves the PC
//   language       like the answer language / automatic / German / English
//   microphone     the Windows default or a recording device
//   options        send automatically after the dictation; names of the open project as a hint for the recognition
//   test           records 5 s with a level meter and shows the recognised text and the time it took (with the values of the
//                  dialog, before OK)
// The texts: UiText.cs (voice.*), in the language of the voice notices like the sound settings.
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
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.VisualStudio.PlatformUI;

namespace TcAgentBridge
{
    public sealed partial class ChatControl
    {
        sealed class ModelItem
        {
            public string Name, File, En, De; public int SizeMb; public bool Installed, Recommended;
        }

        /// <summary>The download list of TcAgent.exe stt models (empty when TcAgent.exe is not there).</summary>
        static List<ModelItem> LoadModels()
        {
            var list = new List<ModelItem>();
            try
            {
                var exe = TcUnitControl.TcAgentExe();
                if (exe == null) return list;
                var psi = new ProcessStartInfo(exe, "stt models") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = System.Text.Encoding.UTF8 };
                using (var p = Process.Start(psi))
                {
                    var o = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(10000);
                    var js = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(o);
                    if (js != null && js.TryGetValue("models", out var ms) && ms is System.Collections.ArrayList arr)
                        foreach (var m in arr.OfType<Dictionary<string, object>>())
                            list.Add(new ModelItem
                            {
                                Name = m["name"] as string, File = m["file"] as string, En = m["en"] as string, De = m["de"] as string,
                                SizeMb = Convert.ToInt32(m["sizeMb"], CultureInfo.InvariantCulture), Installed = m["installed"] is bool b && b,
                                Recommended = m["default"] is bool d && d
                            });
                }
            }
            catch (Exception ex) { BridgePackage.Instance?.LogLine("Voice input: model list - " + ex.Message); }
            return list;
        }

        internal void ShowVoiceSettings()
        {
            var lang = ChatSounds.Language;
            string T(string key, params object[] args) => UiText.Get(key, lang, args);
            var german = UiText.UiLanguage(lang) == "de";
            var v = Voice.Clone();
            var w = Dialog(T("voice.title"), 640, 720);
            var body = new StackPanel { Margin = new Thickness(14, 10, 14, 6) };
            TextBlock Heading(string text)
            {
                var t = new TextBlock { Text = text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 4) };
                body.Children.Add(t);
                return t;
            }
            TextBlock Hint(string text) => new TextBlock { Text = text, Opacity = 0.7, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
            FrameworkElement Labeled(string label, FrameworkElement editor)
            {
                var g = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                var l = new TextBlock { Text = label, Width = 150, VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(l, Dock.Left);
                g.Children.Add(l); g.Children.Add(editor);
                return g;
            }

            // ------------------------------------------------------------ on/off and privacy
            var enabled = new CheckBox { Content = T("voice.enabled"), IsChecked = v.Enabled, FontWeight = FontWeights.SemiBold };
            body.Children.Add(enabled);
            body.Children.Add(Hint(T("voice.privacy")));

            // ------------------------------------------------------------ engine
            Heading(T("voice.engine.heading"));
            var rbWhisper = new RadioButton { Content = T("voice.engine.whisper"), GroupName = "engine", IsChecked = !v.UsesApi, Margin = new Thickness(0, 2, 0, 2) };
            var rbApi = new RadioButton { Content = T("voice.engine.api"), GroupName = "engine", IsChecked = v.UsesApi, Margin = new Thickness(0, 2, 0, 2) };
            body.Children.Add(rbWhisper);

            // the Whisper part
            var whisperPanel = new StackPanel { Margin = new Thickness(20, 2, 0, 6) };
            var modelBox = new ComboBox { MinWidth = 300 };
            var ownFile = new TextBox { Padding = new Thickness(2) };
            var browse = new Button { Content = T("voice.model.browse"), Padding = new Thickness(8, 1, 8, 1), Margin = new Thickness(6, 0, 0, 0) };
            var ownRow = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
            DockPanel.SetDock(browse, Dock.Right); ownRow.Children.Add(browse); ownRow.Children.Add(ownFile);
            var download = new Button { Content = T("voice.model.download"), Padding = new Thickness(10, 2, 10, 2), HorizontalAlignment = HorizontalAlignment.Left };
            var progress = new ProgressBar { Height = 6, Width = 220, Minimum = 0, Maximum = 100, Margin = new Thickness(10, 0, 0, 0), Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center };
            var downloadText = new TextBlock { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Opacity = 0.8, TextWrapping = TextWrapping.Wrap };
            var dlRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
            dlRow.Children.Add(download); dlRow.Children.Add(progress); dlRow.Children.Add(downloadText);
            var folderLink = new TextBlock { Margin = new Thickness(0, 4, 0, 0) };
            var fl = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(T("voice.model.folder")));
            fl.Click += (s, e) => { try { Directory.CreateDirectory(VoiceCore.ModelFolder); Process.Start("explorer.exe", "\"" + VoiceCore.ModelFolder + "\""); } catch { } };
            folderLink.Inlines.Add(fl);
            whisperPanel.Children.Add(Labeled(T("voice.model"), modelBox));
            whisperPanel.Children.Add(ownRow);
            whisperPanel.Children.Add(dlRow);
            whisperPanel.Children.Add(Hint(T("voice.model.hint")));
            whisperPanel.Children.Add(folderLink);
            body.Children.Add(whisperPanel);

            // the service part
            body.Children.Add(rbApi);
            var apiPanel = new StackPanel { Margin = new Thickness(20, 2, 0, 6) };
            var apiUrl = new TextBox { Text = v.ApiUrl, Padding = new Thickness(2) };
            var apiModel = new TextBox { Text = v.ApiModel, Padding = new Thickness(2) };
            var apiKey = new TextBox { Text = v.ApiKeyVar, Padding = new Thickness(2) };
            var leaves = new TextBlock { Text = T("voice.api.leaves"), Foreground = ErrorBrush, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
            apiPanel.Children.Add(Labeled(T("voice.api.url"), apiUrl));
            apiPanel.Children.Add(Labeled(T("voice.api.model"), apiModel));
            apiPanel.Children.Add(Labeled(T("voice.api.keyvar"), apiKey));
            apiPanel.Children.Add(leaves);
            apiPanel.Children.Add(Hint(T("voice.api.hint")));
            body.Children.Add(apiPanel);
            void UpdateLeaves() => leaves.Visibility = VoiceCore.IsLocal(apiUrl.Text) ? Visibility.Collapsed : Visibility.Visible;
            apiUrl.TextChanged += (s, e) => UpdateLeaves();
            UpdateLeaves();

            // models: from TcAgent.exe, filled when they are read
            List<ModelItem> models = new List<ModelItem>();
            const string OwnTag = "*own";
            void FillModels(string select)
            {
                modelBox.Items.Clear();
                foreach (var m in models)
                    modelBox.Items.Add(new ComboBoxItem
                    {
                        Tag = m.Name,
                        Content = $"{m.Name} · {m.SizeMb} MB · {(german ? m.De : m.En)}" + (m.Installed ? "  ✓ " + T("voice.model.installed") : ""),
                    });
                modelBox.Items.Add(new ComboBoxItem { Tag = OwnTag, Content = T("voice.model.own") });
                var known = models.Any(m => string.Equals(m.Name, select, StringComparison.OrdinalIgnoreCase));
                modelBox.SelectedItem = modelBox.Items.Cast<ComboBoxItem>().FirstOrDefault(i => known ? string.Equals(i.Tag as string, select, StringComparison.OrdinalIgnoreCase) : (string)i.Tag == OwnTag);
                if (!known) ownFile.Text = select;
            }
            ModelItem Chosen() => models.FirstOrDefault(m => modelBox.SelectedItem is ComboBoxItem i && string.Equals(i.Tag as string, m.Name, StringComparison.OrdinalIgnoreCase));
            void UpdateModelRow()
            {
                var own = modelBox.SelectedItem is ComboBoxItem i && (string)i.Tag == OwnTag;
                ownRow.Visibility = own ? Visibility.Visible : Visibility.Collapsed;
                var m = Chosen();
                download.Visibility = m != null && !m.Installed ? Visibility.Visible : Visibility.Collapsed;
                if (m != null && !m.Installed && progress.Visibility != Visibility.Visible) downloadText.Text = T("voice.model.notthere", m.SizeMb);
                else if (progress.Visibility != Visibility.Visible) downloadText.Text = own && ownFile.Text.Trim().Length > 0 && !File.Exists(ownFile.Text.Trim()) ? T("voice.model.nofile") : "";
            }
            modelBox.SelectionChanged += (s, e) => UpdateModelRow();
            ownFile.TextChanged += (s, e) => UpdateModelRow();
            browse.Click += (s, e) =>
            {
                var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Whisper ggml (*.bin)|*.bin|*.*|*.*", Title = T("voice.model.own") };
                if (dlg.ShowDialog(w) == true) ownFile.Text = dlg.FileName;
            };
            FillModels(v.Model);
            Task.Run(() => LoadModels()).ContinueWith(t => { models = t.Result; FillModels(v.Model); UpdateModelRow(); }, TaskScheduler.FromCurrentSynchronizationContext());

            Process downloading = null;
            download.Click += async (s, e) =>
            {
                var m = Chosen();
                if (m == null) return;
                if (downloading != null) { try { downloading.Kill(); } catch { } return; }
                var exe = TcUnitControl.TcAgentExe();
                if (exe == null) { downloadText.Text = T("voice.status.noexe"); return; }
                var psi = new ProcessStartInfo(exe, "stt download " + m.Name) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = System.Text.Encoding.UTF8 };
                ChatProxy.Apply(psi);
                download.Content = T("common.cancel");
                progress.Value = 0; progress.Visibility = Visibility.Visible;
                downloadText.Text = T("voice.model.downloading", m.SizeMb);
                string error = null, done = null;
                try
                {
                    downloading = Process.Start(psi);
                    var p = downloading;
                    await Task.Run(() =>
                    {
                        string line;
                        while ((line = p.StandardOutput.ReadLine()) != null)
                        {
                            Dictionary<string, object> js;
                            try { js = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(line); } catch { continue; }
                            if (js == null) continue;
                            if (js.TryGetValue("progress", out var pr)) { var val = Convert.ToDouble(pr, CultureInfo.InvariantCulture); w.Dispatcher.BeginInvoke(new Action(() => progress.Value = val)); }
                            if (js.TryGetValue("error", out var er)) error = Convert.ToString(er);
                            if (js.TryGetValue("file", out var fi)) done = Convert.ToString(fi);
                        }
                        p.WaitForExit();
                    });
                }
                catch (Exception ex) { error = ex.Message; }
                downloading = null;
                download.Content = T("voice.model.download");
                progress.Visibility = Visibility.Collapsed;
                if (done != null) { m.Installed = true; FillModels(m.Name); downloadText.Text = T("voice.model.ready"); }
                else downloadText.Text = error != null ? T("voice.model.failed", error) : T("voice.model.cancelled");
                UpdateModelRow();
            };
            w.Closed += (s, e) => { try { downloading?.Kill(); } catch { } };

            void UpdateEngine()
            {
                whisperPanel.IsEnabled = rbWhisper.IsChecked == true;
                apiPanel.IsEnabled = rbApi.IsChecked == true;
                whisperPanel.Opacity = whisperPanel.IsEnabled ? 1 : 0.5;
                apiPanel.Opacity = apiPanel.IsEnabled ? 1 : 0.5;
            }
            rbWhisper.Checked += (s, e) => UpdateEngine(); rbApi.Checked += (s, e) => UpdateEngine();
            UpdateEngine();

            // ------------------------------------------------------------ language, microphone, options
            Heading(T("voice.more.heading"));
            var langBox = new ComboBox { MinWidth = 260 };
            var answerName = VoiceCore.ResolveLanguage("", answerLanguage, WindowsLanguageTag);
            void LangItem(string value, string label) => langBox.Items.Add(new ComboBoxItem { Content = label, Tag = value });
            LangItem("", T("voice.language.answer", answerName));
            LangItem("auto", T("voice.language.auto"));
            LangItem("de", "Deutsch");
            LangItem("en", "English");
            if (!string.IsNullOrEmpty(v.Language) && !langBox.Items.Cast<ComboBoxItem>().Any(i => (string)i.Tag == v.Language)) LangItem(v.Language, v.Language);
            langBox.SelectedItem = langBox.Items.Cast<ComboBoxItem>().FirstOrDefault(i => string.Equals((string)i.Tag, v.Language ?? "", StringComparison.OrdinalIgnoreCase));
            body.Children.Add(Labeled(T("voice.language"), langBox));

            var micBox = new ComboBox { MinWidth = 260 };
            micBox.Items.Add(new ComboBoxItem { Content = T("voice.mic.default"), Tag = -1 });
            foreach (var (id, name) in MicRecorder.Devices()) micBox.Items.Add(new ComboBoxItem { Content = name, Tag = id });
            micBox.SelectedItem = micBox.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (int)i.Tag == v.Device) ?? micBox.Items[0];
            body.Children.Add(Labeled(T("voice.mic"), micBox));
            if (MicRecorder.BlockedByPrivacy()) body.Children.Add(new TextBlock { Text = T("voice.privacy.blocked"), Foreground = ErrorBrush, TextWrapping = TextWrapping.Wrap });

            var autoSend = new CheckBox { Content = T("voice.autosend"), IsChecked = v.AutoSend, Margin = new Thickness(0, 6, 0, 2) };
            var vocab = new CheckBox { Content = T("voice.vocabulary"), IsChecked = v.Vocabulary, Margin = new Thickness(0, 2, 0, 2) };
            body.Children.Add(autoSend); body.Children.Add(vocab);
            body.Children.Add(Hint(T("voice.keys")));

            // the values of the dialog as settings (for OK and the test)
            VoiceSettings Current()
            {
                var c = v.Clone();
                c.Enabled = enabled.IsChecked == true;
                c.Engine = rbApi.IsChecked == true ? "api" : "whisper";
                var own = modelBox.SelectedItem is ComboBoxItem mi && (string)mi.Tag == OwnTag;
                c.Model = own ? (ownFile.Text.Trim().Length > 0 ? ownFile.Text.Trim() : c.Model) : (Chosen()?.Name ?? c.Model);
                c.Language = langBox.SelectedItem is ComboBoxItem li ? (string)li.Tag : "";
                c.Device = micBox.SelectedItem is ComboBoxItem di ? (int)di.Tag : -1;
                c.AutoSend = autoSend.IsChecked == true;
                c.Vocabulary = vocab.IsChecked == true;
                c.ApiUrl = apiUrl.Text.Trim(); c.ApiModel = apiModel.Text.Trim(); c.ApiKeyVar = apiKey.Text.Trim();
                return c;
            }

            // ------------------------------------------------------------ test
            Heading(T("voice.test.heading"));
            var testButton = new Button { Content = T("voice.test.button"), Padding = new Thickness(10, 2, 10, 2), HorizontalAlignment = HorizontalAlignment.Left };
            var testLevel = new Border { Height = 8, Width = 0, CornerRadius = new CornerRadius(4), Background = ErrorBrush, HorizontalAlignment = HorizontalAlignment.Left };
            var testMeter = new Border { Width = 160, Height = 8, CornerRadius = new CornerRadius(4), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Child = testLevel };
            testMeter.SetResourceReference(Border.BackgroundProperty, EnvironmentColors.ToolWindowBorderBrushKey);
            var testRow = new StackPanel { Orientation = Orientation.Horizontal };
            testRow.Children.Add(testButton); testRow.Children.Add(testMeter);
            var testResult = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Margin = new Thickness(0, 6, 0, 0) };
            testResult.SetResourceReference(ForegroundProperty, ThemedDialogColors.WindowPanelTextBrushKey);
            body.Children.Add(testRow); body.Children.Add(testResult);
            var testing = false;
            testButton.Click += async (s, e) =>
            {
                if (testing || Dictating) return;
                var c = Current();
                if (!c.UsesApi && !File.Exists(VoiceCore.ModelPath(c.Model) ?? "")) { testResult.Text = T("voice.status.nomodel"); return; }
                if (c.UsesApi && c.ApiUrl.Length == 0) { testResult.Text = T("voice.status.noapi"); return; }
                testing = true; testButton.IsEnabled = false;
                double level = 0;
                var rec = new MicRecorder();
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
                try
                {
                    rec.Level += l => level = l;
                    rec.Start(c.Device);
                    if (!c.UsesApi) _ = Stt.Send(new Dictionary<string, object> { ["op"] = "load", ["model"] = VoiceCore.ModelPath(c.Model) }, TimeSpan.FromMinutes(2)).ContinueWith(t => { var _ = t.Exception; });
                    timer.Tick += (o, a) => { testLevel.Width = 160 * Math.Max(0.03, level); testResult.Text = T("voice.test.speak", Math.Max(0, 5 - (int)rec.Elapsed.TotalSeconds)); };
                    timer.Start();
                    await Task.Delay(5000);
                    timer.Stop(); testLevel.Width = 0;
                    var pcm = rec.Stop();
                    testResult.Text = T("voice.status.recognising");
                    var (text, ms) = await Transcribe(c, pcm, ProjectPrompt());
                    testResult.Text = text.Length == 0
                        ? T("voice.test.nothing", (ms / 1000.0).ToString("0.0", CultureInfo.CurrentCulture))
                        : T("voice.test.result", text, (ms / 1000.0).ToString("0.0", CultureInfo.CurrentCulture));
                }
                catch (Exception ex) { testResult.Text = T("voice.status.failed", ex.Message); }
                finally { timer.Stop(); rec.Dispose(); testing = false; testButton.IsEnabled = true; }
            };

            // ------------------------------------------------------------ OK / Cancel
            var ok = CardButton(T("common.ok"), true); ok.IsDefault = true;
            var cancel = CardButton(T("common.cancel")); cancel.IsCancel = true; cancel.Margin = new Thickness(0);
            var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(14, 6, 14, 12) };
            bar.Children.Add(ok); bar.Children.Add(cancel);
            ok.Click += (s, e) =>
            {
                var err = SaveVoice(Current());
                if (err != null) status.Text = T("voice.status.savefailed", err);
                UpdateMicButton();
                w.Close();
            };
            cancel.Click += (s, e) => w.Close();
            var root = new DockPanel();
            DockPanel.SetDock(bar, Dock.Bottom); root.Children.Add(bar);
            root.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            w.Content = root;
            w.ShowDialog();
        }
    }
}
