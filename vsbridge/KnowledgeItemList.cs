// TcAgent Knowledge - the list of knowledge items with kind tiles and kind groups, shared by two dialogs:
//
//   Install plugin           (KnowledgePackages.cs) the kinds a platform brings as expanders: KindHeader + KindNames.
//   Browse and install       (KnowledgeWindow.cs, InstallDialog of a source) the offered items in a list: KindLines gives
//                            every line the tile of its kind, GroupByKind shows a KindHeader per kind above its lines -
//                            the arrow folds a kind (the state stays while the list is filtered), the box ticks the shown
//                            items of the kind that can be ticked (half filled: some of them); ResizableColumns lets the
//                            columns be dragged wider and narrower and to another place (a horizontal scroll bar when
//                            they are wider than the list) and keeps widths and order per user.
//
// One look for both: the tile of the kind from TcAgent.KnowledgeIconCatalog (glyph and colour, an outline in High Contrast),
// the name of the kind, the count quieter beside it. The tiles follow the theme (Tile in KnowledgeIcons.cs).
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.VisualStudio.PlatformUI;

namespace TcAgentBridge
{
    public sealed partial class KnowledgeControl
    {
        /// <summary>The order of the kinds in both dialogs: rules first, then what the agent loads for a task, then the rest.</summary>
        static readonly string[] KindOrder = { "coding-rules", "risk-rules", "rules", "skills", "workflows", "knowledge", "docs", "prompts", "lessons", "doc-templates" };

        /// <summary>The icon size the user chose on the Overview (Icon size) for every list of the window and the Install plugin
        /// dialog (Browse and install: fixed 32 px heads, 16 px lines): small / medium / large = 16 / 32 / 64 px everywhere, medium for a new user (and for the
        /// "Default" of earlier builds - nothing stored). Kept per user in knowledge-window.json ("iconSize").</summary>
        static string iconSize = ReadIconSize();

        static string ReadIconSize() => ReadLayout().TryGetValue("iconSize", out var v) && v is string s && (s == "small" || s == "medium" || s == "large") ? s : "medium";

        /// <summary>The size of an icon whose own size (the default look) is standard.</summary>
        static double IconPx(double standard) => iconSize == "small" ? 16 : iconSize == "large" ? 64 : 32;     // standard: the size before the setting (no longer used)

        /// <summary>Sets the icon size (small, medium, large), keeps it, and builds the icons shown under root again (the others when they
        /// are shown next - IconCell checks the size when it is loaded).</summary>
        static void SetIconSize(string size, DependencyObject root)
        {
            iconSize = size;
            WriteLayout("iconSize", size);
            void Walk(DependencyObject o)
            {
                if (o is IconCell c) c.Rebuild();
                if (o is KindGroupHead h) h.Rebuild();
                if (!(o is Visual)) return;
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) Walk(VisualTreeHelper.GetChild(o, i));
            }
            if (root != null) Walk(root);
        }

        static int KindRank(string kind) { var i = Array.IndexOf(KindOrder, kind ?? ""); return i < 0 ? KindOrder.Length : i; }

        /// <summary>The head of a kind: its tile, its name, the count quieter beside it.</summary>
        static FrameworkElement KindHeader(TcAgent.KnowledgeIconCatalog.Category c, string label, int count, double size = 20, bool fixedSize = false)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 1, 0, 1) };
            var tile = Tile(Cat(c), fixedSize ? size : IconPx(size));     // fixedSize: always this size, else the size of the Overview
            tile.Margin = new Thickness(0, 0, 8, 0);
            p.Children.Add(tile);
            p.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            p.Children.Add(new TextBlock { Text = "  " + count, Opacity = 0.65, VerticalAlignment = VerticalAlignment.Center });
            return p;
        }

        /// <summary>The items of a group (a kind of the knowledge, a class of tools) below its head: one per row in a list with a
        /// header - Name (the small tile of the group, always 16 px, the column as wide as the longest name) and Description (the
        /// rest of the width; empty when there is none). The columns can be dragged wider, narrower and to another place, a
        /// horizontal scroll bar shows when they are wider than the dialog. The mouse wheel scrolls the dialog, not the list.</summary>
        static FrameworkElement KindItemNames(IList<string> names, int count, TcAgent.KnowledgeIconCatalog.Category c, Func<string, string> description = null)
        {
            if (names.Count == 0) return new TextBlock { Text = $"{count} file(s)", Opacity = 0.7, Margin = new Thickness(28, 2, 0, 6) };
            var l = NewList();
            l.Margin = new Thickness(26, 2, 0, 6);
            l.Background = Brushes.Transparent;
            Columns(l, ("Name", 200, nameof(Line.C1)), ("Description", 200, nameof(Line.C7)));
            IconColumn(l, 0, size: 16, fixedSize: true);
            var tile = Cat(c);
            var lines = names.Select(n => { var d = description?.Invoke(n) ?? ""; return new Line { C1 = n, C7 = d, Icon = tile, Sub = " ", Tip = d.Length > 0 ? n + "\n" + d : n }; }).ToList();
            var grid = (GridView)l.View;
            ResizableColumns(l, grid.Columns[1], null, 8, ("Name", 120), ("Description", 120));
            // the name column as wide as the longest name (the tile, its margin and the padding of the cell besides)
            l.Loaded += (s, e) =>
            {
                var face = new Typeface(l.FontFamily, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
                var dpi = VisualTreeHelper.GetDpi(l).PixelsPerDip;
                var widest = lines.Max(x => new FormattedText(x.C1, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, l.FontSize, Brushes.Black, dpi).WidthIncludingTrailingWhitespace);
                grid.Columns[0].Width = Math.Min(640, Math.Ceiling(widest) + 16 + 8 + 20);
            };
            l.ItemsSource = lines;
            l.PreviewMouseWheel += (s, e) =>
            {
                if (e.Handled) return;
                e.Handled = true;
                (VisualTreeHelper.GetParent(l) as UIElement)?.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = UIElement.MouseWheelEvent, Source = l });
            };
            return l;
        }

        /// <summary>The header row of the columns always: the themed dialog styles of Visual Studio give a ListView a template
        /// without the header of a GridView (no columns to drag) - a template of its own with the scroll viewer of a GridView
        /// (a horizontal scroll bar when the columns are wider than the list).</summary>
        internal static void WithHeaderRow(ListView l)
        {
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            border.SetValue(UIElement.SnapsToDevicePixelsProperty, true);
            var scroll = new FrameworkElementFactory(typeof(ScrollViewer));
            scroll.SetResourceReference(FrameworkElement.StyleProperty, GridView.GridViewScrollViewerStyleKey);
            scroll.SetValue(UIElement.FocusableProperty, false);
            scroll.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
            scroll.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
            // scrolling by lines or by pixels as the list says (GroupByKind: by pixels while grouped)
            scroll.SetValue(ScrollViewer.CanContentScrollProperty, new TemplateBindingExtension(ScrollViewer.CanContentScrollProperty));
            scroll.SetValue(Control.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            scroll.AppendChild(new FrameworkElementFactory(typeof(ItemsPresenter)));
            border.AppendChild(scroll);
            l.Template = new ControlTemplate(typeof(ListView)) { VisualTree = border };
        }

        /// <summary>Every line gets the tile of its kind (the key "kind" of its entry); the lines in the order of the kinds.</summary>
        static List<Line> KindLines(IEnumerable<Line> lines)
        {
            var l = lines.ToList();
            foreach (var x in l) x.Icon = Cat(TcAgent.KnowledgeIconCatalog.Kind(S(x.D, "kind")));
            return l.OrderBy(x => KindRank(S(x.D, "kind"))).ThenBy(x => x.C1, StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>The options of the kind groups of a list: the kinds folded by the user, a tick box in each head.</summary>
        sealed class KindGroups { public readonly HashSet<string> Folded = new HashSet<string>(); public bool Ticks; }
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ListView, KindGroups> kindGroups = new System.Runtime.CompilerServices.ConditionalWeakTable<ListView, KindGroups>();

        /// <summary>Groups the lines of a list by their kind, a KindGroupHead above each group (the arrow folds the group; ticks:
        /// a box that ticks the shown lines of the kind); off = one plain list. Call it again after a new ItemsSource (the grouping
        /// belongs to the view of the items) - a folded kind stays folded.</summary>
        static void GroupByKind(ListView l, bool on, bool ticks = false)
        {
            kindGroups.GetValue(l, _ => new KindGroups()).Ticks = ticks;
            if (l.GroupStyle.Count == 0)
            {
                // the group: its head, below it the lines - hidden while the head is folded
                var panel = new FrameworkElementFactory(typeof(DockPanel));
                var head = new FrameworkElementFactory(typeof(KindGroupHead), "head");
                head.SetValue(DockPanel.DockProperty, Dock.Top);
                panel.AppendChild(head);
                var items = new FrameworkElementFactory(typeof(ItemsPresenter));
                items.SetBinding(UIElement.VisibilityProperty, new Binding(nameof(KindGroupHead.Expanded)) { ElementName = "head", Converter = new BooleanToVisibilityConverter() });
                panel.AppendChild(items);
                var container = new Style(typeof(GroupItem));
                container.Setters.Add(new Setter(Control.TemplateProperty, new ControlTemplate(typeof(GroupItem)) { VisualTree = panel }));
                l.GroupStyle.Add(new GroupStyle { ContainerStyle = container });
            }
            // the round arrow of a group head takes a gutter before the tick boxes: the boxes and tiles of the lines move right by
            // it, so they stand under the box and the tile of the head
            var indent = on && ticks ? TickGutter : 0;
            if (GetTickIndent(l).Left != indent && l.View is GridView gv && gv.Columns.FirstOrDefault(c => c.CellTemplate != null && !sortable.ContainsKey(c)) is GridViewColumn tickCol)
            {
                tickCol.Width = (double.IsNaN(tickCol.Width) ? tickCol.ActualWidth : tickCol.Width) - GetTickIndent(l).Left + indent;
                SetTickIndent(l, new Thickness(indent, 0, 0, 0));
            }
            // grouped: scroll by pixels - scrolling by items counts whole groups, so one kind taller than the list (a source
            // that offers only skills) gave no vertical scroll bar at all, and several kinds jumped a whole kind per step (internal#529)
            ScrollViewer.SetCanContentScroll(l, !on);
            if (l.ItemsSource == null) return;
            var view = CollectionViewSource.GetDefaultView(l.ItemsSource);
            using (view.DeferRefresh())
            {
                view.GroupDescriptions.Clear();
                if (on) view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(Line.C2)));
            }
        }

        const double TickGutter = 23;      // the round arrow of a group head and its gap

        /// <summary>The space before the tick box in the lines of a list (GroupByKind with ticks: the gutter of the round arrow).</summary>
        public static readonly DependencyProperty TickIndentProperty =
            DependencyProperty.RegisterAttached("TickIndent", typeof(Thickness), typeof(KnowledgeControl), new FrameworkPropertyMetadata(new Thickness(0), FrameworkPropertyMetadataOptions.Inherits));
        public static Thickness GetTickIndent(DependencyObject o) => (Thickness)o.GetValue(TickIndentProperty);
        public static void SetTickIndent(DependencyObject o, Thickness v) => o.SetValue(TickIndentProperty, v);

        static T Ancestor<T>(DependencyObject o) where T : DependencyObject
        {
            while (o != null && !(o is T)) o = o is Visual || o is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(o) : LogicalTreeHelper.GetParent(o);
            return o as T;
        }

        /// <summary>A click in the head of a kind group (not on a line).</summary>
        static bool InGroupHead(DependencyObject o) => Ancestor<KindGroupHead>(o) != null;

        /// <summary>Columns the user drags wider and narrower at the separators of the header, and to another place by their header
        /// (the tick box column without a header stays first); wider than the list: a horizontal scroll bar. Every column keeps its minimum
        /// (mins: header and width; others 40); fill takes the width the other columns leave (reserve: the scroll bar) until it
        /// is dragged itself, and at least as wide as its longest text (the scroll bar reaches its end) - a double-click on its separator lets it fill again. key: the widths are kept per user in
        /// knowledge-window.json ("columns": widths and order) and come back the next time.</summary>
        static void ResizableColumns(ListView l, GridViewColumn fill, string key, double reserve, params (string Header, double Min)[] mins)
        {
            if (!(l.View is GridView g)) return;
            string Id(GridViewColumn c) => sortable.TryGetValue(c, out var i) ? i.Header : c.Header as string ?? "";
            double Min(GridViewColumn c) { foreach (var m in mins) if (m.Header == Id(c)) return m.Min; return 40; }
            var fillFixed = false; var busy = true;
            g.AllowsColumnReorder = true;
            ScrollViewer.SetHorizontalScrollBarVisibility(l, ScrollBarVisibility.Auto);
            WithHeaderRow(l);
            var stored = key != null && ReadLayout().TryGetValue("columns", out var co) && co is Dictionary<string, object> all
                         && all.TryGetValue(key, out var ko) && ko is Dictionary<string, object> k ? k : new Dictionary<string, object>();
            // { "widths": {header: width}, "order": [header, ...] }; an older file has the widths alone
            var saved = stored.TryGetValue("widths", out var wo) && wo is Dictionary<string, object> wd ? wd : stored.ContainsKey("order") ? new Dictionary<string, object>() : stored;
            var pinned = g.Columns.FirstOrDefault(c => Id(c).Length == 0);     // the tick box column stays first
            if (stored.TryGetValue("order", out var oo) && oo is System.Collections.IEnumerable order && !(oo is string))
            {
                var at = pinned != null && g.Columns.IndexOf(pinned) == 0 ? 1 : 0;
                foreach (var id in order.Cast<object>().Select(x => x?.ToString()))
                {
                    var c = g.Columns.FirstOrDefault(x => Id(x) == id && x != pinned);
                    if (c == null) continue;
                    g.Columns.Move(g.Columns.IndexOf(c), at++);
                }
            }
            foreach (var c in g.Columns)
            {
                var id = Id(c);
                if (id.Length == 0 || !saved.TryGetValue(id, out var v)) continue;
                double w;
                try { w = Convert.ToDouble(v, System.Globalization.CultureInfo.InvariantCulture); } catch { continue; }
                if (w > 0 && !double.IsNaN(w) && !double.IsInfinity(w)) { c.Width = Math.Max(Min(c), w); if (c == fill) fillFixed = true; }
            }
            // the longest text of the fill column over all items (not only the lines on screen), so the horizontal scroll bar
            // reaches the end of it; measured again when the items change
            object textOf = null; int textCount = -1; double textWidth = 0;
            double ContentWidth()
            {
                var path = sortable.TryGetValue(fill, out var si) ? si.Prop : (fill.DisplayMemberBinding as Binding)?.Path?.Path;
                if (string.IsNullOrEmpty(path) || l.Items.Count == 0) return 0;
                if (ReferenceEquals(textOf, l.ItemsSource) && textCount == l.Items.Count) return textWidth;
                textOf = l.ItemsSource; textCount = l.Items.Count; textWidth = 0;
                try
                {
                    var face = new Typeface(l.FontFamily, l.FontStyle, l.FontWeight, l.FontStretch);
                    var dpi = VisualTreeHelper.GetDpi(l).PixelsPerDip;
                    System.Reflection.PropertyInfo prop = null;
                    foreach (var item in l.Items)
                    {
                        if (item == null) continue;
                        if (prop == null || prop.DeclaringType != item.GetType()) prop = item.GetType().GetProperty(path);
                        var text = prop?.GetValue(item) as string;
                        if (string.IsNullOrEmpty(text)) continue;
                        textWidth = Math.Max(textWidth, new FormattedText(text, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, l.FontSize, Brushes.Black, dpi).WidthIncludingTrailingWhitespace);
                    }
                    textWidth = Math.Min(4000, Math.Ceiling(textWidth) + 16);      // the padding of the cell
                }
                catch { textWidth = 0; }
                return textWidth;
            }
            void Fit()
            {
                if (fillFixed || l.ActualWidth <= 0) return;
                var was = busy; busy = true;
                try { fill.Width = Math.Max(Math.Max(Min(fill), ContentWidth()), l.ActualWidth - g.Columns.Where(c => c != fill).Sum(c => c.ActualWidth) - reserve); }
                finally { busy = was; }
            }
            ((System.Collections.Specialized.INotifyCollectionChanged)l.Items).CollectionChanged += (s, e) => l.Dispatcher.BeginInvoke(new Action(Fit), System.Windows.Threading.DispatcherPriority.Background);
            // the widths go to the file shortly after the last change (a drag changes the width at every step)
            var store = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            store.Tick += (s, e) =>
            {
                store.Stop();
                if (key == null) return;
                var widths = new Dictionary<string, object>();
                foreach (var c in g.Columns)
                    if (Id(c).Length > 0 && (c != fill || fillFixed)) widths[Id(c)] = Math.Round(c.ActualWidth, 1);
                var cols = ReadLayout().TryGetValue("columns", out var o) && o is Dictionary<string, object> d ? d : new Dictionary<string, object>();
                cols[key] = new Dictionary<string, object> { ["widths"] = widths, ["order"] = g.Columns.Select(Id).Where(x => x.Length > 0).ToArray() };
                WriteLayout("columns", cols);
            };
            foreach (var c in g.Columns)
            {
                var col = c;
                ((System.ComponentModel.INotifyPropertyChanged)col).PropertyChanged += (s, e) =>
                {
                    if (e.PropertyName != nameof(GridViewColumn.Width) && e.PropertyName != nameof(GridViewColumn.ActualWidth)) return;
                    if (!double.IsNaN(col.Width) && col.Width < Min(col)) { col.Width = Min(col); return; }     // not narrower than its minimum
                    if (busy) return;
                    if (col == fill)
                    {
                        if (e.PropertyName != nameof(GridViewColumn.Width)) return;
                        fillFixed = !double.IsNaN(col.Width);     // dragged: keeps its width; double-click (auto width): fills again
                        if (!fillFixed) l.Dispatcher.BeginInvoke(new Action(Fit), System.Windows.Threading.DispatcherPriority.Background);
                    }
                    else Fit();
                    store.Stop(); store.Start();
                };
            }
            // a column dragged to another place: the tick box column goes back to the front, the order is kept
            g.Columns.CollectionChanged += (s, e) =>
            {
                if (e.Action != System.Collections.Specialized.NotifyCollectionChangedAction.Move) return;
                if (pinned != null && g.Columns.IndexOf(pinned) != 0)
                    l.Dispatcher.BeginInvoke(new Action(() => { var i = g.Columns.IndexOf(pinned); if (i > 0) g.Columns.Move(i, 0); }));
                if (!busy) { store.Stop(); store.Start(); }
            };
            l.SizeChanged += (s, e) => Fit();
            l.Loaded += (s, e) => { busy = false; Fit(); };
            if (l.IsLoaded) { busy = false; Fit(); }
        }

        /// <summary>The details of an offered item (Browse and install): its tile and name, kind · state · license, the
        /// description, then path, files, scripts and requirements in one compact line (selectable); why it is not installable.</summary>
        static FrameworkElement BrowseDetails(Line l)
        {
            var i = l.D;
            var p = new DockPanel();
            p.SetResourceReference(TextElement.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            var tile = Tile(l.Icon as IconTile ?? Cat(TcAgent.KnowledgeIconCatalog.Kind(S(i, "kind"))), 40);
            tile.Margin = new Thickness(0, 0, 12, 0);
            tile.VerticalAlignment = VerticalAlignment.Top;
            DockPanel.SetDock(tile, Dock.Left);
            p.Children.Add(tile);
            var text = new StackPanel();
            text.Children.Add(new TextBlock { Text = S(i, "name"), FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            var cls = S(i, "licenseClass");
            var state = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 0) };
            state.Inlines.Add(new Run(KindName(S(i, "kind")) + "  ·  "));
            state.Inlines.Add(new Run(l.C4) { Foreground = l.Mark });
            state.Inlines.Add(new Run($"  ·  License {S(i, "license")}" + (cls == "accepted" ? "" : $" ({cls})")));
            text.Children.Add(state);
            if (S(i, "refusal") is string rf)
                text.Children.Add(new TextBlock { Text = "⊘ Not installable: " + rf, Foreground = Red, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
            if (!string.IsNullOrWhiteSpace(S(i, "description")))
                text.Children.Add(new TextBlock { Text = S(i, "description"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
            var files = Strings(i, "files"); var scripts = Strings(i, "scripts");
            var needs = new[] { S(i, "requiresPlugin") is string rp && rp.Trim().Length > 0 ? "plugin " + rp : null,
                                S(i, "requiresTcAgent") is string rt && rt.Trim().Length > 0 ? "TcAgent " + rt : null }.Where(x => x != null).ToList();
            var compact = $"{S(i, "source")} @{Short(S(i, "commit"))} · {S(i, "path")} · {files.Count} file(s)" +
                          (scripts.Count > 0 ? $" · ⚠ scripts: {string.Join(", ", scripts)} (never run by TcAgent)" : "") +
                          (needs.Count > 0 ? " · requires " + string.Join(", ", needs) : "");
            var line = new TextBox { Text = compact, IsReadOnly = true, BorderThickness = new Thickness(0), Background = System.Windows.Media.Brushes.Transparent, Padding = new Thickness(0),
                                     TextWrapping = TextWrapping.Wrap, FontSize = 11, Opacity = 0.75, Margin = new Thickness(-2, 4, 0, 0),
                                     ToolTip = files.Count > 0 ? string.Join("\n", files.Take(40)) + (files.Count > 40 ? "\n…" : "") : null };
            line.SetResourceReference(Control.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            text.Children.Add(line);
            p.Children.Add(text);
            return p;
        }

        /// <summary>The head of a group of GroupByKind: the round arrow of an Expander that folds the group (a click on the head does the same), the
        /// box that ticks the shown lines of the kind that can be ticked (half filled: some of them; it follows every tick of a
        /// line), the tile and the name of the kind, the number of its lines.</summary>
        public sealed class KindGroupHead : ContentControl
        {
            public static readonly DependencyProperty ExpandedProperty =
                DependencyProperty.Register(nameof(Expanded), typeof(bool), typeof(KindGroupHead), new PropertyMetadata(true));
            public bool Expanded { get => (bool)GetValue(ExpandedProperty); set => SetValue(ExpandedProperty, value); }

            // the round arrow of the sections of the Install plugin dialog: an Expander without header and content (themed like them)
            readonly Expander arrow = new Expander { Focusable = false, VerticalAlignment = VerticalAlignment.Center, IsExpanded = true, Margin = new Thickness(0, 0, 4, 0), Cursor = Cursors.Arrow };
            readonly CheckBox box = new CheckBox { Focusable = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 15, 0), Visibility = Visibility.Collapsed };
            readonly ContentControl kind = new ContentControl { Focusable = false };
            CollectionViewGroup group; ListView list; KindGroups options;
            readonly List<Line> watched = new List<Line>();

            public KindGroupHead()
            {
                Focusable = false;
                Margin = new Thickness(2, 8, 0, 3);
                // a click on the arrow focuses its toggle, and the list scrolls it into view - the arrow moves away under the
                // mouse and the click does not fold the group: the head asks for no scrolling
                AddHandler(RequestBringIntoViewEvent, new RequestBringIntoViewEventHandler((s, e) => e.Handled = true));
                Background = Brushes.Transparent;     // the whole head takes the click
                Cursor = Cursors.Hand;
                SetResourceReference(TextElement.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
                var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                row.Children.Add(arrow); row.Children.Add(box); row.Children.Add(kind);     // the box above the boxes of the lines, the tile above theirs (TickIndent)
                Content = row;
                box.Cursor = Cursors.Arrow;
                box.Click += (s, e) =>
                {
                    var lines = Tickable();
                    var on = !lines.All(x => x.On);     // all ticked: untick them, otherwise tick all
                    foreach (var x in lines) x.On = on;
                    Refresh();     // the click goes on to the list: it counts the ticks again
                };
                MouseLeftButtonUp += (s, e) => { if (e.OriginalSource is DependencyObject o && (Ancestor<CheckBox>(o) == box || Ancestor<Expander>(o) == arrow)) return; Toggle(); e.Handled = true; };
                arrow.Expanded += (s, e) => Fold(true);
                arrow.Collapsed += (s, e) => Fold(false);
                DataContextChanged += (s, e) => Bind();
                Loaded += (s, e) => Bind();     // also a new icon size (Overview) while it was not shown
                Unloaded += (s, e) => Unwatch();
            }

            internal void Rebuild() => Bind();

            List<Line> Tickable() => group?.Items.OfType<Line>().Where(x => x.Can).ToList() ?? new List<Line>();

            void Toggle() => arrow.IsExpanded = !arrow.IsExpanded;

            void Fold(bool open)
            {
                if (Expanded == open) { ShowArrow(); return; }
                Expanded = open;
                if (options != null && group?.Name != null) { if (Expanded) options.Folded.Remove(group.Name.ToString()); else options.Folded.Add(group.Name.ToString()); }
                ShowArrow();
            }

            void ShowArrow()
            {
                if (arrow.IsExpanded != Expanded) arrow.IsExpanded = Expanded;
                ToolTip = (Expanded ? "Fold" : "Unfold") + " this kind";
                System.Windows.Automation.AutomationProperties.SetName(this, (group?.Name?.ToString() ?? "") + (Expanded ? ", expanded" : ", collapsed"));
            }

            void Bind()
            {
                Unwatch();
                group = DataContext as CollectionViewGroup;
                list = Ancestor<ListView>(this);
                options = list != null && kindGroups.TryGetValue(list, out var o) ? o : null;
                if (group == null) { kind.Content = null; return; }
                var first = group.Items.OfType<Line>().FirstOrDefault();
                kind.Content = KindHeader(TcAgent.KnowledgeIconCatalog.Kind(S(first?.D, "kind")), group.Name?.ToString() ?? "", group.ItemCount, 32, fixedSize: true);     // Browse and install: the head 32 px, its lines 16 px
                Expanded = options == null || !options.Folded.Contains(group.Name?.ToString() ?? "");
                ShowArrow();
                box.Visibility = options?.Ticks == true ? Visibility.Visible : Visibility.Collapsed;
                foreach (var x in group.Items.OfType<Line>()) { x.PropertyChanged += Changed; watched.Add(x); }
                Refresh();
            }

            void Unwatch() { foreach (var x in watched) x.PropertyChanged -= Changed; watched.Clear(); }

            void Changed(object sender, System.ComponentModel.PropertyChangedEventArgs e) { if (e.PropertyName == nameof(Line.On)) Refresh(); }

            void Refresh()
            {
                var lines = Tickable();
                var n = lines.Count(x => x.On);
                box.IsEnabled = lines.Count > 0;
                box.IsChecked = n == 0 ? false : n == lines.Count ? true : (bool?)null;
                box.ToolTip = lines.Count == 0 ? "Nothing of this kind can be installed"
                            : n == lines.Count ? $"Untick the {lines.Count} shown item(s) of this kind" : $"Tick the {lines.Count} shown item(s) of this kind ({n} ticked)";
                ToolTipService.SetShowOnDisabled(box, true);
            }
        }
    }
}
