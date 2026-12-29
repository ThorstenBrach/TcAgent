// TcAgent Chat: @ references to elements of the Solution Explorer (TcAgent-internal#619).
//   "@" at the start of the input or after a space (or the @ button) opens a list above the input. While it is open:
//     a click on a node in the Solution Explorer   puts "@Name" into the input and the focus back into the chat
//     typing after the @                           searches the TwinCAT tree by name (PLC, Motion, tasks, C++, I/O devices)
//     ↑↓ choose · Enter or Tab insert · Esc close   the first entry is the node selected in the Solution Explorer now
//   Solution Explorer context menu "Mention in TcAgent Chat" (next to Copy Path) inserts the selected nodes.
// The input shows "@Name"; on Send every @Name still in the text goes to the agent with its raw tree path (TIPC^...), the
// form the tc_* tools take. A click on the node that is already selected fires no selection change in Visual Studio: that
// node is the first entry of the list (Enter).
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using TcAgent;

namespace TcAgentBridge
{
    public sealed partial class ChatControl
    {
        sealed class Mention
        {
            public string Name, Raw;
        }

        const int MaxMentionHits = 40;

        readonly List<Mention> mentions = new List<Mention>();     // the @Names inserted so far and their raw paths
        readonly Border mentionPanel = new Border { BorderThickness = new Thickness(1), Margin = new Thickness(6, 0, 6, 2), VerticalAlignment = VerticalAlignment.Bottom, Visibility = Visibility.Collapsed };
        readonly ListBox mentionList = new ListBox { BorderThickness = new Thickness(0), MaxHeight = 220, Background = Brushes.Transparent, Focusable = false };
        readonly TextBlock mentionHead = new TextBlock { FontSize = 11.5, Margin = new Thickness(8, 5, 8, 3), TextWrapping = TextWrapping.Wrap };
        readonly Button mentionButton = new Button { Content = "@", Padding = new Thickness(6, 1, 6, 1), Margin = new Thickness(0, 0, 4, 0),
                                                     ToolTip = "Reference an element of the Solution Explorer (or type @): click it there, or type to search" };
        int mentionStart = -1;          // where "@…" starts in the input; -1 = closed
        bool mentionInserting;          // our own change of the input: no new search
        List<(string Name, string Raw)> mentionIndex;
        DateTime mentionIndexAt;

        bool MentionsOpen => mentionPanel.Visibility == Visibility.Visible;

        // the pills of the @Names over the input: drawn at the place of the text, a click shows the element (UpdateMentionPills)
        readonly Canvas mentionPills = new Canvas { ClipToBounds = true };

        FrameworkElement BuildMentionPanel()
        {
            mentionPanel.SetResourceReference(BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
            mentionPanel.BorderBrush = AccentBrush;
            var hint = new TextBlock { Text = "↑↓ choose · Enter insert · Esc close", FontSize = 11, Opacity = 0.6, Margin = new Thickness(8, 3, 8, 3) };
            foreach (var t in new[] { hint, mentionHead }) t.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            var all = new StackPanel();
            all.Children.Add(mentionHead); all.Children.Add(Line());
            all.Children.Add(mentionList);
            all.Children.Add(Line()); all.Children.Add(hint);
            mentionPanel.Child = all;
            ScrollViewer.SetHorizontalScrollBarVisibility(mentionList, ScrollBarVisibility.Disabled);
            mentionList.PreviewMouseLeftButtonUp += (s, e) =>
            {
                if ((e.OriginalSource as DependencyObject) is DependencyObject d && ItemsControl.ContainerFromElement(mentionList, d) is ListBoxItem i && i.Tag is string raw)
                { e.Handled = true; InsertMention(raw, false); }
            };
            // flat like Prompts and Attach: a frame only on hover
            mentionButton.Template = TcUnitControl.FlatButton;
            mentionButton.Focusable = false;
            mentionButton.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            mentionButton.Click += (s, e) =>
            {
                if (MentionsOpen) { CloseMentions(); input.Focus(); return; }
                // an @ at the cursor (with a space before it when needed): the list follows the typing from there
                var at = input.CaretIndex;
                var pre = at > 0 && !char.IsWhiteSpace(input.Text[at - 1]) ? " @" : "@";
                input.Text = input.Text.Insert(at, pre);
                input.CaretIndex = at + pre.Length;
                input.Focus();
            };
            input.TextChanged += (s, e) => { if (!mentionInserting) Dispatcher.BeginInvoke(new Action(MentionTextChanged), System.Windows.Threading.DispatcherPriority.Input); };
            // the pills follow the text: after the layout of a change, a new width or scrolling
            void Pills() => Dispatcher.BeginInvoke(new Action(UpdateMentionPills), System.Windows.Threading.DispatcherPriority.Loaded);
            input.TextChanged += (s, e) => Pills();
            input.SizeChanged += (s, e) => Pills();
            input.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((s, e) => Pills()));
            return mentionPanel;
        }

        // "@na" before the cursor (the @ at the start or after a space or a bracket): the list follows the typing; a space ends it
        void MentionTextChanged()
        {
            if (mentionInserting) return;
            var caret = input.CaretIndex;
            var text = input.Text;
            var at = caret - 1;
            while (at >= 0 && text[at] != '@' && !char.IsWhiteSpace(text[at])) at--;
            var ok = at >= 0 && text[at] == '@' && (at == 0 || char.IsWhiteSpace(text[at - 1]) || "([{\"'".IndexOf(text[at - 1]) >= 0);
            if (ok) OpenMentions(at, text.Substring(at + 1, caret - at - 1));
            else if (MentionsOpen) CloseMentions();
        }

        void OpenMentions(int start, string query)
        {
            var first = !MentionsOpen;
            mentionStart = start;
            if (first)
            {
                if (PromptsOpen) ClosePrompts();
                // from now on a click in the Solution Explorer picks the node (BridgePackage.StartExplorerPick, below)
                try { BridgePackage.Instance?.StartExplorerPick(raws => { foreach (var r in raws) InsertMention(r, true); }); }
                catch (Exception ex) { status.Text = "@: the Solution Explorer cannot be watched - " + ex.Message; }
                mentionPanel.Visibility = Visibility.Visible;
            }
            FillMentions(query);
            UpdateMentionHead();
        }

        void CloseMentions()
        {
            mentionPanel.Visibility = Visibility.Collapsed;
            mentionStart = -1;
            try { BridgePackage.Instance?.StopExplorerPick(); } catch { }
        }

        void UpdateMentionHead()
        {
            mentionHead.Inlines.Clear();
            mentionHead.Inlines.Add(new Bold(new Run("Click an element in the Solution Explorer")));
            mentionHead.Inlines.Add(new Run(" - or type its name to search."));
        }

        void FillMentions(string query)
        {
            var keep = (mentionList.SelectedItem as ListBoxItem)?.Tag as string;
            mentionList.Items.Clear();
            var q = (query ?? "").Trim();
            List<string> selected = null;
            try { selected = BridgePackage.ExplorerSelection(); } catch { }
            // the node selected now: first, Enter takes it (a click on it fires no selection change)
            if (q.Length == 0 && selected != null)
                foreach (var raw in selected.Take(5)) mentionList.Items.Add(MentionRow(raw, "selected in the Solution Explorer"));
            if (q.Length > 0)
            {
                var hits = MentionIndex()
                    .Select(x => (x.Name, x.Raw, Rank: Rank(x.Name, q)))
                    .Where(x => x.Rank >= 0)
                    .OrderBy(x => x.Rank).ThenBy(x => x.Raw.Length).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                    .Take(MaxMentionHits).ToList();
                foreach (var h in hits) mentionList.Items.Add(MentionRow(h.Raw, null));
                if (hits.Count == 0)
                    mentionList.Items.Add(new ListBoxItem { Content = new TextBlock { Text = "Nothing in the TwinCAT tree is called like this - click the element in the Solution Explorer.", Opacity = 0.65, TextWrapping = TextWrapping.Wrap }, IsEnabled = false });
            }
            else if (selected == null || selected.Count == 0)
                mentionList.Items.Add(new ListBoxItem { Content = new TextBlock { Text = "Nothing selected in the Solution Explorer.", Opacity = 0.65 }, IsEnabled = false });
            var rows = mentionList.Items.OfType<ListBoxItem>().Where(i => i.Tag is string).ToList();
            mentionList.SelectedItem = rows.FirstOrDefault(i => (string)i.Tag == keep) ?? rows.FirstOrDefault();
            if (mentionList.SelectedItem != null) mentionList.ScrollIntoView(mentionList.SelectedItem);
        }

        // 0 = the name, 1 = starts with the text, 2 = a word in the name starts with it, 3 = contains it, -1 = no hit
        static int Rank(string name, string q)
        {
            if (string.IsNullOrEmpty(name)) return -1;
            if (name.Equals(q, StringComparison.OrdinalIgnoreCase)) return 0;
            if (name.StartsWith(q, StringComparison.OrdinalIgnoreCase)) return 1;
            var i = name.IndexOf(q, StringComparison.OrdinalIgnoreCase);
            if (i < 0) return -1;
            return name[i - 1] == '_' || char.IsUpper(name[i]) && !char.IsUpper(name[i - 1]) ? 2 : 3;
        }

        ListBoxItem MentionRow(string raw, string note)
        {
            var t = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
            t.Inlines.Add(new Bold(new Run(MentionName(raw))));
            var where = TreePaths.Readable(raw, 6);
            t.Inlines.Add(new Run("   " + where) { Foreground = DimBrush });
            if (note != null) t.Inlines.Add(new Run("  · " + note) { Foreground = DimBrush, FontStyle = FontStyles.Italic });
            t.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            return new ListBoxItem { Content = t, Tag = raw, ToolTip = raw, Padding = new Thickness(6, 1, 6, 1) };
        }

        /// <summary>A `name` in an answer that is exactly one element of the TwinCAT tree (FB_Counter, MAIN, PlcTask ...): its raw
        /// path, else null. Instances, types and calls (fbTest, BOOL, TcUnit.RUN()) are no tree elements and stay code.</summary>
        string ElementOf(string code)
        {
            var n = (code ?? "").Trim();
            if (n.Length < 2 || !Regex.IsMatch(n, @"^[A-Za-z_][\w]*$")) return null;
            if (!Dispatcher.CheckAccess()) return null;          // the tree is read on the UI thread only
            List<(string Name, string Raw)> idx;
            try
            {
                if (mentionIndex == null || DateTime.UtcNow - mentionIndexAt > TimeSpan.FromSeconds(60))
                {
                    try { mentionIndex = BridgePackage.TreeIndex(); } catch { mentionIndex = new List<(string, string)>(); }
                    mentionIndexAt = DateTime.UtcNow;
                }
                idx = mentionIndex;
            }
            catch { return null; }
            var hits = idx.Where(x => string.Equals(x.Name, n, StringComparison.OrdinalIgnoreCase)).Select(x => x.Raw).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return hits.Count == 1 ? hits[0] : null;
        }

        /// <summary>A pill for an element named in an answer: click shows it in the Solution Explorer, Ctrl+click opens it.</summary>
        FrameworkElement ElementPill(string name, string raw)
        {
            var b = SegmentButton(name, true);
            if (b.Content is TextBlock t) t.FontFamily = new FontFamily("Consolas");
            b.ToolTip = TreePaths.Readable(raw) + "\nClick: show in the Solution Explorer · Ctrl+click: open in the editor";
            b.Click += (o, e) => Reveal(raw, (Keyboard.Modifiers & ModifierKeys.Control) != 0);
            var cm = new ContextMenu();
            void Item(string header, Action act) { var mi = new MenuItem { Header = header }; mi.Click += (o, e) => act(); cm.Items.Add(mi); }
            Item("Reveal in Solution Explorer", () => Reveal(raw, false));
            Item("Open in the editor", () => Reveal(raw, true));
            Item("Copy name", () => { try { Clipboard.SetText(name); } catch { } });
            Item("Copy raw path (^)", () => CopyPath(raw, false));
            b.ContextMenu = MenuIcons.On(cm);
            return b;
        }

        // the names of the TwinCAT tree, read again after 30 s (the tree changes while one works)
        List<(string Name, string Raw)> MentionIndex()
        {
            if (mentionIndex == null || DateTime.UtcNow - mentionIndexAt > TimeSpan.FromSeconds(30))
            {
                try { mentionIndex = BridgePackage.TreeIndex(); } catch (Exception ex) { mentionIndex = new List<(string, string)>(); status.Text = "@: the TwinCAT tree could not be read - " + ex.Message; }
                mentionIndexAt = DateTime.UtcNow;
            }
            return mentionIndex;
        }

        // Up/Down choose, Enter/Tab insert, Esc closes; true if the key was handled
        bool MentionKey(KeyEventArgs e)
        {
            // Backspace right after a pill / Delete right before it: the whole @Name goes
            if ((e.Key == Key.Back || e.Key == Key.Delete) && Keyboard.Modifiers == ModifierKeys.None && input.SelectionLength == 0)
            {
                var caret = input.CaretIndex;
                foreach (var (start, len, _) in MentionHits(input.Text))
                    if (e.Key == Key.Back ? caret == start + len : caret == start)
                    {
                        input.Text = input.Text.Remove(start, len);
                        input.CaretIndex = start;
                        return true;
                    }
            }
            if (!MentionsOpen) return false;
            if (e.Key == Key.Escape) { CloseMentions(); return true; }
            var rows = mentionList.Items.OfType<ListBoxItem>().Where(i => i.Tag is string).ToList();
            if (rows.Count == 0) return false;
            if (e.Key == Key.Up || e.Key == Key.Down)
            {
                var at = rows.IndexOf(mentionList.SelectedItem as ListBoxItem) + (e.Key == Key.Down ? 1 : -1);
                mentionList.SelectedItem = rows[Math.Max(0, Math.Min(rows.Count - 1, at))];
                mentionList.ScrollIntoView(mentionList.SelectedItem);
                return true;
            }
            if ((e.Key == Key.Enter || e.Key == Key.Tab) && Keyboard.Modifiers == ModifierKeys.None && mentionList.SelectedItem is ListBoxItem li && li.Tag is string raw)
            {
                InsertMention(raw, false);
                return true;
            }
            return false;
        }

        /// <summary>The name an element gets after the @: its own (the last segment of the readable path).</summary>
        static string MentionName(string raw)
        {
            var segs = TreePaths.Split(raw);
            return segs.Count == 0 ? raw : segs[segs.Count - 1].Text;
        }

        // the @Name of a raw path: its name; another element of the same name already mentioned gets its parent in front
        string MentionText(string raw)
        {
            var name = MentionName(raw);
            var same = mentions.FirstOrDefault(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (same == null || same.Raw == raw) return name;
            var segs = TreePaths.Split(raw);
            return segs.Count >= 2 ? segs[segs.Count - 2].Text + "/" + name : name;
        }

        /// <summary>Puts @Name of a raw tree path into the input: in place of the "@…" being typed, else at the cursor.</summary>
        void InsertMention(string raw, bool fromExplorer)
        {
            if (string.IsNullOrEmpty(raw)) return;
            var name = MentionText(raw);
            mentions.RemoveAll(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            mentions.Add(new Mention { Name = name, Raw = raw });
            var token = "@" + name + " ";
            mentionInserting = true;
            try
            {
                var text = input.Text;
                int from, to;
                if (mentionStart >= 0 && mentionStart < text.Length && text[mentionStart] == '@')
                {
                    from = mentionStart;
                    to = from + 1;
                    while (to < text.Length && !char.IsWhiteSpace(text[to])) to++;
                }
                else
                {
                    from = to = Math.Min(input.CaretIndex, text.Length);
                    if (from > 0 && !char.IsWhiteSpace(text[from - 1])) token = " " + token;
                }
                if (to < text.Length && text[to] == ' ') token = token.TrimEnd();
                input.Text = text.Substring(0, from) + token + text.Substring(to);
                input.CaretIndex = from + token.Length + (to < text.Length && text[to] == ' ' ? 1 : 0);
            }
            finally { mentionInserting = false; }
            CloseMentions();
            if (fromExplorer)
            {
                // back into the chat: the person goes on typing; the Solution Explorer keeps its selection
                var caret = input.CaretIndex;
                try { BridgePackage.Instance?.ShowChat(true); } catch { }
                Dispatcher.BeginInvoke(new Action(() => { input.Focus(); Keyboard.Focus(input); input.CaretIndex = Math.Min(caret, input.Text.Length); }),
                                       System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            }
            status.Text = "@" + name + " = " + TreePaths.Readable(raw);
        }

        /// <summary>Context menu "Mention in TcAgent Chat": the selected nodes as @Names at the cursor.</summary>
        internal void MentionNodes(IList<string> raws)
        {
            if (raws == null || raws.Count == 0) return;
            CloseMentions();
            foreach (var r in raws) InsertMention(r, false);
            FocusInput();
        }

        /// <summary>Where the known @Names are in the text: start (at the @), length and the mention.</summary>
        List<(int Start, int Length, Mention M)> MentionHits(string text) => MentionHits(text, mentions);

        static List<(int Start, int Length, Mention M)> MentionHits(string text, IList<Mention> known)
        {
            var hits = new List<(int, int, Mention)>();
            if (string.IsNullOrEmpty(text) || text.IndexOf('@') < 0 || known.Count == 0) return hits;
            // the longest names first: "@Axis1/Reset" before "@Reset"
            foreach (var m in known.OrderByDescending(x => x.Name.Length))
                foreach (Match x in Regex.Matches(text, @"(?<=^|[\s(\[{""'])@" + Regex.Escape(m.Name) + @"(?![\w/])", RegexOptions.IgnoreCase))
                    if (!hits.Any(h => x.Index < h.Item1 + h.Item2 && h.Item1 < x.Index + x.Length)) hits.Add((x.Index, x.Length, m));
            return hits.OrderBy(h => h.Item1).ToList();
        }

        static readonly Brush MentionPillBack = Freeze(new SolidColorBrush(Color.FromArgb(0x30, 0x3A, 0x86, 0xD8)));
        static readonly Brush MentionPillHover = Freeze(new SolidColorBrush(Color.FromArgb(0x58, 0x3A, 0x86, 0xD8)));

        // a rounded pill behind every @Name of the input (per line it covers); click = show in the Solution Explorer,
        // Ctrl+click = open in the editor, right-click = copy / show / open / remove
        void UpdateMentionPills()
        {
            mentionPills.Children.Clear();
            ColourLeftBehind();
            var hits = MentionHits(input.Text);
            if (hits.Count == 0) return;
            foreach (var (start, len, m) in hits)
            {
                // the parts of the name on each line: from the leading edge of its first to the trailing edge of its last character
                var parts = new List<Rect>();
                for (int i = start; i < start + len; i++)
                {
                    Rect a, b;
                    try { a = input.GetRectFromCharacterIndex(i); b = input.GetRectFromCharacterIndex(i, true); } catch { continue; }
                    if (a.IsEmpty || b.IsEmpty) continue;
                    var r = new Rect(new Point(Math.Min(a.Left, b.Left), a.Top), new Point(Math.Max(a.Left, b.Left), a.Bottom));
                    var last = parts.Count - 1;
                    if (last >= 0 && Math.Abs(parts[last].Top - r.Top) < 1) parts[last] = Rect.Union(parts[last], r);
                    else parts.Add(r);
                }
                foreach (var r in parts)
                {
                    var pill = new Border
                    {
                        Width = r.Width + 6, Height = Math.Max(1, r.Height), CornerRadius = new CornerRadius(Math.Min(9, r.Height / 2)),
                        Background = MentionPillBack, Cursor = Cursors.Hand,
                        ToolTip = "@" + m.Name + "  ·  " + TreePaths.Readable(m.Raw) + "\nClick: show in the Solution Explorer · Ctrl+click: open · right-click: more"
                    };
                    Canvas.SetLeft(pill, r.Left - 3); Canvas.SetTop(pill, r.Top);
                    var raw = m.Raw;
                    var s0 = start; var l0 = len;
                    pill.MouseEnter += (o, e) => pill.Background = MentionPillHover;
                    pill.MouseLeave += (o, e) => pill.Background = MentionPillBack;
                    pill.MouseLeftButtonDown += (o, e) => { e.Handled = true; Reveal(raw, (Keyboard.Modifiers & ModifierKeys.Control) != 0); };
                    var cm = new ContextMenu();
                    void Item(string header, Action act) { var mi = new MenuItem { Header = header }; mi.Click += (o, e) => act(); cm.Items.Add(mi); }
                    Item("Reveal in Solution Explorer", () => Reveal(raw, false));
                    Item("Open in the editor", () => Reveal(raw, true));
                    Item("Copy raw path (^)", () => CopyPath(raw, false));
                    cm.Items.Add(new Separator());
                    Item("Remove from the question", () =>
                    {
                        if (s0 + l0 <= input.Text.Length) { input.Text = input.Text.Remove(s0, l0); input.CaretIndex = s0; }
                        FocusInputAt(Math.Min(s0, input.Text.Length));
                    });
                    pill.ContextMenu = MenuIcons.On(cm);
                    mentionPills.Children.Add(pill);
                }
            }
        }

        static readonly Regex MentionCtxRx = new Regex(@"^- @(?<n>.+?) = (?<r>TI[A-Z]{2}\^.+?)\s*$", RegexOptions.Multiline);

        /// <summary>The question of a bubble with its @Names as pills (click shows, Ctrl+click opens); null without @Names. The paths
        /// come from the context sent with it, else from the names inserted in this window.</summary>
        FrameworkElement MentionBubbleText(string text, string ctx)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf('@') < 0) return null;
            var known = new List<Mention>();
            if (ctx != null) foreach (Match x in MentionCtxRx.Matches(ctx)) known.Add(new Mention { Name = x.Groups["n"].Value, Raw = x.Groups["r"].Value });
            foreach (var m in mentions) if (!known.Any(k => k.Name.Equals(m.Name, StringComparison.OrdinalIgnoreCase))) known.Add(m);
            var hits = MentionHits(text, known);
            if (hits.Count == 0) return null;
            var tb = new TextBlock { TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Segoe UI"), FontSize = 13 };
            var at = 0;
            foreach (var (start, len, m) in hits)
            {
                if (start > at) tb.Inlines.Add(new Run(text.Substring(at, start - at)));
                var raw = m.Raw;
                var b = BubblePill("@" + m.Name);
                b.ToolTip = TreePaths.Readable(raw) + "\nClick: show in the Solution Explorer · Ctrl+click: open in the editor";
                b.Click += (o, e) => Reveal(raw, (Keyboard.Modifiers & ModifierKeys.Control) != 0);
                var cm = new ContextMenu();
                void Item(string header, Action act) { var mi = new MenuItem { Header = header }; mi.Click += (o, e) => act(); cm.Items.Add(mi); }
                Item("Reveal in Solution Explorer", () => Reveal(raw, false));
                Item("Open in the editor", () => Reveal(raw, true));
                Item("Copy raw path (^)", () => CopyPath(raw, false));
                b.ContextMenu = MenuIcons.On(cm);
                tb.Inlines.Add(new InlineUIContainer(b) { BaselineAlignment = BaselineAlignment.Center });
                at = start + len;
            }
            if (at < text.Length) tb.Inlines.Add(new Run(text.Substring(at)));
            // the text can still be copied as a whole
            var copy = new ContextMenu();
            var ci = new MenuItem { Header = "Copy text" };
            ci.Click += (o, e) => { try { Clipboard.SetText(text); } catch { } };
            copy.Items.Add(ci);
            tb.ContextMenu = MenuIcons.On(copy);
            return tb;
        }

        // a pill on the blue question bubble: the window background (white / dark) with the link colour, so it stands out
        // from the bubble in the light and the dark theme; underlined under the mouse and with the keyboard focus
        static Button BubblePill(string text)
        {
            var t = new TextBlock { Text = text, FontWeight = FontWeights.SemiBold, FontSize = 12 };
            var b = new Button
            {
                Content = t, Template = PillTemplate(), Padding = new Thickness(7, 0, 7, 1), Margin = new Thickness(1, 1, 1, 1),
                BorderThickness = new Thickness(0), Cursor = Cursors.Hand, Focusable = true, VerticalAlignment = VerticalAlignment.Center
            };
            b.SetResourceReference(BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
            b.SetResourceReference(ForegroundProperty, EnvironmentColors.ControlLinkTextBrushKey);
            void Line(bool on) => t.TextDecorations = on ? TextDecorations.Underline : null;
            b.MouseEnter += (s, e) => Line(true);
            b.MouseLeave += (s, e) => Line(b.IsKeyboardFocused);
            b.GotKeyboardFocus += (s, e) => Line(true);
            b.LostKeyboardFocus += (s, e) => Line(b.IsMouseOver);
            AutomationName(b, text);
            return b;
        }

        /// <summary>The @Names in the text and their raw paths, for the agent; null if there are none.</summary>
        string MentionPrompt(string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf('@') < 0 || mentions.Count == 0) return null;
            var used = MentionHits(text).Select(h => h.M).Distinct().ToList();
            if (used.Count == 0) return null;
            var sb = new StringBuilder("Elements the user referenced with @ in the request (TwinCAT tree paths - pass the raw path to the tc_* tools):");
            foreach (var m in used) sb.Append("\n- @").Append(m.Name).Append(" = ").Append(m.Raw);
            return sb.ToString();
        }
    }

    public sealed partial class BridgePackage
    {
        const int CmdMention = 0x011F;     // Solution Explorer context menu "Mention in TcAgent Chat" (#619)

        void AddMentionCommand(OleMenuCommandService mcs)
        {
            mcs.AddCommand(new OleMenuCommand((s, e) =>
            {
                try
                {
                    var raws = ExplorerSelection();
                    if (raws.Count == 0) { SetStatus("TcAgent: no tree path for this node."); return; }
                    ShowChat(true);
                    ChatControl.Instance?.MentionNodes(raws);
                }
                catch (Exception ex) { Log("Mention: " + ex); SetStatus("TcAgent: the element could not be put into the chat - " + Inner(ex)); }
            }, new System.ComponentModel.Design.CommandID(CommandSet, CmdMention)));
        }

        /// <summary>The raw tree paths of the nodes selected in the Solution Explorer (UI thread).</summary>
        internal static List<string> ExplorerSelection()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            return SelectedPaths().Select(x => x.Path).Where(p => p != null).Distinct().ToList();
        }

        // ------------------------------------------------------------------ pick mode: the next selection in the Solution Explorer
        sealed class PickSink : IVsSelectionEvents
        {
            readonly BridgePackage owner;
            public PickSink(BridgePackage o) { owner = o; }
            public int OnSelectionChanged(IVsHierarchy pHierOld, uint itemidOld, IVsMultiItemSelect pMISOld, ISelectionContainer pSCOld,
                                          IVsHierarchy pHierNew, uint itemidNew, IVsMultiItemSelect pMISNew, ISelectionContainer pSCNew)
            { owner.PickSelectionChanged(); return 0; }
            public int OnElementValueChanged(uint elementid, object varValueOld, object varValueNew) => 0;
            public int OnCmdUIContextChanged(uint dwCmdUICookie, int fActive) => 0;
        }

        PickSink pickSink;
        uint pickCookie;
        Action<List<string>> pickHandler;
        HashSet<string> pickBefore;        // the selection when the pick began: selecting the Solution Explorer alone does not pick it

        /// <summary>From now on the next selection of a node in the Solution Explorer goes to the handler (once), until StopExplorerPick.</summary>
        internal void StartExplorerPick(Action<List<string>> handler)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            pickHandler = handler;
            HookPickClick();
            try { pickBefore = new HashSet<string>(ExplorerSelection()); } catch { pickBefore = new HashSet<string>(); }
            if (pickCookie != 0) return;
            var mon = (IVsMonitorSelection)GetService(typeof(SVsShellMonitorSelection)) ?? throw new Exception("SVsShellMonitorSelection not available");
            pickSink = pickSink ?? new PickSink(this);
            Microsoft.VisualStudio.ErrorHandler.ThrowOnFailure(mon.AdviseSelectionEvents(pickSink, out pickCookie));
        }

        internal void StopExplorerPick()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            pickHandler = null; pickBefore = null;
            if (pickCookie == 0) return;
            try { ((IVsMonitorSelection)GetService(typeof(SVsShellMonitorSelection)))?.UnadviseSelectionEvents(pickCookie); } catch (Exception ex) { Log("Mention: unadvise " + ex.Message); }
            pickCookie = 0;
        }

        // a click on the node that is already selected changes no selection: a class handler sees the mouse-up of every WPF
        // element of the IDE; on an item of the Solution Explorer's tree (not its expander, scroll bar or search box) the
        // selection after the click is taken, changed or not
        static bool pickClickHooked;
        static MouseButtonEventArgs pickClickSeen;
        bool pickClickLogged;

        void HookPickClick()
        {
            if (pickClickHooked) return;
            pickClickHooked = true;
            EventManager.RegisterClassHandler(typeof(UIElement), UIElement.PreviewMouseLeftButtonUpEvent,
                new MouseButtonEventHandler((s, e) => { if (!ReferenceEquals(e, pickClickSeen)) { pickClickSeen = e; Instance?.PickClick(e); } }), true);
        }

        void PickClick(MouseButtonEventArgs e)
        {
            if (pickHandler == null) return;
            try
            {
                var chain = new List<string>();
                bool item = false;
                for (var d = e.OriginalSource as DependencyObject; d != null && chain.Count < 60; )
                {
                    if (d is System.Windows.Controls.Primitives.ToggleButton || d is System.Windows.Controls.Primitives.ScrollBar || d is System.Windows.Controls.Primitives.TextBoxBase) return;
                    var n = d.GetType().Name;
                    chain.Add(n);
                    if (d is TreeViewItem || d is ListBoxItem || n.IndexOf("TreeViewItem", StringComparison.Ordinal) >= 0) { item = true; break; }
                    d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
                }
                if (!pickClickLogged) { pickClickLogged = true; Log("Mention click: " + (item ? "item" : "no item") + " - " + string.Join(" < ", chain.Take(12))); }
                if (!item) return;
                ThreadHelper.JoinableTaskFactory.RunAsync(async () =>
                {
                    await System.Threading.Tasks.Task.Delay(120);       // the Solution Explorer has taken the click
                    await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                    var h = pickHandler;
                    if (h == null) return;                                 // the selection change took it already
                    var dte = GetGlobalService(typeof(EnvDTE.DTE)) as EnvDTE80.DTE2;
                    if (!string.Equals(dte?.ActiveWindow?.ObjectKind, EnvDTE.Constants.vsWindowKindSolutionExplorer, StringComparison.OrdinalIgnoreCase)) return;
                    var now = ExplorerSelection();
                    if (now.Count == 0) return;
                    pickHandler = null;
                    try { h(now); } catch (Exception ex) { Log("Mention: " + ex); }
                });
            }
            catch (Exception ex) { Log("Mention: click " + ex.Message); }
        }

        void PickSelectionChanged()
        {
            if (pickHandler == null) return;
            try
            {
                // only a selection in the Solution Explorer itself (not the editor, not the chat)
                var dte = GetGlobalService(typeof(EnvDTE.DTE)) as EnvDTE80.DTE2;
                var kind = dte?.ActiveWindow?.ObjectKind;
                if (!string.Equals(kind, EnvDTE.Constants.vsWindowKindSolutionExplorer, StringComparison.OrdinalIgnoreCase)) return;
                var now = ExplorerSelection();
                if (now.Count == 0 || pickBefore != null && pickBefore.SetEquals(now)) return;
                var h = pickHandler;
                pickHandler = null;
                // after the click is done (the Solution Explorer still handles its mouse-up)
                ThreadHelper.JoinableTaskFactory.RunAsync(async () =>
                {
                    await System.Threading.Tasks.Task.Delay(150);
                    await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                    try { h(now); } catch (Exception ex) { Log("Mention: " + ex); }
                });
            }
            catch (Exception ex) { Log("Mention: selection " + ex.Message); }
        }

        // ------------------------------------------------------------------ the names of the TwinCAT tree for the search after @
        const int MaxTreeNodes = 6000;

        /// <summary>Name and raw path of the nodes of the TwinCAT projects of the solution: PLC, Motion, tasks, TcCOM, C++ and the
        /// I/O devices down to their terminals (not their variables). At most MaxTreeNodes, at most 1.5 s.</summary>
        internal static List<(string Name, string Raw)> TreeIndex()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var list = new List<(string, string)>();
            var dte = GetGlobalService(typeof(EnvDTE.DTE)) as EnvDTE80.DTE2;
            if (dte?.Solution?.Projects == null) return list;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            foreach (EnvDTE.Project p in dte.Solution.Projects)
            {
                foreach (var (root, depth) in new[] { ("TIPC", 12), ("TINC", 4), ("TIRT", 2), ("TIRC", 3), ("TICC", 4), ("TIID", 3) })
                {
                    var item = TreeItem(p, root);
                    if (item != null) Walk(item, depth);
                    if (list.Count >= MaxTreeNodes || sw.ElapsedMilliseconds > 1500) return list;
                }
            }
            return list;

            void Walk(object item, int depth)
            {
                if (depth <= 0 || list.Count >= MaxTreeNodes || sw.ElapsedMilliseconds > 1500) return;
                if (!(item is System.Collections.IEnumerable children)) return;
                foreach (var c in children)
                {
                    string name = null, raw = null;
                    try { name = Com(c, "Name", BindingFlags.GetProperty) as string; raw = Com(c, "PathName", BindingFlags.GetProperty) as string; } catch { }
                    if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(raw)) continue;
                    list.Add((name, raw));
                    Walk(c, depth - 1);
                    if (list.Count >= MaxTreeNodes) return;
                }
            }
        }
    }
}
