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

        // ------------------------------------------------------------------ icons of the VS image catalog in our own menus
        // CrispImage and the moniker by reflection: the XAE Shell build has no reference to the ImageMoniker type; outside VS
        // (no image service) there is simply no icon
        static readonly Guid CatalogGuid = new Guid("ae27a6b0-e345-4288-96df-5eaf394ee369");

        static Type LoadedType(string name) =>
            AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetName().Name.StartsWith("Microsoft.VisualStudio", StringComparison.Ordinal))
                     .Select(a => { try { return a.GetType(name, false); } catch { return null; } }).FirstOrDefault(t => t != null);

        /// <summary>A 16 px image of the VS image catalog (KnownImageIds id), or null.</summary>
        static FrameworkElement CatalogIcon(int id)
        {
            try
            {
                var t = LoadedType("Microsoft.VisualStudio.Imaging.CrispImage");
                var p = t?.GetProperty("Moniker");
                if (p == null) return null;
                var img = (FrameworkElement)Activator.CreateInstance(t);
                img.Width = img.Height = 16;
                var m = Activator.CreateInstance(p.PropertyType);
                p.PropertyType.GetField("Guid").SetValue(m, CatalogGuid);
                p.PropertyType.GetField("Id").SetValue(m, id);
                p.SetValue(img, m);
                return img;
            }
            catch { return null; }
        }

        /// <summary>The icons of a menu in the colours of its background (dark theme: light icons), as VS does in its own menus.
        /// The colour is VS's menu colour (the menu's own Background can be the light WPF default even when the theme draws it
        /// dark), set on the menu and on every icon of it and its submenus (TcAgent-internal#621).</summary>
        void ThemeIcons(Control menu)
        {
            try
            {
                var dp = LoadedType("Microsoft.VisualStudio.PlatformUI.ImageThemingUtilities")?.GetField("ImageBackgroundColorProperty")?.GetValue(null) as DependencyProperty;
                if (dp == null) return;
                Color? back = TryFindResource(EnvironmentColors.CommandBarMenuBackgroundGradientBeginColorKey) as Color?;
                if (back == null || back.Value.A < 200) back = (TryFindResource(EnvironmentColors.ToolWindowBackgroundBrushKey) as SolidColorBrush)?.Color;
                if (back == null) return;
                menu.SetValue(dp, back.Value);
                void Icons(ItemsControl items)
                {
                    foreach (var mi in items.Items.OfType<MenuItem>())
                    {
                        if (mi.Icon is DependencyObject icon) icon.SetValue(dp, back.Value);
                        Icons(mi);
                    }
                }
                if (menu is ItemsControl ic) Icons(ic);
            }
            catch { }
        }

        // ------------------------------------------------------------------ the thought cloud of the thinking figure
        static ControlTemplate cloudTemplate;       // created on the UI thread with the first use
        static ControlTemplate CloudTemplate => cloudTemplate ?? (cloudTemplate = (ControlTemplate)XamlReader.Parse(
            "<ControlTemplate TargetType='ToolTip' xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'>" +
            "<Grid><Grid.RowDefinitions><RowDefinition/><RowDefinition Height='22'/></Grid.RowDefinitions>" +
            "<Border CornerRadius='16' BorderThickness='1.5' BorderBrush='{TemplateBinding BorderBrush}' Background='{TemplateBinding Background}' Padding='14,9,14,10'>" +
            "<ContentPresenter/></Border>" +
            "<Ellipse Grid.Row='1' Width='10' Height='10' HorizontalAlignment='Left' VerticalAlignment='Top' Margin='20,3,0,0' StrokeThickness='1.5' " +
            "Stroke='{TemplateBinding BorderBrush}' Fill='{TemplateBinding Background}'/>" +
            "<Ellipse Grid.Row='1' Width='6' Height='6' HorizontalAlignment='Left' VerticalAlignment='Top' Margin='14,14,0,0' StrokeThickness='1.5' " +
            "Stroke='{TemplateBinding BorderBrush}' Fill='{TemplateBinding Background}'/></Grid></ControlTemplate>"));

        /// <summary>A tooltip in the look of the clouds of the chat, in the colours of the theme.</summary>
        internal static ToolTip Cloud(object content)
        {
            var tip = new ToolTip { Template = CloudTemplate, Content = content, HasDropShadow = false, BorderBrush = DimBrush };
            tip.SetResourceReference(BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
            tip.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            return tip;
        }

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
                case "start": workflowName = S("name"); workflowStep = null; workflowSteps = 0; turnWorkflow = workflowName; break;
                case "step": if (workflowName != null) { workflowSteps++; workflowStep = S("step"); } break;
                case "finish": workflowName = null; workflowStep = null; workflowSteps = 0; break;
            }
        }

        void ResetWorkflow() { workflowName = null; workflowStep = null; workflowSteps = 0; lock (turnCalls) turnKnowledge.Reset(); }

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

            FillCloud(thinkingInfo, (string.IsNullOrEmpty(workingName) ? "TcAgent" : workingName) + " is thinking …", lines, "Esc stops the agent");
        }

        /// <summary>The content of a thought cloud: a heading, lines "label  value", a note in small print.</summary>
        internal static void FillCloud(Grid g, string head, List<KeyValuePair<string, string>> lines, string foot)
        {
            g.Children.Clear(); g.RowDefinitions.Clear();
            if (g.ColumnDefinitions.Count == 0)
            {
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            }
            int r = 0;
            void Add(UIElement e, int col, int span = 1)
            {
                while (g.RowDefinitions.Count <= r) g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Grid.SetRow(e, r); Grid.SetColumn(e, col); Grid.SetColumnSpan(e, span);
                g.Children.Add(e);
            }
            Add(new TextBlock { Text = head, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) }, 0, 2); r++;
            foreach (var l in lines)
            {
                Add(new TextBlock { Text = l.Key, Opacity = 0.65, Margin = new Thickness(0, 1, 10, 1) }, 0);
                Add(new TextBlock { Text = l.Value, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 1) }, 1); r++;
            }
            if (foot != null) Add(new TextBlock { Text = foot, Opacity = 0.55, FontSize = 11, Margin = new Thickness(0, 5, 0, 0), TextWrapping = TextWrapping.Wrap }, 0, 2);
        }

        // ------------------------------------------------------------------ the cloud of a finished answer: its statistics
        /// <summary>The numbers of one question: what the token window shows for it, plus time, tool calls and the agent.</summary>
        sealed class TurnStats
        {
            public string Backend, Model, Effort;
            public double? Seconds; public int? Tools, Fails; public bool Stopped;
            public long? In, Out, CacheRead, CacheWrite, Context, Window; public double? Cost;
            public readonly List<KeyValuePair<string, int>> Results = new List<KeyValuePair<string, int>>();   // tool, result characters
        }

        /// <summary>The figure of the answer that is being written (the turn ends: it gets the statistics).</summary>
        FrameworkElement WorkingFigure() => workingThoughts?.Tag as FrameworkElement;

        /// <summary>The figure of the last answer in the conversation.</summary>
        FrameworkElement LastFigure() =>
            msgs.Children.OfType<Grid>().Reverse().Select(g => g.Children.OfType<Canvas>().FirstOrDefault()?.Tag as FrameworkElement).FirstOrDefault(x => x != null);

        /// <summary>The numbers of the turn that just ended (UI thread, after RecordTokens).</summary>
        TurnStats CurrentStats(double seconds)
        {
            var st = new TurnStats
            {
                Backend = workingName, Seconds = seconds, Tools = turnTools, Fails = turnFails, Stopped = stoppedByUser,
                Model = modelBox.Visibility == Visibility.Visible ? modelBox.Selected?.Name : null,
                Effort = effortBox.Visibility == Visibility.Visible ? effortBox.Selected?.Name : null
            };
            lock (tokenLock)
            {
                var t = CurrentTokens();
                if (t != null) { st.In = t.In; st.Out = t.Out; st.CacheRead = t.CacheRead; st.CacheWrite = t.CacheWrite; st.Cost = t.Cost; st.Results.AddRange(t.Tools); }
                st.Context = contextUsed; st.Window = contextSize;
            }
            return st;
        }

        /// <summary>The numbers of every question of a saved conversation, in the order of its questions.</summary>
        static List<TurnStats> SavedStats(TcAgent.ChatHistory.Conversation c)
        {
            var list = new List<TurnStats>();
            TurnStats st = null; int fails = 0;
            long? L(Dictionary<string, object> d, string k)
            {
                if (d == null || !d.TryGetValue(k, out var v) || v == null) return null;
                try { return Convert.ToInt64(v, CultureInfo.InvariantCulture); } catch { return null; }
            }
            foreach (var e in c.Entries)
            {
                switch (e.Type)
                {
                    case "question": st = new TurnStats { Backend = c.Backend }; fails = 0; list.Add(st); break;
                    case "tool": if (st != null && e.Data != null && e.Data.TryGetValue("ok", out var ok) && ok is bool b && !b) fails++; break;
                    case "stopped": if (st != null) st.Stopped = true; break;
                    case "answer":
                        if (st == null) break;
                        var sec = L(e.Data, "seconds"); if (sec != null) st.Seconds = sec;
                        st.Tools = (int?)L(e.Data, "tools"); st.Fails = (int?)L(e.Data, "fails") ?? fails;
                        st.Model = e.S("model"); st.Effort = e.S("effort"); st.Backend = e.S("backend") ?? st.Backend;
                        break;
                    case "tokens":
                        if (st == null) break;
                        st.In = L(e.Data, "in"); st.Out = L(e.Data, "out"); st.CacheRead = L(e.Data, "cacheRead"); st.CacheWrite = L(e.Data, "cacheWrite");
                        st.Context = L(e.Data, "context"); st.Window = L(e.Data, "window");
                        if (e.Data.TryGetValue("cost", out var co) && co != null) try { st.Cost = Convert.ToDouble(co, CultureInfo.InvariantCulture); } catch { }
                        if (e.Data.TryGetValue("tools", out var tl) && tl is System.Collections.IEnumerable items && !(tl is string))
                            foreach (var x in items.OfType<IDictionary<string, object>>())
                                st.Results.Add(new KeyValuePair<string, int>(x.TryGetValue("name", out var n) ? Convert.ToString(n) : "tool", (int)(L(new Dictionary<string, object>(x), "chars") ?? 0)));
                        break;
                }
            }
            return list;
        }

        /// <summary>The figure of a finished answer: resting the mouse on it shows the statistics of its question.</summary>
        void SetFinishedFigure(FrameworkElement avatar, TurnStats st)
        {
            if (avatar == null || st == null) return;
            var grid = new Grid { MaxWidth = 360 };
            var tip = new ToolTip { Template = CloudTemplate, Content = grid, Placement = PlacementMode.Top, HasDropShadow = false, BorderBrush = DimBrush };
            tip.SetResourceReference(BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
            tip.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            tip.Opened += (s, e) => FillStats(grid, st);
            FillStats(grid, st);
            avatar.ToolTip = tip;
            ToolTipService.SetShowDuration(avatar, int.MaxValue);
            ToolTipService.SetInitialShowDelay(avatar, 250);
        }

        static void FillStats(Grid g, TurnStats st)
        {
            var lines = new List<KeyValuePair<string, string>>();
            void Line(string k, string v) { if (!string.IsNullOrEmpty(v)) lines.Add(new KeyValuePair<string, string>(k, v)); }
            string Time(double s) => s < 60 ? $"{s:0} s" : $"{(int)(s / 60)} min {s % 60:00} s";
            if (st.Seconds != null) Line("Time", Time(st.Seconds.Value) + (st.Stopped ? " (stopped)" : ""));
            if (st.Tools != null) Line("Tool calls", $"{st.Tools}" + (st.Fails > 0 ? $" ({st.Fails} failed)" : ""));
            Line("Agent", string.Join(" · ", new[] { st.Backend, st.Model, st.Effort }.Where(x => !string.IsNullOrEmpty(x))));
            if (st.In != null || st.Out != null)
            {
                Line("Tokens", $"{K(st.In)} in · {K(st.Out)} out");
                if (st.CacheRead != null || st.CacheWrite != null) Line("Cache", $"{K(st.CacheRead)} read · {K(st.CacheWrite)} written");
            }
            if (st.Cost != null) Line("Cost", "$" + st.Cost.Value.ToString(st.Cost.Value < 0.1 ? "0.0000" : "0.00", CultureInfo.InvariantCulture));
            if (st.Context != null)
                Line("Context", (st.Window > 0 ? $"{Math.Min(100, 100.0 * st.Context.Value / st.Window.Value):0} % ({K(st.Context)} of {K(st.Window)} tokens)" : K(st.Context) + " tokens") + " at the end");
            var big = st.Results.GroupBy(r => r.Key).Select(x => new KeyValuePair<string, int>(x.Key, x.Sum(r => r.Value))).OrderByDescending(x => x.Value).Take(3).ToList();
            if (big.Count > 0 && big[0].Value > 0) Line("Largest results", string.Join(", ", big.Where(x => x.Value > 0).Select(x => $"{x.Key} {K(x.Value)} chars")));
            var none = st.In == null && st.Out == null && st.Context == null;
            FillCloud(g, "This answer", lines, none ? "No token numbers: the backend did not report them." : null);
        }
    }

    /// <summary>
    /// A row of controls that wraps when it is too narrow. On one line: the children from <see cref="RightFrom"/> on keep to the
    /// right end. When it wraps, the children before <see cref="TailFrom"/> are laid out in columns (each column as wide as its
    /// widest child), so the lines start at the same places (Thorsten 2026-12-20: "wild" before); the tail (Stop, Send) stays
    /// at the right end of the last line.
    /// </summary>
    sealed class FlowRow : Panel
    {
        public int RightFrom;
        public int TailFrom = int.MaxValue;

        List<(int Index, Rect Rect)> Layout(double width)
        {
            var res = new List<(int, Rect)>();
            var vis = Enumerable.Range(0, InternalChildren.Count).Where(i => InternalChildren[i].Visibility != Visibility.Collapsed).ToList();
            if (vis.Count == 0) return res;
            Size D(int i) => InternalChildren[i].DesiredSize;
            double total = vis.Sum(i => D(i).Width);
            if (double.IsInfinity(width) || total <= width + 0.5)
            {
                // one line: the left group from the left, the rest to the right end
                double h = vis.Max(i => D(i).Height), left = 0;
                double right = (double.IsInfinity(width) ? total : width) - vis.Where(i => i >= RightFrom).Sum(i => D(i).Width);
                foreach (var i in vis)
                {
                    double x = i >= RightFrom ? Math.Max(left, right) : left;
                    if (i >= RightFrom) right = x + D(i).Width;
                    left = Math.Max(left, x + D(i).Width);
                    res.Add((i, new Rect(x, (h - D(i).Height) / 2, D(i).Width, D(i).Height)));
                }
                return res;
            }
            var body = vis.Where(i => i < TailFrom).ToList();
            var tail = vis.Where(i => i >= TailFrom).ToList();
            // the most columns that fit
            int cols = Math.Max(1, body.Count);
            double[] colW = null;
            for (; cols >= 1; cols--)
            {
                colW = new double[cols];
                for (int k = 0; k < body.Count; k++) colW[k % cols] = Math.Max(colW[k % cols], D(body[k]).Width);
                if (colW.Sum() <= width + 0.5 || cols == 1) break;
            }
            int rows = (body.Count + cols - 1) / cols;
            double y = 0;
            for (int r = 0; r < rows; r++)
            {
                var line = body.Skip(r * cols).Take(cols).ToList();
                double h = line.Max(i => D(i).Height), x = 0;
                bool last = r == rows - 1;
                double tailW = tail.Sum(i => D(i).Width);
                double used = colW.Take(line.Count).Sum();
                bool tailHere = last && tail.Count > 0 && used + tailW <= width + 0.5;
                if (tailHere) h = Math.Max(h, tail.Max(i => D(i).Height));
                for (int k = 0; k < line.Count; k++)
                {
                    var d = D(line[k]);
                    res.Add((line[k], new Rect(x, y + (h - d.Height) / 2, Math.Min(d.Width, width), d.Height)));
                    x += colW[k];
                }
                if (tailHere)
                {
                    double tx = width - tailW;
                    foreach (var i in tail) { res.Add((i, new Rect(tx, y + (h - D(i).Height) / 2, D(i).Width, D(i).Height))); tx += D(i).Width; }
                    tail.Clear();
                }
                y += h;
            }
            if (tail.Count > 0)
            {
                double h = tail.Max(i => D(i).Height), tx = Math.Max(0, width - tail.Sum(i => D(i).Width));
                foreach (var i in tail) { res.Add((i, new Rect(tx, y + (h - D(i).Height) / 2, D(i).Width, D(i).Height))); tx += D(i).Width; }
            }
            return res;
        }

        protected override Size MeasureOverride(Size available)
        {
            foreach (UIElement c in InternalChildren) c.Measure(new Size(available.Width, double.PositiveInfinity));
            var l = Layout(available.Width);
            if (l.Count == 0) return new Size(0, 0);
            double w = l.Max(x => x.Rect.Right), h = l.Max(x => x.Rect.Bottom);
            return new Size(double.IsInfinity(available.Width) ? w : Math.Min(w, available.Width), h);
        }

        protected override Size ArrangeOverride(Size final)
        {
            var l = Layout(final.Width);
            foreach (var (i, r) in l) InternalChildren[i].Arrange(r);
            // collapsed children still get an arrange
            foreach (UIElement c in InternalChildren) if (c.Visibility == Visibility.Collapsed) c.Arrange(new Rect());
            return new Size(final.Width, l.Count == 0 ? 0 : l.Max(x => x.Rect.Bottom));
        }
    }

}
