// TcAgent Chat - the layout around the input:
//  * a splitter between the conversation and the input: drag it to make the input taller or lower; the height is kept
//    (chat-backends.json "inputHeight"), a double-click gives the input back its own height (it grows with the text);
//  * the row under the input wraps when the window is narrow (FlowRow): Prompts and Attach on the left, the rest on the
//    right end of its line, Send always last;
//  * a thought cloud with the details of the running turn when the mouse rests on the thinking figure.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using Microsoft.VisualStudio.PlatformUI;

namespace TcAgentBridge
{
    public sealed partial class ChatControl
    {
        // ------------------------------------------------------------------ splitter between the conversation and the input
        const double MinConversation = 90, InputLines = 62, InputAutoMax = 220;
        readonly RowDefinition inputRow = new RowDefinition { Height = GridLength.Auto };
        double inputHeight;            // 0: the input grows with its text (up to 220 px); otherwise the height the user dragged

        // per window, not static: a template belongs to the thread that parsed it, and the static fields of ChatControl may be
        // first touched on another thread (the window then could not be created)
        readonly ControlTemplate GripTemplate = (ControlTemplate)XamlReader.Parse(
            "<ControlTemplate TargetType='GridSplitter' xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>" +
            "<Border Background='Transparent'><Border x:Name='g' Width='36' Height='3' CornerRadius='1.5' Background='#C0808080' Opacity='0.4'/></Border>" +
            "<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='g' Property='Opacity' Value='1'/></Trigger>" +
            "<Trigger Property='IsDragging' Value='True'><Setter TargetName='g' Property='Opacity' Value='1'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");

        /// <summary>The conversation (top) and the input part (bottom) with a splitter between them.</summary>
        FrameworkElement SplitInput(FrameworkElement area, FrameworkElement bottom, FrameworkElement field)
        {
            var g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = MinConversation });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(inputRow);
            var split = new GridSplitter
            {
                Height = 6, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Center, Focusable = false,
                ResizeDirection = GridResizeDirection.Rows, ResizeBehavior = GridResizeBehavior.PreviousAndNext, ShowsPreview = false,
                Cursor = Cursors.SizeNS, Template = GripTemplate, ToolTip = "Drag to make the input taller or lower · double-click: its own height again"
            };
            Grid.SetRow(area, 0); Grid.SetRow(split, 1); Grid.SetRow(bottom, 2);
            g.Children.Add(area); g.Children.Add(split); g.Children.Add(bottom);

            // the input keeps about three lines, the conversation stays usable
            split.PreviewMouseLeftButtonDown += (s, e) =>
            {
                if (e.ClickCount > 1) return;
                var now = inputRow.ActualHeight;
                inputRow.MinHeight = Math.Min(now, Math.Max(0, bottom.ActualHeight - field.ActualHeight) + InputLines);
                inputRow.Height = new GridLength(now);
                input.MaxHeight = double.PositiveInfinity;
            };
            split.DragCompleted += (s, e) => { inputHeight = Math.Round(inputRow.ActualHeight); ApplyInputHeight(); SaveInputHeight(); };
            split.MouseDoubleClick += (s, e) => { inputHeight = 0; ApplyInputHeight(); SaveInputHeight(); e.Handled = true; };
            g.SizeChanged += (s, e) => LimitInputRow(g);
            return g;
        }

        void LimitInputRow(FrameworkElement g)
        {
            // a low window: the conversation keeps its minimum, the input gives way (the saved height stays)
            inputRow.MaxHeight = inputHeight > 0 && g.ActualHeight > 0 ? Math.Max(inputRow.MinHeight, g.ActualHeight - MinConversation - 6) : double.PositiveInfinity;
        }

        void ApplyInputHeight()
        {
            if (inputHeight > 0) { inputRow.Height = new GridLength(inputHeight); input.MaxHeight = double.PositiveInfinity; }
            else { inputRow.Height = GridLength.Auto; inputRow.MinHeight = 0; inputRow.MaxHeight = double.PositiveInfinity; input.MaxHeight = InputAutoMax; }
        }

        void ReadInputHeight(Dictionary<string, object> js)
        {
            inputHeight = 0;
            try { if (js.TryGetValue("inputHeight", out var h) && h != null) inputHeight = Math.Max(0, Convert.ToDouble(h, CultureInfo.InvariantCulture)); } catch { }
            ApplyInputHeight();
        }

        void SaveInputHeight()
        {
            try
            {
                if (!File.Exists(SettingsFile)) return;            // setup-clients.ps1 writes the full template later
                var ser = new JavaScriptSerializer();
                var js = ser.Deserialize<Dictionary<string, object>>(File.ReadAllText(SettingsFile));
                if (inputHeight > 0) js["inputHeight"] = (int)inputHeight; else if (!js.Remove("inputHeight")) return;
                File.WriteAllText(SettingsFile, Indent(ser.Serialize(js)), new UTF8Encoding(false));
                settingsStamp = File.GetLastWriteTimeUtc(SettingsFile);     // our own change - nothing to reload
            }
            catch (Exception ex) { status.Text = "Could not remember the height of the input: " + ex.Message; }
        }

        // ------------------------------------------------------------------ the thought cloud of the thinking figure
        readonly ControlTemplate CloudTemplate = (ControlTemplate)XamlReader.Parse(
            "<ControlTemplate TargetType='ToolTip' xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'>" +
            "<Grid><Grid.RowDefinitions><RowDefinition/><RowDefinition Height='22'/></Grid.RowDefinitions>" +
            "<Border CornerRadius='16' BorderThickness='1.5' BorderBrush='{TemplateBinding BorderBrush}' Background='{TemplateBinding Background}' Padding='14,9,14,10'>" +
            "<ContentPresenter/></Border>" +
            "<Ellipse Grid.Row='1' Width='10' Height='10' HorizontalAlignment='Left' VerticalAlignment='Top' Margin='20,3,0,0' StrokeThickness='1.5' " +
            "Stroke='{TemplateBinding BorderBrush}' Fill='{TemplateBinding Background}'/>" +
            "<Ellipse Grid.Row='1' Width='6' Height='6' HorizontalAlignment='Left' VerticalAlignment='Top' Margin='14,14,0,0' StrokeThickness='1.5' " +
            "Stroke='{TemplateBinding BorderBrush}' Fill='{TemplateBinding Background}'/></Grid></ControlTemplate>");

        ToolTip thinkingTip;
        readonly Grid thinkingInfo = new Grid { MaxWidth = 340 };
        volatile ToolCall runningCall;            // the last tool call that started (reader thread)
        int turnFails;
        string workflowName, workflowStep;        // the running workflow, as the agent reported it with tc_workflow
        int workflowSteps;

        ToolTip ThinkingTip()
        {
            if (thinkingTip != null) return thinkingTip;
            thinkingTip = new ToolTip { Template = CloudTemplate, Content = thinkingInfo, Placement = PlacementMode.Top, HasDropShadow = false, BorderBrush = DimBrush };
            thinkingTip.SetResourceReference(BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
            thinkingTip.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            thinkingTip.Opened += (s, e) => UpdateThinkingInfo();
            thinkingInfo.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            thinkingInfo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            return thinkingTip;
        }

        /// <summary>The figure of the running answer gets the thought cloud; the other figures say "TcAgent".</summary>
        void SetThinkingFigure(FrameworkElement thoughts, bool on)
        {
            if (!(thoughts?.Tag is FrameworkElement avatar)) return;
            if (on)
            {
                avatar.ToolTip = ThinkingTip();
                ToolTipService.SetShowDuration(avatar, int.MaxValue);
                ToolTipService.SetInitialShowDelay(avatar, 250);
            }
            else
            {
                if (thinkingTip != null) thinkingTip.IsOpen = false;
                avatar.ToolTip = "TcAgent";
                avatar.ClearValue(ToolTipService.ShowDurationProperty);
                avatar.ClearValue(ToolTipService.InitialShowDelayProperty);
            }
        }

        /// <summary>A tool call starts: remember the workflow the agent reports (reader thread).</summary>
        void NoteWorkflow(string name, Dictionary<string, object> input)
        {
            if (name != "tc_workflow" || input == null) return;
            string S(string k) => input.TryGetValue(k, out var v) ? Convert.ToString(v, CultureInfo.InvariantCulture) : null;
            switch ((S("action") ?? "").ToLowerInvariant())
            {
                case "start": workflowName = S("name"); workflowStep = null; workflowSteps = 0; break;
                case "step": if (workflowName != null) { workflowSteps++; workflowStep = S("step"); } break;
                case "finish": workflowName = null; workflowStep = null; workflowSteps = 0; break;
            }
        }

        void ResetWorkflow() { workflowName = null; workflowStep = null; workflowSteps = 0; }

        /// <summary>The lines of the thought cloud, from the values the status line uses and a few more.</summary>
        void UpdateThinkingInfo()
        {
            if (thinkingTip != null && thinkingTip.IsOpen) FillThinkingInfo();
        }

        void FillThinkingInfo()
        {
            var lines = new List<KeyValuePair<string, string>>();
            var call = runningCall;
            string now;
            if (status.Text.StartsWith("Waiting for your answer")) now = "waits for your answer";
            else if (call != null && call.End < 0) now = call.Name + (string.IsNullOrEmpty(call.Args) ? "" : "  " + Short(call.Args, 90));
            else now = turnTools > 0 ? "thinks about the results" : "thinks";
            lines.Add(new KeyValuePair<string, string>("Now", now));
            var sec = (DateTime.Now - turnStart).TotalSeconds;
            lines.Add(new KeyValuePair<string, string>("Time", sec < 60 ? $"{sec:0} s" : $"{(int)(sec / 60)} min {sec % 60:00} s"));
            var tools = $"{turnTools}" + (turnFails > 0 ? $" ({turnFails} failed)" : "");
            if (lastTool != null && !(call != null && call.End < 0)) tools += " · last: " + lastTool;
            lines.Add(new KeyValuePair<string, string>("Tool calls", tools));
            var model = modelBox.Visibility == Visibility.Visible ? modelBox.Selected?.Name : null;
            var effort = effortBox.Visibility == Visibility.Visible ? effortBox.Selected?.Name : null;
            lines.Add(new KeyValuePair<string, string>("Agent", workingName + (model != null ? " · " + model : "") + (effort != null ? " · " + effort : "")));
            long? used, size;
            lock (tokenLock) { used = contextUsed; size = contextSize; }
            if (used != null)
                lines.Add(new KeyValuePair<string, string>("Context", size > 0 ? $"{Math.Min(100, 100.0 * used.Value / size.Value):0} % ({K(used)} of {K(size)} tokens)" : K(used) + " tokens"));
            if (workflowName != null)
                lines.Add(new KeyValuePair<string, string>("Workflow", workflowName + (workflowSteps > 0 ? $" · {workflowSteps} step{(workflowSteps == 1 ? "" : "s")} done" : "")
                                                                       + (workflowStep != null ? " (last: " + workflowStep + ")" : "")));

            thinkingInfo.Children.Clear(); thinkingInfo.RowDefinitions.Clear();
            int r = 0;
            void Add(UIElement e, int col, int span = 1)
            {
                while (thinkingInfo.RowDefinitions.Count <= r) thinkingInfo.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Grid.SetRow(e, r); Grid.SetColumn(e, col); Grid.SetColumnSpan(e, span);
                thinkingInfo.Children.Add(e);
            }
            Add(new TextBlock { Text = (string.IsNullOrEmpty(workingName) ? "TcAgent" : workingName) + " is thinking …", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) }, 0, 2); r++;
            foreach (var l in lines)
            {
                Add(new TextBlock { Text = l.Key, Opacity = 0.65, Margin = new Thickness(0, 1, 10, 1) }, 0);
                Add(new TextBlock { Text = l.Value, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 1) }, 1); r++;
            }
            Add(new TextBlock { Text = "Esc stops the agent", Opacity = 0.55, FontSize = 11, Margin = new Thickness(0, 5, 0, 0) }, 0, 2);
        }
    }

    /// <summary>
    /// A row of controls that wraps when it is too narrow. The children from <see cref="RightFrom"/> on keep to the right end
    /// of their line (so the last one, Send, is always at the right end); the others start on the left.
    /// </summary>
    sealed class FlowRow : Panel
    {
        public int RightFrom;
        List<List<int>> lines = new List<List<int>>();

        List<List<int>> Break(double width)
        {
            var result = new List<List<int>>(); var line = new List<int>(); double x = 0;
            for (int i = 0; i < InternalChildren.Count; i++)
            {
                var c = InternalChildren[i];
                if (c.Visibility == Visibility.Collapsed) continue;
                var w = c.DesiredSize.Width;
                if (line.Count > 0 && x + w > width + 0.5) { result.Add(line); line = new List<int>(); x = 0; }
                line.Add(i); x += w;
            }
            if (line.Count > 0) result.Add(line);
            return result;
        }

        protected override Size MeasureOverride(Size available)
        {
            foreach (UIElement c in InternalChildren) c.Measure(new Size(available.Width, double.PositiveInfinity));
            lines = Break(available.Width);
            double w = 0, h = 0;
            foreach (var l in lines)
            {
                w = Math.Max(w, l.Sum(i => InternalChildren[i].DesiredSize.Width));
                h += l.Max(i => InternalChildren[i].DesiredSize.Height);
            }
            return new Size(double.IsInfinity(available.Width) ? w : Math.Min(w, available.Width), h);
        }

        protected override Size ArrangeOverride(Size final)
        {
            lines = Break(final.Width);
            double y = 0;
            foreach (var l in lines)
            {
                var h = l.Max(i => InternalChildren[i].DesiredSize.Height);
                double left = 0, right = final.Width - l.Where(i => i >= RightFrom).Sum(i => InternalChildren[i].DesiredSize.Width);
                foreach (var i in l)
                {
                    var c = InternalChildren[i]; var d = c.DesiredSize;
                    var w = Math.Min(d.Width, final.Width);
                    double x;
                    if (i >= RightFrom) { x = Math.Max(left, right); right = x + w; }
                    else { x = left; }
                    if (i < RightFrom) left += w; else left = Math.Max(left, x + w);
                    c.Arrange(new Rect(x, y + (h - d.Height) / 2, w, d.Height));
                }
                y += h;
            }
            // collapsed children still get an arrange
            foreach (UIElement c in InternalChildren) if (c.Visibility == Visibility.Collapsed) c.Arrange(new Rect());
            return new Size(final.Width, y);
        }
    }
}
