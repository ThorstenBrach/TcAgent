// TcAgent Chat - tool window in Visual Studio/TwinCAT with a selectable AI backend (ACP backends: ChatAcp.cs).
// Each request starts the selected agent CLI (Claude Code, GitHub Copilot CLI, Gemini CLI, OpenAI Codex CLI)
// headless, with TcAgent as its MCP toolbox. The editor context (object, part, line, selection)
// and a truncated history are passed along automatically - so every CLI works the same, without its own sessions.
// Configuration: %LOCALAPPDATA%\TcAgent\chat-backends.json (created by setup-clients.ps1; otherwise defaults).
// The backend shows its state as a dot (● ready, ◐ starting / working, ● error); the status line the tool calls and the time.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Task = System.Threading.Tasks.Task;   // the VS 15 shell (XAE Shell) also has Microsoft.VisualStudio.Shell.Task
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace TcAgentBridge
{
    [Guid("e5e9685c-14eb-4e4d-b470-61f48dba2b20")]
    public sealed class ChatPane : ToolWindowPane
    {
        internal static readonly Guid FigureImages = new Guid("5f0b7c3e-2d41-4a8e-9b16-7c3d2e9a4f10"), CatalogImages = new Guid("ae27a6b0-e345-4288-96df-5eaf394ee369");

        /// <summary>The image on the tab of a TcAgent window: the TcAgent figure (TcAgentBridge.imagemanifest) or an image of the
        /// VS image catalog (KnownImageIds). Set by reflection: the XAE Shell build has no reference to the ImageMoniker type.</summary>
        internal static void SetIcon(ToolWindowPane pane, Guid images, int id)
        {
            try
            {
                var p = typeof(ToolWindowPane).GetProperty("BitmapImageMoniker");
                if (p == null) return;
                var m = Activator.CreateInstance(p.PropertyType);
                p.PropertyType.GetField("Guid").SetValue(m, images);
                p.PropertyType.GetField("Id").SetValue(m, id);
                p.SetValue(pane, m);
            }
            catch { }
        }

        public ChatPane() : base(null)
        {
            Caption = "TcAgent Chat";
            SetIcon(this, FigureImages, 1);              // the TcAgent figure on the tab (TcAgentBridge.imagemanifest)
            var chat = new ChatControl();
            chat.PendingCountChanged += n => Caption = PendingCards.Caption("TcAgent Chat", n);     // "TcAgent Chat (2)" (#580)
            Content = chat;
        }
    }

    sealed class Backend
    {
        public string Key, Name, Exe, Args, Format;
        public bool Stdin;
    }

    public sealed partial class ChatControl : UserControl
    {
        static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TcAgent");
        static readonly string SettingsFile = Path.Combine(Dir, "chat-backends.json");

        readonly ComboBox backendBox = new ComboBox { MinWidth = 170, Margin = new Thickness(0, 0, 6, 0) };
        readonly CheckBox buildBox = new CheckBox { Content = "Check after changes", IsChecked = true, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
        readonly CheckBox contextBox = new CheckBox { Content = "Send editor context", IsChecked = true, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
        readonly TextBox input = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 40, MaxHeight = 220, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        readonly Button send = new Button { Content = "Send", Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(6, 0, 0, 0) };
        readonly Button stop = new Button { Content = "Stop", Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(6, 0, 0, 0), IsEnabled = false };
        readonly Button setup = new Button { Content = "Set up clients", Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0, 0, 6, 0),
                                             ToolTip = "Register TcAgent in Claude, Copilot, Gemini and Codex (setup-clients.ps1)" };
        readonly Button clear = new Button { Content = "New chat", Padding = new Thickness(8, 2, 8, 2), ToolTip = "Clear history - next request starts without previous conversation" };
        readonly Button tests = new Button { Content = "Tests", Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0, 0, 6, 0), ToolTip = "TcUnit Tests window: run and watch the TcUnit tests of this solution" };
        readonly TextBlock status = new TextBlock { Margin = new Thickness(0, 4, 0, 0), Opacity = 0.75 };
        readonly TextBlock versionLabel = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 8, 0), FontSize = 11, Opacity = 0.7 };

        // TcAgent version in the top bar: the server the chat starts (mcp-claude.json) and the extension; a mismatch is
        // shown in orange - the chat then still talks to the old TcAgent.exe until "Set up clients" / a VS 2022 start
        internal void UpdateVersionLabel()
        {
            if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(UpdateVersionLabel)); return; }
            var ext = BridgePackage.BridgeVersion;
            var srv = Installer.RegisteredServerVersion();
            versionLabel.Visibility = Visibility.Visible;     // only a problem stays visible in the top bar
            if (srv == null)
            {
                versionLabel.Text = "TcAgent " + ext + " (server not set up)";
                versionLabel.ToolTip = "No TcAgent server registered for the chat yet - click \"Set up clients\" (or start Visual Studio 2022 once after installing the VSIX).";
                versionLabel.ClearValue(TextBlock.ForegroundProperty); versionLabel.Opacity = 0.9;
            }
            else if (srv == ext)
            {
                // all fine: the version is in the "..." menu, the top bar stays clean
                versionLabel.Text = "TcAgent " + ext;
                versionLabel.ToolTip = "TcAgent server and extension " + ext;
                versionLabel.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey); versionLabel.Opacity = 0.7;
                versionLabel.Visibility = Visibility.Collapsed;
                return;
            }
            else if (RegisteredVersion.IsSourceBuildOf(srv, ext))
            {
                // a build from the source folder (bin\publish) of this release: no mismatch, a quiet note only
                versionLabel.Text = "TcAgent " + ext + " (source build)";
                versionLabel.ToolTip = "The AI clients and the chat start a build from the source folder (TcAgent " + srv + "), registered with setup-clients.ps1.";
                versionLabel.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey); versionLabel.Opacity = 0.7;
            }
            else
            {
                versionLabel.Text = "TcAgent server " + srv + " \u2260 extension " + ext;
                versionLabel.ToolTip = "The chat still starts TcAgent " + srv + ". Click \"Set up clients\" (or start Visual Studio 2022 once after installing the VSIX), then \"New chat\".";
                versionLabel.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xE0, 0x7B, 0x00)); versionLabel.Opacity = 1;
            }
        }

        // the backend chosen last is the default next time (chat-backends.json "default")
        void SaveDefaultBackend(string key)
        {
            if (string.IsNullOrEmpty(key)) return;
            try
            {
                var ser = new JavaScriptSerializer();
                // no file yet: setup-clients.ps1 writes the full template later - do not create a partial one before it
                if (!File.Exists(SettingsFile)) return;
                var js = ser.Deserialize<Dictionary<string, object>>(File.ReadAllText(SettingsFile));
                if (js.TryGetValue("default", out var d) && d as string == key) return;
                js["default"] = key;
                Directory.CreateDirectory(Dir);
                File.WriteAllText(SettingsFile, Indent(ser.Serialize(js)), new UTF8Encoding(false));
                settingsStamp = File.GetLastWriteTimeUtc(SettingsFile);     // our own change - nothing to reload
            }
            catch (Exception ex) { status.Text = "Could not remember the backend: " + ex.Message; }
        }

        // ------------------------------------------------------------------ the language of the answers
        // chat-backends.json "answerLanguage": missing = the language of Windows, "request" = the language of the question,
        // otherwise a language tag ("de"). Prepared prompts are English: without this the answers would be too.
        const string AnswerRequest = "request";
        string answerLanguage;

        static CultureInfo Neutral(string tag)
        {
            try { var c = new CultureInfo(tag); return c.IsNeutralCulture || c.Parent == CultureInfo.InvariantCulture ? c : c.Parent; }
            catch { return null; }
        }

        [DllImport("kernel32.dll")] static extern ushort GetUserDefaultUILanguage();

        // the display language of Windows - in the IDE CurrentUICulture is the language of the IDE, which may be another one
        static string DisplayLanguage
        {
            get { try { return new CultureInfo(GetUserDefaultUILanguage()).Name; } catch { return CultureInfo.CurrentUICulture.Name; } }
        }

        static CultureInfo WindowsLanguage => Neutral(DisplayLanguage) ?? CultureInfo.GetCultureInfo("en");

        /// <summary>The languages of this Windows user (Settings > Language), then the display language and English.</summary>
        internal static List<CultureInfo> InstalledLanguages()
        {
            var tags = new List<string> { DisplayLanguage };
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Control Panel\International\User Profile"))
                    if (k?.GetValue("Languages") is string[] list) tags.AddRange(list);
            }
            catch { }
            tags.Add("en");
            return tags.Select(Neutral).Where(c => c != null && c != CultureInfo.InvariantCulture).GroupBy(c => c.Name).Select(g => g.First()).ToList();
        }

        static string Title(CultureInfo c) => c.TextInfo.ToTitleCase(c.NativeName);

        // the answers in the chosen language - files for knowledge or configuration always in English (KnowledgeLanguage.cs)
        string LanguageRule()
        {
            if (answerLanguage == AnswerRequest) return KnowledgeLanguage.AnswerRule(null);
            var c = (string.IsNullOrEmpty(answerLanguage) ? null : Neutral(answerLanguage)) ?? WindowsLanguage;
            return KnowledgeLanguage.AnswerRule(c.EnglishName);
        }

        void SetAnswerLanguage(string value)
        {
            answerLanguage = value;
            ChatSounds.Use(ChatSounds.Mode, value);        // the voice follows the answer language (ChatSounds.cs)
            try
            {
                if (!File.Exists(SettingsFile)) return;            // setup-clients.ps1 writes the full template later
                var ser = new JavaScriptSerializer();
                var js = ser.Deserialize<Dictionary<string, object>>(File.ReadAllText(SettingsFile));
                if (string.IsNullOrEmpty(value)) js.Remove("answerLanguage"); else js["answerLanguage"] = value;
                File.WriteAllText(SettingsFile, Indent(ser.Serialize(js)), new UTF8Encoding(false));
                settingsStamp = File.GetLastWriteTimeUtc(SettingsFile);     // our own change - nothing to reload
            }
            catch (Exception ex) { status.Text = "Could not remember the language: " + ex.Message; }
        }

        // JavaScriptSerializer writes one line - keep chat-backends.json readable for manual editing
        static string Indent(string json)
        {
            var sb = new StringBuilder(); int depth = 0; bool str = false, esc = false;
            for (int i = 0; i < json.Length; i++)
            {
                var ch = json[i];
                if (str)
                {
                    // inside a string: copy verbatim, track escapes (a string may end with an escaped backslash: "C:\\")
                    sb.Append(ch);
                    if (esc) esc = false; else if (ch == '\\') esc = true; else if (ch == '"') str = false;
                    continue;
                }
                if (ch == '"') { str = true; sb.Append(ch); continue; }
                switch (ch)
                {
                    case '{': case '[': sb.Append(ch).Append('\n').Append(' ', ++depth * 2); break;
                    case '}': case ']': sb.Append('\n').Append(' ', --depth * 2).Append(ch); break;
                    case ',': sb.Append(ch).Append('\n').Append(' ', depth * 2); break;
                    case ':': sb.Append(": "); break;
                    default: sb.Append(ch); break;
                }
            }
            return sb.ToString();
        }

        readonly List<Backend> backends = new List<Backend>();
        readonly List<KeyValuePair<string, string>> history = new List<KeyValuePair<string, string>>();
        int historyChars = 6000, preferred;
        Process proc;

        internal static ChatControl Instance;

        // A CLI could not reach GitHub's MCP policy and blocks the tcagent server (Copilot CLI fails closed): almost always the
        // proxy it got. One hint in the info bar, at most once a minute (ChatProxy.cs, #569).
        DateTime lastProxyHint;
        internal void ProxyHint(string text)
        {
            if (!ChatProxy.IsPolicyBlock(text)) return;
            if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(() => ProxyHint(text))); return; }
            if ((DateTime.Now - lastProxyHint).TotalSeconds < 60) return;
            lastProxyHint = DateTime.Now;
            Info("The AI client blocked the tcagent server: it could not fetch GitHub's MCP policy - usually the proxy it gets. " +
                 "Set it in TcAgent settings > Proxy (Test button there), then New chat.",
                 text.Trim() + "\nThe client gets: " + ChatProxy.Describe() +
                 "\nThe command-line clients use HTTPS_PROXY / HTTP_PROXY, not the Windows proxy. TCAGENT_PROXY = system takes the Windows proxy, an address sets one, none removes it.",
                 true);
        }

        internal void Notice(string msg)
        {
            if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(() => Notice(msg))); return; }
            msg = (msg ?? "").Trim();
            var setupDone = Regex.Match(msg, @"^TcAgent (\S+) registered:");
            if (setupDone.Success)
            {
                // "TcAgent x is set up for n clients - restart the open ones", the paths only in the details
                var lines = msg.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("- ")).ToList();
                var clients = lines.Count(l => !Regex.IsMatch(l, @"^- (Settings|Guide|Chat window|Environment)\b", RegexOptions.IgnoreCase));
                Info($"✓ TcAgent {setupDone.Groups[1].Value} is set up for {clients} client{(clients == 1 ? "" : "s")} - restart the open ones (desktop apps: tray icon > Quit).",
                     ShortPaths(string.Join("\n", lines)));
            }
            else if (msg.Contains("\n") || msg.Length > 160 || Regex.IsMatch(msg, @"could not|failed|not found|error", RegexOptions.IgnoreCase))
            {
                var first = msg.Split('\n')[0];
                Info(Short(ShortPaths(first), 200), msg.Contains("\n") || first.Length > 200 ? ShortPaths(msg) : null, Regex.IsMatch(msg, @"could not|failed|not found|error", RegexOptions.IgnoreCase));
            }
            else SystemLine(msg);
            UpdateVersionLabel();      // e.g. after the automatic setup at startup ("TcAgent x registered")
        }

        /// <summary>Puts a text into the input without sending it (Knowledge window: the order of an advice) - the person reads and sends.</summary>
        internal void Prefill(string text)
        {
            input.Text = text ?? "";
            FocusInput();
        }

        internal void FocusInput()
        {
            input.Focus();
            Keyboard.Focus(input);
            input.CaretIndex = input.Text.Length;
        }

        public ChatControl()
        {
            Instance = this;
            msgs = new MessagePanel(scroller) { Margin = new Thickness(8, 4, 8, 4) };
            LoadSettings();
            FillBackends(null);

            Content = BuildView();
            InitPickers();      // model and effort next to Send (ChatModels.cs)
            InitTokens();       // context fill and tokens, the token profile preview (ChatTokens.cs)

            // Adopt the VS color theme (light/dark)
            SetResourceReference(BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
            SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            ThemeView();
            contextBox.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            buildBox.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            status.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);

            send.Click += (s, e) => Send();
            stop.Click += (s, e) => Stop();
            setup.Click += (s, e) =>
            {
                status.Text = "Setting up AI clients …";
                System.Threading.Tasks.Task.Run(() =>
                {
                    Installer.Run(true, _ => { }, m => BridgePackage.Instance?.Notify(m));
                    UpdateVersionLabel();
                    Dispatcher.BeginInvoke(new Action(ReloadSettingsIfChanged));   // the setup may have changed the backends
                });
            };
            tests.Click += (s, e) =>
            {
                try { BridgePackage.Instance?.ShowTcUnit(true); } catch (Exception ex) { status.Text = "TcUnit window: " + ex.Message; }
            };
            clear.Click += (s, e) =>
            {
                ClearFollowUps();
                history.Clear(); msgs.Children.Clear(); cur = null; lock (toolCalls) toolCalls.Clear(); contextOff = false; TokensClear(); ResetWorkflow();
                ForgetConversation();       // the saved conversation stays; the next question starts a new one (ChatRecord.cs)
                KillSession(); ClearSessionFolders(); UpdateVersionLabel(); ShowEmptyState(); questionNo = 0; UpdateContextChip(); status.Text = "New conversation."; WarmUp();
            };
            // Pre-start the Claude session as soon as the window becomes visible or the backend changes
            IsVisibleChanged += (s, e) => { if (IsVisible) { WarmUp(); StartChecks(); } };
            backendBox.SelectionChanged += (s, e) => { SaveDefaultBackend(Current?.Key); UpdatePlaceholder(); if (IsVisible && !busy) WarmUp(); };
            Dispatcher.ShutdownStarted += (s, e) => KillSession();
            input.PreviewKeyDown += (s, e) =>
            {
                if (InputKey(e)) e.Handled = true;
                else if (e.Key == Key.Escape && busy) { e.Handled = true; Stop(); }
                else if (e.Key == Key.Escape) { e.Handled = true; BridgePackage.Instance?.ReturnToEditor(); }
            };
            status.Text = File.Exists(SettingsFile) ? "Ready." : "Default settings - \"⋯ > Set up clients\" sets up all clients.";
            turnClock.Tick += (s, e) => ShowWorking();
            ShowEmptyState();
            UpdatePlaceholder();
            // the conversation of this solution, kept from the last session (ChatRecord.cs)
            WatchSolution();
            LoadProjectConversation();
        }

        // ------------------------------------------------------------------ Settings
        DateTime settingsStamp;

        // the backend in the combo box: short name and a dot for its state (the word in the tooltip and the status line)
        readonly Dictionary<string, (TextBlock Dot, string State)> backendState = new Dictionary<string, (TextBlock, string)>();

        /// <summary>"Claude (Claude Code)" -> "Claude Code", "GitHub Copilot (CLI)" -> "GitHub Copilot".</summary>
        internal static string ShortName(string name)
        {
            var m = Regex.Match(name ?? "", @"^(.*?)\s*\((.+)\)\s*$");
            if (!m.Success) return name;
            return m.Groups[2].Value.Trim().Equals("CLI", StringComparison.OrdinalIgnoreCase) ? m.Groups[1].Value.Trim() : m.Groups[2].Value.Trim();
        }

        void SetState(Backend be, string state, string why = null)
        {
            if (be == null) return;
            if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(() => SetState(be, state, why))); return; }
            if (!backendState.TryGetValue(be.Key, out var e)) return;
            var (glyph, brush, word) = state switch
            {
                "ready" => ("●", OkBrush, "ready"),
                "starting" => ("◐", CardBorder, "starting"),
                "working" => ("◐", CardBorder, "working"),
                "error" => ("●", ErrorBrush, "error"),
                _ => ("○", DimBrush, "not started")
            };
            e.Dot.Text = glyph; e.Dot.Foreground = brush;
            backendState[be.Key] = (e.Dot, state);
            ((FrameworkElement)e.Dot.Parent).ToolTip = $"{be.Name}: {word}" + (string.IsNullOrEmpty(why) ? "" : "\n" + why);
            if (be == Current && state != "working") status.Text = $"{glyph} {ShortName(be.Name)} {word}" + (string.IsNullOrEmpty(why) ? "" : " - " + why.Split('\n')[0]);
        }

        void UpdatePlaceholder()
        {
            if (busy) FollowUpHints();         // what Enter does while the agent works (ChatFollowUp.cs, #681)
            else
            {
                placeholder.Text = $"Ask {ShortName(Current?.Name) ?? "the agent"} about this solution …";
                keys.Text = KeysText;
            }
            backendBox.ToolTip = Current?.Name;
        }

        void FillBackends(string keepKey)
        {
            backendBox.Items.Clear();
            backendState.Clear();
            foreach (var b in backends)
            {
                var dot = new TextBlock { Text = "○", Foreground = DimBrush, FontFamily = new FontFamily("Segoe UI Symbol"), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
                var name = new TextBlock { Text = ShortName(b.Name), VerticalAlignment = VerticalAlignment.Center };
                var sp = new StackPanel { Orientation = Orientation.Horizontal, ToolTip = b.Name };
                sp.Children.Add(dot); sp.Children.Add(name);
                backendState[b.Key] = (dot, "idle");
                backendBox.Items.Add(new ComboBoxItem { Content = sp, Tag = b });
            }
            var keep = keepKey == null ? -1 : backends.FindIndex(x => x.Key == keepKey);
            if (backendBox.Items.Count > 0) backendBox.SelectedIndex = keep >= 0 ? keep : Math.Min(preferred, backendBox.Items.Count - 1);
        }

        // chat-backends.json changed (client setup, edited by hand): read it again before the next question - otherwise the
        // window keeps working with the backends it read when it was created
        void ReloadSettingsIfChanged()
        {
            // TcAgent was updated (new VSIX, Set up clients): a running session still talks to the old server - start it again
            var server = Installer.RegisteredServerVersion();
            if (sess != null && !sess.Exited && server != null && sess.Server != null && server != sess.Server && sess.Turn == null)
            {
                SystemLine($"TcAgent {server} is set up - the chat session starts again with it (it used {sess.Server}).");
                KillSession();
            }
            try { if (!File.Exists(SettingsFile) || File.GetLastWriteTimeUtc(SettingsFile) == settingsStamp) return; } catch { return; }
            var key = Current?.Key;
            var old = Current;
            backends.Clear();
            LoadSettings();
            // a running session of a backend whose settings changed is started again with the new ones
            var now = backends.FirstOrDefault(x => x.Key == key);
            if (sess != null && (now == null || old == null || old.Args != now.Args || old.Format != now.Format || old.Exe != now.Exe)) KillSession();
            FillBackends(key);
        }

        void LoadSettings()
        {
            try { settingsStamp = File.Exists(SettingsFile) ? File.GetLastWriteTimeUtc(SettingsFile) : default; } catch { }
            var defaults = new[]
            {
                new Backend { Key = "claude", Name = "Claude (Claude Code)", Exe = "claude", Args = "-p --input-format stream-json --output-format stream-json --verbose --strict-mcp-config --mcp-config {mcpClaude} --allowedTools mcp__tcagent WebSearch", Stdin = true, Format = "claude-stream" },
                new Backend { Key = "copilot", Name = "GitHub Copilot (CLI)", Exe = "copilot", Args = "--acp --no-ask-user --allow-tool tcagent", Format = "acp" },
                new Backend { Key = "gemini", Name = "Gemini (Gemini CLI)", Exe = "gemini", Args = "--allowed-mcp-server-names tcagent", Stdin = true },
                new Backend { Key = "codex", Name = "ChatGPT (Codex CLI)", Exe = "codex", Args = "exec --skip-git-repo-check -", Stdin = true },
                // a local model (Ollama or another OpenAI-compatible server) through OpenCode's ACP mode - docs/OFFLINE.md
                new Backend { Key = "opencode", Name = "Local model", Exe = "opencode", Args = "acp", Format = "acp" },
            };
            string def = null;
            try
            {
                if (File.Exists(SettingsFile))
                {
                    var js = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(SettingsFile));
                    def = js.TryGetValue("default", out var d) ? d as string : null;
                    if (js.TryGetValue("historyChars", out var hc) && hc is int h) historyChars = h;
                    if (js.TryGetValue("sendContext", out var sc) && sc is bool b0) contextBox.IsChecked = b0;
                    answerLanguage = js.TryGetValue("answerLanguage", out var al) ? al as string : null;
                    if (js.TryGetValue("buildAfterChange", out var ba) && ba is bool b1) buildBox.IsChecked = b1;
                    if (js.TryGetValue("saveHistory", out var sh) && sh is bool b2) saveHistory = b2;
                    ReadInputHeight(js);         // the height of the input (ChatLayout.cs)
                    if (js.TryGetValue("backends", out var bo) && bo is Dictionary<string, object> bs)
                        foreach (var kv in bs)
                            if (kv.Value is Dictionary<string, object> v)
                                backends.Add(new Backend
                                {
                                    Key = kv.Key, Name = v.TryGetValue("name", out var n) ? n as string : kv.Key,
                                    Exe = v.TryGetValue("exe", out var x) ? x as string : kv.Key, Args = v.TryGetValue("args", out var a) ? a as string : "",
                                    Stdin = v.TryGetValue("stdin", out var si) && si is bool sb && sb,
                                    Format = v.TryGetValue("format", out var fm) ? fm as string : null
                                });
                }
            }
            catch (Exception ex) { status.Text = "chat-backends.json is invalid: " + ex.Message; }
            if (backends.Count == 0) backends.AddRange(defaults);
            // the local model comes along by itself once OpenCode is installed - also when chat-backends.json was written before
            else if (!backends.Any(IsOpenCode) && OpenCodeInstalled()) backends.Add(defaults.First(x => x.Key == "opencode"));
            preferred = Math.Max(0, backends.FindIndex(x => x.Key == def));
            UpdateSoundButton();           // "soundMode" may have changed in the file (ChatSoundsView.cs)
        }

        // ------------------------------------------------------------------ Send
        // Two kinds of backends:
        //  * one-shot: one process per question (Copilot, Gemini, Codex) - the history is sent along in the prompt
        //  * persistent: Claude Code with --input-format stream-json and every ACP backend (ChatAcp.cs) stay open in the
        //    background; follow-up questions save the startup, MCP connection and history (the agent keeps the history itself)
        static bool IsPersistent(Backend be) => be.Format == "claude-stream" && (be.Args ?? "").Contains("--input-format stream-json") || IsAcp(be);

        sealed class Session
        {
            public Process P; public Backend Be; public Stream In;
            public readonly StringBuilder Answer = new StringBuilder(), Err = new StringBuilder();
            public TaskCompletionSource<string> Turn; public Stopwatch TurnSw; public string Summary;
            public bool Exited, Greeted, Interrupted, Resumed; public readonly Stopwatch Up = Stopwatch.StartNew();
            public AcpState Acp;                // ACP backends (ChatAcp.cs)
            public string Server;               // TcAgent version registered when the session started
            public Task Writes = Task.CompletedTask;    // the writes to stdin, in order (WriteIn)
            public readonly TcAgent.InjectedMessages Injected = new TcAgent.InjectedMessages();     // messages sent into the running answer (ChatFollowUp.cs, #681)
            public volatile bool InputStuck;    // a write has not finished for a while: the agent does not read its input
        }
        Session sess;

        // What the chat does with the agent right now - read by the stall watchdog of the bridge (TcAgentBridge.cs)
        internal static volatile string Activity;

        // ------------------------------------------------------------------ writes to the agent's stdin
        // Never on the UI thread: an agent that does not read its input (busy, or itself waiting until its output is read)
        // blocks the write - on the UI thread that froze the whole IDE ("not responding"). The writes run one after another
        // on a pool thread; one that has not finished after 15 s is reported in the chat, and Stop then ends the session.
        const int InputStuckMs = 15000;

        Task WriteIn(Session s, string json, string what)
        {
            var bytes = new UTF8Encoding(false).GetBytes(json);
            Task t;
            lock (s)
            {
                t = s.Writes = s.Writes.ContinueWith(_ =>
                {
                    Activity = $"writing {what} to {s.Be?.Name} ({bytes.Length / 1024} KB)";
                    try { lock (writeLock) { s.In.Write(bytes, 0, bytes.Length); s.In.Flush(); } }
                    finally { Activity = null; }
                }, System.Threading.CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
            }
            _ = Task.WhenAny(t, Task.Delay(InputStuckMs)).ContinueWith(w =>
            {
                if (t.IsCompleted || s.Exited || s.InputStuck) return;
                s.InputStuck = true;
                BridgePackage.Instance?.LogLine($"Chat: {s.Be?.Name} has not read {what} for {InputStuckMs / 1000} s (stdin blocked)");
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (sess != s) return;
                    SystemLine($"{s.Be?.Name} has not taken {what} for {InputStuckMs / 1000} s - it does not read its input. Stop ends the session; the next question starts a new one.", true);
                }));
            }, TaskScheduler.Default);
            t.ContinueWith(_ => s.InputStuck = false, TaskContinuationOptions.OnlyOnRanToCompletion);
            return t;
        }

        Backend Current => (backendBox.SelectedItem as ComboBoxItem)?.Tag as Backend;

        (string file, string args) CommandLine(Backend be, string prompt, string workDir)
        {
            var a = be.Args ?? "";
            a = a.Replace("{mcpClaude}", Quote(Path.Combine(Dir, "mcp-claude.json")))
                 .Replace("{mcpCopilot}", Quote(Path.Combine(Dir, "mcp-copilot.json")))
                 .Replace("{prompt}", Quote(prompt ?? ""));
            // attachments (PDF, images) are read by Claude Code with its Read tool from the attachments folder
            if ((be.Exe ?? "").IndexOf("claude", StringComparison.OrdinalIgnoreCase) >= 0 && a.Contains("--allowedTools"))
            {
                if (!Regex.IsMatch(a, @"--allowedTools\s[^-]*\bRead\b")) a = a.Replace("--allowedTools ", "--allowedTools Read ");
                if (!a.Contains("--add-dir")) { Directory.CreateDirectory(AttachDir); a += " --add-dir " + Quote(AttachDir); }
                // permission questions (e.g. a file outside the shared folders) come to this window as can_use_tool requests
                // instead of being refused silently - only the persistent session can answer them (stdin stays open)
                if (IsPersistent(be) && !a.Contains("--permission-prompt-tool")) a += " --permission-prompt-tool stdio";
            }
            // Codex: its own approval cannot be shown in "codex exec"; TcAgent asks itself before runtime actions (CodexArgs.cs, TcAgent#10)
            if ((be.Exe ?? "").IndexOf("codex", StringComparison.OrdinalIgnoreCase) >= 0) a = CodexArgs.ForChat(a, CodexConfig());
            a += SharedArgs(be, workDir);
            a += PickArgs(be);          // the chosen model and effort of Claude Code (ChatModels.cs)
            var (f, prefix) = Resolve(be.Exe);
            return (f, (prefix + " " + a).Trim());
        }

        static string CodexConfig()
        {
            try
            {
                var home = Environment.GetEnvironmentVariable("CODEX_HOME");
                var f = Path.Combine(string.IsNullOrEmpty(home) ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex") : home, "config.toml");
                return File.Exists(f) ? File.ReadAllText(f) : null;
            }
            catch (Exception ex) { BridgePackage.Instance?.LogLine("Chat: Codex config.toml not read: " + ex.Message); return null; }
        }

        static ProcessStartInfo Psi(string file, string args, Backend be, string workDir)
        {
            var psi = new ProcessStartInfo(file, args)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = new UTF8Encoding(false), StandardErrorEncoding = new UTF8Encoding(false),
                WorkingDirectory = workDir ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
            };
            psi.EnvironmentVariables["TCAGENT_CLIENT"] = "chat:" + be.Key;
            psi.EnvironmentVariables["NO_COLOR"] = "1";
            // TcAgent always works in THIS IDE - no project name needed, even when several instances are open
            psi.EnvironmentVariables["TCAGENT_VS_PID"] = Process.GetCurrentProcess().Id.ToString();
            psi.EnvironmentVariables["TCAGENT_QUESTION_FILE"] = QuestionFile;     // one changeset per question (#625)
            psi.EnvironmentVariables.Remove("TCAGENT_SOLUTION");
            // Otherwise Claude Code loads MCP tools lazily via ToolSearch (one extra round each); TcAgent has few tools
            if (!psi.EnvironmentVariables.ContainsKey("ENABLE_TOOL_SEARCH")) psi.EnvironmentVariables["ENABLE_TOOL_SEARCH"] = "false";
            LocalModelEnv(psi, be);     // OpenCode with the local model of the TcAgent settings (ChatLocal.cs)
            ChatProxy.Apply(psi);       // HTTPS_PROXY/HTTP_PROXY/NO_PROXY from the TcAgent settings, only for this process (ChatProxy.cs, #569)
            return psi;
        }

        // Start the persistent session (also in advance once the window is visible -> first question without startup time)
        // Never on the UI thread: on a cold start Process.Start can wait for seconds (a big program, the virus scanner), and
        // Visual Studio blames the extension for that time. A warm-up and a question share one start.
        Task<Session> starting;
        Backend startingBe;
        volatile int startGeneration;       // KillSession: a start still under way is no longer wanted

        async Task<Session> EnsureSession(Backend be)
        {
            if (sess != null && !sess.Exited && sess.Be == be) return sess;
            if (starting != null && startingBe == be) return await starting;
            KillSession();
            var t = StartSession(be, SolutionDir(), startGeneration);
            starting = t; startingBe = be;
            try { return await t; }
            finally { if (starting == t) { starting = null; startingBe = null; } }
        }

        async Task<Session> StartSession(Backend be, string workDir, int generation)
        {
            var sw = Stopwatch.StartNew();
            // the agent's own session of the reopened conversation (ChatRecord.cs): Claude Code --resume, ACP session/load
            var resume = TakeResume(be);
            var s = await Task.Run(() =>
            {
                var (file, args) = CommandLine(be, null, workDir);
                if (resume != null && be.Format == "claude-stream") args += " --resume " + resume;
                var n = new Session { Be = be, Acp = IsAcp(be) ? new AcpState { ResumeId = resume } : null, Server = Installer.RegisteredServerVersion() };
                // Claude continues its session: it knows the instructions and the conversation - the next prompt is a follow-up
                if (resume != null && n.Acp == null) { n.Greeted = true; n.Resumed = true; }
                n.P = Process.Start(Psi(file, args, be, workDir));
                n.In = n.P.StandardInput.BaseStream;
                return n;
            });
            BridgePackage.Instance?.LogLine($"Chat: {be.Key} started in {sw.ElapsedMilliseconds} ms");
            if (generation != startGeneration)
            {
                try { Process.Start(new ProcessStartInfo("taskkill", $"/T /F /PID {s.P.Id}") { CreateNoWindow = true, UseShellExecute = false }); } catch { }
                throw new OperationCanceledException("The chat session was closed while it started.");
            }
            _ = Task.Run(() =>
            {
                string line;
                try { while ((line = s.P.StandardOutput.ReadLine()) != null) if (s.Acp != null) OnAcpLine(s, line); else OnSessionLine(s, line); } catch { }
                s.Exited = true;
                s.Turn?.TrySetResult(null);
            });
            _ = Task.Run(() => { string line; try { while ((line = s.P.StandardError.ReadLine()) != null) { lock (s.Err) s.Err.AppendLine(line); ProxyHint(line); } } catch { } });
            if (s.Acp == null) lock (tokenLock) sessionCost.Started(s.Resumed);     // a new process counts its cost from 0 (#602)
            sess = s;
            if (s.Resumed) { handover = null; SystemLine("↻ Continues the agent's session of the last conversation."); }
            return s;
        }

        void OnSessionLine(Session s, string line)
        {
            // a permission or question card waits for the user: on its own task, so this reader keeps reading the output -
            // otherwise the agent (several agents streaming) blocks on a full stdout pipe and both sides wait for each other
            if (line.IndexOf("\"control_request\"", StringComparison.Ordinal) >= 0 && ParseControl(line) is Dictionary<string, object> ctl)
            {
                Task.Run(() => { try { ControlRequest(s, ctl); } catch (Exception ex) { BridgePackage.Instance?.LogLine("Chat: control request: " + ex.Message); } });
                return;
            }
            if (InjectedEvent(s, line)) return;             // a message sent while it works was read (ChatFollowUp.cs, #681)
            if (ContextAnswer(line)) return;                // the fill after a compaction (ChatTokens.cs, #599)
            var t = s.TurnSw?.Elapsed.TotalSeconds ?? 0;
            var (show, final, stat, sum, done) = ClaudeEvent(line, t, s.Answer.Length > 0);
            if (stat != null && stat.StartsWith("Claude ready")) SetState(s.Be, s.Turn == null ? "ready" : "working");
            if (s.Turn == null) return;                     // do not show output before the first question (startup)
            if (final != null) s.Answer.AppendLine(final);
            if (sum != null) s.Summary = sum;
            if (show != null) AgentAppend(show);
            // a message that came too late for this answer gets a second one: the turn goes on until that is there too (#681)
            if (done && s.Injected.Result()) s.Turn?.TrySetResult(s.Answer.ToString());
            else if (done && claudeError is ClaudeError err) { AgentAppend("\n⚠ " + err.Text + "\n"); claudeError = null; }
        }

        // ------------------------------------------------------------------ Permission questions of Claude Code
        // With --permission-prompt-tool stdio Claude Code asks this window before a tool call its rules do not allow
        // (a file outside the working folder and the shared folders, a command ...):
        //   {"type":"control_request","request_id":..,"request":{"subtype":"can_use_tool","tool_name":"Read","input":{..},
        //    "description":"D:\\...","decision_reason":"Path is outside allowed working directories","permission_suggestions":[..]}}
        // The answer goes back on stdin as control_response: allow (once, or with the suggested rules for this session) or deny.
        readonly object writeLock = new object();

        static Dictionary<string, object> ParseControl(string line)
        {
            Dictionary<string, object> e;
            try { e = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(line); }
            catch { return null; }
            return e != null && (e.TryGetValue("type", out var ty) ? ty as string : null) == "control_request" ? e : null;
        }

        void ControlRequest(Session s, Dictionary<string, object> e)
        {
            var id = e.TryGetValue("request_id", out var ri) ? ri as string : null;
            var req = e.TryGetValue("request", out var rq) ? rq as Dictionary<string, object> : null;
            var subtype = req != null && req.TryGetValue("subtype", out var su) ? su as string : null;
            Dictionary<string, object> response;
            if (subtype == "can_use_tool")
            {
                var tool = (req.TryGetValue("display_name", out var dn) ? dn as string : null) ?? (req.TryGetValue("tool_name", out var tn) ? tn as string : "?");
                var input = req.TryGetValue("input", out var ip) ? ip as Dictionary<string, object> : null;
                var what = req.TryGetValue("description", out var de) ? de as string : null;
                var why = req.TryGetValue("decision_reason", out var dr) ? dr as string : null;
                var suggestions = req.TryGetValue("permission_suggestions", out var ps) ? ps as IEnumerable : null;
                if (SharedRead(req.TryGetValue("tool_name", out var tr) ? tr as string : null, input))
                {
                    WriteControl(s, new Dictionary<string, object> { ["subtype"] = "success", ["request_id"] = id,
                        ["response"] = new Dictionary<string, object> { ["behavior"] = "allow", ["updatedInput"] = input } });
                    return;
                }
                // follow-up question of the agent (tool AskUserQuestion): options to click or a free answer
                if ((req.TryGetValue("tool_name", out var tq) ? tq as string : null) == "AskUserQuestion" && input != null)
                {
                    // card in the chat (ChatCards.cs), waits for the answer or until the time of the setting is over (#685)
                    bool expired = false;
                    var answers = AskQuestions(input, CardClock.ForAgent(TcSetting("TCAGENT_ASK_WAIT"), 0, DateTime.UtcNow), () => expired = true);
                    var ra = new Dictionary<string, object>();
                    if (answers == null)
                    {
                        ra["behavior"] = "deny";
                        ra["message"] = expired
                            ? "The question EXPIRED: the user did not answer in time and has decided nothing. Do not guess the answer and do not ask the same again at once; continue without it if you can, otherwise end your turn and say what you need."
                            : "The user closed the question without answering. Do not ask the same again; continue without it or ask in your answer.";
                    }
                    else
                    {
                        var updated = new Dictionary<string, object>(input) { ["answers"] = answers };
                        ra["behavior"] = "allow";
                        ra["updatedInput"] = updated;
                    }
                    WriteControl(s, new Dictionary<string, object> { ["subtype"] = "success", ["request_id"] = id, ["response"] = ra });
                    return;
                }
                var choice = AskPermission(tool, what, why, input, SuggestionText(suggestions));   // card in the chat (ChatCards.cs)
                var r = new Dictionary<string, object>();
                if (choice == "deny" || choice == "expired")
                {
                    r["behavior"] = "deny";
                    r["message"] = choice == "expired"
                        ? "The permission request EXPIRED: the user did not answer in time and has not denied it. Do not retry it at once and do not work around it; continue without it if you can, otherwise end your turn and say what you need the permission for."
                        : "The user denied this in the TcAgent Chat. Do not retry it; ask the user how to continue.";
                }
                else
                {
                    r["behavior"] = "allow";
                    r["updatedInput"] = input ?? new Dictionary<string, object>();
                    if (choice == "session" && suggestions != null) r["updatedPermissions"] = suggestions;
                }
                response = new Dictionary<string, object> { ["subtype"] = "success", ["request_id"] = id, ["response"] = r };
            }
            // other requests of the protocol are not used by this window - answer so the CLI does not wait
            else response = new Dictionary<string, object> { ["subtype"] = "error", ["request_id"] = id, ["error"] = "not supported by the TcAgent Chat: " + subtype };
            WriteControl(s, response);
        }

        void WriteControl(Session s, Dictionary<string, object> response)
        {
            var json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(new Dictionary<string, object> { ["type"] = "control_response", ["response"] = response }) + "\n";
            _ = WriteIn(s, json, "the answer to its request").ContinueWith(t => { _ = t.Exception; });   // a session that ended meanwhile: nothing to do
        }

        // "Read in D:\...\**" from the suggested rules ({"type":"addRules","rules":[{"toolName":"Read","ruleContent":"//d/x/**"}]},
        // {"type":"addDirectories","directories":[..]})
        static string SuggestionText(IEnumerable suggestions)
        {
            if (suggestions == null) return null;
            var parts = new List<string>();
            foreach (var o in suggestions)
            {
                if (!(o is Dictionary<string, object> sg)) continue;
                if (sg.TryGetValue("rules", out var rs) && rs is IEnumerable rules)
                    foreach (var x in rules)
                        if (x is Dictionary<string, object> rule)
                        {
                            var content = rule.TryGetValue("ruleContent", out var rc) ? rc as string : null;
                            // "//d/GitLocal/x/**" -> "D:\GitLocal\x\**"
                            if (content != null && Regex.IsMatch(content, "^//[a-zA-Z]/")) content = char.ToUpperInvariant(content[2]) + ":" + content.Substring(3).Replace('/', '\\');
                            parts.Add((rule.TryGetValue("toolName", out var tn) ? tn as string : "?") + (content != null ? " in " + content : ""));
                        }
                if (sg.TryGetValue("directories", out var ds) && ds is IEnumerable dirs)
                    foreach (var d in dirs) parts.Add("folder " + d);
            }
            return parts.Count > 0 ? string.Join(", ", parts) : null;
        }

        internal void EndSession() => KillSession();

        void KillSession()
        {
            var s = sess; sess = null;
            startGeneration++; starting = null; startingBe = null;
            CancelOpenCards();          // a card that is still open counts as "deny" / "not answered"
            lateAnswers.Clear();
            if (s == null) return;
            SetState(s.Be, "idle");
            s.Turn?.TrySetResult(null);
            if (s.Exited) return;
            // taskkill first, then close stdin off the UI thread: a write the agent never read holds the pipe, and closing it
            // waits for that write
            try { Process.Start(new ProcessStartInfo("taskkill", $"/T /F /PID {s.P.Id}") { CreateNoWindow = true, UseShellExecute = false }); } catch { }
            var input = s.In;
            Task.Run(() => { try { input.Close(); } catch { } });
        }

        // The first warm-up waits until the IDE has loaded: the window is there at once and shows "starting", the agent and its
        // server do not compete with the solution load. A question sent before that starts the session right away.
        Task ideLoaded;

        async Task WaitForIde()
        {
            await Task.Delay(3000);
            await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }

        async void WarmUp()
        {
            var be = Current;
            if (be == null) return;
            try
            {
                if (ideLoaded == null || !ideLoaded.IsCompleted)
                {
                    SetState(be, "starting", "as soon as the IDE has loaded");
                    await (ideLoaded = ideLoaded ?? WaitForIde());
                    if (be != Current) { SetState(be, "idle"); return; }    // the warm-up of the new backend is under way
                    if (busy) return;               // a question was faster
                }
                if (!IsPersistent(be))
                {
                    // a backend that starts per question: ready if its program is there
                    await Task.Run(() => Resolve(be.Exe));
                    SetState(be, "ready", "starts with each question");
                    return;
                }
                if (sess != null && !sess.Exited && sess.Be == be) return;
                SetState(be, "starting");
                var s = await EnsureSession(be);
                if (s.Acp != null) _ = AcpOpen(s).ContinueWith(t => SetState(be, t.IsFaulted || s.Exited ? "error" : "ready", t.Exception?.GetBaseException().Message));
                else _ = Task.Delay(2500).ContinueWith(t =>
                {
                    if (sess != s) return;
                    string err; lock (s.Err) err = s.Err.ToString().Trim();
                    SetState(be, s.Exited ? "error" : "ready", s.Exited ? Tail(err, 300) : null);
                });
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { SetState(be, "error", ex.Message); }
        }

        bool busy;

        internal bool IsBusy => busy;

        // while the agent works: "◐ Claude Code is working · 3 tool calls · 12 s · tc_check"; afterwards "Done in …"
        readonly System.Windows.Threading.DispatcherTimer turnClock = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        DateTime turnStart;
        string workingName, lastTool, doneText;

        void ShowWorking()
        {
            UpdateElapsed();                   // the live time next to the figure, also while a card waits (#588)
            if (!busy) return;
            if (status.Text.StartsWith("Waiting for your answer")) return;   // an open card says what is needed
            var n = turnTools;
            status.Text = $"◐ {workingName} is working · {n} tool call{(n == 1 ? "" : "s")} · {ChatTurnActions.Elapsed(DateTime.Now - turnStart)}" + (lastTool != null ? " · " + lastTool : "");
            UpdateThinkingInfo();
        }

        string Done(double sec) => $"✓ Done in {ChatTurnActions.Elapsed(TimeSpan.FromSeconds(sec))} · {turnTools} tool call{(turnTools == 1 ? "" : "s")}";

        // Question from outside (inline box in the code window); the context was already captured there
        internal void SendExternal(string text, string ctx) => Send(text, ctx);

        // Backend name for the inline box - even if the chat window does not exist yet
        internal static string DefaultBackendName()
        {
            if (Instance?.Current != null) return Instance.Current.Name;
            try
            {
                var js = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(SettingsFile));
                var def = js.TryGetValue("default", out var d) ? d as string : "claude";
                if (js.TryGetValue("backends", out var bo) && bo is Dictionary<string, object> bs && bs.TryGetValue(def ?? "", out var b)
                    && b is Dictionary<string, object> bd && bd.TryGetValue("name", out var n)) return n as string;
            }
            catch { }
            return "Claude (Claude Code)";
        }

        // regen: a question sent again by Regenerate (its context and attachments as before, #579)
        // answer: the answer to a question card that nobody collected (SendLateAnswers, #680)
        // compact: "/compact" goes to the agent's own session as it is (no prompt around it, no question bubble, no answer bar) - #599
        /// <summary>The question the agent works on now, for the change log: every question of this chat is its own changeset in
        /// the window TcAgent Changes (#625). TcAgent.exe reads it before each recorded change (TCAGENT_QUESTION_FILE).</summary>
        internal static readonly string QuestionFile = Path.Combine(Dir, "bridge", "questions", Process.GetCurrentProcess().Id + ".json");

        static int questionNo;                                   // questions of this conversation (0 again for a new chat)
        static string questionId;                                // the id of the question now = its changeset (usage statistics, #620)

        static void StartQuestion(string text)
        {
            questionNo++;
            questionId = DateTime.Now.Ticks.ToString(CultureInfo.InvariantCulture);
            try
            {
                var title = Regex.Replace(text ?? "", @"\s+", " ").Trim();
                if (title.Length > 120) title = title.Substring(0, 119).TrimEnd() + "…";
                Directory.CreateDirectory(Path.GetDirectoryName(QuestionFile));
                var json = new JavaScriptSerializer().Serialize(new Dictionary<string, object>
                {
                    ["id"] = questionId, ["title"] = title, ["n"] = questionNo, ["at"] = DateTime.Now.ToString("s", CultureInfo.InvariantCulture),
                });
                var tmp = QuestionFile + ".tmp";
                File.WriteAllText(tmp, json);
                if (File.Exists(QuestionFile)) File.Delete(QuestionFile);
                File.Move(tmp, QuestionFile);
            }
            catch { }
        }

        async void Send(string external = null, string externalCtx = null, ChatTurn regen = null, bool compact = false, bool answer = false, FollowUp queued = null)
        {
            if (busy)
            {
                // a message while the agent works: into the running answer or into the queue (ChatFollowUp.cs, #681)
                if (regen == null && !compact && !answer && queued == null) SendWhileBusy(external, externalCtx);
                return;
            }
            ReloadSettingsIfChanged();
            var text = (queued?.Text ?? external ?? input.Text).Trim();
            if (text.Length == 0) return;
            var be = Current;
            if (be == null) return;

            string ctx = compact ? null
                       : queued != null ? queued.Ctx
                       : regen != null ? regen.Ctx
                       : external != null ? (contextBox.IsChecked == true ? externalCtx : null)
                                          : (contextBox.IsChecked == true && !contextOff ? EditorContext() : null);
            if (queued == null) contextOff = false;
            // the @Names in the question and their tree paths: always, also without editor context (ChatMentions.cs, #619)
            if (!compact && regen == null && queued == null && MentionPrompt(text) is string refs) ctx = (ctx != null ? ctx + "\n\n" : "") + refs;
            var att = regen != null ? new List<Attachment>(regen.Att) : queued != null ? queued.Att : external == null && !compact ? TakeAttachments() : new List<Attachment>();
            var turn = new ChatTurn { Id = ChatTurnActions.NewTurnId(), Text = text, Ctx = ctx, Att = att, Backend = ShortName(be.Name) };
            if (compact) SystemLine("⇣ Compacting the conversation …");
            else AddUserBubble(text, ctx, att, queued != null ? queued.FromCode : external != null && regen == null && !answer);
            var firstElement = msgs.Children.Count > 0 ? msgs.Children[msgs.Children.Count - 1] : null;   // the question (#579)
            if (!compact && firstElement != null) turnQuestions[turn.Id] = firstElement;                            // for the Ratings tab (#597)
            if (!compact) RecordQuestion(text, ctx, att, turn.Id);
            if (!compact) StartQuestion(text);
            var before = ContextPercent();
            TokensTurnStart(text);
            var answered = history.Count;
            if (external == null && queued == null) { RememberPrompt(text); input.Clear(); }
            var docs = AttachmentPrompt(att);
            if (docs != null) ctx = (ctx != null ? ctx + "\n\n" : "") + docs;
            busy = true; stoppedByUser = false; stop.IsEnabled = true; stop.Visibility = Visibility.Visible;      // Send stays: messages for the running answer (#681)
            turnBackend = be; turnCtx = ctx; turnAdded.Clear();
            beforeCard.Clear(); turnTools = 0; turnFails = 0; lastTool = null; runningCall = null; turnStart = DateTime.Now; workingName = ShortName(be.Name);
            lock (turnCalls) { turnCalls.Clear(); turnKnowledge.NewTurn(be.Key); } turnWorkflow = workflowName;
            SetState(be, "working");
            turnClock.Start();
            ChatSounds.WorkStarted(this);      // the typing sound now and then, if switched on (ChatSounds.cs, #533)
            UpdatePendingBubble();             // "· thinking …" next to the open cards (#580)
            UpdateElapsed();                   // ⏱ 0:00 (#588)
            bool failed = false;
            compacting = compact;
            UpdatePlaceholder(); UpdateQueue();
            try
            {
                if (IsPersistent(be)) await SendPersistent(be, text, ctx);
                else await SendOnce(be, text, ctx);
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                failed = true;
                SystemLine($"{be.Name} could not be started: {ex.Message}\nIs the CLI installed and signed in? If needed, enter its path in chat-backends.json.", true);
                SetState(be, "error", ex.Message);
            }
            catch (OperationCanceledException) { }          // stopped while the session started
            catch (Exception ex) { failed = true; SystemLine(ex.Message, true); }
            finally
            {
                turnClock.Stop();
                compacting = false;
                ChatSounds.WorkEnded(this);
                FlushAgent();                   // what is still to be shown, also "read by" of the messages added on the way (#681)
                if (turnAdded.Count > 0) { DropEmptyBubble(); turn.Text = QuestionWithAdded(text); }
                TakeBackUnread();               // messages the agent has not read go back into the queue
                if (history.Count > answered) RecordAnswer(history[history.Count - 1].Value, (DateTime.Now - turnStart).TotalSeconds);
                else if (stoppedByUser) Record("stopped");
                RecordTokens();                 // the numbers of this question, saved with the conversation (ChatTokens.cs)
                try { RecordUsage(turn.Id, text, compact, (DateTime.Now - turnStart).TotalSeconds); } catch { }    // and for the usage statistics (#620)
                var figure = WorkingFigure();   // its figure shows them when the mouse rests on it (ChatLayout.cs)
                if (!compact)
                    try { EndKnowledge(turn, text, history.Count > answered ? history[history.Count - 1].Value : null); }       // the skills and lessons it used (#603)
                    catch (Exception ex) { SystemLine("Used knowledge: " + ex.Message, true); }
                FlushAgent(); cur = null; busy = false; SetWorking(null);
                UpdatePendingBubble();          // the open cards without "thinking" (#580)
                UpdateElapsed();                // the time goes (#588)
                var stats = CurrentStats((DateTime.Now - turnStart).TotalSeconds);
                if (compact && !failed && !stoppedByUser) CompactDone(before);
                else if (!compact && !failed) CompactAfterNextAnswer();
                if (history.Count > answered && !stoppedByUser && !compact)
                    try { AddAnswerBar(turn, stats, history[answered], firstElement); }       // 👍 👎 ↻ ⧉ 🗑 (ChatAnswerBar.cs, #579)
                    catch (Exception ex) { SystemLine("Action bar: " + ex.Message, true); }
                SetFinishedFigure(figure, stats); stop.IsEnabled = false; stop.Visibility = Visibility.Collapsed; PickAfterTurn();
                var st = backendState.TryGetValue(be.Key, out var bs) ? bs.State : null;
                if (!failed && st == "working") SetState(be, sess != null && sess.Be == be || !IsPersistent(be) ? "ready" : "idle", null);
                status.Text = doneText ?? status.Text;
                doneText = null;
                UpdateContextChip();
                // answers to question cards the agent did not collect in this turn go to it now; not after Stop (#680)
                if (stoppedByUser) { if (lateAnswers.DropAnswered()) SystemLine("⊘ Your answer to the question card was not passed on, because you stopped the agent."); }
                // then the queue, one message after the other; it waits after an answer that failed (#681)
                if (!stoppedByUser && queue.Count > 0 && (failed || !compact && history.Count <= answered)) queuePaused = true;
                UpdatePlaceholder(); UpdateQueue();
                _ = Dispatcher.BeginInvoke(new Action(SendNext));
            }
        }

        async Task SendPersistent(Backend be, string text, string ctx)
        {
            if (IsAcp(be)) { await SendAcp(be, text, ctx); return; }
            var warm = sess != null && !sess.Exited && sess.Be == be;
            if (!warm) status.Text = $"{be.Name} is starting ...";
            var s = await EnsureSession(be);
            s.Answer.Clear(); s.Summary = null; s.Interrupted = false;
            s.TurnSw = Stopwatch.StartNew();
            claudeNote = claudeError = null;
            s.Turn = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            var prompt = compacting ? text : BuildPrompt(text, ctx, followUp: s.Greeted, askTool: true);
            if (!compacting) s.Greeted = true;
            status.Text = compacting ? $"{be.Name} is compacting the conversation ..." : $"{be.Name} is working ... ({(warm ? "session running" : "session starting")})";
            StartAgent(be.Name);
            s.Injected.Begin();
            // not s.In.WriteAsync: on the synchronous pipe stream it can wait on the UI thread (WriteIn)
            var written = WriteIn(s, ClaudeUserLine(Guid.NewGuid().ToString(), prompt), "the question");
            await Task.WhenAny(written, s.Turn.Task);
            if (written.IsFaulted && !s.Turn.Task.IsCompleted) s.Turn.TrySetResult(null);     // the session ended: reported below
            var answer = await s.Turn.Task;
            s.Turn = null;
            FlushAgent();                       // before the lines below, and for the messages read on the way (#681)
            if (answer == null)
            {
                string err; lock (s.Err) err = s.Err.ToString().Trim();
                FlushAgent();
                SystemLine($"{be.Name} session ended." + (err.Length > 0 ? "\n" + Tail(err, 2500) : ""), true);
                doneText = "Session ended - the next question starts a new one.";
                SetState(be, "error", "the session ended" + (err.Length > 0 ? ": " + Tail(err, 300) : ""));
                if (sess == s) sess = null;
                return;
            }
            if (s.Interrupted) { FlushAgent(); SystemLine("⊘ Stopped by you - the conversation goes on with the next question."); }
            doneText = Done(s.TurnSw.Elapsed.TotalSeconds) + (s.Summary != null ? " · " + s.Summary : "");
            if (!s.Interrupted && claudeError == null) ChatSounds.TurnEnded(s.TurnSw.Elapsed);     // the "done" notice after a long turn (ChatSounds.cs)
            if (answer.Length > 0 && !compacting) history.Add(new KeyValuePair<string, string>(QuestionWithAdded(text), answer.Trim()));
            if (!s.Interrupted) ClaudeFailed(be);
            if (compacting && !s.Interrupted && compactSeen && compactError == null) await AskContextUsage(s);     // the ring shows the new fill at once (#599)
        }

        async Task SendOnce(Backend be, string text, string ctx)
        {
            var prompt = BuildPrompt(text, ctx, followUp: false);
            var workDir = SolutionDir();
            var answer = new StringBuilder();
            var errors = new StringBuilder();
            var sw = Stopwatch.StartNew();
            claudeNote = claudeError = null;
            status.Text = $"{be.Name} is starting ...";
            string file = null;
            bool codex = false;
            proc = await Task.Run(() =>
            {
                var (f, args) = CommandLine(be, prompt, workDir);
                file = f;
                codex = (be.Exe ?? "").IndexOf("codex", StringComparison.OrdinalIgnoreCase) >= 0 && CodexArgs.IsJson(args);
                return Process.Start(Psi(f, args, be, workDir));
            });
            try
            {
                status.Text = $"{be.Name} is working ... ({Path.GetFileName(file)})";
                StartAgent(be.Name);
                // Prompt via stdin (UTF-8, independent of the console code page)
                var stdin = proc.StandardInput.BaseStream;
                if (be.Stdin) { var bytes = new UTF8Encoding(false).GetBytes(prompt); await stdin.WriteAsync(bytes, 0, bytes.Length); }
                stdin.Close();
                var p = proc;
                bool stream = be.Format == "claude-stream";
                string summary = null;
                // Codex ends its turn with an event; its process may need minutes more to shut down (TcAgent-internal#644)
                var turnEnd = new TaskCompletionSource<string>();
                var run = Guid.NewGuid().ToString("N").Substring(0, 8) + "-";      // Codex counts its items anew in every run
                var json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                var started = new HashSet<string>();
                void CodexLine(string line)
                {
                    if (turnEnd.Task.IsCompleted) return;
                    CodexEvent e;
                    try { e = CodexEvent.Of(json.Deserialize<Dictionary<string, object>>(line)); }
                    catch { lock (errors) errors.AppendLine(line); return; }
                    if (e == null) return;
                    if (e.Text != null) { var t = e.Text.TrimEnd() + "\n"; answer.Append(t); AgentAppend(t); }
                    if (e.Tool != null)
                    {
                        if (started.Add(e.Id ?? "")) AgentAppend(ToolStart(run + e.Id, e.Tool, e.Input, sw.Elapsed.TotalSeconds));
                        if (e.Ended) ToolEnd(run + e.Id, e.Ok, e.Result, sw.Elapsed.TotalSeconds);
                    }
                    if (e.Error != null) lock (errors) errors.AppendLine(e.Error);
                    if (e.Done) turnEnd.TrySetResult(e.Error);
                }
                var outTask = Task.Run(() =>
                {
                    string line;
                    while ((line = p.StandardOutput.ReadLine()) != null)
                    {
                        if (codex) { CodexLine(line); continue; }
                        if (!stream)
                        {
                            var l = line;
                            answer.AppendLine(l);
                            AgentAppend(l + "\n");
                            continue;
                        }
                        var (show, final, stat, sum, _) = ClaudeEvent(line, sw.Elapsed.TotalSeconds, answer.Length > 0);
                        if (final != null) answer.AppendLine(final);
                        if (sum != null) summary = sum;
                        if (show != null) AgentAppend(show);
                    }
                });
                var errTask = Task.Run(() => { string line; while ((line = p.StandardError.ReadLine()) != null) lock (errors) errors.AppendLine(line); });
                async Task Ended() { await Task.Run(() => p.WaitForExit()); await Task.WhenAll(outTask, errTask); }
                var ended = Ended();
                await Task.WhenAny(ended, turnEnd.Task);
                if (turnEnd.Task.IsCompleted && !ended.IsCompleted)
                {
                    var at = sw.Elapsed;
                    _ = ended.ContinueWith(_ => BridgePackage.Instance?.LogLine($"Chat: {be.Name} ended {(sw.Elapsed - at).TotalSeconds:0.0} s after its answer"));
                }
                else await ended;
                var turnError = turnEnd.Task.IsCompleted ? turnEnd.Task.Result : null;
                var code = turnEnd.Task.IsCompleted ? 0 : p.ExitCode;
                if (claudeError != null) ClaudeFailed(be);
                else if (turnError != null)
                {
                    FlushAgent();
                    DropEmptyBubble();
                    SystemLine($"{be.Name}: {Tail(turnError, 2500)}", true);
                    doneText = "The question was not answered.";
                    SetState(be, "error", Tail(turnError, 300));
                    return;
                }
                else if (code != 0 || answer.Length == 0)
                {
                    string err; lock (errors) err = errors.ToString().Trim();
                    FlushAgent();
                    SystemLine($"{be.Name} exited with code {code}." + (err.Length > 0 ? "\n" + Tail(err, 2500) : ""), true);
                }
                doneText = Done(sw.Elapsed.TotalSeconds) + (summary != null ? " · " + summary : "");
                if (answer.Length > 0) history.Add(new KeyValuePair<string, string>(text, answer.ToString().Trim()));
            }
            finally { proc = null; }
        }

        // Evaluate one event from "claude -p --output-format stream-json --verbose".
        // Returns: text to display, answer text for the history, status line, summary, answer complete.
        // the error of the running turn (reader thread; read when the turn has ended)
        volatile ClaudeError claudeNote, claudeError;

        /// <summary>The turn ended with an error of Claude Code: an error line, and for a missing or expired login the button
        /// that signs in (TcAgent#12). The next question then starts a new process that continues the conversation.</summary>
        void ClaudeFailed(Backend be)
        {
            var err = claudeError;
            if (err == null || compacting && !err.SignIn) return;       // CompactDone reports it
            FlushAgent();
            DropEmptyBubble();
            doneText = "The question was not answered.";
            if (!err.SignIn) { SystemLine($"{be.Name}: {err.Text}", true); SetState(be, "error", Tail(err.Text, 300)); return; }
            string id;
            lock (writesLock) id = agentSessionBackend == be.Key ? agentSession : null;
            KillSession();
            if (id != null) resumeSession = id;
            SystemLine($"Claude Code is not signed in or its login has expired. Sign in (or run \"claude auth login\" in a terminal), then ask again.\n{err.Text}", true);
            var b = CardButton("Sign in", primary: true);
            b.HorizontalAlignment = HorizontalAlignment.Left;
            b.Margin = new Thickness(4, 0, 0, 8);
            b.ToolTip = "Opens a terminal with \"claude auth login\"";
            b.Click += async (o, e) =>
            {
                b.IsEnabled = false;
                try { await Task.Run(() => OpenClaudeLogin(be)); status.Text = "Sign in in the terminal and the browser, then ask again."; }
                catch (Exception ex) { SystemLine("The terminal could not be opened: " + ex.Message, true); }
                finally { b.IsEnabled = true; }
            };
            AddMessage(b);
            SetState(be, "error", "not signed in");
        }

        static void OpenClaudeLogin(Backend be)
        {
            var (file, prefix) = Resolve(be.Exe);
            // /k: the window stays open, so the result can be read; /s: only the outer quotes are removed
            var psi = new ProcessStartInfo(Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe", $"/s /k \"{(Quote(file) + " " + prefix).Trim()} auth login\"")
            {
                UseShellExecute = false, CreateNoWindow = false,
                WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
            };
            ChatProxy.Apply(psi);       // the same way out as the chat's own Claude Code
            Process.Start(psi)?.Dispose();
        }

        (string show, string final, string stat, string sum, bool done) ClaudeEvent(string line, double t, bool haveText)
        {
            Dictionary<string, object> e;
            try { e = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(line); }
            catch { return (line + "\n", null, null, null, false); }   // not JSON -> show raw
            if (e == null) return (null, null, null, null, false);
            var type = e.TryGetValue("type", out var ty) ? ty as string : null;
            CompactEvent(type, e);              // /compact: its boundary and result (ChatTokens.cs, #599)
            if (type == "system" && (e.TryGetValue("subtype", out var st) ? st as string : null) == "init")
            {
                if (e.TryGetValue("session_id", out var sid)) NoteSession(sid as string, sess?.Be);     // for a later --resume (ChatRecord.cs); not the combo box: a reader thread
                return (null, null, $"Claude ready after {t:0.0} s - thinking ...", null, false);
            }
            if (type == "assistant" && e.TryGetValue("message", out var mo) && mo is Dictionary<string, object> m
                && m.TryGetValue("content", out var co) && co is IEnumerable items)
            {
                // an error of the API or the sign-in is no answer (ClaudeErrors.cs, TcAgent#12): shown when the turn ends
                if (ClaudeError.OfAssistant(e) is ClaudeError note) { claudeNote = note; return (null, null, null, null, false); }
                TokensClaudeAssistant(m);       // the context of this model call (ChatTokens.cs)
                var show = new StringBuilder(); var final = new StringBuilder(); string stat = null;
                foreach (var it in items)
                {
                    if (!(it is Dictionary<string, object> c)) continue;
                    var ct = c.TryGetValue("type", out var x) ? x as string : null;
                    if (ct == "text" && c.TryGetValue("text", out var tx) && tx is string s && s.Trim().Length > 0)
                    { show.Append(s.TrimEnd()).Append('\n'); final.Append(s.TrimEnd()).Append('\n'); }
                    else if (ct == "tool_use")
                    {
                        var name = (c.TryGetValue("name", out var nm) ? nm as string : "?") ?? "?";
                        var input = c.TryGetValue("input", out var inp) ? inp as Dictionary<string, object> : null;
                        if (name == "TodoWrite" && input != null && input.TryGetValue("todos", out var todos)) RecordPlan(todos);   // the agent's task list
                        if (show.Length > 0 && show[show.Length - 1] != '\n') show.Append('\n');
                        show.Append(ToolStart(c.TryGetValue("id", out var tid) ? tid as string : null, name, input, t));
                    }
                }
                return (show.Length > 0 ? show.ToString() : null, final.Length > 0 ? final.ToString() : null, stat, null, false);
            }
            // the results of the tool calls: {"type":"user","message":{"content":[{"type":"tool_result","tool_use_id":..,"content":..,"is_error":..}]}}
            if (type == "user" && e.TryGetValue("message", out var um) && um is Dictionary<string, object> umd && umd.TryGetValue("content", out var uc) && uc is IEnumerable uitems)
            {
                foreach (var it in uitems)
                    if (it is Dictionary<string, object> r0 && (r0.TryGetValue("type", out var rt) ? rt as string : null) == "tool_result")
                    {
                        var content = r0.TryGetValue("content", out var rc) ? rc : null;
                        var text = content as string ?? string.Join("\n", ((content as IEnumerable)?.OfType<Dictionary<string, object>>() ?? Enumerable.Empty<Dictionary<string, object>>())
                                                                          .Select(x => x.TryGetValue("text", out var xt) ? xt as string : null).Where(x => x != null));
                        ToolEnd(r0.TryGetValue("tool_use_id", out var ru) ? ru as string : null, !(r0.TryGetValue("is_error", out var ie) && ie is bool ib && ib), text, t);
                    }
                return (null, null, null, null, false);
            }
            if (type == "result")
            {
                TokensClaudeResult(e);          // the totals of the question as the CLI reports them (ChatTokens.cs)
                string sum = null;
                try
                {
                    var turns = e.TryGetValue("num_turns", out var nt) ? Convert.ToInt32(nt) : 0;
                    var api = e.TryGetValue("duration_api_ms", out var da) ? Convert.ToDouble(da) / 1000 : 0;
                    sum = $"{turns} steps, model time {api:0} s";
                }
                catch { }
                claudeError = ClaudeError.OfResult(e, claudeNote);
                if (claudeError != null) return (null, null, null, sum, true);
                // answer text only if it did not already arrive via the assistant events
                var res = e.TryGetValue("result", out var r) ? r as string : null;
                if (!haveText && !string.IsNullOrWhiteSpace(res)) return (res.TrimEnd() + "\n", res, null, sum, true);
                return (null, null, null, sum, true);
            }
            return (null, null, null, null, false);
        }

        static string Short(string s, int n) { s = (s ?? "").Replace("\r", " ").Replace("\n", " "); return s.Length <= n ? s : s.Substring(0, n) + "..."; }

        void Stop()
        {
            stoppedByUser = busy;
            HoldQueue();            // nothing goes out by itself after Stop (#681)
            if (starting != null)
            {
                KillSession();          // the question is dropped; the next one starts a new session
                SystemLine("⊘ Stopped by you.");
                return;
            }
            if (sess != null && sess.InputStuck)
            {
                KillSession();          // the agent does not read its input: an interrupt would not reach it either
                SystemLine("⊘ Stopped by you - the agent did not read its input, the next question starts a new session.");
                return;
            }
            if (sess != null && sess.Turn != null && sess.Acp?.SessionId != null)
            {
                AcpCancel(sess);        // the agent ends the turn; the session stays open
                return;
            }
            if (sess != null && sess.Turn != null && sess.Be.Format == "claude-stream")
            {
                ClaudeInterrupt(sess);  // Claude Code ends the turn; the session and its history stay
                return;
            }
            if (sess != null && sess.Turn != null)
            {
                KillSession();          // abort the running answer; the next question starts a new session
                SystemLine("⊘ Stopped by you - the next question starts a new session.");
                return;
            }
            var p = proc;
            if (p == null) return;
            try { Process.Start(new ProcessStartInfo("taskkill", $"/T /F /PID {p.Id}") { CreateNoWindow = true, UseShellExecute = false }); } catch { }
            SystemLine("⊘ Stopped by you.");
        }

        // Stop in a running Claude Code session: {"type":"control_request","request":{"subtype":"interrupt"}} on stdin.
        // Claude Code ends the turn with a result (subtype error_during_execution) and waits for the next question with the
        // whole conversation. Open cards are answered "not answered" first, so a waiting tool call returns. If the turn has
        // not ended after a few seconds, the session is ended as before.
        void ClaudeInterrupt(Session s)
        {
            s.Interrupted = true;
            var turn = s.Turn;
            // first the messages it has not read: otherwise they would start a new answer right after the stop (#681)
            var json = CancelUnread(s) + new JavaScriptSerializer().Serialize(new Dictionary<string, object>
            {
                ["type"] = "control_request", ["request_id"] = "stop-" + Guid.NewGuid().ToString("N"),
                ["request"] = new Dictionary<string, object> { ["subtype"] = "interrupt" }
            }) + "\n";
            // off the UI thread (WriteIn); if the write fails the session has ended - start anew with the next question
            WriteIn(s, json, "the stop request").ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (sess != s) return;
                KillSession(); SystemLine("⊘ Stopped by you - the next question starts a new session.");
            })), TaskContinuationOptions.OnlyOnFaulted);
            CancelOpenCards();
            status.Text = "Stopping ...";
            _ = Task.Delay(8000).ContinueWith(_ => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (sess != s || s.Turn != turn || turn == null || turn.Task.IsCompleted) return;
                KillSession();
                SystemLine("⊘ Stopped by you - the agent did not stop in time, the next question starts a new session.");
            })));
        }

        string BuildPrompt(string text, string ctx, bool followUp, bool askTool = false)
        {
            var sb = new StringBuilder();
            var buildRule = buildBox.IsChecked == true
                ? "After code changes, check for compiler errors once at the end with tc_check (not after every intermediate step); do not check for pure questions. Use tc_build only if the user asks for it, the project is to be activated or a workflow step needs a build - and only after a clean tc_check (the check is much faster and generates no code)."
                : "Do NOT check/build (no tc_check, no tc_build) - the user does that. Only write changes and save them with tc_save.";
            if (followUp)
            {
                // running session: Claude already knows the instructions and history
                sb.AppendLine("[Note] " + buildRule + " " + LanguageRule() + (SharedNote() is string shared ? " " + shared : ""));
                if (ctx != null) sb.AppendLine("\n[User's editor context]\n" + ctx);
                sb.AppendLine("\n[Request]\n" + text);
                return sb.ToString();
            }
            sb.AppendLine("You are working in a TwinCAT 3 project (Visual Studio). Use the MCP tools of the \"tcagent\" server (tc_*, ads_*) " +
                          "and follow the TcAgent guide (AGENTS.md, or the twincat-tcagent skill). " +
                          "Answer concisely; name changed objects with their tree path. " + LanguageRule() + " Before writing code for the first time, call tc_coding_rules once and follow the rules. " + buildRule);
            // the user decides about code changes: an error found on the way to something else is reported, not silently fixed
            sb.AppendLine("Change code only when the user asked for a change. If the request is something else (activate, run tests, go online, explain, check) and you find " +
                          "compiler errors or other problems on the way, report them and ask with tc_ask_user whether to fix them - do not fix them on your own.");
            // tc_ask_user shows a question card in this window - for every backend
            sb.AppendLine("If you need a decision or missing information from the user before you can go on, ask with the tcagent tool tc_ask_user " +
                          "(2-4 short options; the user can also type a free answer) instead of ending your answer with a question. Do not ask about things you can find out with the tools.");
            // permission cards: only the persistent session forwards the CLI's permission questions to this window
            if (askTool) sb.AppendLine("Tool calls your permissions do not cover (e.g. files outside the working folder) are shown to the user in this chat as a permission question " +
                                       "(allow once / for this session / deny); you only see the outcome. A denied call is the user's decision - do not try it another way; " +
                                       "an error after an allowed call is a real error of the tool, not a missing permission.");
            if (SharedNote() is string folders) sb.AppendLine(folders);
            if (ctx != null) sb.AppendLine("\n[User's editor context]\n" + ctx);
            // the project was opened again: what was discussed last time (ChatRecord.cs) - once per opened conversation
            if (TakeHandover() is string last) sb.AppendLine("\n[Last conversation in this project]\n" + last);
            if (history.Count > 0)
            {
                var h = new StringBuilder();
                foreach (var kv in Enumerable.Reverse(history))
                {
                    var entry = $"User: {kv.Key}\nAssistant: {kv.Value}\n";
                    if (h.Length + entry.Length > historyChars) break;
                    h.Insert(0, entry);
                }
                sb.AppendLine("\n[Previous conversation, truncated]\n" + h);
            }
            sb.AppendLine("\n[Request]\n" + text);
            return sb.ToString();
        }

        string EditorContext()
        {
            try { return FormatContext(BridgePackage.Instance?.ContextForChat()); }
            catch { return null; }
        }

        internal static string FormatContext(Dictionary<string, object> c)
        {
            try
            {
                if (c == null) return null;
                var sb = new StringBuilder();
                // Qualified name from the document path: "...\\FB.TcPOU@Method" -> FB.Method
                string obj = null;
                if (c.TryGetValue("document", out var dobj) && dobj is string doc && doc.Length > 0)
                {
                    var at = doc.LastIndexOf('@');
                    obj = at > 0 ? Path.GetFileNameWithoutExtension(doc.Substring(0, at)) + "." + doc.Substring(at + 1)
                                 : Path.GetFileNameWithoutExtension(doc);
                }
                else if (c.TryGetValue("frameCaption", out var cap)) obj = cap as string;
                sb.Append("Open object: ").Append(obj ?? "?");
                if (c.TryGetValue("active", out var act) && act is Dictionary<string, object> a)
                {
                    sb.Append($"\nCursor: {a["part"]}, line {a["line"]}, column {a["column"]}");
                    if (a.TryGetValue("selectedText", out var st) && st is string s && s.Length > 0)
                        sb.Append("\nSelected:\n").Append(s.Length > 3000 ? s.Substring(0, 3000) + "..." : s);
                    if (a.TryGetValue("excerpt", out var ex) && ex is string exs && exs.Length > 0)
                        sb.Append($"\nCode around the cursor ({a["part"]}, > = cursor line):\n").Append(exs);
                }
                sb.Append("\n(This context is current - call tc_editor_context only if more is needed, e.g. the tree path for tc_plc_write.)");
                return sb.ToString();
            }
            catch { return null; }
        }

        static string SolutionDir()
        {
            try
            {
                var sol = (IVsSolution)Package.GetGlobalService(typeof(SVsSolution));
                sol.GetSolutionInfo(out var dir, out _, out _);
                return string.IsNullOrEmpty(dir) ? null : dir;
            }
            catch { return null; }
        }

        static string Tail(string s, int n) => s.Length <= n ? s : "..." + s.Substring(s.Length - n);

        // ------------------------------------------------------------------ Locate the program (including npm shims .cmd -> node + script)
        static (string file, string prefix) Resolve(string exe)
        {
            if (string.IsNullOrWhiteSpace(exe)) throw new Exception("No program configured");
            var candidates = new List<string>();
            if (Path.IsPathRooted(exe)) candidates.Add(exe);
            else
            {
                var dirs = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';').Where(d => d.Length > 0).ToList();
                dirs.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm"));
                dirs.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin"));
                dirs.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"));
                foreach (var d in dirs)
                    foreach (var ext in new[] { ".exe", ".cmd", ".bat", "" })
                        candidates.Add(Path.Combine(d.Trim('"'), exe + ext));
            }
            foreach (var c in candidates)
            {
                if (!File.Exists(c)) continue;
                var ext = Path.GetExtension(c).ToLowerInvariant();
                if (ext == ".exe") return (c, "");
                if (ext == ".cmd" || ext == ".bat")
                {
                    // npm shim: ... "%dp0%\node_modules\<package>\<file>.js" %*  -> start directly with node (no cmd quoting)
                    var m = Regex.Match(File.ReadAllText(c), @"%(?:~)?dp0%?\\?(?<p>node_modules\\[^""%]+?\.(?:js|mjs|cjs))", RegexOptions.IgnoreCase);
                    if (m.Success)
                    {
                        var dir = Path.GetDirectoryName(c);
                        var js = Path.Combine(dir, m.Groups["p"].Value);
                        var node = File.Exists(Path.Combine(dir, "node.exe")) ? Path.Combine(dir, "node.exe") : Resolve("node").file;
                        return (node, Quote(js));
                    }
                    return (Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /c " + Quote(c));
                }
            }
            throw new System.ComponentModel.Win32Exception(2, $"'{exe}' not found (PATH, %APPDATA%\\npm, ~\\.local\\bin)");
        }

        // Windows argument quoting (CommandLineToArgvW rules)
        static string Quote(string s)
        {
            if (string.IsNullOrEmpty(s)) return "\"\"";
            if (s.IndexOfAny(new[] { ' ', '\t', '\n', '\r', '"' }) < 0) return s;
            var sb = new StringBuilder("\"");
            int bs = 0;
            foreach (var ch in s)
            {
                if (ch == '\\') { bs++; continue; }
                if (ch == '"') { sb.Append('\\', bs * 2 + 1).Append('"'); bs = 0; continue; }
                sb.Append('\\', bs).Append(ch); bs = 0;
            }
            sb.Append('\\', bs * 2).Append('"');
            return sb.ToString();
        }
    }
}
