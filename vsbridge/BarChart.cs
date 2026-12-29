// A bar chart with an axis, a slim scroll bar and a switch Normal | Heatmap (TcAgent-internal#684): the tokens per question
// (ChatTokens.cs) and the two charts of Usage and cost (ChatUsage.cs). Normal: all bars in one blue. Heatmap: the height stays,
// the color shows a second number (the cost of an answer). A window always opens with Normal.
// The bars use the height the chart gets (ChartRows.cs). The scale and the colors are in BarScale.cs.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.VisualStudio.PlatformUI;

namespace TcAgentBridge
{
    internal sealed class BarChart : DockPanel
    {
        public sealed class Bar
        {
            public double Value;                                   // the height
            public double? Heat;                                   // the color of the heatmap; null: not known (grey)
            public string Tip, Label;                              // Label: below the bar, null = none
        }

        public const double Pitch = 18;                            // a bar and its gap
        const double BarW = 15, Head = 24, Foot = 17, Cut = 8, AxisW = 46;     // Head: room for a cut bar and its number
        double plot = 118;                                         // the height of the bars, from the height of the chart

        static readonly Brush Normal = Frozen(Color.FromRgb(0x1E, 0x88, 0xE5)), Unknown = Frozen(Color.FromRgb(0x9E, 0x9E, 0x9E));
        static Brush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        static Color HeatColor(double share) { var (r, g, b) = BarScale.Heat(share); return Color.FromRgb(r, g, b); }

        readonly TextBlock title = Small(0.7), note = Small(0.6), low = Small(0.6), high = Small(0.6);
        readonly RadioButton normal = new RadioButton { Content = "Normal", ToolTip = "All bars in one color", Margin = new Thickness(0, 0, 12, 0) };
        readonly RadioButton heat = new RadioButton { Content = "Heatmap", ToolTip = "The color of a bar shows how expensive it is" };
        readonly StackPanel legend = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 0) };
        readonly Grid area = new Grid();
        readonly Canvas axis = new Canvas { ClipToBounds = true };
        readonly Canvas canvas = new Canvas { HorizontalAlignment = HorizontalAlignment.Left };
        readonly ScrollViewer scroll;
        readonly ScrollBar slider = new ScrollBar { Orientation = Orientation.Horizontal, Height = 8, MinHeight = 0, Margin = new Thickness(AxisW, 2, 0, 0), Visibility = Visibility.Collapsed };
        readonly List<Canvas> bars = new List<Canvas>();
        List<Bar> data = new List<Bar>();
        string heatNote, normalNote;
        double heatTop, top;
        Func<double, string> format;
        int selected = -1;
        bool heatmap, setting;

        /// <summary>Switched between Normal (false) and Heatmap (true) by the user.</summary>
        public event Action<bool> HeatmapChanged;

        /// <summary>A click on a bar: its index.</summary>
        public event Action<int> BarClicked;

        public BarChart()
        {
            var modes = new StackPanel { Orientation = Orientation.Horizontal };
            modes.Children.Add(normal); modes.Children.Add(heat);
            var headRow = new DockPanel { Margin = new Thickness(0, 0, 0, 2) };
            SetDock(modes, Dock.Right); headRow.Children.Add(modes); headRow.Children.Add(title);
            SetDock(headRow, Dock.Top); Children.Add(headRow);

            // the grid lines lie behind the bars and do not scroll
            scroll = new ScrollViewer { Content = canvas, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                                        Margin = new Thickness(AxisW, 0, 0, 0), Focusable = false };
            area.Children.Add(axis); area.Children.Add(scroll);
            area.SizeChanged += (s, e) => { if (e.HeightChanged) Draw(); };
            slider.Template = SliderTemplate;
            slider.SetResourceReference(Control.ForegroundProperty, ThemedDialogColors.WindowPanelTextBrushKey);

            var ramp = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            foreach (var x in new[] { 0, 0.5, 1 }) ramp.GradientStops.Add(new GradientStop(HeatColor(x), x));
            low.Margin = new Thickness(0, 0, 5, 0); high.Margin = new Thickness(5, 0, 0, 0);
            legend.Children.Add(low);
            legend.Children.Add(new Rectangle { Width = 80, Height = 8, RadiusX = 2, RadiusY = 2, Fill = ramp, VerticalAlignment = VerticalAlignment.Center });
            legend.Children.Add(high);
            var bottom = new DockPanel { Margin = new Thickness(0, 5, 0, 0) };
            SetDock(legend, Dock.Left); bottom.Children.Add(legend); bottom.Children.Add(note);
            SetDock(bottom, Dock.Bottom); Children.Add(bottom);
            SetDock(slider, Dock.Bottom); Children.Add(slider);
            Children.Add(area);                                    // the rest: the bars

            normal.Checked += (s, e) => Choose(false);
            heat.Checked += (s, e) => Choose(true);
            slider.Scroll += (s, e) => scroll.ScrollToHorizontalOffset(e.NewValue);
            scroll.ScrollChanged += (s, e) =>
            {
                slider.Maximum = scroll.ScrollableWidth; slider.ViewportSize = scroll.ViewportWidth;
                slider.LargeChange = Math.Max(1, scroll.ViewportWidth); slider.SmallChange = Pitch;
                slider.Value = scroll.HorizontalOffset;
                slider.Visibility = scroll.ScrollableWidth > 0.5 ? Visibility.Visible : Visibility.Collapsed;
            };
            PreviewMouseWheel += (s, e) =>
            {
                if (!(Parent is UIElement up)) return;
                e.Handled = true;                                  // the wheel scrolls the dialog, not the (sideways only) bars
                up.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent, Source = this });
            };
            ShowMode();
        }

        static TextBlock Small(double opacity) => new TextBlock { FontSize = 11, Opacity = opacity, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };

        /// <summary>Draws the bars. format / step: the labels of the height and their smallest unit; heatFormat / heatStep: those of the color.
        /// normalNote / heatNote: the line below the chart in the two modes.</summary>
        public void Show(string head, List<Bar> values, Func<double, string> format, double step,
                         Func<double, string> heatFormat, double heatStep, string normalNote, string heatNote)
        {
            data = values; this.normalNote = normalNote; this.heatNote = heatNote;
            title.Text = head;
            this.format = format; selected = -1;
            top = BarScale.Top(values.Select(b => b.Value), step);
            if (top <= 0) data = new List<Bar>();
            heatTop = BarScale.Top(data.Select(b => b.Heat ?? 0), heatStep);
            low.Text = heatFormat(0);
            high.Text = heatFormat(heatTop) + (data.Any(b => b.Heat > heatTop) ? " and more" : "");
            Draw();
        }

        // the axis and the bars in the height there is now
        void Draw()
        {
            axis.Children.Clear(); canvas.Children.Clear(); bars.Clear();
            if (area.ActualHeight > 0) plot = Math.Max(20, area.ActualHeight - Head - Foot);
            canvas.Height = Head + plot + Foot;
            if (top <= 0) { canvas.Width = 0; ShowMode(); return; }

            foreach (var share in new[] { 0, 0.5, 1 })
            {
                var y = Head + plot * (1 - share);
                var line = new Rectangle { Height = 1, Opacity = share == 0 ? 0.35 : 0.13, Width = 4000, SnapsToDevicePixels = true };
                line.SetResourceReference(Shape.FillProperty, ThemedDialogColors.WindowPanelTextBrushKey);
                Canvas.SetLeft(line, AxisW); Canvas.SetTop(line, y); axis.Children.Add(line);
                var text = Small(0.65); text.Text = format(top * share); text.Width = AxisW - 6; text.TextAlignment = TextAlignment.Right; text.TextWrapping = TextWrapping.NoWrap;
                Canvas.SetTop(text, y - 8); axis.Children.Add(text);
            }

            var lastCut = -9;
            for (int i = 0; i < data.Count; i++)
            {
                var b = data[i]; var index = i;
                // the whole column reacts to the mouse, also above a low bar
                var col = new Canvas { Width = Pitch, Height = Head + plot, Background = Brushes.Transparent, ToolTip = b.Tip, Cursor = BarClicked != null ? Cursors.Hand : null };
                var cut = b.Value > top * (1 + 1e-9);
                var h = cut ? plot + Cut : b.Value > 0 ? Math.Max(2, plot * b.Value / top) : 0;
                if (h > 0) col.Children.Add(new Path { Data = Outline(h, cut) });
                if (cut && i - lastCut > 2)                        // no room for the numbers of neighbours - they have the tooltip
                {
                    var t = Small(0.8); t.Text = format(b.Value); t.TextWrapping = TextWrapping.NoWrap;
                    Center(t, BarW / 2, i * Pitch); Canvas.SetTop(t, 0); col.Children.Add(t); lastCut = i;
                }
                col.MouseLeftButtonUp += (s, e) => BarClicked?.Invoke(index);
                Canvas.SetLeft(col, i * Pitch); canvas.Children.Add(col); bars.Add(col);
                if (b.Label != null)
                {
                    var l = Small(0.65); l.Text = b.Label; l.TextWrapping = TextWrapping.NoWrap; l.IsHitTestVisible = false;
                    Center(l, i * Pitch + BarW / 2, 0); Canvas.SetTop(l, Head + plot + 2); canvas.Children.Add(l);
                }
            }
            canvas.Width = data.Count * Pitch + 24;                // the last label may be wider than its bar
            ShowMode(); Fade();
        }

        // centred on x, but not left of the chart; offset: where the parent of the text starts in the chart
        static void Center(TextBlock t, double x, double offset)
        {
            t.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(t, Math.Max(-offset, x - t.DesiredSize.Width / 2));
        }

        // a bar with rounded upper corners; cut: with a slanted gap below its end
        Geometry Outline(double h, bool cut)
        {
            double y = Head + plot - h, bottom = Head + plot;
            var r = Math.Min(3, h);
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                var end = cut ? y + 15 : bottom;                   // where the upper part ends on the left side
                c.BeginFigure(new Point(0, end), true, true);
                c.LineTo(new Point(0, y + r), true, false);
                c.ArcTo(new Point(r, y), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
                c.LineTo(new Point(BarW - r, y), true, false);
                c.ArcTo(new Point(BarW, y + r), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
                c.LineTo(new Point(BarW, cut ? end - 5 : bottom), true, false);
                if (cut)
                {
                    c.BeginFigure(new Point(0, bottom), true, true);
                    c.LineTo(new Point(0, end + 4), true, false);
                    c.LineTo(new Point(BarW, end - 1), true, false);
                    c.LineTo(new Point(BarW, bottom), true, false);
                }
            }
            g.Freeze(); return g;
        }

        /// <summary>One bar stays, the others fade (an index outside: all stay).</summary>
        public void Select(int index)
        {
            selected = index;
            if (!Fade()) return;
            double left = index * Pitch, right = left + Pitch;
            if (left < scroll.HorizontalOffset) scroll.ScrollToHorizontalOffset(left);
            else if (right > scroll.HorizontalOffset + scroll.ViewportWidth) scroll.ScrollToHorizontalOffset(right - scroll.ViewportWidth);
        }

        bool Fade()
        {
            var one = selected >= 0 && selected < bars.Count;
            for (int i = 0; i < bars.Count; i++) bars[i].Opacity = !one || i == selected ? 1 : 0.3;
            return one;
        }

        /// <summary>The bar at the left edge (a table next to the chart was scrolled).</summary>
        public void ScrollTo(double index) => scroll.ScrollToHorizontalOffset(index * Pitch);

        // ------------------------------------------------------------------ Normal | Heatmap
        public bool Heatmap { get => heatmap; set { if (value != heatmap) { heatmap = value; ShowMode(); } } }

        void Choose(bool on)
        {
            if (setting || on == heatmap) return;
            Heatmap = on; HeatmapChanged?.Invoke(on);
        }

        void ShowMode()
        {
            setting = true; heat.IsChecked = heatmap; normal.IsChecked = !heatmap; setting = false;
            for (int i = 0; i < bars.Count; i++)
            {
                var fill = !heatmap ? Normal : data[i].Heat == null || heatTop <= 0 ? Unknown : Frozen(HeatColor(data[i].Heat.Value / heatTop));
                foreach (var p in bars[i].Children.OfType<Path>()) p.Fill = fill;
            }
            legend.Visibility = heatmap && heatTop > 0 ? Visibility.Visible : Visibility.Collapsed;
            note.Text = heatmap ? heatNote : normalNote;
        }

        // a slim scroll bar without arrows, in the text color of the theme
        static ControlTemplate sliderTemplate;
        static ControlTemplate SliderTemplate => sliderTemplate ?? (sliderTemplate = (ControlTemplate)XamlReader.Parse(
            "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ScrollBar'>" +
            "<ControlTemplate.Resources>" +
            "<ControlTemplate x:Key='page' TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate>" +
            "<ControlTemplate x:Key='thumb' TargetType='Thumb'><Border x:Name='b' Background='{TemplateBinding Foreground}' CornerRadius='3' Opacity='0.3'/>" +
            "<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Opacity' Value='0.5'/></Trigger>" +
            "<Trigger Property='IsDragging' Value='True'><Setter TargetName='b' Property='Opacity' Value='0.6'/></Trigger></ControlTemplate.Triggers></ControlTemplate>" +
            "</ControlTemplate.Resources>" +
            "<Grid Background='Transparent'><Border Background='{TemplateBinding Foreground}' CornerRadius='3' Opacity='0.08' Margin='0,1'/>" +
            "<Track x:Name='PART_Track' Margin='0,1'>" +
            "<Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageLeftCommand' Focusable='False' Template='{StaticResource page}'/></Track.DecreaseRepeatButton>" +
            "<Track.Thumb><Thumb MinWidth='24' Foreground='{Binding Foreground, RelativeSource={RelativeSource AncestorType=ScrollBar}}' Template='{StaticResource thumb}'/></Track.Thumb>" +
            "<Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageRightCommand' Focusable='False' Template='{StaticResource page}'/></Track.IncreaseRepeatButton>" +
            "</Track></Grid></ControlTemplate>"));
    }
}
