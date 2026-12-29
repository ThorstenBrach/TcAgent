// TcAgent Chat - the view: an info bar (one line, details on request), the start with suggestions, message bubbles (agent
// left, user right) with tool calls as compact lines (✓/✗, result, time, diff), a small Markdown renderer, the input with
// a placeholder, chips for the editor context and the attachments (paste, drag & drop, "Attach …") and prompt history (Up/Down).
// The backend logic (sessions, CLIs, prompts) is in ChatWindow.cs.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.VisualStudio.PlatformUI;

using TcAgent;

namespace TcAgentBridge
{
    sealed class Attachment
    {
        public string Name, Path, Kind;   // Kind: file, image, text
        public override string ToString() => Name;
    }

    public sealed partial class ChatControl
    {
        // properties, not field initializers: the order of static initializers across partial files is undefined
        static string AttachDir => System.IO.Path.Combine(Dir, "attachments");
        static string InputHistoryFile => System.IO.Path.Combine(Dir, "chat-input-history.json");
        const int MaxMessages = 300, MaxInputHistory = 500, InlineTextLimit = 150_000;

        // theme-neutral colors: translucent, so they work on the light and the dark theme
        static readonly Brush UserBubble = Freeze(new SolidColorBrush(Color.FromArgb(0x38, 0x00, 0x78, 0xD4)));
        static readonly Brush AgentBubble = Freeze(new SolidColorBrush(Color.FromArgb(0x14, 0x80, 0x80, 0x80)));
        static readonly Brush CodeBack = Freeze(new SolidColorBrush(Color.FromArgb(0x24, 0x80, 0x80, 0x80)));
        static readonly Brush DimBrush = Freeze(new SolidColorBrush(Color.FromArgb(0xC0, 0x80, 0x80, 0x80)));
        static readonly Brush ErrorBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xD1, 0x34, 0x38)));
        static readonly Brush OkBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x2E, 0xA0, 0x43)));
        static readonly Brush WarnBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xE8, 0x8A, 0x1A)));
        static Brush Freeze(SolidColorBrush b) { b.Freeze(); return b; }

        readonly ScrollViewer scroller = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        readonly MessagePanel msgs;      // only the messages in the view follow a resize at once (MessagePanel.cs, #682)
        readonly WrapPanel chips = new WrapPanel { Margin = new Thickness(4, 4, 4, 0) };
        readonly Button attach = new Button { Content = "📎 Attach …", Padding = new Thickness(6, 1, 6, 1), ToolTip = "Attach documents for the agent - or paste (Ctrl+V) / drop files and screenshots into the input" };
        readonly List<Attachment> attachments = new List<Attachment>();
        readonly List<string> inputHistory = new List<string>();
        int historyPos = -1;      // -1 = editing a new prompt
        string draft = "";

        // ------------------------------------------------------------------ layout
        // the info bar below the top bar: one line (e.g. the result of "Set up clients"), the details only on request
        readonly Border infoBar = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 6, 6, 6), Margin = new Thickness(8, 4, 8, 2), Visibility = Visibility.Collapsed,
                                               Background = Freeze(new SolidColorBrush(Color.FromArgb(0x30, 0xE8, 0xB0, 0x1A))), BorderBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x80, 0xE8, 0xB0, 0x1A))) };
        readonly TextBlock infoText = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        readonly TextBox infoDetails = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0), Background = Brushes.Transparent,
                                                     FontFamily = new FontFamily("Consolas"), FontSize = 11.5, Margin = new Thickness(0, 4, 0, 0), Visibility = Visibility.Collapsed,
                                                     MaxHeight = 220, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        readonly TextBlock infoLinks = new TextBlock { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(10, 0, 6, 0) };
        // the start: what to ask - clickable suggestions instead of a welcome text
        readonly StackPanel emptyState = new StackPanel { Margin = new Thickness(14, 18, 14, 8) };
        // the editor context that goes with the next question (removable chip above the input)
        readonly Border contextChip = new Border { CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 1, 2, 1), Margin = new Thickness(0, 0, 4, 2), Visibility = Visibility.Collapsed };
        readonly TextBlock contextChipText = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        bool contextOff;           // ✕ on the chip: the next question goes without the editor context
        const string KeysText = "Enter send · Shift+Enter new line · / prepared prompts · ↑/↓ earlier prompts · Esc stop (while working) or back to the editor · Ctrl+V pastes files and screenshots";
        readonly TextBlock keys = new TextBlock { Text = KeysText, Opacity = 0.55, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10, 2, 8, 0) };
        readonly TextBlock placeholder = new TextBlock { Opacity = 0.5, Margin = new Thickness(7, 5, 4, 0), IsHitTestVisible = false, TextTrimming = TextTrimming.CharacterEllipsis };

        static readonly string[] Suggestions =
        {
            "Explain the open object",
            "Check the project for compiler errors",
            "Write a TcUnit test for the selected function block",
            "Which coding rules apply here?",
            "Run the TcUnit tests and summarize the result"
        };

        FrameworkElement BuildView()
        {
            // top bar (ChatHeader.cs): the name of the conversation | (version only if something is wrong) client, speaker, ⋯; New chat is in the bar with the conversations (ChatSidebar.cs)
            var top = new DockPanel { Margin = new Thickness(6, 5, 6, 4) };
            var menuGlyph = new Grid { Width = 24 };
            menuGlyph.Children.Add(new TextBlock { Text = "⋯", HorizontalAlignment = HorizontalAlignment.Center });
            menuGlyph.Children.Add(updateDot);
            var menuButton = new Button { Content = menuGlyph, Width = 28, Padding = new Thickness(0, 0, 0, 2), Margin = new Thickness(2, 0, 0, 0), FontSize = 14,
                                          ToolTip = "Chat options, the TcAgent windows, set up clients and help" };
            HeadButton(menuButton);
            menuButton.Click += (s, e) => ShowMenu(menuButton);
            DockPanel.SetDock(menuButton, Dock.Right);
            top.Children.Add(menuButton);
            AddSoundButton(top);           // the sound mode (ChatSoundsView.cs)
            DockPanel.SetDock(versionLabel, Dock.Right);
            top.Children.Add(versionLabel);
            UpdateVersionLabel();
            var head = ChatHead(top);

            // info bar: text, links (Details, ✕); the details below, left-aligned
            var ib = new DockPanel();
            DockPanel.SetDock(infoLinks, Dock.Right); ib.Children.Add(infoLinks);
            var ibText = new StackPanel();
            ibText.Children.Add(infoText); ibText.Children.Add(infoDetails);
            ib.Children.Add(ibText);
            infoBar.Child = ib;
            TaStyle.Part(infoBar); TaStyle.Part(notices);      // the notices have the look of the dialogs (#686)

            msgs.BeforeMeasure = LimitUserBubble;
            msgs.Log = t => BridgePackage.Instance?.LogLine(t);
            scroller.Content = msgs;
            BuildEmptyState();
            var area = new Grid();
            area.Children.Add(scroller); area.Children.Add(emptyState); area.Children.Add(BuildPromptPanel()); area.Children.Add(BuildMentionPanel());   // @ references (ChatMentions.cs, #619)

            // input in a rounded frame: chips (editor context, attachments), the text with a placeholder, the buttons; the keys below
            // the row wraps when the window is narrow; Send stays at the right end (FlowRow, ChatLayout.cs)
            var row = new FlowRow { Margin = new Thickness(4, 2, 4, 4), RightFrom = 2 };
            row.Children.Add(promptsButton); row.Children.Add(mentionButton); row.Children.Add(attach);
            row.Children.Add(tokenButton); row.Children.Add(profileBox); // context fill, token profile preview (ChatTokens.cs)
            row.Children.Add(modelBox); row.Children.Add(effortBox);     // shown only if the backend offers them (ChatModels.cs)
            AddMicButton(row);             // the recording state and the microphone, right before Send (ChatVoice.cs, #573, #616)
            row.Children.Add(stop); row.Children.Add(send);
            row.TailFrom = row.Children.IndexOf(stop);                   // wrapped: the rest in columns, Stop/Send at the right end
            chips.Children.Add(contextChip);
            BuildContextChip();
            var field = new Grid();
            field.Children.Add(input); field.Children.Add(placeholder); field.Children.Add(mentionPills);   // @Name as pills (ChatMentions.cs, #619)
            input.TextChanged += (s, e) => placeholder.Visibility = input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            var box = new DockPanel();
            // chips left, ⏱ time of the turn and the open cards right in the same row: never over the conversation (ChatPendingCards.cs, #588 #580)
            var chipsRow = new DockPanel();
            var strip = BuildAgentStrip();
            DockPanel.SetDock(strip, Dock.Right);
            chipsRow.Children.Add(strip); chipsRow.Children.Add(chips);
            DockPanel.SetDock(chipsRow, Dock.Top); DockPanel.SetDock(row, Dock.Bottom);
            box.Children.Add(chipsRow); box.Children.Add(row); box.Children.Add(field);
            var frame = new Border { CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Margin = new Thickness(6, 2, 6, 0), Child = box };
            frame.SetResourceReference(Border.BorderBrushProperty, EnvironmentColors.ToolWindowBorderBrushKey);
            // the keys in full, wrapped when the window is narrow (never cut off)
            keys.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);

            var bottom = new DockPanel();
            var statusRow = StatusRow(status);
            DockPanel.SetDock(statusRow, Dock.Bottom);
            bottom.Children.Add(statusRow);
            DockPanel.SetDock(keys, Dock.Bottom); bottom.Children.Add(keys);
            var changesBar = ChangesBar(); DockPanel.SetDock(changesBar, Dock.Top); bottom.Children.Add(changesBar);   // ChatChangesBar.cs (#434)
            var queueBox = QueueBar(); DockPanel.SetDock(queueBox, Dock.Top); bottom.Children.Add(queueBox);            // the messages that wait (ChatFollowUp.cs, #681)
            bottom.Children.Add(frame);

            var root = new DockPanel();
            DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(notices, Dock.Top); DockPanel.SetDock(infoBar, Dock.Top);
            // the conversation and the input with a splitter between them (ChatLayout.cs)
            root.Children.Add(head); root.Children.Add(notices); root.Children.Add(infoBar); root.Children.Add(SplitInput(area, bottom, field));

            input.BorderThickness = new Thickness(0);
            input.Padding = new Thickness(4);
            input.FontFamily = new FontFamily("Segoe UI");
            input.FontSize = 13;
            input.AllowDrop = true;
            input.PreviewDragOver += (s, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) { e.Effects = DragDropEffects.Copy; e.Handled = true; } };
            input.PreviewDrop += (s, e) =>
            {
                if (e.Data.GetData(DataFormats.FileDrop) is string[] files) { AddFiles(files); e.Handled = true; }
            };
            input.GotKeyboardFocus += (s, e) => UpdateContextChip();
            attach.Click += (s, e) => ShowAttachMenu();
            // a line icon like the other symbols, not the paper clip emoji (Thorsten 2026-12-20)
            attach.Content = GlyphText("\uE723", "Attach …");
            // the input row flat like the input of current IDE chats: text and symbols without frames, a frame only on hover
            foreach (var b in new[] { promptsButton, attach, stop, send })
            {
                b.Template = TcUnitControl.FlatButton;
                b.Focusable = false;
                b.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            }
            Symbol(send, "\uE724", "Send (Enter)");
            // Stop next to Send while the agent works: a filled square
            var square = new System.Windows.Shapes.Rectangle { Width = 10, Height = 10, RadiusX = 1.5, RadiusY = 1.5, VerticalAlignment = VerticalAlignment.Center };
            square.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, EnvironmentColors.ToolWindowTextBrushKey);
            stop.Content = square;
            stop.Padding = new Thickness(8, 5, 8, 5); stop.Margin = new Thickness(2, 0, 0, 0);
            stop.ToolTip = "Stop the answer (Esc)";
            stop.Visibility = Visibility.Collapsed;
            foreach (var t in new[] { infoText, contextChipText, placeholder }) t.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            infoDetails.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            LoadInputHistory();
            return WithSidebar(root);
        }

        /// <summary>The TcAgent figure as a flat symbol (hat with the red band, sunglasses, coat) in the text color of the theme,
        /// faded like the symbols of other IDE chats - for the empty chat.</summary>
        internal static FrameworkElement AgentIcon(double size)
        {
            var c = new Canvas { Width = 100, Height = 100 };
            void Part(string data, bool fill, bool red = false)
            {
                var p = new System.Windows.Shapes.Path { Data = Geometry.Parse(data), Opacity = red ? 0.9 : 0.5 };
                if (red) p.Fill = new SolidColorBrush(Color.FromRgb(0xE0, 0x31, 0x2B));
                else if (fill) p.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, EnvironmentColors.ToolWindowTextBrushKey);
                else
                {
                    p.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, EnvironmentColors.ToolWindowTextBrushKey);
                    p.StrokeThickness = 3.5; p.StrokeLineJoin = PenLineJoin.Round;
                }
                c.Children.Add(p);
            }
            Part("M16,98 C18,86 26,79 36,75 L42,86 L50,81 L58,86 L64,75 C74,79 82,86 84,98 Z", true);                               // coat, collar up
            Part("M35,44 L35,58 C35,69 42,76 50,76 C58,76 65,69 65,58 L65,44", false);                                                // face
            Part("M33,48.5 L67,48.5 L67,51.5 L65,51.5 L65,55 C65,58 63.5,60 61,60 L56.5,60 C54,60 52.5,58 52.5,55 L52.5,52.5 L47.5,52.5 " +
                 "L47.5,55 C47.5,58 46,60 43.5,60 L39,60 C36.5,60 35,58 35,55 L35,51.5 L33,51.5 Z", true);                              // sunglasses
            Part("M30,37 C30,22 35,11 43,11 C46,11 48,14 50,15 C52,14 54,11 57,11 C65,11 70,22 70,37 Z", true);                       // crown
            Part("M30,31 L70,31 L70,37 L30,37 Z", true, true);                                                                       // band
            Part("M12,42 C12,37.5 28,36 50,36 C72,36 88,37.5 88,42 C88,44.5 84,45 78,44 C70,42.8 60,42.5 50,42.5 C40,42.5 30,42.8 22,44 " +
                 "C16,45 12,44.5 12,42 Z", true);                                                                                       // brim
            return new Viewbox { Width = size, Height = size, Child = c };
        }

        /// <summary>The last line of the chat: the status and at its right end the keyboard shortcuts, the Knowledge window and the settings, one click away.</summary>
        static FrameworkElement StatusRow(TextBlock status)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 4, 2) };
            void Add(string glyph, string name, string tip, Action open)
            {
                var b = new Button { Template = TcUnitControl.FlatButton, Focusable = false, VerticalAlignment = VerticalAlignment.Center };
                Symbol(b, glyph, tip);
                b.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
                System.Windows.Automation.AutomationProperties.SetName(b, name);
                b.Click += (s, e) => { try { open(); } catch (Exception ex) { status.Text = name + ": " + ex.Message; } };
                DockPanel.SetDock(b, Dock.Right);
                row.Children.Add(b);
            }
            Add("\uE713", "Settings", "Settings\nEvery setting of TcAgent and the target systems\nthe agent may write to", () => BridgePackage.Instance?.ShowSettings());
            Add("\uE8F1", "Knowledge", "Knowledge\nThe rules, skills, workflows and lessons the agent gets,\nthe ratings and the feedback", () => BridgePackage.Instance?.ShowKnowledge(true));
            Add("\uE8AB", "Agent changes", "Agent changes\nEvery object an agent changed, old and new side by side:\naccept or reject (window TcAgent Changes)", () => BridgePackage.Instance?.ShowChanges(true));   // ChangesWindow.cs, #434
            Add("\uE765", "Keyboard shortcuts", "Keyboard shortcuts\nEvery TcAgent function with its key", () => BridgePackage.Instance?.ShowShortcuts());   // ShortcutsWindow.cs, #618
            status.Margin = new Thickness(8, 2, 8, 2);
            status.VerticalAlignment = VerticalAlignment.Center;
            status.TextTrimming = TextTrimming.CharacterEllipsis;
            row.Children.Add(status);
            return row;
        }

        /// <summary>A Segoe MDL2 symbol in front of a text, in one line.</summary>
        static StackPanel GlyphText(string glyph, string text)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            p.Children.Add(new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 5, 0) });
            p.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            return p;
        }

        static void Symbol(Button b, string glyph, string tip)
        {
            b.Content = new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 14, VerticalAlignment = VerticalAlignment.Center };
            b.Padding = new Thickness(6, 3, 6, 3);
            b.Margin = new Thickness(2, 0, 0, 0);
            b.ToolTip = tip;
        }

        void BuildEmptyState()
        {
            var title = new TextBlock { Text = "Ask about this TwinCAT solution", FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4), TextWrapping = TextWrapping.Wrap };
            var sub = new TextBlock { TextWrapping = TextWrapping.Wrap, Opacity = 0.7, Margin = new Thickness(0, 0, 0, 10),
                                      Text = "The agent works directly in this solution through the TcAgent tools. Paste or drop manuals, data sheets and screenshots into the input to attach them." };
            foreach (var t in new[] { title, sub }) t.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            var icon = AgentIcon(56);
            icon.HorizontalAlignment = HorizontalAlignment.Left;
            icon.Margin = new Thickness(0, 0, 0, 10);
            emptyState.Children.Add(icon);
            emptyState.Children.Add(title); emptyState.Children.Add(sub);
            foreach (var s in Suggestions)
            {
                var text = s;
                var b = new Button { Content = new TextBlock { Text = "› " + s, TextWrapping = TextWrapping.Wrap }, HorizontalAlignment = HorizontalAlignment.Left, HorizontalContentAlignment = HorizontalAlignment.Left,
                                     Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 0, 6), Background = AgentBubble, BorderThickness = new Thickness(0), Cursor = Cursors.Hand,
                                     ToolTip = "Puts the question into the input - edit it if you like, then Enter" };
                ((TextBlock)b.Content).SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
                b.Click += (o, e) => { input.Text = text; FocusInput(); };
                emptyState.Children.Add(b);
            }
            if (!File.Exists(SettingsFile) && Installer.IsVsixInstall)
            {
                var setupLink = new TextBlock { Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap };
                setupLink.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
                setupLink.Inlines.Add(new Run("The AI clients are not set up yet: "));
                var h = new Hyperlink(new Run("Set up clients"));
                h.Click += (o, e) => setup.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                setupLink.Inlines.Add(h);
                emptyState.Children.Add(setupLink);
            }
        }

        void ShowEmptyState() => emptyState.Visibility = msgs.Children.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        // ------------------------------------------------------------------ the editor context chip
        void BuildContextChip()
        {
            var close = new Button { Content = "×", Padding = new Thickness(4, 0, 4, 0), Margin = new Thickness(4, 0, 0, 0), BorderThickness = new Thickness(0), Background = Brushes.Transparent,
                                     Cursor = Cursors.Hand, ToolTip = "Send the next question without the editor context" };
            close.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            close.Click += (s, e) => { contextOff = true; UpdateContextChip(); input.Focus(); };
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(contextChipText); sp.Children.Add(close);
            contextChip.Child = sp;
            contextChip.Background = AgentBubble;
        }

        // what goes with the next question: the open object and the cursor line - shown before it is sent
        void UpdateContextChip()
        {
            string label = null;
            if (contextBox.IsChecked == true && !contextOff)
                try { label = ContextLabel(EditorContext()); } catch { }
            contextChipText.Text = label ?? "";
            contextChip.ToolTip = "Goes with the next question: the open object, the cursor line and a selection";
            contextChip.Visibility = label != null ? Visibility.Visible : Visibility.Collapsed;
        }

        // ------------------------------------------------------------------ info bar
        /// <summary>One line in the info bar; details (left-aligned, selectable) only on "Details".</summary>
        void Info(string text, string details = null, bool warn = false)
        {
            infoText.Text = (warn ? "⚠ " : "") + text;
            infoDetails.Text = details ?? "";
            infoDetails.Visibility = Visibility.Collapsed;
            infoLinks.Inlines.Clear();
            if (!string.IsNullOrEmpty(details))
            {
                var d = new Hyperlink(new Run("Details"));
                d.Click += (s, e) => { var open = infoDetails.Visibility != Visibility.Visible; infoDetails.Visibility = open ? Visibility.Visible : Visibility.Collapsed; ((Run)d.Inlines.FirstInline).Text = open ? "Hide" : "Details"; };
                infoLinks.Inlines.Add(d);
                infoLinks.Inlines.Add(new Run("   "));
                var c = new Hyperlink(new Run("Copy"));
                c.Click += (s, e) => { try { Clipboard.SetText(text + "\n" + details); status.Text = "Copied."; } catch { } };
                infoLinks.Inlines.Add(c);
                infoLinks.Inlines.Add(new Run("   "));
            }
            var x = new Hyperlink(new Run("✕")) { TextDecorations = null, ToolTip = "Close" };
            x.Click += (s, e) => infoBar.Visibility = Visibility.Collapsed;
            infoLinks.Inlines.Add(x);
            infoBar.Visibility = Visibility.Visible;
        }

        // user folders as variables: shorter, and no user name on the screen
        static string ShortPaths(string s)
        {
            foreach (var (folder, name) in new[] { (Environment.SpecialFolder.LocalApplicationData, "%LOCALAPPDATA%"), (Environment.SpecialFolder.ApplicationData, "%APPDATA%"),
                                                   (Environment.SpecialFolder.UserProfile, "%USERPROFILE%") })
            {
                var p = Environment.GetFolderPath(folder);
                if (!string.IsNullOrEmpty(p)) s = Regex.Replace(s, Regex.Escape(p), name.Replace("$", "$$"), RegexOptions.IgnoreCase);
            }
            return s;
        }

        // menu of the "..." button, grouped: Chat / Actions / Windows / Setup and help (with the Logs of Tools > TcAgent logs) - and the version
        void ShowMenu(FrameworkElement at)
        {
            var menu = new ContextMenu { PlacementTarget = at, Placement = PlacementMode.Bottom };
            // icons of the VS image catalog (KnownImageIds), themed for the colour of the menu (ChatLayout.cs)
            menu.Opened += (s, e) => ThemeIcons(menu);
            MenuItem Item(string header, Action click, string tip = null, bool? check = null, int icon = 0)
            {
                var mi = new MenuItem { Header = header, ToolTip = tip };
                if (check != null) { mi.IsCheckable = true; mi.IsChecked = check.Value; }
                else if (icon > 0) mi.Icon = CatalogIcon(icon);
                mi.Click += (s, e) => click();
                return mi;
            }
            MenuItem Group(string header) => new MenuItem { Header = header, IsEnabled = false, FontWeight = FontWeights.SemiBold };
            menu.Items.Add(Group("Chat"));
            menu.Items.Add(Item("Send editor context", () => { contextBox.IsChecked = contextBox.IsChecked != true; contextOff = false; UpdateContextChip(); },
                                "Send the open object, cursor line and selection with each request", contextBox.IsChecked == true));
            menu.Items.Add(Item("Check after changes", () => buildBox.IsChecked = buildBox.IsChecked != true,
                                "The agent checks for compiler errors (tc_check) once after its changes", buildBox.IsChecked == true));
            var language = new MenuItem { Header = "Answer language", Icon = CatalogIcon(3195), ToolTip = "The language the agent answers in - also for prepared prompts, which are English. Knowledge files the agent writes (lessons, skills, rules ...) are always English." };
            void Language(string header, string value, string tip = null)
            {
                var chosen = string.Equals(answerLanguage ?? "", value ?? "", StringComparison.OrdinalIgnoreCase);
                language.Items.Add(Item(header, () => SetAnswerLanguage(value), tip, chosen));
            }
            Language($"Language of Windows ({Title(WindowsLanguage)})", null);
            Language("Language of the question", AnswerRequest);
            language.Items.Add(new Separator());
            foreach (var c in InstalledLanguages()) Language(Title(c), c.Name);
            menu.Items.Add(language);
            menu.Items.Add(SoundsMenu((h, c, t, k) => Item(h, c, t, k)));     // ChatSoundsView.cs
            menu.Items.Add(Item("Settings …", () => { try { BridgePackage.Instance?.ShowSettings(); } catch { } },
                                "Every setting of TcAgent and the target systems the agent may write to - saved settings take effect at once; Reload there reads changed files again", icon: 2767));
            menu.Items.Add(Item("Shared folders …", ShowSharedFolders, "Folders the agent may read without asking", icon: 2162));
            menu.Items.Add(Item("New chat", NewChat, NewChatTip, icon: 47));
            menu.Items.Add(Item("Copy conversation", CopyConversation, "The questions and answers of this chat as text", icon: 645));
            menu.Items.Add(Item("Usage and cost …", ShowUsage,
                                "Tokens and cost of the TcAgent Chat over time, per project, per model and reasoning, per question (changeset) - local statistics, export as CSV", icon: 545));     // ColumnChart
            menu.Items.Add(Item("Earlier conversations …", ShowEarlierConversations,
                                "The saved conversations of this solution: read one, continue one (with the agent's own session if it is still there), rename or delete one", icon: 1499));
            menu.Items.Add(Item("Delete chat history of this solution …", DeleteProjectHistory,
                                "The conversations of this solution are kept on this PC (%LOCALAPPDATA%\\TcAgent\\chats) - the agent reads them with tc_chat_history", icon: 482));
            menu.Items.Add(new Separator());
            // the actions of the Tools menu, on the code at the cursor of the active editor (the chat window keeps the editor as the active document)
            menu.Items.Add(Group("Actions"));
            void AddAction(string header, Action<BridgePackage> run, string what, string tip, int icon) =>
                menu.Items.Add(Item(header, () => { try { if (BridgePackage.Instance is BridgePackage pk) run(pk); } catch (Exception ex) { BridgePackage.Instance?.LogLine(what + ": " + ex.Message); } }, tip, icon: icon));
            AddAction("Format ST code", p => p.FormatFromEditor(), "Format", "Formats the ST code of the active editor (Ctrl+Alt+F by default)", 1318);
            AddAction("Condition at the cursor", p => p.ShowConditionFromEditor(), "Condition", "The Inline-Logic-View of the condition at the cursor (Ctrl+Alt+B by default)", 597);
            AddAction("Inline-Scope at the cursor", p => p.ShowScopeFromEditor(), "Scope", "The history of the variable at the cursor in a small scope (Ctrl+Alt+T by default)", 1706);
            AddAction("Rewrite condition …", p => p.ShowConditionWindowFromEditor(), "Condition window", "The condition at the cursor in a large window with its truth table and simpler rewrites", 2520);
            menu.Items.Add(new Separator());
            menu.Items.Add(Group("Windows"));
            menu.Items.Add(Item("Tests", () => tests.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)), tests.ToolTip as string, icon: 3100));
            menu.Items.Add(Item("Knowledge", () => { try { BridgePackage.Instance?.ShowKnowledge(true); } catch { } },
                                "TcAgent Knowledge window: what the agent gets (rules, skills, workflows, lessons) and how the workflows develop", icon: 1697));
            menu.Items.Add(Item("Web Advisor", () => { try { BridgePackage.Instance?.OpenWebAdvisor(); } catch (Exception ex) { status.Text = "Web Advisor: " + ex.Message; } },
                                "The diagnosis page of this project in the browser: only reads. It is switched on in the settings, page Web Advisor", icon: 3480));
            menu.Items.Add(Item("Formatter settings …", () => { try { BridgePackage.Instance?.ShowFormatSettings(); } catch { } },
                                "The rules of the ST formatter (Ctrl+Alt+F) with a preview", icon: 2768));
            menu.Items.Add(new Separator());
            menu.Items.Add(Group("Setup and help"));
            if (Installer.IsVsixInstall) menu.Items.Add(Item("Set up clients", () => setup.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)), setup.ToolTip as string, icon: 52));
            menu.Items.Add(Item("Copy diagnostics", () => KnowledgeControl.CopyDiagnostics(s => status.Text = s),
                                "Versions of TcAgent, the extension, TwinCAT and the IDEs for the Diagnostics field of an issue", icon: 647));
            var logs = new MenuItem { Header = "Logs", Icon = CatalogIcon(1755), ToolTip = "TcAgent's log files - the same as Tools > TcAgent logs: a read-only snapshot, choose the entry again to refresh" };
            void LogItem(string header, BridgePackage.LogEntry entry, string tip, int icon) => logs.Items.Add(Item(header, () => BridgePackage.Instance?.OpenLog(entry), tip, icon: icon));
            LogItem("Open TcAgent log (today)", BridgePackage.LogEntry.Today, "The newest log of the TcAgent server: every tool call with pid and client", 1755);
            LogItem("Open bridge log", BridgePackage.LogEntry.Bridge, "The log of this extension in all IDEs", 1146);
            LogItem("Open IDE exits", BridgePackage.LogEntry.IdeExits, "One line for each end of an attached IDE", 1756);
            LogItem("Open log folder", BridgePackage.LogEntry.Folder, "%LOCALAPPDATA%\\TcAgent\\logs in the Explorer", 1298);
            menu.Items.Add(logs);
            menu.Items.Add(Item("Open user guide", () => { try { System.Diagnostics.Process.Start(UserGuideUrl); } catch (Exception ex) { status.Text = "Could not open the user guide: " + ex.Message; } },
                                "The user guide of TcAgent in the browser", icon: 1478));
            if (B(update, "available"))
            {
                var mi = Item($"Update to {S(update, "latest")} …", ShowWhatsNew, "The release notes, download and installation", icon: 1025);
                mi.Foreground = AccentBrush; mi.FontWeight = FontWeights.SemiBold;
                menu.Items.Add(mi);
            }
            menu.Items.Add(Item("Check for updates", () => _ = CheckNow(), "Ask GitHub for a new version of TcAgent now", icon: 2527));
            menu.Items.Add(Item("About …", ShowAbout, "Author, versions, components and licenses", icon: 1));
            menu.Items.Add(new Separator());
            menu.Items.Add(new MenuItem { Header = versionLabel.Text?.Length > 0 && versionLabel.Visibility == Visibility.Visible ? versionLabel.Text
                                                    : $"TcAgent {BridgePackage.BridgeVersion}" + (Installer.RegisteredServerVersion() is string srv && srv != BridgePackage.BridgeVersion ? $" (server {srv})" : ""),
                                          IsEnabled = false });
            ThemeIcons(menu);   // before it opens, so the icons are drawn light on a dark menu right away
            menu.IsOpen = true;
        }

        const string UserGuideUrl = "https://github.com/ThorstenBrach/TcAgent/blob/main/docs/USER_GUIDE.md#what-the-vs-extension-tcagentbridge-adds";

        void CopyConversation()
        {
            var sb = new StringBuilder();
            foreach (var kv in history) sb.Append("You: ").AppendLine(kv.Key).AppendLine().Append("Agent: ").AppendLine(kv.Value).AppendLine();
            try { Clipboard.SetText(sb.Length > 0 ? sb.ToString() : "(empty)"); status.Text = history.Count > 0 ? $"Copied: {history.Count} question(s) and answer(s)." : "Nothing to copy yet."; }
            catch (Exception ex) { status.Text = "Could not copy: " + ex.Message; }
        }

        void ThemeView()
        {
            foreach (var c in new Control[] { input, attach })
            {
                c.SetResourceReference(BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
                c.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            }
            input.SetResourceReference(TextBoxBase.CaretBrushProperty, EnvironmentColors.ToolWindowTextBrushKey);
        }

        // the user's bubble: the width of the chat less the left indent and the picture with the tip (ChatBubbles.cs)
        double BubbleMax => Math.Max(160, scroller.ActualWidth - 60 - AvatarSize - TailWidth);

        // the row of a user's message for a new width of the list: the left indent, the picture and the tip stay free
        static void LimitUserBubble(UIElement row, double width)
        {
            var b = (row as Grid)?.Children.OfType<Border>().FirstOrDefault(x => x.Tag as string == "user");
            if (b != null) b.MaxWidth = Math.Max(160, width - 40 - AvatarSize - TailWidth);
        }

        // unread messages for the running answer stay at the end, what the agent writes comes above them (ChatFollowUp.cs, #681)
        UIElement AddMessage(UIElement e, bool last = false)
        {
            var row = Speaker(e);
            var at = last ? -1 : FirstUnread();
            if (at >= 0) msgs.Children.Insert(at, row); else msgs.Children.Add(row);      // answers and cards from the figure, the user's messages from the user's picture
            while (msgs.Children.Count > MaxMessages) msgs.Children.RemoveAt(0);
            ShowEmptyState();
            ScrollDown();
            return row;
        }

        void ScrollDown()
        {
            // only follow the output if the user is at the end (does not jump while reading further up)
            if (scroller.VerticalOffset >= scroller.ScrollableHeight - 40) scroller.ScrollToEnd();
        }

        static TextBox Selectable(string text, double size = 13, double opacity = 1) => new TextBox
        {
            Text = text, IsReadOnly = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent, TextWrapping = TextWrapping.Wrap,
            FontFamily = new FontFamily("Segoe UI"), FontSize = size, Opacity = opacity, Padding = new Thickness(0)
        };

        // ------------------------------------------------------------------ messages
        UIElement AddUserBubble(string text, string ctx, IList<Attachment> att, bool fromCode, UIElement note = null)
        {
            var panel = new StackPanel();
            // @Names as pills that show the element in the Solution Explorer (ChatMentions.cs, #619); else the plain text
            var t = MentionBubbleText(text, ctx) ?? (FrameworkElement)Selectable(text);
            t.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            panel.Children.Add(t);
            if (att != null && att.Count > 0)
                panel.Children.Add(Selectable("📎 " + string.Join(", ", att.Select(a => a.Name)), 11, 0.75));
            var where = ContextLabel(ctx);
            if (where != null || fromCode)
                panel.Children.Add(Selectable((fromCode ? "from code" + (where != null ? " · " : "") : "") + (where ?? ""), 11, 0.6));
            foreach (var tb in panel.Children.OfType<TextBox>()) tb.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            if (!fromCode && !string.IsNullOrWhiteSpace(text))
            {
                var save = new Hyperlink(new Run("Save as prompt …")) { ToolTip = "Keep this message in the prompt library" };
                save.Click += (s, e) => SaveAsPrompt(text);
                panel.Children.Add(new TextBlock(save) { FontSize = 11, Opacity = 0.7, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 2, 0, 0) });
            }
            if (note != null) panel.Children.Add(note);        // sent / read, for a message into the running answer
            var row = AddMessage(new Border
            {
                Tag = "user", HorizontalAlignment = HorizontalAlignment.Right, MaxWidth = BubbleMax, Margin = new Thickness(40, 6, 0, 6),
                Padding = new Thickness(10, 6, 10, 6), CornerRadius = new CornerRadius(10), Background = UserBubble, Child = panel
            }, last: note != null);
            scroller.ScrollToEnd();
            return row;
        }

        // "Open object: MAIN\nCursor: impl, line 12, column 3" -> "📄 MAIN · line 12"; nothing if no editor was open
        static string ContextLabel(string ctx)
        {
            if (string.IsNullOrEmpty(ctx)) return null;
            var obj = Regex.Match(ctx, @"^Open object:\s*(.+)$", RegexOptions.Multiline).Groups[1].Value.Trim();
            var line = Regex.Match(ctx, @"^Cursor:.*?line (\d+)", RegexOptions.Multiline).Groups[1].Value;
            var sel = ctx.Contains("\nSelected:\n");
            if (obj.Length == 0 || obj == "?") return null;
            return "📄 " + obj + (line.Length > 0 ? " · line " + line : "") + (sel ? " · selection" : "");
        }

        // an event of the chat (stopped, backend changed, confirmed ...): one dimmed line, left-aligned; an error with ⚠ in red
        void SystemLine(string text, bool error = false)
        {
            var t = Selectable((error ? "⚠ " : "") + text.Trim('\n'), 11.5, error ? 1 : 0.65);
            if (error) t.Foreground = ErrorBrush; else t.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            t.HorizontalAlignment = HorizontalAlignment.Stretch;
            t.TextAlignment = TextAlignment.Left;
            t.Margin = new Thickness(4, 4, 20, 4);
            AddMessage(t);
        }

        sealed class AgentMsg
        {
            public readonly StringBuilder Raw = new StringBuilder();
            public RichTextBox Box;
        }
        AgentMsg cur;

        void StartAgent(string name)
        {
            var box = new RichTextBox
            {
                IsReadOnly = true, IsDocumentEnabled = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent,
                Padding = new Thickness(0), FontFamily = new FontFamily("Segoe UI"), FontSize = 13
            };
            box.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            box.Document = new FlowDocument { PagePadding = new Thickness(0) };
            box.Document.Blocks.Add(new Paragraph(new Run("…")) { Margin = new Thickness(0), Foreground = DimBrush });
            var m = new AgentMsg { Box = box };
            // header: the backend ("Copy" is in the action bar under the finished answer, ChatAnswerBar.cs)
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 2) };
            var who = new TextBlock { Text = ShortName(name), FontSize = 11, Opacity = 0.6 };
            who.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            head.Children.Add(who);
            var panel = new StackPanel();
            panel.Children.Add(head); panel.Children.Add(box);
            AddMessage(new Border
            {
                Tag = "agent", DataContext = m, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 6, 16, 6),
                Padding = new Thickness(10, 6, 10, 8), CornerRadius = new CornerRadius(10), Background = AgentBubble, Child = panel
            });
            cur = m;
        }

        // output of the running answer (any thread) - buffered, rendered at most every 120 ms
        readonly StringBuilder pending = new StringBuilder();
        System.Windows.Threading.DispatcherTimer flushTimer;

        void AgentAppend(string text)
        {
            lock (pending) pending.Append(text);
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() =>
            {
                if (flushTimer == null)
                {
                    flushTimer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background, Dispatcher)
                        { Interval = TimeSpan.FromMilliseconds(120) };
                    flushTimer.Tick += (s, e) => FlushAgent();
                }
                if (!flushTimer.IsEnabled) flushTimer.Start();
            }));
        }

        // a tool call got its result: draw the answer again (the line turns ✓ / ✗)
        void ToolChanged(string id) => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() =>
        {
            FlushAgent();
            if (cur != null) Render(cur);
            foreach (var m in beforeCard.Where(x => x.Raw.ToString().Contains(ToolMark + "#" + id + "\n")).ToList()) Render(m);
        }));

        // the bubbles of this turn that a card closed: the call that asked ends only after the answer, its line is in such a
        // bubble and must still change from ◐ to ✓ / ✗ (#601)
        readonly List<AgentMsg> beforeCard = new List<AgentMsg>();

        /// <summary>A card comes next: later text starts a new bubble.</summary>
        void EndBubble()
        {
            if (cur != null) beforeCard.Add(cur);
            cur = null;
        }

        /// <summary>The answer never came (an error of the agent): its bubble with only "…" goes, the error line stays (TcAgent#12).</summary>
        void DropEmptyBubble()
        {
            if (cur == null || cur.Raw.Length > 0) return;
            var bubble = Bubbles().FirstOrDefault(b => b.DataContext == cur);
            var row = msgs.Children.OfType<UIElement>().LastOrDefault(x => x == bubble || x is Panel p && p.Children.Contains(bubble));
            if (bubble != null && row != null) msgs.Children.Remove(row);
            cur = null;
        }

        void FlushAgent()
        {
            string t;
            lock (pending) { t = pending.ToString(); pending.Clear(); }
            flushTimer?.Stop();
            // "read by": what was written before it stays above that message, the rest starts a new bubble below it (#681)
            for (int i; (i = t.IndexOf(ReadMark)) >= 0;)
            {
                var end = t.IndexOf('\n', i);
                ShowAgent(t.Substring(0, i));
                MessageRead(t.Substring(i + 1, end - i - 1));
                t = t.Substring(end + 1);
            }
            ShowAgent(t);
        }

        void ShowAgent(string t)
        {
            if (t.Length == 0) return;
            if (cur == null) StartAgent((busy ? turnBackend : null)?.Name ?? Current?.Name ?? "Agent");
            cur.Raw.Append(t);
            Render(cur);
            ScrollDown();
        }

        // ------------------------------------------------------------------ tool calls: one compact line each
        // "✓ tc_plc_read · 42 lines · 0.4 s"   "✗ tc_build · 3 errors · 2.1 s"   "◐ tc_check …" while it runs;
        // a call that writes code has "diff" (the saved file against what the agent writes), every call "details"
        sealed class ToolCall
        {
            public string Id, Name, Args, Short, First;   // First: the first line of the result, whole (Short: cut, for the history)
            public Dictionary<string, object> Input;
            public double Start, End = -1;
            public bool? Ok;
            public string Before, After, Target;     // for "diff"
            public bool PassagesOnly;                // "diff" compares only the changed passages (tc_plc_write with edits)
            public bool Open;                        // "details" expanded
            public string Full;                      // the result, for "details"
        }
        readonly Dictionary<string, ToolCall> toolCalls = new Dictionary<string, ToolCall>();
        int turnTools;

        static readonly HashSet<string> CodeWriters = new HashSet<string> { "tc_plc_write", "tc_plc_create" };

        /// <summary>A tool call starts (reader thread): remembered, a marker line goes into the answer.</summary>
        string ToolStart(string id, string name, Dictionary<string, object> input, double t)
        {
            name = Regex.Replace(name ?? "tool", @"^(?:mcp__[^_]+(?:_[^_]+)*?__|tcagent[-_/:.])", "");
            var tool = Regex.Match(name, @"\b((?:tc|ads)_[a-z_]+)\b");      // an ACP title like "tc_status (MCP: tcagent)"
            name = tool.Success ? tool.Groups[1].Value : Short(name, 50);
            var call = new ToolCall { Id = string.IsNullOrEmpty(id) ? Guid.NewGuid().ToString("N") : id, Name = name, Input = input, Start = t,
                                      Args = input != null && input.Count > 0 ? string.Join(", ", input.Take(4).Select(kv => kv.Key + "=" + Short(ArgText(kv.Value), 60))) : "" };
            if (CodeWriters.Contains(name) && input != null) try { Snapshot(call); } catch { }
            lock (toolCalls) toolCalls[call.Id] = call;
            System.Threading.Interlocked.Increment(ref turnTools);
            lastTool = name; runningCall = call;
            lock (turnCalls) turnCalls.Add(new KeyValuePair<string, string>(name, call.Args));     // for the action bar (#579)
            NoteWorkflow(name, input);
            ChatSounds.WorkToolStarted(this, call.Id, name);     // the typing sound follows the tool calls (ChatSounds.cs, #581)
            return ToolMark + "#" + call.Id + "\n";
        }

        /// <summary>An argument for the tool line: lists and objects readable (the question of tc_ask_user, not "System.Collections.ArrayList").</summary>
        static string ArgText(object v)
        {
            if (v == null || v is string) return (string)v ?? "";
            if (v is IDictionary<string, object> d)
            {
                foreach (var k in new[] { "question", "title", "text", "name", "path" })
                    if (d.TryGetValue(k, out var x) && x is string xs && xs.Length > 0) return xs;
                return string.Join(", ", d.Take(2).Select(kv => kv.Key + "=" + ArgText(kv.Value)));
            }
            if (v is System.Collections.IEnumerable e)
            {
                var items = e.Cast<object>().ToList();
                if (items.Count == 0) return "[]";
                var first = ArgText(items[0]);
                return items.Count == 1 ? first : first + $" (+{items.Count - 1})";
            }
            return Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>An argument in full for the details box: lists and objects as JSON.</summary>
        static string ArgFull(object v)
        {
            if (v == null || v is string) return (string)v ?? "";
            if (v is System.Collections.IEnumerable)
                try { return new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(v); } catch { }
            return Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>The result of a tool call (reader thread): ✓ / ✗, the first line of the result, the time.</summary>
        void ToolEnd(string id, bool ok, string result, double t)
        {
            ToolCall call;
            lock (toolCalls) toolCalls.TryGetValue(id ?? "", out call);
            if (call == null) return;
            ChatSounds.WorkToolEnded(this, call.Id);
            call.End = t; call.Ok = ok;
            if (!ok) System.Threading.Interlocked.Increment(ref turnFails);
            var first = (result ?? "").Replace("\r", "").Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0 && l != "{" && l != "[") ?? "";
            call.Short = Short(first, 90); call.First = first;
            call.Full = Tail((result ?? "").Trim(), 3000);
            var ms = call.End >= call.Start ? (long)Math.Round((call.End - call.Start) * 1000) : (long?)null;
            RecordTool(call.Name, ok, call.Short, call.Input != null && call.Input.TryGetValue("action", out var act) ? act as string : null, ms, (result ?? "").Length);
            TokensTool(call.Name, result, ok, ms);
            lock (turnCalls) turnKnowledge.Note(call.Name, call.Input, result, ok);      // for the rating (#603)
            ToolChanged(call.Id);
        }

        // the object as it is saved now - before the agent writes it (the IDE writes only when the tool runs, a moment later)
        void Snapshot(ToolCall call)
        {
            string S(string k) => call.Input.TryGetValue(k, out var v) ? v as string : null;
            var newDecl = S("declaration"); var newImpl = S("implementation");
            string oldDecl = "", oldImpl = "";
            if (call.Name == "tc_plc_write")
            {
                call.Target = S("path");
                var (d, i) = SavedObject(call.Target);
                oldDecl = d ?? ""; oldImpl = i ?? "";
                // single passages: the whole text after them. When they do not fit the saved file (the object has changes that are
                // not saved yet, or a passage is wrong) only the passages themselves are compared
                if (call.Input.TryGetValue("edits", out var list) && list != null)
                {
                    var edits = EditList(list);
                    try
                    {
                        if (edits.Any(e => e.Part == PlcEdit.Declaration)) newDecl = PlcEdits.Apply(PlcEdit.Declaration, oldDecl, edits);
                        if (edits.Any(e => e.Part == PlcEdit.Implementation)) newImpl = PlcEdits.Apply(PlcEdit.Implementation, oldImpl, edits);
                    }
                    catch
                    {
                        (call.Before, call.After) = PlcEdits.Passages(edits);
                        call.PassagesOnly = true;
                        return;
                    }
                }
            }
            else call.Target = (S("parentPath") ?? "") + "^" + S("name");
            call.Before = "(* Declaration *)\n" + oldDecl.Trim() + "\n\n(* Implementation *)\n" + oldImpl.Trim() + "\n";
            call.After = "(* Declaration *)\n" + (newDecl ?? oldDecl).Trim() + "\n\n(* Implementation *)\n" + (newImpl ?? oldImpl).Trim() + "\n";
        }

        // the entries of `edits` (tc_plc_write); some clients send the list as a JSON string
        static List<PlcEdit> EditList(object value)
        {
            if (value is string s) value = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(s);
            var entries = value is IDictionary<string, object> one ? new List<object> { one } : ((System.Collections.IEnumerable)value).Cast<object>().ToList();
            return entries.Select((e, n) => PlcEdit.From(k => e is IDictionary<string, object> d && d.TryGetValue(k, out var v) ? v as string : null, n + 1)).ToList();
        }

        // declaration and implementation of a PLC object from its file in the solution folder (TcPOU/TcGVL/TcDUT, also a
        // method, action or property of a POU)
        static (string Decl, string Impl) SavedObject(string treePath)
        {
            var dir = SolutionDir();
            if (string.IsNullOrEmpty(treePath) || dir == null) return (null, null);
            var parts = treePath.Split('^');
            for (int i = parts.Length - 1; i >= Math.Max(1, parts.Length - 2); i--)
            {
                var name = parts[i];
                var file = Directory.EnumerateFiles(dir, name + ".Tc*", SearchOption.AllDirectories)
                                    .FirstOrDefault(f => !f.Contains("\\_Boot\\") && !f.Contains("\\_CompileInfo\\") && !f.Contains("\\_Libraries\\") &&
                                                         Regex.IsMatch(Path.GetExtension(f), @"^\.Tc(POU|GVL|DUT|IO|TTO)$", RegexOptions.IgnoreCase));
                if (file == null) continue;
                var x = System.Xml.Linq.XDocument.Load(file).Root?.Elements().FirstOrDefault();
                if (x == null) return (null, null);
                if (i < parts.Length - 1)
                {
                    var member = parts[parts.Length - 1];
                    x = x.Elements().FirstOrDefault(e => (string)e.Attribute("Name") == member) ?? x;
                }
                string Text(System.Xml.Linq.XElement e) => e == null ? null : string.Concat(e.DescendantNodesAndSelf().OfType<System.Xml.Linq.XCData>().Select(c => c.Value));
                return (Text(x.Element("Declaration")), Text(x.Element("Implementation")));
            }
            return (null, null);
        }

        // the compare window of the IDE: the saved file left, what the agent writes right
        void OpenDiff(ToolCall call)
        {
            try
            {
                var dir = Path.Combine(Path.GetTempPath(), "tcagent-diff");
                Directory.CreateDirectory(dir);
                var left = Path.Combine(dir, call.Id + "-saved.st"); var right = Path.Combine(dir, call.Id + "-agent.st");
                File.WriteAllText(left, call.Before ?? "", Encoding.UTF8); File.WriteAllText(right, call.After ?? "", Encoding.UTF8);
                var diff = Microsoft.VisualStudio.Shell.Package.GetGlobalService(typeof(Microsoft.VisualStudio.Shell.Interop.SVsDifferenceService)) as Microsoft.VisualStudio.Shell.Interop.IVsDifferenceService;
                if (diff == null) { status.Text = "No compare window in this IDE - the files are in " + dir; return; }
                var caption = $"{call.Name}: {call.Target?.Split('^').LastOrDefault()}";
                diff.OpenComparisonWindow2(left, right, caption, call.Target, call.Name == "tc_plc_create" ? "Before (new object)" : call.PassagesOnly ? "Old passages (object not saved yet)" : "Saved file",
                                           "Written by the agent", caption, null,
                                           (uint)(Microsoft.VisualStudio.Shell.Interop.__VSDIFFSERVICEOPTIONS.VSDIFFOPT_LeftFileIsTemporary | Microsoft.VisualStudio.Shell.Interop.__VSDIFFSERVICEOPTIONS.VSDIFFOPT_RightFileIsTemporary));
            }
            catch (Exception ex) { status.Text = "Compare: " + ex.Message; }
        }

        Paragraph ToolLine(ToolCall c)
        {
            var p = new Paragraph { Margin = new Thickness(0, 1, 0, 1), FontSize = 11.5, ToolTip = c.Name + (c.Args.Length > 0 ? " " + c.Args : "") };
            var (mark, brush) = c.Ok == null ? ("◐", (Brush)CardBorder) : c.Ok == true ? ("✓", OkBrush) : ("✗", ErrorBrush);
            p.Inlines.Add(new Run(mark + " ") { Foreground = brush, FontFamily = new FontFamily("Segoe UI Symbol") });
            p.Inlines.Add(new Run(c.Name) { FontWeight = FontWeights.SemiBold });
            // tree paths readable (ChatBreadcrumb.cs, #575); the tooltip and "details" keep the raw arguments
            var args = c.Input != null && c.Input.Count > 0 ? string.Join(", ", c.Input.Take(4).Select(kv => kv.Key + "=" + Short(ShowPaths(ArgText(kv.Value)), 60))) : "";
            var rest = c.Ok == null ? (args.Length > 0 ? " · " + Short(args, 70) : "") + " …"
                                    : (c.First?.Length > 0 ? " · " + Short(ShowPaths(c.First), 90) : "") + $" · {Math.Max(0, c.End - c.Start):0.0} s";
            p.Inlines.Add(new Run(rest) { Foreground = c.Ok == false ? ErrorBrush : DimBrush });
            if (c.Before != null && c.After != null)
            {
                p.Inlines.Add(new Run("  "));
                var d = new Hyperlink(new Run("diff")) { ToolTip = c.PassagesOnly ? "The changed passages, old against new (compare window)" : "The saved object against what the agent writes (compare window)" };
                d.Click += (s, e) => OpenDiff(c);
                p.Inlines.Add(d);
            }
            p.Inlines.Add(new Run("  "));
            var det = new Hyperlink(new Run(c.Open ? "hide" : "details")) { ToolTip = "The parameters and the result of this call" };
            det.Click += (s, e) => { c.Open = !c.Open; if (cur != null && cur.Raw.ToString().Contains("#" + c.Id)) Render(cur); else RenderOwner(c); };
            p.Inlines.Add(det);
            return p;
        }

        // the answer that holds the call (an earlier one): drawn again for "details"
        void RenderOwner(ToolCall c)
        {
            foreach (var b in Bubbles())
                if (b.DataContext is AgentMsg m && m.Raw.ToString().Contains("#" + c.Id)) { Render(m); return; }
        }

        string Details(ToolCall c)
        {
            var sb = new StringBuilder(c.Name).Append('\n');
            if (c.Input != null) foreach (var kv in c.Input) sb.Append("  ").Append(kv.Key).Append(" = ").Append(Short(ArgFull(kv.Value), 400)).Append('\n');
            if (c.Ok != null) sb.Append(c.Ok == true ? "Result:\n" : "Failed:\n").Append(c.Full ?? "");
            return sb.ToString().TrimEnd();
        }

        // ------------------------------------------------------------------ Markdown (small subset)
        internal const char ToolMark = '\u0001';

        void Render(AgentMsg m)
        {
            var doc = new FlowDocument { PagePadding = new Thickness(0), FontFamily = new FontFamily("Segoe UI"), FontSize = 13 };
            RenderLines(m.Raw.ToString().Replace("\r", "").Split('\n'), doc.Blocks);
            m.Box.Document = doc;
        }

        // Markdown (small subset) into blocks: headings, lists, tables, code, quotes (recursive), rules, tool lines
        void RenderLines(IList<string> lines, BlockCollection blocks)
        {
            Paragraph para = null;
            StringBuilder code = null;
            List<string[]> table = null;
            Section tableBlock = null;
            for (var li0 = 0; li0 < lines.Count; li0++)
            {
                var line = lines[li0];
                if (table != null && !line.TrimStart().StartsWith("|")) table = null;
                if (code != null)
                {
                    if (line.TrimStart().StartsWith("```")) { blocks.Add(CodeBlock(code.ToString().TrimEnd('\n'))); code = null; }
                    else code.Append(line).Append('\n');
                    continue;
                }
                if (line.TrimStart().StartsWith("```")) { para = null; code = new StringBuilder(); continue; }
                if (line.Length > 0 && line[0] == ToolMark)
                {
                    para = null;
                    ToolCall tc = null;
                    if (line.Length > 1 && line[1] == '#') lock (toolCalls) toolCalls.TryGetValue(line.Substring(2).Trim(), out tc);
                    if (tc != null)
                    {
                        blocks.Add(ToolLine(tc));
                        if (tc.Open) blocks.Add(DetailsBlock(Details(tc)));
                    }
                    else blocks.Add(new Paragraph(new Run("⚙ " + line.Substring(1).Trim())) { Margin = new Thickness(0, 1, 0, 1), FontSize = 11, Foreground = DimBrush });
                    continue;
                }
                if (line.Trim().Length == 0) { para = null; continue; }
                // > quote: its lines rendered the same way inside a frame with a bar on the left (cards the agent writes)
                if (Regex.IsMatch(line, @"^\s{0,3}>"))
                {
                    para = null; table = null;
                    var inner = new List<string>();
                    while (li0 < lines.Count && Regex.IsMatch(lines[li0], @"^\s{0,3}>"))
                        inner.Add(Regex.Replace(lines[li0++], @"^\s{0,3}> ?", ""));
                    li0--;
                    var quote = new Section { BorderThickness = new Thickness(3, 0, 0, 0), BorderBrush = CardBorder, Padding = new Thickness(10, 2, 4, 2),
                                              Margin = new Thickness(0, 4, 0, 4), Background = CodeBack };
                    RenderLines(inner, quote.Blocks);
                    // copy icon top right, floating beside the first lines; copies the quote's text without the "> "
                    var floater = new Floater(new BlockUIContainer(CopyButton(string.Join("\n", inner).Trim(), "Copy this quote", "Quote copied.")))
                                  { HorizontalAlignment = HorizontalAlignment.Right, Width = 26, Padding = new Thickness(0), Margin = new Thickness(4, 0, 0, 0) };
                    if (quote.Blocks.FirstBlock is Paragraph first && first.Inlines.FirstInline != null) first.Inlines.InsertBefore(first.Inlines.FirstInline, floater);
                    else if (quote.Blocks.FirstBlock != null) quote.Blocks.InsertBefore(quote.Blocks.FirstBlock, new Paragraph(floater) { Margin = new Thickness(0) });
                    blocks.Add(quote);
                    continue;
                }
                // --- *** ___: a thin line
                if (Regex.IsMatch(line, @"^\s{0,3}([-*_])(\s*\1){2,}\s*$"))
                {
                    para = null; table = null;
                    blocks.Add(new Paragraph { Margin = new Thickness(0, 6, 0, 6), BorderThickness = new Thickness(0, 0, 0, 1), BorderBrush = DimBrush, FontSize = 2 });
                    continue;
                }
                var h = Regex.Match(line, @"^(#{1,6})\s+(.*)$");
                if (h.Success)
                {
                    para = null;
                    var p = new Paragraph { Margin = new Thickness(0, 6, 0, 2), FontWeight = FontWeights.SemiBold, FontSize = h.Groups[1].Length <= 2 ? 15 : 13.5 };
                    AddInlines(p, h.Groups[2].Value);
                    blocks.Add(p);
                    continue;
                }
                var li = Regex.Match(line, @"^(\s*)([-*•]|\d+[.)])\s+(.*)$");
                if (li.Success)
                {
                    para = null;
                    var p = new Paragraph { Margin = new Thickness(12 + li.Groups[1].Length * 6, 1, 0, 1), TextIndent = -10 };
                    p.Inlines.Add(new Run((char.IsDigit(li.Groups[2].Value[0]) ? li.Groups[2].Value : "•") + " "));
                    AddInlines(p, li.Groups[3].Value);
                    blocks.Add(p);
                    continue;
                }
                if (line.TrimStart().StartsWith("|"))
                {
                    para = null;
                    if (table == null) { table = new List<string[]>(); blocks.Add(tableBlock = new Section()); }
                    if (!Regex.IsMatch(line, @"^\s*\|[\s:|-]+\|\s*$")) table.Add(Cells(line));   // skip the separator row
                    tableBlock.Blocks.Clear();
                    if (table.Count > 0) tableBlock.Blocks.Add(TableBlock(table));   // only a separator row so far: nothing to show yet
                    continue;
                }
                table = null;
                if (para == null) { para = new Paragraph { Margin = new Thickness(0, 3, 0, 3) }; blocks.Add(para); }
                else para.Inlines.Add(new LineBreak());
                AddInlines(para, line);
            }
            if (code != null) blocks.Add(CodeBlock(code.ToString().TrimEnd('\n')));   // still streaming
        }

        static string[] Cells(string line)
        {
            var t = line.Trim();
            if (t.StartsWith("|")) t = t.Substring(1);
            if (t.EndsWith("|")) t = t.Substring(0, t.Length - 1);
            return t.Split('|').Select(c => c.Trim()).ToArray();
        }

        Block TableBlock(List<string[]> rows)
        {
            int cols = rows.Max(r => r.Length);
            var tbl = new Table { CellSpacing = 0, Margin = new Thickness(0, 4, 0, 4), BorderBrush = DimBrush, BorderThickness = new Thickness(0.5) };
            // column widths by content (a short "Folder" column next to a long "Content" column), at least 8 %
            var len = Enumerable.Range(0, cols).Select(c => (double)Math.Max(4, rows.Max(r => c < r.Length ? Math.Min(r[c].Length, 80) : 0))).ToArray();
            var sum = len.Sum();
            for (int i = 0; i < cols; i++) tbl.Columns.Add(new TableColumn { Width = new GridLength(Math.Max(0.08, len[i] / sum), GridUnitType.Star) });
            var group = new TableRowGroup();
            for (int r = 0; r < rows.Count; r++)
            {
                var row = new TableRow();
                if (r == 0) row.Background = CodeBack;
                for (int c = 0; c < cols; c++)
                {
                    var p = new Paragraph { Margin = new Thickness(0), FontSize = 12.5 };
                    if (r == 0) p.FontWeight = FontWeights.SemiBold;
                    AddInlines(p, c < rows[r].Length ? rows[r][c] : "");
                    row.Cells.Add(new TableCell(p) { Padding = new Thickness(5, 2, 5, 2), BorderBrush = DimBrush, BorderThickness = new Thickness(0.5) });
                }
                group.Rows.Add(row);
            }
            tbl.RowGroups.Add(group);
            return tbl;
        }

        // the "details" of a tool call: the text and a copy button in the top right corner (TcAgent-internal#590)
        Block DetailsBlock(string text)
        {
            var box = new TextBox
            {
                Text = text, IsReadOnly = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent, TextWrapping = TextWrapping.Wrap,
                FontFamily = new FontFamily("Consolas"), FontSize = 12, Padding = new Thickness(0, 0, 30, 0)
            };
            box.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            var copy = CopyButton(text, "Copy the parameters and the result", "Details copied.");
            var grid = new Grid();
            grid.Children.Add(box);
            grid.Children.Add(copy);
            var border = new Border { Background = CodeBack, Padding = new Thickness(6, 4, 4, 4), Child = grid };
            return new BlockUIContainer(border) { Margin = new Thickness(0, 4, 0, 4) };
        }

        /// <summary>The small copy icon in the top right corner of a box (details #590, quotes).</summary>
        Button CopyButton(string text, string tip, string done)
        {
            var copy = new Button
            {
                Content = ChatIcons.Icon(ChatIcons.Copy, 14), ToolTip = tip, Padding = new Thickness(4),
                Background = Brushes.Transparent, BorderThickness = new Thickness(0), Cursor = Cursors.Hand, Opacity = 0.7,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top
            };
            System.Windows.Automation.AutomationProperties.SetName(copy, tip);
            copy.MouseEnter += (s, e) => copy.Opacity = 1;
            copy.MouseLeave += (s, e) => copy.Opacity = 0.7;
            copy.Click += (s, e) =>
            {
                try { Clipboard.SetText(text); status.Text = done; }
                catch (Exception ex) { status.Text = "Could not copy: " + ex.Message; }
            };
            return copy;
        }

        static Block CodeBlock(string text) => new Paragraph(new Run(text))
        {
            FontFamily = new FontFamily("Consolas"), FontSize = 12, Background = CodeBack, Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(0, 4, 0, 4)
        };

        // **bold**, *italic*, `code`, [text](url)
        // tree paths in the text and in `code` become breadcrumbs (ChatBreadcrumb.cs, #575); Copy keeps the raw text
        void AddInlines(Paragraph p, string s)
        {
            int i = 0;
            foreach (Match m in Regex.Matches(s, @"\*\*(.+?)\*\*|`([^`]+)`|\[([^\]]+)\]\(([^)]+)\)|(?<![\w*])\*(?!\s)(.+?)(?<!\s)\*(?![\w*])"))
            {
                if (m.Index > i) AddPathText(p.Inlines, s.Substring(i, m.Index - i));
                if (m.Groups[1].Success) p.Inlines.Add(new Bold(new Run(m.Groups[1].Value)));
                else if (m.Groups[2].Success && !RawPaths && TreePaths.IsPath(m.Groups[2].Value.Trim()) && TreePaths.Find(m.Groups[2].Value).Count == 1)
                    AddPathText(p.Inlines, m.Groups[2].Value.Trim());
                else if (m.Groups[2].Success && FilePaths.Find(m.Groups[2].Value).Count > 0) AddPathText(p.Inlines, m.Groups[2].Value, mono: true);   // #596
                else if (m.Groups[2].Success && ElementOf(m.Groups[2].Value) is string element)   // an element of the project: pill with link (#619)
                    p.Inlines.Add(new InlineUIContainer(ElementPill(m.Groups[2].Value.Trim(), element)) { BaselineAlignment = BaselineAlignment.Center });
                else if (m.Groups[2].Success) p.Inlines.Add(new Run(m.Groups[2].Value) { FontFamily = new FontFamily("Consolas"), Background = CodeBack });
                else if (m.Groups[3].Success)
                {
                    var link = new Hyperlink(new Run(m.Groups[3].Value)) { ToolTip = m.Groups[4].Value };
                    var url = m.Groups[4].Value;
                    link.Click += (o, e) => { try { if (Regex.IsMatch(url, "^(https?|file)://", RegexOptions.IgnoreCase)) System.Diagnostics.Process.Start(url); } catch { } };
                    p.Inlines.Add(link);
                }
                else p.Inlines.Add(new Italic(new Run(m.Groups[5].Value)));
                i = m.Index + m.Length;
            }
            if (i < s.Length) AddPathText(p.Inlines, s.Substring(i));
        }

        // ------------------------------------------------------------------ input: keys, history, paste
        // returns true if the key was handled
        bool InputKey(KeyEventArgs e)
        {
            var mods = Keyboard.Modifiers;
            if (MentionKey(e)) return true;      // the @ list (ChatMentions.cs, #619)
            if (PromptKey(e)) return true;
            if (e.Key == Key.Enter && (mods & ModifierKeys.Shift) == 0) { Send(); return true; }
            if (e.Key == Key.V && (mods & ModifierKeys.Control) != 0 && PasteSpecial()) return true;
            if (e.Key == Key.Up && mods == ModifierKeys.None && input.GetLineIndexFromCharacterIndex(input.CaretIndex) <= 0) return HistoryStep(-1);
            if (e.Key == Key.Down && mods == ModifierKeys.None && historyPos >= 0
                && input.GetLineIndexFromCharacterIndex(input.CaretIndex) >= Math.Max(0, input.LineCount - 1)) return HistoryStep(+1);
            return false;
        }

        bool HistoryStep(int dir)
        {
            if (inputHistory.Count == 0) return false;
            if (historyPos < 0)
            {
                if (dir > 0) return false;
                draft = input.Text;
                historyPos = inputHistory.Count;
            }
            var next = historyPos + dir;
            if (next < 0) return true;                                  // oldest reached
            if (next >= inputHistory.Count) { historyPos = -1; input.Text = draft; input.CaretIndex = input.Text.Length; return true; }
            historyPos = next;
            input.Text = inputHistory[historyPos];
            input.CaretIndex = input.Text.Length;
            return true;
        }

        void RememberPrompt(string text)
        {
            historyPos = -1; draft = "";
            if (inputHistory.Count > 0 && inputHistory[inputHistory.Count - 1] == text) return;
            inputHistory.Add(text);
            if (inputHistory.Count > MaxInputHistory) inputHistory.RemoveRange(0, inputHistory.Count - MaxInputHistory);
            try { Directory.CreateDirectory(Dir); File.WriteAllText(InputHistoryFile, new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(inputHistory), Encoding.UTF8); }
            catch { }
        }

        void LoadInputHistory()
        {
            try
            {
                if (File.Exists(InputHistoryFile))
                    inputHistory.AddRange(new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<List<string>>(File.ReadAllText(InputHistoryFile)) ?? new List<string>());
            }
            catch { }
        }

        // files, images and long texts from the clipboard become attachments; short text is pasted normally
        bool PasteSpecial()
        {
            try
            {
                if (Clipboard.ContainsFileDropList()) { foreach (var f in Clipboard.GetFileDropList()) AddFile(f); return true; }
                if (Clipboard.ContainsImage())
                {
                    var img = Clipboard.GetImage();
                    if (img == null) return false;
                    var file = NewAttachPath("screenshot.png");
                    using (var fs = File.Create(file)) { var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(img)); enc.Save(fs); }
                    AddAttachment(new Attachment { Name = System.IO.Path.GetFileName(file), Path = file, Kind = "image" });
                    return true;
                }
                if (Clipboard.ContainsText())
                {
                    var text = Clipboard.GetText();
                    if (text.Length < 3000) return false;
                    var file = NewAttachPath("pasted.txt");
                    File.WriteAllText(file, text, Encoding.UTF8);
                    var lines = text.Count(c => c == '\n') + 1;
                    AddAttachment(new Attachment { Name = $"Pasted text ({lines} lines)", Path = file, Kind = "text" });
                    return true;
                }
            }
            catch (Exception ex) { status.Text = "Paste: " + ex.Message; }
            return false;
        }

        static string NewAttachPath(string name)
        {
            var dir = System.IO.Path.Combine(AttachDir, DateTime.Now.ToString("yyyyMMdd"));
            Directory.CreateDirectory(dir);
            return System.IO.Path.Combine(dir, $"{DateTime.Now:HHmmss-fff}_{name}");
        }

        void AddFile(string path)
        {
            if (!File.Exists(path)) return;
            if (attachments.Any(a => string.Equals(a.Path, path, StringComparison.OrdinalIgnoreCase))) return;
            var ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
            AddAttachment(new Attachment
            {
                Name = System.IO.Path.GetFileName(path), Path = path,
                Kind = ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".gif" || ext == ".bmp" ? "image" : "file"
            });
        }

        void AddAttachment(Attachment a)
        {
            attachments.Add(a);
            var close = new Button { Content = "×", Padding = new Thickness(4, 0, 4, 0), Margin = new Thickness(4, 0, 0, 0), BorderThickness = new Thickness(0), Background = Brushes.Transparent, Cursor = Cursors.Hand };
            close.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            var label = GlyphText("\uE723", a.Name);
            label.ToolTip = a.Path;
            label.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(label); sp.Children.Add(close);
            var chip = new Border { Child = sp, Background = AgentBubble, CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 1, 2, 1), Margin = new Thickness(0, 0, 4, 2) };
            close.Click += (s, e) => { attachments.Remove(a); chips.Children.Remove(chip); };
            chips.Children.Add(chip);
            input.Focus();
        }

        List<Attachment> TakeAttachments()
        {
            var list = attachments.ToList();
            attachments.Clear();
            foreach (var c in chips.Children.OfType<Border>().Where(b => b != contextChip && !folderChips.ContainsValue(b)).ToList()) chips.Children.Remove(c);
            return list;
        }

        // ------------------------------------------------------------------ attachments -> prompt
        // Text documents (and the text of .docx files) go into the prompt; PDFs and images are referenced by path
        // (Claude Code reads them with its Read tool - the attachments folder is added with --add-dir).
        static string AttachmentPrompt(IList<Attachment> att)
        {
            if (att == null || att.Count == 0) return null;
            var sb = new StringBuilder("[Attached documents - use them for this request]\n");
            int inlined = 0;
            foreach (var a in att)
            {
                string text = null;
                var ext = System.IO.Path.GetExtension(a.Path).ToLowerInvariant();
                try
                {
                    if (a.Kind == "text" || IsTextFile(ext)) text = File.ReadAllText(a.Path);
                    else if (ext == ".docx") text = DocxText(a.Path);
                }
                catch { }
                if (text != null && inlined + text.Length <= InlineTextLimit)
                {
                    inlined += text.Length;
                    sb.Append($"\n--- {a.Name} ({a.Path}) ---\n").Append(text.TrimEnd()).Append("\n--- end of ").Append(a.Name).Append(" ---\n");
                }
                else
                    sb.Append($"\n- {a.Name}: {a.Path}" + (a.Kind == "image" ? " (image)" : ext == ".pdf" ? " (PDF)" : "") +
                              " - read this file with your file tools.\n");
            }
            return sb.ToString();
        }

        static bool IsTextFile(string ext) => new[]
        {
            ".txt", ".md", ".markdown", ".csv", ".tsv", ".json", ".xml", ".log", ".ini", ".cfg", ".yaml", ".yml", ".st", ".iec",
            ".tcpou", ".tcgvl", ".tcdut", ".tcio", ".tsproj", ".tmc", ".xti", ".html", ".htm", ".js", ".ts", ".py", ".cs", ".c", ".cpp", ".h", ".ps1", ".bat", ".cmd"
        }.Contains(ext);

        // Text of a Word document (paragraphs of word/document.xml) - enough for manuals and specifications
        static string DocxText(string path)
        {
            using (var zip = ZipFile.OpenRead(path))
            {
                var e = zip.GetEntry("word/document.xml");
                if (e == null) return null;
                string xml;
                using (var r = new StreamReader(e.Open(), Encoding.UTF8)) xml = r.ReadToEnd();
                xml = Regex.Replace(xml, @"</w:p>", "\n");
                xml = Regex.Replace(xml, @"<w:tab/>", "\t");
                xml = Regex.Replace(xml, @"<w:br[^>]*/>", "\n");
                var text = Regex.Replace(xml, "<[^>]+>", "");
                return System.Net.WebUtility.HtmlDecode(Regex.Replace(text, @"\n{3,}", "\n\n")).Trim();
            }
        }
    }
}
