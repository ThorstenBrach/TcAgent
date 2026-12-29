// Three areas one above the other with a splitter above and below the chart (TcAgent-internal#690): the token details
// (ChatTokens.cs: questions, chart, tools) and the tabs of Usage and cost (ChatUsage.cs: tiles, chart, table).
// One area fills the window, the chart and the other one have a height of their own. The heights are remembered per window in
// %LOCALAPPDATA%\TcAgent\bridge\chart-windows.json; a double-click on a splitter brings the default back. A window too low
// for all three least heights scrolls.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.VisualStudio.PlatformUI;

namespace TcAgentBridge
{
    internal sealed class ChartRows : ScrollViewer
    {
        public const double ChartHeight = 215;
        const double MinChart = 110, Split = 11;

        readonly Grid grid = new Grid { VerticalAlignment = VerticalAlignment.Top };
        readonly RowDefinition top = new RowDefinition(), chart = new RowDefinition { MinHeight = MinChart }, bottom = new RowDefinition();
        readonly RowDefinition other;                              // the area that does not fill: top or bottom
        readonly FrameworkElement otherContent;
        readonly bool topFills;
        readonly double fillWish;
        readonly string key;
        bool dragging;

        /// <summary>key: the name the heights are remembered under (the tabs of a window share one). topFills: the upper area takes the rest
        /// of the window, otherwise the lower one. minTop, minBottom: the least heights. fillWish: the height the filling area would like to
        /// have - by default the lower area gives way for it (only with topFills; otherwise the upper one is as high as its content).</summary>
        public ChartRows(string key, FrameworkElement upper, BarChart bars, FrameworkElement lower, bool topFills, double minTop, double minBottom, double fillWish = 0)
        {
            this.key = key; this.topFills = topFills; this.fillWish = fillWish;
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto; Focusable = false;
            FontWeight = FontWeights.Normal;                       // not the bold of the selected tab
            top.MinHeight = minTop; bottom.MinHeight = minBottom;
            (topFills ? top : bottom).Height = new GridLength(1, GridUnitType.Star);
            other = topFills ? bottom : top;
            otherContent = topFills ? lower : upper;
            // the area with a height of its own scrolls when it is lower than its content
            var scroll = new ScrollViewer { Content = otherContent, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };

            foreach (var r in new[] { top, new RowDefinition { Height = new GridLength(Split) }, chart, new RowDefinition { Height = new GridLength(Split) }, bottom }) grid.RowDefinitions.Add(r);
            void Put(UIElement e, int row) { Grid.SetRow(e, row); grid.Children.Add(e); }
            Put(topFills ? upper : scroll, 0); Put(Splitter(top, chart), 1); Put(bars, 2); Put(Splitter(chart, bottom), 3); Put(topFills ? scroll : lower, 4);
            Content = grid;

            Apply();
            all.Add(new WeakReference<ChartRows>(this));
            SizeChanged += (s, e) => Fit();
            grid.LayoutUpdated += (s, e) => Fit();
        }

        // moves the border between its two neighbours, the third area stays. Not a GridSplitter: between two rows with a height of their
        // own it changes only the upper one, and the area that fills the window pays for it.
        Thumb Splitter(RowDefinition above, RowDefinition below)
        {
            var s = new Thumb { Height = Split, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Center,
                                Background = Brushes.Transparent, Cursor = Cursors.SizeNS, Focusable = false,
                                ToolTip = "Drag to change the heights - double-click: the default heights" };
            // the grip is drawn here, not by the style: it is also there with the look of the IDE (high contrast)
            var line = new FrameworkElementFactory(typeof(Border));
            line.SetValue(HeightProperty, 1.0); line.SetValue(OpacityProperty, 0.15); line.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            line.SetResourceReference(Border.BackgroundProperty, ThemedDialogColors.WindowPanelTextBrushKey);
            var grip = new FrameworkElementFactory(typeof(Border));
            grip.SetValue(HeightProperty, 3.0); grip.SetValue(WidthProperty, 36.0); grip.SetValue(Border.CornerRadiusProperty, new CornerRadius(1.5)); grip.SetValue(OpacityProperty, 0.4);
            grip.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center); grip.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            grip.SetResourceReference(Border.BackgroundProperty, ThemedDialogColors.WindowPanelTextBrushKey);
            var root = new FrameworkElementFactory(typeof(Grid));
            root.SetValue(Panel.BackgroundProperty, Brushes.Transparent);
            root.AppendChild(line); root.AppendChild(grip);
            s.Template = new ControlTemplate(typeof(Thumb)) { VisualTree = root };
            var moved = false;
            s.DragStarted += (o, e) => { dragging = true; moved = false; };
            s.DragDelta += (o, e) =>
            {
                double a = above.ActualHeight, b = below.ActualHeight;
                var by = Math.Max(Math.Min(0, above.MinHeight - a), Math.Min(Math.Max(0, b - below.MinHeight), e.VerticalChange));
                if (by == 0) return;
                moved = true;
                // the area that fills the window follows by itself
                if (!above.Height.IsStar) above.Height = new GridLength(a + by);
                if (!below.Height.IsStar) below.Height = new GridLength(b - by);
                grid.UpdateLayout();                               // the next change counts from here
            };
            s.DragCompleted += (o, e) => { grid.UpdateLayout(); dragging = false; if (moved) Remember(new[] { Math.Round(chart.ActualHeight), Math.Round(other.ActualHeight) }); };
            s.MouseDoubleClick += (o, e) => { Remember(null); e.Handled = true; };
            return s;
        }

        // ------------------------------------------------------------------ heights
        void Apply()
        {
            if (Heights(key) == null && !topFills) other.Height = GridLength.Auto;
            Fit();
        }

        // The areas fill the window. A window too low for the remembered heights: first the area with its own height gives way, then the
        // chart, each down to its least height; then the whole scrolls. The remembered heights stay, a larger window shows them again.
        void Fit()
        {
            if (ActualHeight <= 0) return;
            var fill = topFills ? top : bottom;
            if (!dragging)
            {
                var h = Heights(key);
                var bars = h != null ? Math.Max(MinChart, h[0]) : ChartHeight;
                var room = ActualHeight - 2 * Split - fill.MinHeight;
                var own = h != null ? Math.Max(other.MinHeight, h[1])
                        : topFills ? Math.Max(150, Math.Min(ActualHeight - 2 * Split - bars - Math.Max(top.MinHeight, fillWish), otherContent.DesiredSize.Height))
                        : other.ActualHeight;                      // as high as its content
                if (h != null || topFills)
                {
                    own = Math.Max(other.MinHeight, Math.Min(own, room - bars));
                    Set(other, own);
                }
                Set(chart, Math.Max(MinChart, Math.Min(bars, room - own)));
            }
            var height = Math.Max(ActualHeight, fill.MinHeight + chart.Height.Value + (other.Height.IsAuto ? other.ActualHeight : other.Height.Value) + 2 * Split);
            if (double.IsNaN(grid.Height) || Math.Abs(height - grid.Height) > 0.5) grid.Height = height;
        }

        static void Set(RowDefinition row, double height)
        {
            if (!row.Height.IsAbsolute || Math.Abs(row.Height.Value - height) > 0.5) row.Height = new GridLength(height);
        }

        // ------------------------------------------------------------------ remembered: { "<key>": [ chart, other ] }
        static readonly List<WeakReference<ChartRows>> all = new List<WeakReference<ChartRows>>();
        static Dictionary<string, double[]> saved;
        static string LayoutFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TcAgent", "bridge", "chart-windows.json");

        static double[] Heights(string key)
        {
            if (saved == null)
            {
                saved = new Dictionary<string, double[]>();
                try
                {
                    if (File.Exists(LayoutFile) && new JavaScriptSerializer().DeserializeObject(File.ReadAllText(LayoutFile)) is Dictionary<string, object> d)
                        foreach (var kv in d)
                            if (kv.Value is IEnumerable e && !(kv.Value is string))
                            {
                                var h = e.Cast<object>().Select(x => Convert.ToDouble(x, CultureInfo.InvariantCulture)).ToArray();
                                if (h.Length == 2 && h.All(x => x > 0 && x < 10000)) saved[kv.Key] = h;
                            }
                }
                catch { }
            }
            return saved.TryGetValue(key, out var v) ? v : null;
        }

        void Remember(double[] heights)
        {
            Heights(key);
            if (heights != null) saved[key] = heights; else saved.Remove(key);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LayoutFile));
                File.WriteAllText(LayoutFile, new JavaScriptSerializer().Serialize(saved) + "\n", new System.Text.UTF8Encoding(false));
            }
            catch { }
            all.RemoveAll(r => !r.TryGetTarget(out _));
            foreach (var r in all) if (r.TryGetTarget(out var o) && o.key == key) o.Apply();      // the other tabs, too
        }
    }
}
