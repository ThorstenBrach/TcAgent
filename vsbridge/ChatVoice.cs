// TcAgent Chat - voice input (TcAgent-internal#573): the microphone button in the input row, the recording state and the
// way from the voice to the text in the input box.
//
//   click             starts the dictation, the next click stops it (toggle)
//   hold (> 0.6 s)    push-to-talk: talk while the button is held, release stops
//   Esc               cancels a running dictation (the audio is dropped)
//   Tools > Dictate into the TcAgent Chat (VS command Tools.TcAgentDictation, Ctrl+Shift+Alt+M by default, rebind in
//                     Tools > Options > Environment > Keyboard): opens the chat and starts / stops the dictation
//   right click       Voice input settings … (ChatVoiceDialog.cs)
// The recognised text goes into the input box at the cursor, never straight to the agent - unless "send automatically"
// is on. Off by default: until it is switched on, the button only opens the settings (which install the speech recognition
// when switching on). Switched off (by the user, or by a voice.json of the company or team): the button is greyed and its
// tooltip says where to switch it on. While recording: red button, a red dot
// with the time and a level meter next to it; after 2 minutes the dictation stops by itself.
// The audio stays in memory; it goes to TcAgent.exe stt (VoiceRecorder.cs) and is cleared after the transcription.
// Engine "windows": a click on the microphone presses Win+H (Windows' own voice typing writes into the input box).
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.VisualStudio.PlatformUI;

namespace TcAgentBridge
{
    public sealed partial class ChatControl
    {
        static readonly TimeSpan HoldThreshold = TimeSpan.FromMilliseconds(600), MaxDictation = TimeSpan.FromMinutes(2);

        readonly Button micButton = new Button();
        readonly StackPanel recPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed, Margin = new Thickness(4, 0, 4, 0) };
        readonly TextBlock recClock = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = 11, Margin = new Thickness(3, 0, 6, 0) };
        readonly Border recLevel = new Border { Height = 6, Width = 0, CornerRadius = new CornerRadius(3), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
        readonly DispatcherTimer recTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };

        MicRecorder recorder;
        static SttClient stt;
        DateTime micDownAt;
        bool micIgnoreUp, transcribing;
        string fallbackNote;                 // the chosen model is missing: which one records instead (shown while listening)
        double lastLevel, peakLevel;
        VoiceCore.SilenceWatch silence;
        VoiceSettings voice;

        // the texts follow the language of the voice notices, like the sound settings (UiText.cs)
        static string VT(string key, params object[] args) => UiText.Get(key, ChatSounds.Language, args);

        static SttClient Stt => stt ?? (stt = new SttClient(m => BridgePackage.Instance?.LogLine(m)));

        internal bool Dictating => recorder != null && recorder.Running;

        /// <summary>What the company or team decided in voice.json (TcAgent.exe stt status), null until it was read.</summary>
        internal sealed class VoicePolicy
        {
            public bool? Enabled, Api;
            public string EnabledBy, ApiBy, Source, SourceBy;
        }
        static VoicePolicy voicePolicy;

        /// <summary>On: the company/team value if it set one (locked), else the switch of the user.</summary>
        bool VoiceOn => voicePolicy?.Enabled ?? Voice.Enabled;

        /// <summary>Runs TcAgent.exe with the arguments and returns its last JSON line (null when there is no TcAgent.exe).</summary>
        internal static Dictionary<string, object> SttJson(string arguments, int timeoutMs = 15000)
        {
            var exe = TcUnitControl.TcAgentExe();
            if (exe == null) return null;
            var psi = new ProcessStartInfo(exe, arguments) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = System.Text.Encoding.UTF8 };
            ChatProxy.Apply(psi);
            using (var p = Process.Start(psi))
            {
                var lines = p.StandardOutput.ReadToEnd().Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("{")).ToList();
                p.WaitForExit(timeoutMs);
                return lines.Count == 0 ? null : new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(lines.Last());
            }
        }

        internal static VoicePolicy PolicyOf(Dictionary<string, object> status)
        {
            var p = new VoicePolicy();
            if (status != null && status.TryGetValue("policy", out var o) && o is Dictionary<string, object> d)
            {
                p.Enabled = d.TryGetValue("enabled", out var e) && e is bool be ? be : (bool?)null;
                p.Api = d.TryGetValue("api", out var a) && a is bool ba ? ba : (bool?)null;
                p.EnabledBy = d.TryGetValue("enabledBy", out var eb) ? eb as string : null;
                p.ApiBy = d.TryGetValue("apiBy", out var ab) ? ab as string : null;
                p.Source = d.TryGetValue("source", out var so) ? so as string : null;
                p.SourceBy = d.TryGetValue("sourceBy", out var sb) ? sb as string : null;
            }
            return p;
        }

        /// <summary>Reads voice.json of the company/team (through TcAgent.exe) and shows or hides the microphone.</summary>
        void RefreshVoiceStatus()
        {
            Task.Run(() => { try { return SttJson("stt status"); } catch (Exception ex) { BridgePackage.Instance?.LogLine("Voice input: status - " + ex.Message); return null; } })
                .ContinueWith(t =>
                {
                    if (t.Result == null) return;
                    voicePolicy = PolicyOf(t.Result);
                    UpdateMicButton();
                }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        /// <summary>The voice settings of chat-backends.json "voiceInput" (read again each time: the dialog or a hand edit).</summary>
        VoiceSettings Voice
        {
            get
            {
                try
                {
                    if (File.Exists(SettingsFile))
                    {
                        var js = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(SettingsFile));
                        if (js != null && js.TryGetValue("voiceInput", out var v)) voice = VoiceSettings.From(v);
                    }
                }
                catch { }
                return voice ?? (voice = new VoiceSettings());
            }
        }

        /// <summary>Writes the voice settings (no file yet: they last until the IDE closes, like the sound settings).</summary>
        string SaveVoice(VoiceSettings v)
        {
            voice = v.Clone();
            return SaveSoundSettings(js => js["voiceInput"] = v.ToJson());
        }

        /// <summary>The microphone button and the recording state in the input row; called once by BuildView.</summary>
        void AddMicButton(Panel row)
        {
            micButton.Template = TcUnitControl.FlatButton;
            micButton.Focusable = false;
            micButton.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            Symbol(micButton, "\uE720", null);           // Segoe MDL2 Assets: Microphone
            AutomationProperties.SetName(micButton, "Voice input");
            micButton.ToolTipOpening += (s, e) => micButton.ToolTip = MicTip();
            micButton.ToolTip = "";
            micButton.PreviewMouseLeftButtonDown += (s, e) =>
            {
                e.Handled = true;
                micButton.CaptureMouse();          // the release arrives even off the button (push-to-talk)
                MicDown();
                if (!Dictating) micButton.ReleaseMouseCapture();   // stopped, or the settings opened instead
            };
            micButton.PreviewMouseLeftButtonUp += (s, e) => { e.Handled = true; micButton.ReleaseMouseCapture(); MicUp(); };
            // right click: while voice input is on, the microphones to pick from (the choice is the setting "device", the same as
            // in the settings, #616); always the way to the settings
            var menu = new ContextMenu();
            menu.Opened += (s, e) => FillMicMenu(menu);
            micButton.ContextMenu = menu;

            var dot = new TextBlock { Text = "●", Foreground = ErrorBrush, FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
            recClock.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            recLevel.Background = LevelBrush(44);
            var meter = recMeter = new Border { Width = 44, Height = 6, CornerRadius = new CornerRadius(3), VerticalAlignment = VerticalAlignment.Center, Child = recLevel };
            meter.SetResourceReference(Border.BackgroundProperty, EnvironmentColors.ToolWindowBorderBrushKey);
            recPanel.Children.Add(dot); recPanel.Children.Add(recClock); recPanel.Children.Add(meter);
            recPanel.ToolTip = "";
            recPanel.ToolTipOpening += (s, e) => recPanel.ToolTip = VT("voice.recording.tip");
            row.Children.Add(recPanel);              // the red dot, time and level left of the microphone
            row.Children.Add(micButton);

            recTimer.Tick += (s, e) =>
            {
                if (winTyping) { recClock.Text = VoiceCore.Clock(DateTime.UtcNow - winStarted); return; }
                if (!Dictating) return;
                recClock.Text = VoiceCore.Clock(recorder.Elapsed);
                recLevel.Width = 44 * Math.Max(0.04, lastLevel);
                if (recorder.Elapsed >= MaxDictation) { StopDictation(); return; }
                // optional: stop by itself after some seconds without speech (#616)
                var peak = peakLevel; peakLevel = 0;
                var r = silence?.Feed(peak, recTimer.Interval.TotalSeconds) ?? VoiceCore.SilenceWatch.Result.Go;
                if (r == VoiceCore.SilenceWatch.Result.Stop) { micIgnoreUp = true; StopDictation(); }
                else if (r == VoiceCore.SilenceWatch.Result.Cancel) { micIgnoreUp = true; CancelDictation(); status.Text = VT("voice.status.nothingheard", Voice.SilenceStopSeconds); }
            };
            // Esc cancels a dictation - before the input's own Esc (stop the answer / back to the editor)
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape && Dictating) { e.Handled = true; CancelDictation(); }
                else if (e.Key == Key.Escape && winTyping) { e.Handled = true; EndWindowsVoiceTyping(true); }
            };
            Dispatcher.ShutdownStarted += (s, e) => { try { recorder?.Dispose(); stt?.Dispose(); } catch { } };
            UpdateMicButton();
            RefreshVoiceStatus();
        }

        /// <summary>The colours of a level meter as audio programs have them: green, from 60 % yellow, from 85 % red. Tied to
        /// the full width of the meter (not the bar), so a loud level shows all three colours (#616).</summary>
        internal static Brush LevelBrush(double meterWidth)
        {
            var green = Color.FromRgb(0x3C, 0xB3, 0x4A); var yellow = Color.FromRgb(0xF2, 0xC2, 0x1B); var red = Color.FromRgb(0xE0, 0x3A, 0x2F);
            var b = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, 0), EndPoint = new Point(meterWidth, 0) };
            b.GradientStops.Add(new GradientStop(green, 0));
            b.GradientStops.Add(new GradientStop(green, 0.55));
            b.GradientStops.Add(new GradientStop(yellow, 0.65));
            b.GradientStops.Add(new GradientStop(yellow, 0.8));
            b.GradientStops.Add(new GradientStop(red, 0.9));
            b.GradientStops.Add(new GradientStop(red, 1));
            b.Freeze();
            return b;
        }

        // ------------------------------------------------------------------ Windows voice typing (engine "windows", #616)
        // The microphone puts the cursor into the input box and presses Win+H: Windows' own voice typing writes into it live;
        // its bar shows where Windows puts it (it cannot be hidden, moved or embedded - Windows refused all three on the test
        // PC). Our microphone is red with the time while the bar is open. The next click (or Esc, the dictation command,
        // 2 minutes) closes the bar through its own close button (UI Automation), so it does not stay open after the
        // dictation; closing it in the bar ends our state too. The background interface for programs (WinRT SpeechRecognizer)
        // recognised no word on the test PC - Win+H uses Windows 11's newer recognition that programs cannot call.
        // The audio goes to Microsoft - the settings say so; a company/team "api": false forbids it like an external service.
        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc proc, IntPtr lParam);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, EnumWindowsProc proc, IntPtr lParam);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out BarRect r);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out BarPoint p);
        [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] static extern void mouse_event(uint flags, int dx, int dy, uint data, UIntPtr extra);
        [StructLayout(LayoutKind.Sequential)] struct BarRect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct BarPoint { public int X, Y; }
        const uint MouseLeftDown = 0x0002, MouseLeftUp = 0x0004;
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder name, int max);
        const byte VkLWin = 0x5B, VkH = 0x48;
        const uint KeyUp = 0x0002;

        bool winTyping, winNotFoundLogged;       // we pressed Win+H and its bar is open
        int winMissing;                          // watch ticks in a row without a visible bar popup
        DateTime winStarted;
        List<IntPtr> winBar = new List<IntPtr>();
        DispatcherTimer winWatch;
        Border recMeter;

        static void PressWinH()
        {
            keybd_event(VkLWin, 0, 0, UIntPtr.Zero);
            keybd_event(VkH, 0, 0, UIntPtr.Zero);
            keybd_event(VkH, 0, KeyUp, UIntPtr.Zero);
            keybd_event(VkLWin, 0, KeyUp, UIntPtr.Zero);
        }

        /// <summary>The visible popups of Windows' text input host (the voice typing bar is 'Xaml_WindowedPopupClass').</summary>
        static List<IntPtr> VoiceBarWindows()
        {
            var host = new HashSet<uint>(Process.GetProcessesByName("TextInputHost").Select(p => { try { return (uint)p.Id; } finally { p.Dispose(); } }));
            var list = new List<IntPtr>();
            if (host.Count == 0) return list;
            bool IsBar(IntPtr h)
            {
                if (!IsWindowVisible(h)) return false;
                var c = new System.Text.StringBuilder(64); GetClassName(h, c, 64);
                return c.ToString() == "Xaml_WindowedPopupClass";
            }
            EnumWindows((h, l) =>
            {
                GetWindowThreadProcessId(h, out var pid);
                if (!host.Contains(pid)) return true;
                if (IsBar(h)) list.Add(h);
                // also below the host's windows: an earlier test version (0.63.187) could leave the bar as a child window
                else EnumChildWindows(h, (c, l2) => { if (IsBar(c) && !list.Contains(c)) list.Add(c); return true; }, IntPtr.Zero);
                return true;
            }, IntPtr.Zero);
            return list;
        }

        void WindowsVoiceTyping()
        {
            if (voicePolicy?.Api == false) { status.Text = VT("voice.policy.noapi", voicePolicy.ApiBy); return; }
            if (winTyping) { EndWindowsVoiceTyping(true); return; }
            FocusInputAt(input.CaretIndex);
            var before = new HashSet<IntPtr>(VoiceBarWindows());
            // after the focus has arrived (the click on the button is still being handled)
            Dispatcher.BeginInvoke(new Action(() =>
            {
                try { PressWinH(); }
                catch (Exception ex) { status.Text = VT("voice.status.failed", ex.Message); return; }
                winTyping = true; winStarted = DateTime.UtcNow; winBar = new List<IntPtr>(); winNotFoundLogged = false; winMissing = 0;
                recClock.Text = "0:00"; recMeter.Visibility = Visibility.Collapsed;      // Windows does not tell the level
                recTimer.Start();
                UpdateMicButton();
                status.Text = VT("voice.status.windows");
                winWatch?.Stop();
                winWatch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
                winWatch.Tick += (s, e) =>
                {
                    if (!winTyping) { winWatch?.Stop(); return; }
                    var open = VoiceBarWindows();
                    if (winBar.Count == 0)
                    {
                        winBar = open.Where(h => !before.Contains(h)).ToList();
                        if (winBar.Count == 0) winBar = open;               // the bar was open already (pressed by hand)
                        if (winBar.Count > 0) BridgePackage.Instance?.LogLine($"Voice input (Win+H): bar open ({winBar.Count} window(s))");
                        // not found: stay red until the next click (that presses Win+H again), only log it once
                        else if (DateTime.UtcNow - winStarted >= MaxDictation) EndWindowsVoiceTyping(true);
                        else if ((DateTime.UtcNow - winStarted).TotalSeconds > 3 && !winNotFoundLogged) { winNotFoundLogged = true; BridgePackage.Instance?.LogLine("Voice input (Win+H): no bar found"); }
                        return;
                    }
                    // the bar changes its popup window when it stops listening (0.63.191: the first one hid after ~5 s while the
                    // bar stayed): follow whatever bar popup is visible; ended only when none has been visible for a while
                    if (open.Count > 0)
                    {
                        if (!open.SequenceEqual(winBar)) BridgePackage.Instance?.LogLine($"Voice input (Win+H): bar now {open.Count} window(s)");
                        winBar = open; winMissing = 0;
                    }
                    // no popup any more: the bar may live on inside TextInputHost's full-screen window (0.63.191) - stay red
                    // until the next click, which closes it whatever shows it
                    else if (++winMissing == 5) BridgePackage.Instance?.LogLine("Voice input (Win+H): bar popup gone - waiting for the next click");
                    else if (DateTime.UtcNow - winStarted >= MaxDictation) EndWindowsVoiceTyping(true);
                };
                winWatch.Start();
            }), DispatcherPriority.Input);
        }

        /// <summary>Ends our state; with close the bar is closed through its close button (fallbacks: a click on its X,
        /// ending TextInputHost.exe, Win+H).</summary>
        void EndWindowsVoiceTyping(bool close)
        {
            winWatch?.Stop(); winWatch = null;
            var bar = winBar; winBar = new List<IntPtr>();
            winTyping = false;
            recTimer.Stop();
            recMeter.Visibility = Visibility.Visible;
            UpdateMicButton();
            status.Text = VT("voice.status.windows.done");
            if (!close) return;
            var nowOpen = VoiceBarWindows();
            if (nowOpen.Count > 0) bar = nowOpen;
            // no bar popup to see: the bar lives inside TextInputHost's own window - UI Automation, else ending TextInputHost
            if (bar.Count == 0) BridgePackage.Instance?.LogLine("Voice input (Win+H): no bar popup visible - closing through TextInputHost");
            // UI Automation across processes: off the UI thread (a busy TextInputHost must not hang Visual Studio)
            Task.Run(() =>
            {
                var how = CloseVoiceBar(bar);
                BridgePackage.Instance?.LogLine("Voice input (Win+H): bar closed by " + how);
                Dispatcher.BeginInvoke(new Action(() => { FocusInputAt(input.CaretIndex); if (how == "nothing") try { PressWinH(); } catch { } }));
            });
        }

        static string CloseVoiceBar(List<IntPtr> bar)
        {
            // the bar's buttons are not below its popup window (0.63.189: none found there, and WM_CLOSE only hid the popup
            // window): search everything UI Automation shows of TextInputHost
            var roots = new List<AutomationElement>();
            foreach (var h in bar) try { roots.Add(AutomationElement.FromHandle(h)); } catch { }
            try
            {
                foreach (var p in Process.GetProcessesByName("TextInputHost"))
                    using (p)
                        foreach (AutomationElement e in AutomationElement.RootElement.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ProcessIdProperty, p.Id)))
                            roots.Add(e);
            }
            catch (Exception ex) { BridgePackage.Instance?.LogLine("Voice input (Win+H): UI Automation: " + ex.Message); }
            var seen = new List<string>();
            foreach (var root in roots)
            {
                try
                {
                    foreach (AutomationElement b in root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button)))
                    {
                        var id = b.Current.AutomationId ?? ""; var name = b.Current.Name ?? "";
                        if (seen.Count < 40) seen.Add($"'{name}'/{id}");
                        if (!(id.IndexOf("close", StringComparison.OrdinalIgnoreCase) >= 0 || name == "Close" || name == "Schließen" || name == "Schliessen")) continue;
                        if (b.Current.IsOffscreen) continue;
                        if (b.TryGetCurrentPattern(InvokePattern.Pattern, out var pat)) { ((InvokePattern)pat).Invoke(); return $"its close button ('{name}'/{id})"; }
                    }
                }
                catch (Exception ex) { BridgePackage.Instance?.LogLine("Voice input (Win+H): UI Automation: " + ex.Message); }
            }
            BridgePackage.Instance?.LogLine($"Voice input (Win+H): no close button in {roots.Count} element(s); buttons: " + string.Join(", ", seen));
            // next: a click on the X - top right of the bar (Thorsten's screenshot: about 81 % across, 22 % down)
            var rects = new List<BarRect>();
            foreach (var h in bar.Where(IsWindowVisible)) if (GetWindowRect(h, out var hr) && hr.Right - hr.Left >= 40) rects.Add(hr);
            foreach (var r in rects)
            {
                int x = r.Left + (int)((r.Right - r.Left) * 0.81), y = r.Top + (int)((r.Bottom - r.Top) * 0.22);
                GetCursorPos(out var back);
                SetCursorPos(x, y);
                mouse_event(MouseLeftDown, 0, 0, 0, UIntPtr.Zero);
                mouse_event(MouseLeftUp, 0, 0, 0, UIntPtr.Zero);
                SetCursorPos(back.X, back.Y);
                System.Threading.Thread.Sleep(500);
                if (!bar.Any(IsWindowVisible)) return $"a click on its X at {x},{y}";
                BridgePackage.Instance?.LogLine($"Voice input (Win+H): click at {x},{y} did not close the bar");
            }
            // last way (Thorsten): end TextInputHost.exe - a process of this user, Windows starts it again by itself; the emoji
            // panel, touch keyboard and clipboard history are gone for a moment
            var killed = 0;
            foreach (var p in Process.GetProcessesByName("TextInputHost"))
                using (p)
                    try { p.Kill(); p.WaitForExit(2000); killed++; }
                    catch (Exception ex) { BridgePackage.Instance?.LogLine("Voice input (Win+H): ending TextInputHost failed: " + ex.Message); }
            return killed > 0 ? $"ending TextInputHost ({killed})" : "nothing";
        }

        void FillMicMenu(ContextMenu menu)
        {
            menu.Items.Clear();
            if (VoiceOn && !Voice.UsesWindows)          // Windows voice typing takes its own microphone
            {
                var v = Voice;
                menu.Items.Add(new MenuItem { Header = VT("voice.mic"), IsEnabled = false });
                var devices = new List<(int Id, string Name)> { (-1, VT("voice.mic.default")) };
                devices.AddRange(MicRecorder.Devices());
                // a device that is gone (unplugged): the setting stays, the recording takes the Windows default
                if (v.Device >= 0 && !devices.Any(d => d.Id == v.Device)) devices.Add((v.Device, VT("voice.mic.gone", v.Device)));
                foreach (var (id, name) in devices)
                {
                    var item = new MenuItem { Header = name, IsCheckable = true, IsChecked = id == v.Device, IsEnabled = !Dictating };
                    var pick = id;
                    item.Click += (s, e) =>
                    {
                        var c = Voice.Clone();
                        if (c.Device == pick) return;
                        c.Device = pick;
                        var err = SaveVoice(c);
                        status.Text = err != null ? VT("voice.status.savefailed", err) : VT("voice.status.mic", name);
                    };
                    menu.Items.Add(item);
                }
                menu.Items.Add(new Separator());
            }
            var settings = new MenuItem { Header = VT("voice.menu.settings") };
            settings.Click += (s, e) => ShowVoiceSettings();
            menu.Items.Add(settings);
        }

        /// <summary>Ends the transcription process (it holds the Whisper libraries - before they are removed).</summary>
        static void StopStt()
        {
            try { stt?.Dispose(); } catch { }
            stt = null;
        }

        string MicTip()
        {
            var v = Voice;
            if (voicePolicy?.Enabled == false) return VT("voice.button.locked", voicePolicy.EnabledBy);
            if (!VoiceOn) return VT("voice.button.off");
            if (Dictating) return VT("voice.button.recording");
            if (v.UsesWindows) return VT("voice.button.tip.windows");
            return VT("voice.button.tip", v.UsesApi ? VT("voice.engine.api.short") : VT("voice.engine.whisper.short"));
        }

        void UpdateMicButton()
        {
            var on = Dictating || winTyping;
            if (on) micButton.Foreground = ErrorBrush;
            else if (!VoiceOn) micButton.SetResourceReference(ForegroundProperty, EnvironmentColors.SystemGrayTextBrushKey);   // greyed: switched off
            else micButton.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            ((TextBlock)micButton.Content).Text = transcribing ? "\uE916" : "\uE720";      // Stopwatch while the text is recognised
            micButton.Opacity = VoiceOn || on ? 1 : 0.5;
            recPanel.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        }

        void MicDown()
        {
            if (transcribing) return;
            if (winTyping) { micIgnoreUp = true; EndWindowsVoiceTyping(true); return; }
            if (VoiceOn && !Dictating && Voice.UsesWindows) { micIgnoreUp = true; StartDictation(); return; }   // Win+H, no recording of ours
            if (Dictating) { micIgnoreUp = true; StopDictation(); return; }
            micIgnoreUp = false;
            micDownAt = DateTime.UtcNow;
            StartDictation();
        }

        void MicUp()
        {
            if (micIgnoreUp) { micIgnoreUp = false; return; }
            // held long: push-to-talk - releasing stops; a short click leaves it running until the next click
            if (Dictating && DateTime.UtcNow - micDownAt >= HoldThreshold) StopDictation();
        }

        /// <summary>The command Tools > Dictate into the TcAgent Chat: starts or stops.</summary>
        internal void ToggleDictation()
        {
            if (transcribing) return;
            if (Dictating) StopDictation(); else StartDictation();
        }

        void StartDictation()
        {
            var v = Voice;
            if (voicePolicy?.Enabled == false) { status.Text = VT("voice.policy.off", voicePolicy.EnabledBy); return; }
            if (!VoiceOn) { ShowVoiceSettings(); return; }
            if (v.UsesApi && voicePolicy?.Api == false) { status.Text = VT("voice.policy.noapi", voicePolicy.ApiBy); ShowVoiceSettings(); return; }
            if (v.UsesWindows) { WindowsVoiceTyping(); return; }
            if (v.UsesApi && string.IsNullOrWhiteSpace(v.ApiUrl)) { status.Text = VT("voice.status.noapi"); ShowVoiceSettings(); return; }
            string model = null;
            if (!v.UsesApi)
            {
                if (!VoiceCore.RuntimeInstalled()) { status.Text = VT("voice.status.noruntime"); ShowVoiceSettings(); return; }
                // the chosen model, or one that is installed when its download did not finish (a .part file only)
                model = VoiceCore.UsableModel(v.Model, out var fallback);
                if (model == null) { status.Text = VT("voice.status.nomodel"); ShowVoiceSettings(); return; }
                if (fallback != null) BridgePackage.Instance?.LogLine($"Voice input: model '{v.Model}' is not installed - using '{fallback}'");
                fallbackNote = fallback == null ? null : VT("voice.status.fallback", v.Model, fallback);
            }
            if (MicRecorder.BlockedByPrivacy()) { MicPrivacyHint(); return; }
            try
            {
                recorder = new MicRecorder();
                recorder.Level += l => { lastLevel = l; if (l > peakLevel) peakLevel = l; };
                recorder.Start(v.Device);
                silence = new VoiceCore.SilenceWatch(v.SilenceStopSeconds);
                peakLevel = 0;
            }
            catch (Exception ex)
            {
                recorder?.Dispose(); recorder = null;
                status.Text = VT("voice.status.micfailed", ex.Message);
                return;
            }
            lastLevel = 0; recClock.Text = "0:00";
            recTimer.Start();
            UpdateMicButton();
            status.Text = VT("voice.status.listening") + (fallbackNote != null ? " " + fallbackNote : "");
            // the model loads while the person talks
            if (model != null) _ = Stt.Send(new Dictionary<string, object> { ["op"] = "load", ["model"] = model, ["gpu"] = v.Gpu, ["keepMinutes"] = v.KeepLoadedMinutes }, TimeSpan.FromMinutes(2)).ContinueWith(t => { var _ = t.Exception; });
        }

        void CancelDictation()
        {
            recTimer.Stop();
            try { recorder?.Cancel(); } catch { }
            recorder?.Dispose(); recorder = null;
            UpdateMicButton();
            status.Text = VT("voice.status.cancelled");
        }

        async void StopDictation()
        {
            recTimer.Stop();
            byte[] pcm;
            try { pcm = recorder?.Stop(); } catch (Exception ex) { pcm = null; status.Text = VT("voice.status.micfailed", ex.Message); }
            recorder?.Dispose(); recorder = null;
            UpdateMicButton();
            if (pcm == null) return;
            if (pcm.Length < VoiceCore.SampleRate / 2)       // under 0.25 s: a click, not a dictation
            {
                Array.Clear(pcm, 0, pcm.Length);
                status.Text = VT("voice.status.tooshort");
                return;
            }
            transcribing = true; UpdateMicButton();
            status.Text = VT("voice.status.recognising");
            try
            {
                var (text, ms, where) = await Transcribe(Voice, pcm, ProjectPrompt());
                if (text.Length == 0) { status.Text = VT("voice.status.nothing"); return; }
                var (newText, caret) = VoiceCore.Insert(input.Text, input.SelectionStart, input.SelectionLength, text);
                input.Text = newText;
                input.CaretIndex = caret;
                FocusInputAt(caret);
                status.Text = VT("voice.status.done", (ms / 1000.0).ToString("0.0", System.Globalization.CultureInfo.CurrentCulture) + (where != null ? ", " + where : ""));
                if (Voice.AutoSend && !busy && input.Text.Trim().Length > 0) Send();
            }
            catch (Exception ex) { status.Text = VT("voice.status.failed", ex.Message); BridgePackage.Instance?.LogLine("Voice input: " + ex); }
            finally { transcribing = false; UpdateMicButton(); }
        }

        void FocusInputAt(int caret)
        {
            input.Focus();
            Keyboard.Focus(input);
            input.CaretIndex = caret;
        }

        /// <summary>Audio -> text with the given settings (also the test of the settings dialog). The audio is cleared afterwards.</summary>
        internal static async Task<(string Text, long Ms, string Where)> Transcribe(VoiceSettings v, byte[] pcm, string prompt, string answerLanguageSetting = null)
        {
            var sw = Stopwatch.StartNew();
            VoiceCore.Normalize(pcm);                    // quiet headsets: raised before the recognition (#616)
            var b64 = Convert.ToBase64String(pcm);
            Array.Clear(pcm, 0, pcm.Length);
            var rq = new Dictionary<string, object>
            {
                ["op"] = "transcribe", ["engine"] = v.UsesApi ? "api" : "whisper", ["pcm"] = b64,
                ["language"] = VoiceCore.ResolveLanguage(v.Language, answerLanguageSetting ?? Instance?.answerLanguage, WindowsLanguageTag),
            };
            if (v.Vocabulary && !string.IsNullOrEmpty(prompt)) rq["prompt"] = prompt;
            if (v.UsesApi) { rq["url"] = v.ApiUrl; rq["apiModel"] = v.ApiModel; rq["keyVar"] = v.ApiKeyVar; }
            else { rq["model"] = VoiceCore.UsableModel(v.Model, out _) ?? VoiceCore.ModelPath(v.Model); rq["gpu"] = v.Gpu; rq["keepMinutes"] = v.KeepLoadedMinutes; }
            var answer = await Stt.Send(rq, TimeSpan.FromMinutes(3));
            b64 = null;
            if (answer.TryGetValue("error", out var err) && err != null) throw new InvalidOperationException(Convert.ToString(err));
            var text = answer.TryGetValue("text", out var t) ? Convert.ToString(t) ?? "" : "";
            var where = VoiceCore.RuntimeLabel(answer.TryGetValue("runtime", out var r) ? Convert.ToString(r) : null, VT("voice.engine.api.short"));
            BridgePackage.Instance?.LogLine($"Voice input: {sw.ElapsedMilliseconds} ms, {(answer.TryGetValue("seconds", out var secs) ? secs : "?")} s audio, {(r ?? "?")}");
            return (text.Trim(), sw.ElapsedMilliseconds, where);
        }

        static string WindowsLanguageTag => WindowsLanguage.Name;

        // ------------------------------------------------------------------ the vocabulary of the open project
        static (string Dir, DateTime At, string Prompt) promptCache;

        /// <summary>The base terms and the names of the PLC objects of the open solution (*.plcproj up to 4 folders deep).</summary>
        static string ProjectPrompt()
        {
            var dir = SolutionDir();
            if (dir == null) return VoiceCore.Prompt(null);
            if (promptCache.Dir == dir && (DateTime.UtcNow - promptCache.At).TotalMinutes < 5) return promptCache.Prompt;
            var names = new List<string>();
            try
            {
                foreach (var f in PlcProjects(dir, 4).Take(20))
                    try { names.AddRange(VoiceCore.ObjectNames(File.ReadAllText(f))); } catch { }
            }
            catch { }
            // the program and the function blocks first: they are what people say
            var ordered = names.OrderBy(n => n.Equals("MAIN", StringComparison.OrdinalIgnoreCase) ? 0 : n.EndsWith("FB", StringComparison.Ordinal) || n.StartsWith("FB_", StringComparison.Ordinal) ? 1 : 2);
            var p = VoiceCore.Prompt(ordered);
            promptCache = (dir, DateTime.UtcNow, p);
            return p;
        }

        static IEnumerable<string> PlcProjects(string dir, int depth)
        {
            string[] here;
            try { here = Directory.GetFiles(dir, "*.plcproj"); } catch { yield break; }
            foreach (var f in here) yield return f;
            if (depth <= 0) yield break;
            string[] subs;
            try { subs = Directory.GetDirectories(dir); } catch { yield break; }
            foreach (var s in subs)
            {
                var name = Path.GetFileName(s);
                if (name.StartsWith(".") || name.Equals("_Boot", StringComparison.OrdinalIgnoreCase) || name.Equals("_Libraries", StringComparison.OrdinalIgnoreCase)) continue;
                foreach (var f in PlcProjects(s, depth - 1)) yield return f;
            }
        }

        void MicPrivacyHint()
        {
            if (MessageBox.Show(VT("voice.privacy.text"), VT("voice.privacy.title"), MessageBoxButton.YesNo, MessageBoxImage.Information) == MessageBoxResult.Yes)
                try { Process.Start(new ProcessStartInfo("ms-settings:privacy-microphone") { UseShellExecute = true }); } catch { }
        }
    }
}
