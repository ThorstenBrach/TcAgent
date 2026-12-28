// TcAgent Chat - the list of the messages. A StackPanel lays out all of them for every step of a resize; with a long
// conversation that blocked the whole IDE for seconds (TcAgent-internal#682). Here only the messages in the view follow
// the new width at once (when they are expensive: as soon as the width rests), the others keep their old layout and
// follow in small slices while the IDE is idle. What the user reads stays where it is. The rules are in MessageRows.cs.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace TcAgentBridge
{
    sealed class MessagePanel : Panel
    {
        sealed class Row { public double Width, Top, Height; public Visibility Shown; }

        readonly ScrollViewer scroller;
        readonly Dictionary<UIElement, Row> rows = new Dictionary<UIElement, Row>();
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly DispatcherTimer timer;
        double width = double.NaN;
        TimeSpan lastChange = TimeSpan.FromDays(-1);
        bool resizing;
        double nearCost;                        // ms, the visible messages at the last new width
        bool keepEnd; UIElement keepRow; double keepRest;     // what stays in place: the end, or a row and how far it is scrolled
        double sumNear, sumRest; int sumRows;   // for the log

        /// <summary>Called before a message is laid out for a width (the user's bubbles get their greatest width).</summary>
        public Action<UIElement, double> BeforeMeasure;
        public Action<string> Log;

        public MessagePanel(ScrollViewer scroller)
        {
            this.scroller = scroller;
            timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(30) };
            timer.Tick += (s, e) => Follow();
            scroller.ScrollChanged += (s, e) => { if (e.VerticalChange != 0 && !Waiting && StaleNear()) InvalidateMeasure(); };
            IsVisibleChanged += (s, e) => { if (IsVisible && AnyStale()) timer.Start(); };
        }

        static bool Same(double a, double b) => Math.Abs(a - b) < 0.5;
        double ViewTop => scroller.VerticalOffset - Margin.Top;
        bool Waiting => resizing && nearCost > MessageRows.LiveCost && clock.Elapsed - lastChange < MessageRows.Resizing;
        bool Stale(UIElement e) => rows.TryGetValue(e, out var r) && !Same(r.Width, width);
        bool AnyStale() => InternalChildren.Cast<UIElement>().Any(Stale);
        bool StaleNear() => InternalChildren.Cast<UIElement>().Any(e => Stale(e) && IsNear(rows[e]));
        bool IsNear(Row r) => MessageRows.Near(r.Top, r.Height, ViewTop, scroller.ViewportHeight);

        void MeasureRow(UIElement e)
        {
            BeforeMeasure?.Invoke(e, width);
            e.Measure(new Size(width, double.PositiveInfinity));
            if (!rows.TryGetValue(e, out var r)) rows[e] = r = new Row { Top = double.MaxValue / 4 };
            r.Width = width; r.Shown = e.Visibility;
        }

        protected override Size MeasureOverride(Size available)
        {
            if (!Same(available.Width, width))
            {
                if (!double.IsNaN(width)) resizing = clock.Elapsed - lastChange < MessageRows.Resizing;
                width = available.Width;
                lastChange = clock.Elapsed;
            }
            var wait = Waiting;
            var stale = false; var measured = 0;
            var cost = new Stopwatch();
            double height = 0, widest = 0;
            foreach (UIElement e in InternalChildren)
            {
                if (!rows.TryGetValue(e, out var r) || !e.IsMeasureValid || r.Shown != e.Visibility) MeasureRow(e);
                else if (!Same(r.Width, width))
                {
                    if (!wait && IsNear(r))
                    {
                        Keep();
                        cost.Start(); MeasureRow(e); cost.Stop();
                        measured++;
                    }
                    else stale = true;
                }
                height += e.DesiredSize.Height;
                widest = Math.Max(widest, e.DesiredSize.Width);
            }
            if (measured > 0)
            {
                nearCost = cost.Elapsed.TotalMilliseconds;
                sumNear += nearCost; sumRows += measured;
                // the time the layout took does not count as a pause of the mouse
                if (resizing || nearCost > MessageRows.LiveCost) lastChange = clock.Elapsed;
            }
            if (stale && !timer.IsEnabled) timer.Start();
            return new Size(Math.Min(widest, width), height);
        }

        protected override Size ArrangeOverride(Size final)
        {
            double y = 0;
            foreach (UIElement e in InternalChildren)
            {
                var h = e.DesiredSize.Height;
                rows.TryGetValue(e, out var r);
                // a message with the old layout keeps its old width, else its text would be laid out here
                e.Arrange(new Rect(0, y, r != null && !Same(r.Width, width) ? r.Width : final.Width, h));
                if (r != null) { r.Top = y; r.Height = h; }
                y += h;
            }
            Restore();
            return final;
        }

        // the width rests: first the messages in the view, then the others in slices, the nearest first
        void Follow()
        {
            if (!IsVisible) { timer.Stop(); return; }
            if (clock.Elapsed - lastChange < MessageRows.Settled) return;
            resizing = false;
            if (StaleNear()) { InvalidateMeasure(); return; }
            var stale = InternalChildren.Cast<UIElement>().Where(Stale).ToList();
            if (stale.Count == 0)
            {
                timer.Stop();
                if (sumNear + sumRest > 200) Log?.Invoke($"Chat: {sumRows} messages laid out for a new width, in the view {sumNear:0} ms, the others in slices {sumRest:0} ms");
                sumNear = sumRest = 0; sumRows = 0;
                return;
            }
            if (Mouse.LeftButton == MouseButtonState.Pressed) return;      // a splitter or the scroll bar is still being dragged
            Keep();
            var cost = Stopwatch.StartNew();
            foreach (var i in MessageRows.ByDistance(stale.Select(e => (rows[e].Top, rows[e].Height)).ToList(), ViewTop, scroller.ViewportHeight))
            {
                MeasureRow(stale[i]); sumRows++;
                if (cost.Elapsed.TotalMilliseconds > MessageRows.Slice) break;
            }
            sumRest += cost.Elapsed.TotalMilliseconds;
            InvalidateMeasure();
        }

        void Keep()
        {
            if (keepEnd || keepRow != null) return;
            if (scroller.ScrollableHeight - scroller.VerticalOffset <= 40) { keepEnd = true; return; }
            var known = InternalChildren.Cast<UIElement>().Where(rows.ContainsKey).ToList();
            var i = MessageRows.First(known.Select(e => (rows[e].Top, rows[e].Height)).ToList(), ViewTop);
            if (i < 0) return;
            keepRow = known[i]; keepRest = ViewTop - rows[keepRow].Top;
        }

        void Restore()
        {
            if (keepEnd) scroller.ScrollToEnd();
            else if (keepRow != null && rows.TryGetValue(keepRow, out var r))
            {
                var to = Math.Max(0, r.Top + Math.Min(keepRest, r.Height) + Margin.Top);
                if (!Same(to, scroller.VerticalOffset)) scroller.ScrollToVerticalOffset(to);
            }
            keepEnd = false; keepRow = null;
        }

        protected override void OnVisualChildrenChanged(DependencyObject added, DependencyObject removed)
        {
            base.OnVisualChildrenChanged(added, removed);
            if (removed is UIElement e) { rows.Remove(e); if (keepRow == e) keepRow = null; }
        }
    }
}
