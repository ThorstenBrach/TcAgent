// TcAgent Chat - the bar with the conversations at the left edge (TcAgent-internal#570):
//  * open: New chat, a search, the saved conversations of the solution grouped by their last use, each with its name (or the
//    first question), the fill of its context window, tokens and cost. A click goes on with a conversation, double-click / F2 renames it, Del deletes it;
//  * collapsed: a narrow strip with open, New chat and search, so New chat is always there (its button in the top bar is gone);
//  * a chat narrower than NarrowBelow always has the strip; there the bar opens over the chat and closes after a choice.
// Kept in chat-backends.json: "sidebar" (open / collapsed) and "sidebarWidth". The files are read in the background, unchanged
// ones only once (ChatHistory.OverviewCache).
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Task = System.Threading.Tasks.Task;   // the VS 15 shell (XAE Shell) also has Microsoft.VisualStudio.Shell.Task
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.VisualStudio.PlatformUI;
using TcAgent;

namespace TcAgentBridge
{
    public sealed partial class ChatControl
    {
        const double NarrowBelow = 560, SidebarMin = 180, SidebarMax = 420, SidebarDefault = 250;
        const string NewChatTip = "Starts a new conversation. This one stays saved.";

        bool sidebarOpen = true, sidebarOver;       // the wish of the user in a wide chat; opened over a narrow chat
        double sidebarWidth = SidebarDefault;
        Grid sidebarGrid;
        ColumnDefinition sidebarColumn;
        GridSplitter sidebarSplit;
        FrameworkElement sidebarRail;
        Border sidebarPanel;
        readonly TextBox sidebarSearch = new TextBox { Padding = new Thickness(26, 4, 4, 4), ToolTip = "Search in the names and questions (Esc clears)" };
        readonly ListBox sidebarList = new ListBox { BorderThickness = new Thickness(0), Background = Brushes.Transparent };
        readonly TextBlock sidebarHint = new TextBlock { TextWrapping = TextWrapping.Wrap, Opacity = 0.7, Margin = new Thickness(12, 10, 12, 0), Visibility = Visibility.Collapsed };
        readonly TextBlock sidebarCount = new TextBlock { FontSize = 11, Opacity = 0.7 }, sidebarSum = new TextBlock { FontSize = 11, Opacity = 0.7 };

        readonly ChatHistory.OverviewCache overviews = new ChatHistory.OverviewCache();
        List<ChatHistory.Overview> conversations = new List<ChatHistory.Overview>();
        string shownFile;                           // the conversation in the chat, also one that is only handed over (convFile is null then)
        string sidebarDrawn;                        // what the list shows, to leave it alone when nothing changed
        int sidebarRun;
        TextBox sidebarEdit;                        // the name being changed: the list is not drawn again meanwhile
        bool sidebarStale;
        ListBoxItem sidebarPressed;                 // a click begins and ends on the same entry

        string ActiveFile => convFile ?? shownFile;
        static bool SameFile(string a, string b) => a != null && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        // ------------------------------------------------------------------ layout
        /// <summary>The chat with the bar on its left.</summary>
        FrameworkElement WithSidebar(FrameworkElement chat)
        {
            emptyState.IsVisibleChanged += (s, e) => MarkActive();       // a new chat, or the first question of one
            sidebarGrid = new Grid();
            sidebarColumn = new ColumnDefinition { Width = GridLength.Auto };
            sidebarGrid.ColumnDefinitions.Add(sidebarColumn);
            sidebarGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            sidebarGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var rail = new StackPanel { Width = 34, Margin = new Thickness(0, 6, 0, 0) };
            rail.Children.Add(SideButton(ChatIcons.Panel, "Show the conversations", "Conversations\nThe saved conversations of this solution", ToggleSidebar));
            rail.Children.Add(SideButton(ChatIcons.Compose, "New chat", "New chat\n" + NewChatTip, NewChat));
            rail.Children.Add(SideButton(ChatIcons.Search, "Search the conversations", "Search the conversations", () => { if (sidebarPanel.Visibility != Visibility.Visible) ToggleSidebar(); FocusLater(sidebarSearch); }));
            sidebarRail = SideFrame(rail);

            sidebarPanel = SideFrame(BuildSidebar());
            sidebarSplit = new GridSplitter
            {
                Width = 6, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Stretch, Focusable = false,
                ResizeDirection = GridResizeDirection.Columns, ResizeBehavior = GridResizeBehavior.PreviousAndNext, ShowsPreview = false, Cursor = Cursors.SizeWE,
                ToolTip = "Drag to make the bar wider or narrower · double-click: its own width again",
                Template = (ControlTemplate)XamlReader.Parse(
                    "<ControlTemplate TargetType='GridSplitter' xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>" +
                    "<Border Background='Transparent'><Border x:Name='g' Width='3' Height='36' CornerRadius='1.5' Background='#C0808080' Opacity='0.4'/></Border>" +
                    "<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='g' Property='Opacity' Value='1'/></Trigger>" +
                    "<Trigger Property='IsDragging' Value='True'><Setter TargetName='g' Property='Opacity' Value='1'/></Trigger></ControlTemplate.Triggers></ControlTemplate>")
            };
            sidebarSplit.DragCompleted += (s, e) => { sidebarWidth = Math.Round(sidebarColumn.ActualWidth); SaveSidebar(); };
            sidebarSplit.MouseDoubleClick += (s, e) => { sidebarWidth = SidebarDefault; ApplySidebar(); SaveSidebar(); e.Handled = true; };

            Grid.SetColumn(sidebarSplit, 1); Grid.SetColumn(chat, 2);
            sidebarGrid.Children.Add(sidebarRail); sidebarGrid.Children.Add(sidebarSplit); sidebarGrid.Children.Add(chat); sidebarGrid.Children.Add(sidebarPanel);
            Panel.SetZIndex(sidebarPanel, 5);
            sidebarGrid.SizeChanged += (s, e) => { if (e.WidthChanged) ApplySidebar(); };
            // opened over a narrow chat: a click beside it closes it
            sidebarGrid.PreviewMouseDown += (s, e) => { if (sidebarOver && !sidebarPanel.IsMouseOver) { sidebarOver = false; ApplySidebar(); } };
            ApplySidebar();
            return sidebarGrid;
        }

        // a slightly darker or lighter field on the colour of the window, opaque (it can lie over the chat)
        static Border SideFrame(FrameworkElement child)
        {
            var tint = new Border { Background = new SolidColorBrush(Color.FromArgb(0x16, 0x80, 0x80, 0x80)), BorderThickness = new Thickness(0, 0, 1, 0), Child = child };
            tint.SetResourceReference(Border.BorderBrushProperty, EnvironmentColors.ToolWindowBorderBrushKey);
            var back = new Border { Child = tint };
            back.SetResourceReference(Border.BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
            return back;
        }

        static Button SideButton(string icon, string name, string tip, Action act)
        {
            var b = new Button { Template = TcUnitControl.FlatButton, Content = ChatIcons.Icon(icon, 18), Padding = new Thickness(5, 4, 5, 4), Margin = new Thickness(2, 0, 2, 4), ToolTip = tip };
            b.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            System.Windows.Automation.AutomationProperties.SetName(b, name);
            b.Click += (s, e) => act();
            return b;
        }

        void ApplySidebar()
        {
            if (sidebarGrid == null) return;
            var width = sidebarGrid.ActualWidth;
            var narrow = width < NarrowBelow;           // also before the first layout: the strip
            if (!narrow) sidebarOver = false;
            var docked = sidebarOpen && !narrow;
            sidebarRail.Visibility = docked ? Visibility.Collapsed : Visibility.Visible;
            sidebarSplit.Visibility = docked ? Visibility.Visible : Visibility.Collapsed;
            sidebarPanel.Visibility = docked || sidebarOver ? Visibility.Visible : Visibility.Collapsed;
            sidebarColumn.MinWidth = docked ? SidebarMin : 0;
            sidebarColumn.MaxWidth = docked ? Math.Min(SidebarMax, width - 300) : double.PositiveInfinity;
            sidebarColumn.Width = docked ? new GridLength(sidebarWidth) : GridLength.Auto;
            Grid.SetColumnSpan(sidebarPanel, docked ? 1 : 3);
            sidebarPanel.HorizontalAlignment = docked ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
            sidebarPanel.Width = docked ? double.NaN : Math.Max(0, Math.Min(sidebarWidth, width - 24));
        }

        void ToggleSidebar()
        {
            if (sidebarGrid.ActualWidth < NarrowBelow) sidebarOver = !sidebarOver;
            else { sidebarOpen = !sidebarOpen; SaveSidebar(); }
            ApplySidebar();
            if (sidebarPanel.Visibility == Visibility.Visible) RefreshSidebar();       // another IDE may have written conversations
        }

        void CloseOverlay()
        {
            if (!sidebarOver) return;
            sidebarOver = false; ApplySidebar(); FocusInput();
        }

        void FocusLater(UIElement e) => Dispatcher.BeginInvoke(new Action(() => { e.Focus(); Keyboard.Focus(e); }), DispatcherPriority.Input);

        void ReadSidebar(Dictionary<string, object> js)
        {
            sidebarOpen = !(js.TryGetValue("sidebar", out var o) && o as string == "collapsed");
            sidebarWidth = SidebarDefault;
            try { if (js.TryGetValue("sidebarWidth", out var w) && w != null) sidebarWidth = Math.Max(SidebarMin, Math.Min(SidebarMax, Convert.ToDouble(w, CultureInfo.InvariantCulture))); } catch { }
            ApplySidebar();
        }

        void SaveSidebar()
        {
            try
            {
                if (!File.Exists(SettingsFile)) return;            // setup-clients.ps1 writes the full template later
                var ser = new JavaScriptSerializer();
                var js = ser.Deserialize<Dictionary<string, object>>(File.ReadAllText(SettingsFile));
                js["sidebar"] = sidebarOpen ? "open" : "collapsed";
                js["sidebarWidth"] = (int)sidebarWidth;
                File.WriteAllText(SettingsFile, Indent(ser.Serialize(js)), new UTF8Encoding(false));
                settingsStamp = File.GetLastWriteTimeUtc(SettingsFile);     // our own change - nothing to reload
            }
            catch (Exception ex) { status.Text = "Could not remember the conversation bar: " + ex.Message; }
        }

        // ------------------------------------------------------------------ the open bar
        FrameworkElement BuildSidebar()
        {
            var head = new DockPanel { Margin = new Thickness(10, 6, 2, 2) };
            var close = SideButton(ChatIcons.Panel, "Collapse the conversations", "Collapse the bar", ToggleSidebar);
            DockPanel.SetDock(close, Dock.Right); head.Children.Add(close);
            head.Children.Add(Themed(new TextBlock { Text = "Conversations", FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }));

            var label = new StackPanel { Orientation = Orientation.Horizontal };
            label.Children.Add(ChatIcons.Icon(ChatIcons.Compose));
            label.Children.Add(new TextBlock { Text = "New chat", Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            var fresh = new Button { Template = TcUnitControl.FlatButton, Content = label, Padding = new Thickness(7, 4, 7, 4), ToolTip = NewChatTip };
            // the flat template centres its content; this button is as wide as the bar, so its text begins on the left
            fresh.ApplyTemplate();
            if (VisualTreeHelper.GetChildrenCount(fresh) > 0 && VisualTreeHelper.GetChild(fresh, 0) is Border inner && inner.Child is FrameworkElement text) text.HorizontalAlignment = HorizontalAlignment.Left;
            System.Windows.Automation.AutomationProperties.SetName(fresh, "New chat");
            fresh.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            fresh.Click += (s, e) => NewChat();
            var freshFrame = new Border { Child = fresh, CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(1), Margin = new Thickness(8, 2, 8, 6) };
            freshFrame.SetResourceReference(Border.BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
            freshFrame.SetResourceReference(Border.BorderBrushProperty, EnvironmentColors.ToolWindowBorderBrushKey);

            // Search with the magnifier and its hint inside; the border shows the focus
            sidebarSearch.Template = (ControlTemplate)XamlReader.Parse(
                "<ControlTemplate TargetType='TextBox' xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>" +
                "<Border Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='5' SnapsToDevicePixels='True'>" +
                "<ScrollViewer x:Name='PART_ContentHost' Margin='{TemplateBinding Padding}' Focusable='False' VerticalAlignment='Center'/></Border></ControlTemplate>");
            sidebarSearch.IsKeyboardFocusedChanged += (s, e) =>
                sidebarSearch.SetResourceReference(BorderBrushProperty, sidebarSearch.IsKeyboardFocused ? EnvironmentColors.SystemHighlightBrushKey : EnvironmentColors.ToolWindowBorderBrushKey);
            sidebarSearch.SetResourceReference(BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
            sidebarSearch.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            sidebarSearch.SetResourceReference(TextBox.CaretBrushProperty, EnvironmentColors.ToolWindowTextBrushKey);
            sidebarSearch.SetResourceReference(BorderBrushProperty, EnvironmentColors.ToolWindowBorderBrushKey);
            System.Windows.Automation.AutomationProperties.SetName(sidebarSearch, "Search the conversations");
            var hint = Themed(new TextBlock { Text = "Search", Opacity = 0.55, Margin = new Thickness(29, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false });
            var lens = ChatIcons.Icon(ChatIcons.Search, 14);
            lens.Opacity = 0.7; lens.Margin = new Thickness(9, 0, 0, 0); lens.HorizontalAlignment = HorizontalAlignment.Left; lens.IsHitTestVisible = false;
            sidebarSearch.TextChanged += (s, e) => { hint.Visibility = sidebarSearch.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; FillSidebar(); };
            var search = new Grid { Margin = new Thickness(8, 0, 8, 4) };
            search.Children.Add(sidebarSearch); search.Children.Add(hint); search.Children.Add(lens);

            var foot = new DockPanel { Margin = new Thickness(12, 4, 10, 6) };
            DockPanel.SetDock(sidebarSum, Dock.Right);
            foot.Children.Add(Themed(sidebarSum)); foot.Children.Add(Themed(sidebarCount));

            var item = new Style(typeof(ListBoxItem));
            item.Setters.Add(new Setter(HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
            item.Setters.Add(new Setter(PaddingProperty, new Thickness(10, 4, 2, 5)));
            item.Setters.Add(new Setter(ForegroundProperty, new DynamicResourceExtension(EnvironmentColors.ToolWindowTextBrushKey)));
            // the open conversation as in the other lists of TcAgent: rounded, with the bar in the accent color at its left (TaStyle.cs, #686)
            if (TaStyle.Named(typeof(ListBoxItem)) is Style look)
            {
                item.BasedOn = look;
                TaStyle.Tint(sidebarList);
                // the look makes the whole entry bold; here only its name is (MarkActive)
                var selected = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true };
                selected.Setters.Add(new Setter(FontWeightProperty, FontWeights.Normal));
                item.Triggers.Add(selected);
            }
            else TcUnitControl.ThemedSelection(item, false);
            sidebarList.ItemContainerStyle = item;
            sidebarList.Margin = new Thickness(4, 0, 0, 0);
            ScrollViewer.SetHorizontalScrollBarVisibility(sidebarList, ScrollBarVisibility.Disabled);
            System.Windows.Automation.AutomationProperties.SetName(sidebarList, "Conversations");
            sidebarList.PreviewKeyDown += (s, e) =>
            {
                if (sidebarEdit != null || !(KeyEntry() is ChatHistory.Overview o)) return;
                if (e.Key == Key.Enter) { e.Handled = true; OpenFromSidebar(o); }
                else if (e.Key == Key.F2) { e.Handled = true; RenameInSidebar(o); }
                else if (e.Key == Key.Delete) { e.Handled = true; DeleteConversation(o.File, o.Started, o.Title); }
            };

            var p = new DockPanel();
            foreach (var x in new FrameworkElement[] { head, freshFrame, search }) { DockPanel.SetDock(x, Dock.Top); p.Children.Add(x); }
            DockPanel.SetDock(foot, Dock.Bottom); p.Children.Add(foot);
            DockPanel.SetDock(sidebarHint, Dock.Top); p.Children.Add(Themed(sidebarHint));
            p.Children.Add(sidebarList);
            p.KeyDown += (s, e) =>
            {
                if (e.Key != Key.Escape) return;
                if (sidebarSearch.IsKeyboardFocused && sidebarSearch.Text.Length > 0) sidebarSearch.Clear();
                else if (sidebarOver) CloseOverlay();
                else FocusInput();
                e.Handled = true;
            };
            return p;
        }

        static TextBlock Themed(TextBlock t) { t.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey); return t; }

        /// <summary>Reads the conversations of the solution in the background, after the events still to be written. Any thread.</summary>
        void RefreshSidebar()
        {
            if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(RefreshSidebar)); return; }
            if (sidebarGrid == null) return;
            string dir;
            try { dir = SolutionDir(); } catch { return; }
            var run = ++sidebarRun;
            Task before;
            lock (writesLock) before = writes;
            before.ContinueWith(_ =>
            {
                List<ChatHistory.Overview> list = null; string error = null;
                try { list = overviews.Read(dir); } catch (Exception ex) { error = ex.Message; }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (run != sidebarRun) return;      // a newer one is on its way
                    if (list == null) { status.Text = "Conversations: " + error; return; }
                    conversations = list;
                    FillSidebar();
                }));
            }, TaskScheduler.Default);
        }

        void FillSidebar()
        {
            if (sidebarEdit != null) { sidebarStale = true; return; }
            sidebarStale = false;
            var words = sidebarSearch.Text.ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var shown = conversations.Where(o => words.All(o.Text.Contains)).ToList();
            var now = DateTime.Now;
            string When(ChatHistory.Overview o) => o.Last.Date >= now.Date.AddDays(-1) ? o.Last.ToString("HH:mm") : o.Last.Year == now.Year ? o.Last.ToString("dd.MM.") : o.Last.ToString("dd.MM.yyyy");
            var drawn = string.Join("\n", shown.Select(o => string.Join("|", o.File, o.Title, o.Questions, ChatHistory.LastUse(o.Last, now), When(o), FillText(o.Fill), UsageStats.Summary(o.Sum))));
            if (drawn != sidebarDrawn)
            {
                sidebarDrawn = drawn;
                var focus = sidebarList.IsKeyboardFocusWithin ? KeyEntry()?.File : null;
                var scroll = Child<ScrollViewer>(sidebarList);
                var offset = scroll?.VerticalOffset ?? 0;
                sidebarList.Items.Clear(); sidebarRings.Clear();
                string group = null;
                foreach (var o in shown)
                {
                    var g = ChatHistory.LastUse(o.Last, now);
                    if (g != group)
                    {
                        group = g;
                        sidebarList.Items.Add(new ListBoxItem { Content = new TextBlock { Text = g, FontSize = 11, Opacity = 0.7 }, IsEnabled = false, Focusable = false, Padding = new Thickness(6, 8, 0, 2) });
                    }
                    sidebarList.Items.Add(SidebarItem(o, When(o)));
                }
                if (offset > 0 || focus != null) sidebarList.UpdateLayout();
                if (offset > 0) scroll.ScrollToVerticalOffset(offset);
                if (focus != null) sidebarList.Items.OfType<ListBoxItem>().FirstOrDefault(i => SameFile((i.Tag as ChatHistory.Overview)?.File, focus))?.Focus();
            }
            sidebarHint.Text = !saveHistory ? "The chat history is switched off (chat-backends.json: saveHistory)."
                             : conversations.Count == 0 ? "No conversation yet. Your first question starts one." : "No conversation matches the search.";
            sidebarHint.Visibility = shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            var sum = new UsageStats.Row();
            foreach (var u in shown.SelectMany(o => o.Sum.Items)) sum.Add(u);
            sidebarCount.Text = shown.Count == conversations.Count ? $"All {shown.Count}" : $"{shown.Count} of {conversations.Count}";
            sidebarSum.Text = UsageStats.Summary(sum);
            MarkActive();
        }

        static T Child<T>(DependencyObject d) where T : DependencyObject
        {
            for (int i = 0, n = VisualTreeHelper.GetChildrenCount(d); i < n; i++)
            {
                var c = VisualTreeHelper.GetChild(d, i);
                if ((c as T ?? Child<T>(c)) is T found) return found;
            }
            return null;
        }

        // line 1: the name, line 2: when, and at the right end tokens and cost; ⋯ (on hover) has the actions
        ListBoxItem SidebarItem(ChatHistory.Overview o, string when)
        {
            var name = new TextBlock { Text = o.Title, TextTrimming = TextTrimming.CharacterEllipsis };
            var names = new StackPanel();
            names.Children.Add(name);
            // time and ring always whole; the sum takes the rest: in a narrow bar without the word "tokens"
            var wide = UsageStats.Summary(o.Sum); var small = wide.Replace(" tokens", "");
            var sum = new TextBlock { Text = wide, FontSize = 11, Opacity = 0.7, Margin = new Thickness(8, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Right, TextTrimming = TextTrimming.CharacterEllipsis };
            var line = new Grid { Margin = new Thickness(0, 0, 6, 0) };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); line.ColumnDefinitions.Add(new ColumnDefinition());
            line.SizeChanged += (s, e) => { if (e.WidthChanged) sum.Text = e.NewSize.Width < 205 ? small : wide; };
            Grid.SetColumn(sum, 2); line.Children.Add(sum);
            var time = new TextBlock { Text = when, FontSize = 11, Opacity = 0.7 };
            line.Children.Add(time);
            var ring = new FillRing { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(8, 0, 0, 0) };
            Grid.SetColumn(ring, 1);
            ring.Show(o.Fill);
            line.Children.Add(ring);
            var more = new Button { Template = TcUnitControl.FlatButton, Content = "⋯", Padding = new Thickness(4, 0, 4, 2), VerticalAlignment = VerticalAlignment.Top, Focusable = false, Opacity = 0, ToolTip = "Actions for this conversation" };
            more.SetBinding(ForegroundProperty, new System.Windows.Data.Binding("Foreground") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(ListBoxItem), 1) });
            System.Windows.Automation.AutomationProperties.SetName(more, "Actions for this conversation");
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition()); row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetColumn(more, 1); Grid.SetRowSpan(more, 2); Grid.SetRow(line, 1); Grid.SetColumnSpan(line, 2);
            row.Children.Add(names); row.Children.Add(line); row.Children.Add(more);

            var item = new ListBoxItem { Content = row, Tag = o };
            sidebarRings[o.File] = ring;
            System.Windows.Automation.AutomationProperties.SetName(item, o.Title);
            item.ToolTip = (o.Name != null ? o.Name + "\nFirst question: " : "") + o.FirstQuestion +
                           $"\n{o.Questions} question{(o.Questions == 1 ? "" : "s")}, {o.Started:dd.MM.yyyy HH:mm} to {o.Last:dd.MM.yyyy HH:mm}" + (o.Backend != null ? ", " + o.Backend : "") +
                           (o.Fill != null ? $"\nContext window {FillText(o.Fill)} full ({K(o.Context)} of {K(o.Window)} tokens)" : "") +
                           (o.Sum.Tokens > 0 ? "\n" + SumDetails(o.Sum) : "");
            var menu = new ContextMenu();
            MenuItem Entry(string header, string key, Action act) { var m = new MenuItem { Header = header, InputGestureText = key }; m.Click += (s, e) => Dispatcher.BeginInvoke(act, DispatcherPriority.ContextIdle); menu.Items.Add(m); return m; }     // after the menu has given the focus back
            Entry("Rename", "F2", () => RenameInSidebar(o));
            Entry("Read", "", () => ReadConversation(o.File)).ToolTip = ReadTip;
            Entry("Token details …", "", () => ShowTokensOf(o)).ToolTip = "The tokens and cost of this conversation per question, its context window and its largest tool results";
            Entry("Usage and cost …", "", () => ShowUsage(o)).ToolTip = "The statistics, filtered to this conversation";
            // compacting works on the running session of the agent, so only for the conversation in the chat (#599)
            var compact = Entry("Compact conversation", "", CompactConversation);
            ToolTipService.SetShowOnDisabled(compact, true);
            menu.Opened += (s, e) =>
            {
                var why = SameFile(o.File, convFile) ? CompactBlocked() : "Open the conversation first (a click in the list).";
                compact.IsEnabled = why == null;
                compact.ToolTip = why ?? "The agent summarises the conversation and goes on with the summary: frees the context window.";
            };
            Entry("Open folder", "", () => OpenConversationFolder(o.File)).ToolTip = FolderTip;
            menu.Items.Add(new Separator());
            Entry("Delete …", "Del", () => DeleteConversation(o.File, o.Started, o.Title));
            item.ContextMenu = MenuIcons.On(menu);
            more.Click += (s, e) => { menu.PlacementTarget = more; menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom; menu.IsOpen = true; };
            menu.Closed += (s, e) => { menu.ClearValue(ContextMenu.PlacementTargetProperty); menu.ClearValue(ContextMenu.PlacementProperty); };
            item.MouseEnter += (s, e) => more.Opacity = 1;
            item.MouseLeave += (s, e) => more.Opacity = 0;
            item.PreviewMouseRightButtonDown += (s, e) => { if (sidebarEdit == null) e.Handled = true; };       // the menu opens, the marked conversation stays the one in the chat
            item.PreviewMouseLeftButtonDown += (s, e) => { sidebarPressed = item; if (e.ClickCount == 2 && sidebarEdit == null && !more.IsMouseOver) { e.Handled = true; RenameInSidebar(o); } };
            item.PreviewMouseLeftButtonUp += (s, e) => { var pressed = sidebarPressed == item; sidebarPressed = null; if (pressed && sidebarEdit == null && !more.IsMouseOver) OpenFromSidebar(o); };
            return item;
        }

        // ---- the fill of the context window, like the ring at the input (ChatTokens.cs); nothing where it is not known
        static string FillText(double? fill) => fill == null ? "" : (fill.Value * 100).ToString("0", CultureInfo.InvariantCulture) + "%";

        readonly Dictionary<string, FillRing> sidebarRings = new Dictionary<string, FillRing>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The ring of the conversation in the chat follows the one at the input while the agent works.</summary>
        void UpdateSidebarFill(double? fill)
        {
            if (fill != null && ActiveFile is string f && sidebarRings.TryGetValue(f, out var ring)) ring.Show(fill);
        }

        sealed class FillRing : StackPanel
        {
            readonly System.Windows.Shapes.Path arc = new System.Windows.Shapes.Path { StrokeThickness = 2 };
            readonly TextBlock text = new TextBlock { FontSize = 11, Margin = new Thickness(3, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };

            public FillRing()
            {
                Orientation = Orientation.Horizontal;
                var track = new System.Windows.Shapes.Ellipse { Width = 14, Height = 14, StrokeThickness = 2, Opacity = 0.25 };
                Ink(track);
                var g = new Grid { Width = 14, Height = 14 };
                g.Children.Add(track); g.Children.Add(arc);
                Children.Add(new Viewbox { Width = 11, Height = 11, Child = g, VerticalAlignment = VerticalAlignment.Center });
                Children.Add(text);
            }

            // the text colour of the entry, also when it is marked
            static void Ink(System.Windows.Shapes.Shape s) =>
                s.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(ListBoxItem), 1) });

            public void Show(double? fill)
            {
                Visibility = fill != null ? Visibility.Visible : Visibility.Collapsed;
                if (fill == null) return;
                text.Text = FillText(fill);
                arc.Data = Arc(fill.Value, 7, 1.1);
                // orange from 70 %, red from 90 %, like at the input
                var warn = fill >= 0.9 ? FullFill : fill >= 0.7 ? WarnFill : null;
                if (warn != null) { arc.Stroke = warn; text.Foreground = warn; text.Opacity = 1; }
                else { Ink(arc); text.ClearValue(TextBlock.ForegroundProperty); text.Opacity = 0.7; }
            }
        }

        static string SumDetails(UsageStats.Row r) =>
            $"Input {UsageStats.Tok(r.In)} · cache read {UsageStats.Tok(r.CacheRead)} · cache write {UsageStats.Tok(r.CacheWrite)} · output {UsageStats.Tok(r.Out)}";

        // the panel with the name (and the field to change it) of an entry, see SidebarItem
        static StackPanel NamePlace(ListBoxItem i) => (StackPanel)((Grid)i.Content).Children[0];
        static TextBlock NameOf(ListBoxItem i) => (TextBlock)NamePlace(i).Children[0];

        /// <summary>The entry the keys act on: the focused one, which need not be the marked one.</summary>
        ChatHistory.Overview KeyEntry() => ((Keyboard.FocusedElement as ListBoxItem ?? sidebarList.SelectedItem as ListBoxItem)?.Tag) as ChatHistory.Overview;

        /// <summary>The conversation in the chat: marked in the list, its name in the head of the chat (ChatHeader.cs).</summary>
        void MarkActive()
        {
            if (sidebarGrid == null) return;
            var file = ActiveFile;
            ListBoxItem active = null;
            foreach (var i in sidebarList.Items.OfType<ListBoxItem>())
            {
                if (!(i.Tag is ChatHistory.Overview o)) continue;
                var on = SameFile(o.File, file);
                NameOf(i).FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
                if (on) active = i;
            }
            sidebarList.SelectedItem = active;
            ShowTitle(conversations.FirstOrDefault(o => SameFile(o.File, file))?.Title);
        }

        // ------------------------------------------------------------------ actions, also of Earlier conversations (ChatRecord.cs)
        void OpenFromSidebar(ChatHistory.Overview o)
        {
            if (SameFile(o.File, convFile)) { CloseOverlay(); return; }       // it is the running one
            if (!ContinueConversation(o.File)) { MarkActive(); return; }
            if (sidebarOver) CloseOverlay();
        }

        void RenameInSidebar(ChatHistory.Overview o)
        {
            var item = sidebarList.Items.OfType<ListBoxItem>().FirstOrDefault(i => SameFile((i.Tag as ChatHistory.Overview)?.File, o.File));
            if (sidebarEdit != null || item == null) return;
            sidebarList.ScrollIntoView(item);
            sidebarEdit = EditName(NamePlace(item), NameOf(item), o.Name, o.Title, name =>
            {
                if (!ChatHistory.Rename(o.File, name)) { status.Text = "The name could not be saved: " + o.File; return; }
                RefreshSidebar();
            }, focused =>
            {
                sidebarEdit = null;
                if (focused) item.Focus();
                if (sidebarStale) FillSidebar();
            });
        }

        /// <summary>A name is changed in its place in a list, like a file in the Explorer: Enter or a click elsewhere keeps it, Esc
        /// does not; empty = the first question again. save: only with a changed name; closed: whether the field had the focus.</summary>
        static TextBox EditName(Panel place, TextBlock label, string name, string title, Action<string> save, Action<bool> closed)
        {
            var box = new TextBox { Text = title, MaxLength = ChatHistory.NameLength, Padding = new Thickness(2, 1, 2, 1), FontWeight = FontWeights.Normal, ToolTip = "Enter keeps the name, Esc does not. Empty: the first question is shown again." };
            box.SetResourceReference(BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
            box.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            box.SetResourceReference(TextBox.CaretBrushProperty, EnvironmentColors.ToolWindowTextBrushKey);
            System.Windows.Automation.AutomationProperties.SetName(box, "Name of the conversation");
            var done = false;
            void Done(bool keep)
            {
                if (done) return;
                done = true;
                var focused = box.IsKeyboardFocusWithin;
                var text = ChatHistory.CleanName(box.Text);
                place.Children.Remove(box); label.Visibility = Visibility.Visible;
                closed(focused);
                if (keep && text != name && !(name == null && text == ChatHistory.CleanName(title))) save(text);
            }
            box.PreviewKeyDown += (s, e) =>
            {
                if (e.Key != Key.Enter && e.Key != Key.Escape) return;
                e.Handled = true;       // Esc must not close a window
                Done(e.Key == Key.Enter);
            };
            box.LostKeyboardFocus += (s, e) => { if (!(e.NewFocus is ContextMenu || e.NewFocus is MenuItem)) Done(true); };     // its own menu (Paste) goes on editing
            box.Loaded += (s, e) => { box.Focus(); Keyboard.Focus(box); box.SelectAll(); };
            label.Visibility = Visibility.Collapsed;
            place.Children.Add(box);
            return box;
        }

        const string ReadTip = "The whole conversation as text: questions, answers, tool calls, answers to questions, the plan";
        const string FolderTip = "Opens the folder with the saved conversations of this solution in the Explorer, the selected one marked";

        /// <summary>A saved conversation as plain text in a window.</summary>
        static void ReadConversation(string file) => TextDialog("Conversation " + Path.GetFileNameWithoutExtension(file), ChatHistory.Format(ChatHistory.Load(file), full: true));

        /// <summary>The folder of the saved conversations in the Explorer, the file marked (null: only the folder).</summary>
        void OpenConversationFolder(string file)
        {
            try
            {
                var args = ChatHistory.ExplorerArgs(file != null ? Path.GetDirectoryName(file) : ChatHistory.FolderFor(SolutionDir()), file);
                if (args != null) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(SystemPrograms.Explorer, args) { UseShellExecute = false });
                else status.Text = "The folder of the saved conversations does not exist.";
            }
            catch (Exception ex) { status.Text = "Could not open the folder: " + ex.Message; }
        }

        /// <summary>Shows a saved conversation; the next question continues it. False while the agent works.</summary>
        bool ContinueConversation(string file)
        {
            if (busy) { status.Text = "Wait until the agent has answered, or stop it first."; return false; }
            Task before; lock (writesLock) before = writes;
            before.Wait(2000);                          // what is still to be written may belong to it
            var c = ChatHistory.Load(file);
            if (c.Questions.Count == 0) { status.Text = "This conversation is no longer there."; RefreshSidebar(); return false; }
            var dir = SolutionDir();
            ClearFollowUps();
            history.Clear(); msgs.Children.Clear(); cur = null; lock (toolCalls) toolCalls.Clear(); TokensClear(); ResetWorkflow();
            ForgetConversation();
            KillSession();
            ShowConversation(c, dir, true, "Continued conversation");
            ShowEmptyState();
            if (IsVisible) WarmUp();
            return true;
        }

        /// <summary>Deletes a saved conversation after a question; the one in the chat makes room for a new one.</summary>
        bool DeleteConversation(string file, DateTime started, string title)
        {
            var active = SameFile(file, ActiveFile);
            if (active && busy) { status.Text = "Wait until the agent has answered, or stop it first."; return false; }
            if (MessageBox.Show($"Delete the conversation of {started:dd.MM.yyyy HH:mm}?\n\n{title}\n\nThis cannot be undone.", "TcAgent Chat", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return false;
            if (active && busy) { status.Text = "Wait until the agent has answered, or stop it first."; return false; }       // a queued question may have started meanwhile
            if (active) NewChat();
            Task before; lock (writesLock) before = writes;
            before.Wait(2000);
            try { File.Delete(file); }
            catch (Exception ex) { status.Text = "Could not delete: " + ex.Message; RefreshSidebar(); return false; }
            status.Text = "Conversation deleted.";
            RefreshSidebar();
            return true;
        }

        void NewChat()
        {
            ClearFollowUps();
            history.Clear(); msgs.Children.Clear(); cur = null; lock (toolCalls) toolCalls.Clear(); contextOff = false; TokensClear(); ResetWorkflow();
            ForgetConversation();       // the saved conversation stays; the next question starts a new one (ChatRecord.cs)
            KillSession(); ClearSessionFolders(); UpdateVersionLabel(); ShowEmptyState(); questionNo = 0; UpdateContextChip(); status.Text = "New conversation."; WarmUp();
            RefreshSidebar();
            if (sidebarOver) CloseOverlay();
        }
    }
}
