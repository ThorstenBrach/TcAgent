// TcAgent Chat - the voice input settings (TcAgent-internal#573): the page Voice input of the TcAgent settings window
// (Settings > Voice input; a right click on the microphone and a click on it while it is off open the window on that page;
// the window saves it, #616; SettingsPage.cs). Writes chat-backends.json "voiceInput" (VoiceCore.cs) on OK / Save.
//   on/off         voice input is off by default; nothing is recorded until it is switched on. Switching it on with the
//                  built-in Whisper installs the speech recognition (TcAgent.exe stt install: the whisper.cpp runtime, not in
//                  the VSIX) and the chosen model; "Install from folder" takes both from an offline folder; "Remove" deletes
//                  runtime and models (%LOCALAPPDATA%\TcAgent\voice). voice.json of the company/team can lock the switch,
//                  forbid the external service or name the offline folder (SpeechCore.cs)
//   engine         built-in Whisper (offline, on this PC), an external service with the OpenAI-compatible API, or Windows voice
//                  typing (Win+H; the audio goes to Microsoft, #616)
//   Whisper        the model: a download from the list (TcAgent.exe stt download, SHA-1 checked) or an own ggml file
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

        sealed class VoiceStatus
        {
            public List<ModelItem> Models = new List<ModelItem>();
            public bool RuntimeInstalled, GpuInstalled, Read;
            public int RuntimeMb = 15, UsedMb;
            public VoicePolicy Policy = new VoicePolicy();
        }

        /// <summary>TcAgent.exe stt status: runtime, models, company/team decisions (empty when TcAgent.exe is not there).</summary>
        static VoiceStatus LoadStatus()
        {
            var st = new VoiceStatus();
            try
            {
                var js = SttJson("stt status");
                if (js == null) return st;
                st.Read = true;
                st.Policy = PolicyOf(js);
                if (js.TryGetValue("runtime", out var r) && r is Dictionary<string, object> rt)
                {
                    st.RuntimeInstalled = rt.TryGetValue("installed", out var i) && i is bool bi && bi;
                    st.GpuInstalled = rt.TryGetValue("gpu", out var g) && g is bool bg && bg;
                    if (rt.TryGetValue("sizeMb", out var mb)) st.RuntimeMb = Convert.ToInt32(mb, CultureInfo.InvariantCulture);
                }
                if (js.TryGetValue("usedMb", out var u)) st.UsedMb = Convert.ToInt32(u, CultureInfo.InvariantCulture);
                if (js.TryGetValue("models", out var ms) && ms is System.Collections.ArrayList arr)
                    foreach (var m in arr.OfType<Dictionary<string, object>>())
                        st.Models.Add(new ModelItem
                        {
                            Name = m["name"] as string, File = m["file"] as string, En = m["en"] as string, De = m["de"] as string,
                            SizeMb = Convert.ToInt32(m["sizeMb"], CultureInfo.InvariantCulture), Installed = m["installed"] is bool b && b,
                            Recommended = m["default"] is bool d && d
                        });
            }
            catch (Exception ex) { BridgePackage.Instance?.LogLine("Voice input: status - " + ex.Message); }
            return st;
        }

        /// <summary>The voice input settings: the TcAgent settings window on its page Voice input (#616); a dialog of its own
        /// only when the settings window cannot open (no extension package).</summary>
        internal void ShowVoiceSettings()
        {
            if (BridgePackage.Instance != null)
            {
                try { BridgePackage.Instance.ShowSettings("voice"); return; }
                catch (Exception ex) { BridgePackage.Instance.LogLine("Voice input settings: " + ex.Message); }
            }
            var w = Dialog(UiText.Get("voice.title", ChatSounds.Language), 640, 720);
            var page = VoiceSettingsPage(w, false, () => w.Close());
            w.Content = page.View;
            w.Closed += (s, e) => page.Closed();
            w.ShowDialog();
        }

        /// <summary>The voice input settings as a page: in its own dialog (embedded false: OK and Cancel, close is called after
        /// OK) or in the TcAgent settings window (embedded true: no OK/Cancel, the window calls Save/Discard, #616).</summary>
        /// <summary>A notice where the audio goes: a yellow box with a warning sign (#616, Thorsten: yellow rather than red). The text
        /// keeps the theme's colour, the box is a translucent amber, so it reads in light and dark themes.</summary>
        static Border Warning(TextBlock text)
        {
            text.TextWrapping = TextWrapping.Wrap;
            text.VerticalAlignment = VerticalAlignment.Center;
            var sign = new TextBlock { Text = "\u26A0", FontSize = 14, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Top,
                                       Foreground = new SolidColorBrush(Color.FromRgb(0xE0, 0xA0, 0x00)) };
            var dock = new DockPanel();
            DockPanel.SetDock(sign, Dock.Left);
            dock.Children.Add(sign); dock.Children.Add(text);
            return new Border
            {
                Child = dock, Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(0, 4, 0, 2), CornerRadius = new CornerRadius(3),
                Background = new SolidColorBrush(Color.FromArgb(0x38, 0xF2, 0xC2, 0x1B)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0xA0, 0xE0, 0xA0, 0x00)), BorderThickness = new Thickness(1),
            };
        }

        internal SettingsPage VoiceSettingsPage(Window owner, bool embedded, Action close)
        {
            var page = new SettingsPage();
            var lang = ChatSounds.Language;
            string T(string key, params object[] args) => UiText.Get(key, lang, args);
            var german = UiText.UiLanguage(lang) == "de";
            VoiceSettings saved = null;                            // the values as saved (as the page shows them)
            Func<VoiceSettings> current = null;                    // the values as the page has them now
            Func<bool> locked = () => false;                       // the switch is decided by company/team
            Action stop = null;                                    // stops a running install or download
            var builds = 0;                                        // Discard builds the page again: late answers of an old build are dropped
            string Signature(VoiceSettings c, bool lockedNow) => string.Join("\u0001", lockedNow ? "" : c.Enabled.ToString(), c.Engine, c.Model, c.Language ?? "", c.Device,
                                                                               c.AutoSend, c.SilenceStopSeconds, c.Gpu, c.KeepLoadedMinutes, c.Vocabulary, c.WinBar, c.ApiUrl, c.ApiModel, c.ApiKeyVar);

            void Build()
            {
                var v = Voice.Clone();
                var build = ++builds;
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
                var lockedHint = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0), Visibility = Visibility.Collapsed };
                lockedHint.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
                body.Children.Add(lockedHint);
                body.Children.Add(Hint(T("voice.privacy")));

                // ------------------------------------------------------------ engine
                Heading(T("voice.engine.heading"));
                var rbWhisper = new RadioButton { Content = T("voice.engine.whisper"), GroupName = "engine", IsChecked = !v.UsesApi && !v.UsesWindows, Margin = new Thickness(0, 2, 0, 2) };
                var rbWin = new RadioButton { Content = T("voice.engine.windows"), GroupName = "engine", IsChecked = v.UsesWindows, Margin = new Thickness(0, 2, 0, 2) };
                var rbApi = new RadioButton { Content = T("voice.engine.api"), GroupName = "engine", IsChecked = v.UsesApi, Margin = new Thickness(0, 2, 0, 2) };
                body.Children.Add(rbWhisper);

                // the Whisper part
                var whisperPanel = new StackPanel { Margin = new Thickness(20, 2, 0, 6) };
                var modelBox = new ComboBox { MinWidth = 300 };
                var ownFile = new TextBox { Padding = new Thickness(2) };
                var browse = new Button { Content = T("voice.model.browse"), Padding = new Thickness(8, 1, 8, 1), Margin = new Thickness(6, 0, 0, 0) };
                var ownRow = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
                DockPanel.SetDock(browse, Dock.Right); ownRow.Children.Add(browse); ownRow.Children.Add(ownFile);
                var download = new Button { Content = T("voice.install"), Padding = new Thickness(10, 2, 10, 2), HorizontalAlignment = HorizontalAlignment.Left };
                var progress = new ProgressBar { Height = 6, Width = 220, Minimum = 0, Maximum = 100, Margin = new Thickness(10, 0, 0, 0), Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center };
                var downloadText = new TextBlock { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Opacity = 0.8, TextWrapping = TextWrapping.Wrap };
                // Uninstall: next to Install, as visible as it (#616: removing must be as easy as installing)
                var uninstall = new Button { Content = T("voice.uninstall"), Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(0, 0, 8, 0), HorizontalAlignment = HorizontalAlignment.Left, ToolTip = T("voice.uninstall.tip") };
                var dlRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
                dlRow.Children.Add(download); dlRow.Children.Add(uninstall); dlRow.Children.Add(progress); dlRow.Children.Add(downloadText);
                download.Margin = new Thickness(0, 0, 8, 0);
                var folderLink = new TextBlock { Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap };
                System.Windows.Documents.Hyperlink Link(string text, Action click)
                {
                    var h = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(text));
                    h.Click += (s, e) => click();
                    return h;
                }
                var fromLink = Link(T("voice.install.from"), () => { });
                folderLink.Inlines.Add(Link(T("voice.model.folder"), () => { try { Directory.CreateDirectory(VoiceCore.VoiceRoot); Process.Start("explorer.exe", "\"" + VoiceCore.VoiceRoot + "\""); } catch { } }));
                folderLink.Inlines.Add(new System.Windows.Documents.Run("   ·   "));
                folderLink.Inlines.Add(fromLink);
                var runtimeText = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) };
                // the graphics card (Vulkan): much faster than the CPU, falls back to the CPU by itself (#616)
                var gpuOn = new CheckBox { Content = T("voice.gpu"), IsChecked = v.Gpu, Margin = new Thickness(0, 4, 0, 2), ToolTip = T("voice.gpu.tip") };
                whisperPanel.Children.Add(runtimeText);
                whisperPanel.Children.Add(Labeled(T("voice.model"), modelBox));
                whisperPanel.Children.Add(gpuOn);
                // how long the model stays in memory after a dictation (#616): fast next dictation vs. free RAM / graphics memory
                var keepBox = new TextBox { Text = v.KeepLoadedMinutes.ToString(CultureInfo.InvariantCulture), Width = 44, Margin = new Thickness(6, 0, 6, 0),
                                            HorizontalContentAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                var keepRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2), ToolTip = T("voice.keep.tip") };
                keepRow.Children.Add(new TextBlock { Text = T("voice.keep"), VerticalAlignment = VerticalAlignment.Center });
                keepRow.Children.Add(keepBox);
                keepRow.Children.Add(new TextBlock { Text = T("voice.keep.minutes"), VerticalAlignment = VerticalAlignment.Center });
                whisperPanel.Children.Add(keepRow);
                whisperPanel.Children.Add(ownRow);
                whisperPanel.Children.Add(dlRow);
                whisperPanel.Children.Add(Hint(T("voice.model.hint")));
                whisperPanel.Children.Add(folderLink);
                body.Children.Add(whisperPanel);

                // Windows voice typing (Win+H): second place (Thorsten), no settings of its own, only the plain words where the audio goes
                body.Children.Add(rbWin);
                var winPanel = new StackPanel { Margin = new Thickness(20, 2, 0, 6) };
                winPanel.Children.Add(Warning(new TextBlock { Text = T("voice.windows.leaves") }));
                var barBox = new ComboBox { MinWidth = 260 };
                foreach (var b in VoiceSettings.WinBars)
                    barBox.Items.Add(new ComboBoxItem { Content = T("voice.windows.bar." + b), Tag = b, IsSelected = b == v.WinBar });
                winPanel.Children.Add(Labeled(T("voice.windows.bar"), barBox));
                winPanel.Children.Add(Hint(T("voice.windows.hint")));
                body.Children.Add(winPanel);

                // the service part
                body.Children.Add(rbApi);
                var apiPanel = new StackPanel { Margin = new Thickness(20, 2, 0, 6) };
                var apiUrl = new TextBox { Text = v.ApiUrl, Padding = new Thickness(2) };
                var apiModel = new TextBox { Text = v.ApiModel, Padding = new Thickness(2) };
                var apiKey = new TextBox { Text = v.ApiKeyVar, Padding = new Thickness(2) };
                var leaves = new TextBlock { Text = T("voice.api.leaves") };
                apiPanel.Children.Add(Labeled(T("voice.api.url"), apiUrl));
                apiPanel.Children.Add(Labeled(T("voice.api.model"), apiModel));
                apiPanel.Children.Add(Labeled(T("voice.api.keyvar"), apiKey));
                apiPanel.Children.Add(Warning(leaves));
                apiPanel.Children.Add(Hint(T("voice.api.hint")));
                body.Children.Add(apiPanel);
                // always (yellow box) where the audio goes (#616), stronger when the address is not on this PC
                void UpdateLeaves() => leaves.Text = T(VoiceCore.IsLocal(apiUrl.Text) ? "voice.api.leaves.any" : "voice.api.leaves");
                apiUrl.TextChanged += (s, e) => UpdateLeaves();
                UpdateLeaves();

                // runtime, models and the decisions of company/team: from TcAgent.exe, filled when they are read
                var st = new VoiceStatus();
                List<ModelItem> models = st.Models;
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
                Process running = null;
                bool Busy() => running != null;
                void UpdateModelRow()
                {
                    var own = modelBox.SelectedItem is ComboBoxItem i && (string)i.Tag == OwnTag;
                    ownRow.Visibility = own ? Visibility.Visible : Visibility.Collapsed;
                    var m = Chosen();
                    // the GPU part came later (0.63.174): an older install offers Install again when the graphics card is wanted
                    var needRuntime = st.Read && (!st.RuntimeInstalled || gpuOn.IsChecked == true && !st.GpuInstalled);
                    var needModel = m != null && !m.Installed;
                    runtimeText.Text = !st.Read ? "" : !st.RuntimeInstalled ? T("voice.runtime.missing", st.RuntimeMb)
                                     : gpuOn.IsChecked == true && !st.GpuInstalled ? T("voice.runtime.nogpu") : T("voice.runtime.installed");
                    download.Visibility = needRuntime || needModel || Busy() ? Visibility.Visible : Visibility.Collapsed;
                    if (!Busy())
                    {
                        download.Content = T("voice.install");
                        var mb = (needRuntime ? st.RuntimeMb : 0) + (needModel ? m.SizeMb : 0);
                        if (needRuntime || needModel) downloadText.Text = T("voice.install.size", mb);
                        else downloadText.Text = own && ownFile.Text.Trim().Length > 0 && !File.Exists(ownFile.Text.Trim()) ? T("voice.model.nofile") : "";
                    }
                    var anyInstalled = st.RuntimeInstalled || models.Any(x => x.Installed);
                    uninstall.Visibility = anyInstalled && !Busy() ? Visibility.Visible : Visibility.Collapsed;
                    fromLink.IsEnabled = !Busy() && st.Policy.Enabled != false;
                }
                modelBox.SelectionChanged += (s, e) => UpdateModelRow();
                gpuOn.Checked += (s, e) => UpdateModelRow(); gpuOn.Unchecked += (s, e) => UpdateModelRow();
                ownFile.TextChanged += (s, e) => UpdateModelRow();
                browse.Click += (s, e) =>
                {
                    var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Whisper ggml (*.bin)|*.bin|*.*|*.*", Title = T("voice.model.own") };
                    if (dlg.ShowDialog(owner) == true) ownFile.Text = dlg.FileName;
                };
                void ApplyPolicy()
                {
                    var p = st.Policy;
                    if (p.Enabled != null)
                    {
                        enabled.IsChecked = p.Enabled; enabled.IsEnabled = false;
                        lockedHint.Text = T(p.Enabled == true ? "voice.policy.on" : "voice.policy.off", p.EnabledBy);
                        lockedHint.Visibility = Visibility.Visible;
                    }
                    if (p.Api == false)
                    {
                        rbApi.IsEnabled = false;
                        rbApi.Content = T("voice.engine.api") + " – " + T("voice.policy.noapi", p.ApiBy);
                        rbWin.IsEnabled = false;
                        rbWin.Content = T("voice.engine.windows") + " – " + T("voice.policy.noapi", p.ApiBy);
                        if (rbApi.IsChecked == true || rbWin.IsChecked == true) rbWhisper.IsChecked = true;
                    }
                }
                void Reload(string select)
                {
                    Task.Run(() => LoadStatus()).ContinueWith(t =>
                    {
                        if (build != builds) return;
                        var wasDirty = page.Dirty();
                        st = t.Result; models = st.Models;
                        voicePolicy = st.Policy;
                        // the saved model is not on this PC (its download did not finish) but another one is: show the one the
                        // dictation really uses, not "small" with an Install button as if nothing was installed (#616)
                        string fallback = null;
                        if (!wasDirty && !models.Any(m => m.Installed && string.Equals(m.Name, select, StringComparison.OrdinalIgnoreCase))
                            && VoiceCore.UsableModel(select, out var fb) != null && fb != null && models.Any(m => m.Installed && string.Equals(m.Name, fb, StringComparison.OrdinalIgnoreCase)))
                        {
                            fallback = fb;
                            select = fb;
                        }
                        FillModels(select); ApplyPolicy(); UpdateModelRow();
                        if (fallback != null) downloadText.Text = T("voice.model.fallback", v.Model, fallback);
                        if (!wasDirty && current != null) saved = current();              // what the company/team decided is no change of the user
                        page.Changed?.Invoke();
                    }, TaskScheduler.FromCurrentSynchronizationContext());
                }
                FillModels(v.Model);
                Reload(v.Model);

                // one step of TcAgent.exe stt (install, download) with its progress lines; returns the error or null
                async Task<string> RunStep(string arguments, string label)
                {
                    var exe = TcUnitControl.TcAgentExe();
                    if (exe == null) return T("voice.status.noexe");
                    var psi = new ProcessStartInfo(exe, arguments) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = System.Text.Encoding.UTF8 };
                    ChatProxy.Apply(psi);
                    progress.Value = 0; progress.Visibility = Visibility.Visible;
                    downloadText.Text = label;
                    string error = null; var ok = false;
                    try
                    {
                        running = Process.Start(psi);
                        var p = running;
                        UpdateModelRow();
                        download.Content = T("common.cancel");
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
                    return ok ? null : error ?? T("voice.model.cancelled");
                }

                // switching on installs what the built-in Whisper needs: the runtime, then the chosen model
                var cancelled = false;
                async Task Install(string from)
                {
                    if (Busy()) return;
                    cancelled = false;
                    var src = from != null ? " --from \"" + from + "\"" : "";
                    string error = null;
                    if (!st.RuntimeInstalled || gpuOn.IsChecked == true && !st.GpuInstalled)
                    {
                        StopStt();                              // the transcription process holds the libraries (#616)
                        error = await RunStep("stt install" + src, T("voice.runtime.installing", st.RuntimeMb));
                        if (error == null) st.RuntimeInstalled = st.GpuInstalled = true;
                    }
                    var m = Chosen();
                    if (error == null && !cancelled && m != null && !m.Installed)
                    {
                        error = await RunStep("stt download " + m.Name + src, T("voice.model.downloading", m.SizeMb));
                        if (error == null) { m.Installed = true; FillModels(m.Name); }
                    }
                    UpdateModelRow();
                    downloadText.Text = error == null ? T("voice.model.ready") : T("voice.model.failed", error);
                }
                download.Click += async (s, e) =>
                {
                    if (Busy()) { cancelled = true; try { running.Kill(); } catch { } return; }
                    await Install(null);
                };
                fromLink.Click += async (s, e) =>
                {
                    if (Busy()) return;
                    using (var dlg = new System.Windows.Forms.FolderBrowserDialog { Description = T("voice.install.from") })
                        if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK) await Install(dlg.SelectedPath);
                };
                uninstall.Click += async (s, e) =>
                {
                    if (Busy()) return;
                    if (MessageBox.Show(owner, T("voice.remove.ask", st.UsedMb), T("voice.title"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                    StopStt();                                  // the transcription process holds the libraries
                    var js = await Task.Run(() => { try { return SttJson("stt remove", 60000); } catch (Exception ex) { return new Dictionary<string, object> { ["error"] = ex.Message }; } });
                    downloadText.Text = js != null && js.TryGetValue("error", out var er) ? T("voice.model.failed", er) : T("voice.removed");
                    if (voicePolicy?.Enabled == null)
                    {
                        enabled.IsChecked = false;
                        var off = Voice.Clone(); off.Enabled = false; SaveVoice(off);      // also when the dialog is cancelled
                        if (saved != null) saved.Enabled = false;
                        UpdateMicButton();
                    }
                    Reload(v.Model);
                };
                enabled.Checked += async (s, e) =>
                {
                    if (rbWhisper.IsChecked == true && st.Read && (!st.RuntimeInstalled || (Chosen() != null && !Chosen().Installed))) await Install(null);
                };
                stop = () => { try { running?.Kill(); } catch { } };

                void UpdateEngine()
                {
                    whisperPanel.IsEnabled = rbWhisper.IsChecked == true;
                    apiPanel.IsEnabled = rbApi.IsChecked == true;
                    winPanel.IsEnabled = rbWin.IsChecked == true;
                    whisperPanel.Opacity = whisperPanel.IsEnabled ? 1 : 0.5;
                    apiPanel.Opacity = apiPanel.IsEnabled ? 1 : 0.5;
                    winPanel.Opacity = winPanel.IsEnabled ? 1 : 0.5;
                }
                rbWhisper.Checked += (s, e) => UpdateEngine(); rbApi.Checked += (s, e) => UpdateEngine(); rbWin.Checked += (s, e) => UpdateEngine();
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
                // optional: stop the recording after some seconds without speech (#616)
                var silenceOn = new CheckBox { Content = T("voice.silence.check"), IsChecked = v.SilenceStopSeconds > 0, VerticalAlignment = VerticalAlignment.Center };
                var silenceSecs = new TextBox { Text = (v.SilenceStopSeconds > 0 ? v.SilenceStopSeconds : 3).ToString(CultureInfo.InvariantCulture), Width = 40, Margin = new Thickness(6, 0, 6, 0),
                                                HorizontalContentAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                var silenceRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2), ToolTip = T("voice.silence.tip") };
                silenceRow.Children.Add(silenceOn); silenceRow.Children.Add(silenceSecs);
                silenceRow.Children.Add(new TextBlock { Text = T("voice.silence.seconds"), VerticalAlignment = VerticalAlignment.Center });
                void SilenceEnabled() => silenceSecs.IsEnabled = silenceOn.IsChecked == true;
                silenceOn.Checked += (s, e) => SilenceEnabled(); silenceOn.Unchecked += (s, e) => SilenceEnabled();
                SilenceEnabled();
                body.Children.Add(autoSend); body.Children.Add(silenceRow); body.Children.Add(vocab);
                body.Children.Add(Hint(T("voice.keys")));

                // the values of the dialog as settings (for OK and the test)
                VoiceSettings Current()
                {
                    var c = v.Clone();
                    c.Enabled = enabled.IsChecked == true;
                    c.Engine = rbApi.IsChecked == true ? "api" : rbWin.IsChecked == true ? "windows" : "whisper";
                    var own = modelBox.SelectedItem is ComboBoxItem mi && (string)mi.Tag == OwnTag;
                    c.Model = own ? (ownFile.Text.Trim().Length > 0 ? ownFile.Text.Trim() : c.Model) : (Chosen()?.Name ?? c.Model);
                    c.Language = langBox.SelectedItem is ComboBoxItem li ? (string)li.Tag : "";
                    c.Device = micBox.SelectedItem is ComboBoxItem di ? (int)di.Tag : -1;
                    c.AutoSend = autoSend.IsChecked == true;
                    c.Gpu = gpuOn.IsChecked == true;
                    c.KeepLoadedMinutes = int.TryParse(keepBox.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var keep)
                        ? Math.Min(VoiceSettings.MaxKeepLoadedMinutes, keep) : v.KeepLoadedMinutes;
                    c.SilenceStopSeconds = silenceOn.IsChecked == true && int.TryParse(silenceSecs.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var sil)
                        ? Math.Max(1, Math.Min(VoiceSettings.MaxSilenceStopSeconds, sil)) : 0;
                    c.Vocabulary = vocab.IsChecked == true;
                    c.WinBar = barBox.SelectedItem is ComboBoxItem bi ? (string)bi.Tag : c.WinBar;
                    c.ApiUrl = apiUrl.Text.Trim(); c.ApiModel = apiModel.Text.Trim(); c.ApiKeyVar = apiKey.Text.Trim();
                    return c;
                }

                // ------------------------------------------------------------ test
                Heading(T("voice.test.heading"));
                var testButton = new Button { Content = T("voice.test.button"), Padding = new Thickness(10, 2, 10, 2), HorizontalAlignment = HorizontalAlignment.Left };
                var testLevel = new Border { Height = 8, Width = 0, CornerRadius = new CornerRadius(4), Background = LevelBrush(160), HorizontalAlignment = HorizontalAlignment.Left };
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
                    if (c.UsesWindows) { testResult.Text = T("voice.test.windows"); return; }
                    if (!c.UsesApi && !VoiceCore.RuntimeInstalled()) { testResult.Text = T("voice.status.noruntime"); return; }
                    if (!c.UsesApi && VoiceCore.UsableModel(c.Model, out _) == null) { testResult.Text = T("voice.status.nomodel"); return; }
                    if (c.UsesApi && c.ApiUrl.Length == 0) { testResult.Text = T("voice.status.noapi"); return; }
                    testing = true; testButton.IsEnabled = false;
                    double level = 0;
                    var rec = new MicRecorder();
                    var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
                    try
                    {
                        rec.Level += l => level = l;
                        rec.Start(c.Device);
                        if (!c.UsesApi) _ = Stt.Send(new Dictionary<string, object> { ["op"] = "load", ["model"] = VoiceCore.UsableModel(c.Model, out _), ["gpu"] = c.Gpu }, TimeSpan.FromMinutes(2)).ContinueWith(t => { var _ = t.Exception; });
                        timer.Tick += (o, a) => { testLevel.Width = 160 * Math.Max(0.03, level); testResult.Text = T("voice.test.speak", Math.Max(0, 5 - (int)rec.Elapsed.TotalSeconds)); };
                        timer.Start();
                        await Task.Delay(5000);
                        timer.Stop(); testLevel.Width = 0;
                        var pcm = rec.Stop();
                        testResult.Text = T("voice.status.recognising");
                        var (text, ms, where) = await Transcribe(c, pcm, ProjectPrompt());
                        testResult.Text = text.Length == 0
                            ? T("voice.test.nothing", (ms / 1000.0).ToString("0.0", CultureInfo.CurrentCulture))
                            : T("voice.test.result", text, (ms / 1000.0).ToString("0.0", CultureInfo.CurrentCulture) + (where != null ? ", " + where : ""));
                    }
                    catch (Exception ex) { testResult.Text = T("voice.status.failed", ex.Message); }
                    finally { timer.Stop(); rec.Dispose(); testing = false; testButton.IsEnabled = true; }
                };

                current = Current;
                locked = () => !enabled.IsEnabled;
                saved = Current();

                // ------------------------------------------------------------ OK / Cancel (only in the dialog: the settings window saves the page itself, #616)
                var root = new DockPanel();
                if (!embedded)
                {
                    var ok = CardButton(T("common.ok"), true); ok.IsDefault = true;
                    var cancel = CardButton(T("common.cancel")); cancel.IsCancel = true; cancel.Margin = new Thickness(0);
                    var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(14, 6, 14, 12) };
                    bar.Children.Add(ok); bar.Children.Add(cancel);
                    ok.Click += (s, e) =>
                    {
                        var err = page.Save();
                        if (err != null) status.Text = err;
                        close?.Invoke();
                    };
                    cancel.Click += (s, e) => close?.Invoke();
                    DockPanel.SetDock(bar, Dock.Bottom); root.Children.Add(bar);
                }
                root.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
                page.View.Content = root;
            }

            Build();
            page.Dirty = () => current != null && saved != null && Signature(current(), locked()) != Signature(saved, locked());
            page.Save = () =>
            {
                var c = current();
                if (saved != null && saved.Gpu != c.Gpu) StopStt();     // the library (GPU or CPU) is chosen when the process starts
                var err = SaveVoice(c);
                UpdateMicButton();
                if (err != null) return T("voice.status.savefailed", err);
                saved = c;
                return null;
            };
            page.Discard = () => { stop?.Invoke(); Build(); };
            page.Closed = () => stop?.Invoke();
            return page;
        }
    }
}
