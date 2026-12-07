// Manual test step during a TcUnit run (PLC library TcAgent: ManualCheckFB, UserInputFB): the modal dialog in Visual
// Studio. TcAgent.exe (src\OilOperator.cs) asks over the bridge:
//   oil_ready   can a person answer here? (the IDE window is visible - a hidden IDE of a pipeline cannot)
//   oil_show    shows the step and waits for the answer: title, instruction, image, the buttons of the step (check) or
//               the input fields (input, validated before OK), comment, remaining time, and always "Abort test run"
//   oil_close   closes the dialog of a step the PLC ended (timeout, reset)
// Only a mouse click or key press of the person answers; there is no other way into this dialog.
// "Abort test run" is a software stop of the test run - never a replacement for the emergency stop of the machine.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using TcAgent;

namespace TcAgentBridge
{
    internal static class ManualStep
    {
        static readonly Dictionary<long, Window> open = new Dictionary<long, Window>();
        static readonly Brush Red = new SolidColorBrush(Color.FromRgb(0xC6, 0x2F, 0x2F));

        internal static bool Ready()
        {
            var main = Application.Current?.MainWindow;
            return main != null && main.IsVisible;
        }

        internal static void Close(long id)
        {
            Window w;
            lock (open) open.TryGetValue(id, out w);
            if (w != null) { w.Tag = "closed"; w.Close(); }
        }

        static string S(Dictionary<string, object> d, string k) => d != null && d.TryGetValue(k, out var v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : null;
        static double D(Dictionary<string, object> d, string k) => double.TryParse(S(d, k), NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : 0;
        static int I(Dictionary<string, object> d, string k) => (int)Math.Round(D(d, k));
        static IEnumerable<object> L(Dictionary<string, object> d, string k) => d != null && d.TryGetValue(k, out var v) && v is IEnumerable e && !(v is string) ? e.Cast<object>() : Enumerable.Empty<object>();

        /// <summary>Shows the step (call on the UI thread) and returns the answer for TcAgent.exe.</summary>
        internal static Dictionary<string, object> Show(Dictionary<string, object> req)
        {
            long id = (long)D(req, "id");
            bool input = S(req, "kind") == "input";
            var fields = L(req, "fields").OfType<Dictionary<string, object>>().Select(f => new OilField
            {
                Type = (OilFieldType)I(f, "type"), Label = S(f, "label") ?? "", Min = D(f, "min"), Max = D(f, "max"), Unit = S(f, "unit") ?? "",
                Decimals = I(f, "decimals"), MaxLength = I(f, "maxLength"), Options = S(f, "options") ?? "", DefaultText = S(f, "default") ?? ""
            }).ToList();
            var defaults = L(req, "fields").OfType<Dictionary<string, object>>().Select(f => S(f, "default") ?? "").ToList();
            var result = new Dictionary<string, object> { ["answered"] = false, ["reason"] = "closed" };
            ChatSounds.Notify("question");     // the step waits for the user - a notice per the sound mode (ChatSounds.cs)

            var win = new Window
            {
                Icon = BridgePackage.AppIcon, Title = "TcAgent - manual test step", SizeToContent = SizeToContent.WidthAndHeight,
                ResizeMode = ResizeMode.NoResize, ShowInTaskbar = true, Topmost = true, MinWidth = 520, MaxWidth = 900, MaxHeight = 960
            };
            var owner = Application.Current?.MainWindow;
            if (owner != null && owner.IsVisible && owner.WindowState != WindowState.Minimized) { win.Owner = owner; win.WindowStartupLocation = WindowStartupLocation.CenterOwner; }
            else win.WindowStartupLocation = WindowStartupLocation.CenterScreen;

            var panel = new StackPanel { Margin = new Thickness(18, 14, 18, 14) };
            var scroll = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 900 };
            TextBlock Words(string text, double size = 13, bool bold = false, Brush color = null)
            {
                var t = new TextBlock { Text = text ?? "", TextWrapping = TextWrapping.Wrap, FontSize = size, Margin = new Thickness(0, 0, 0, 6), MaxWidth = 840 };
                if (bold) t.FontWeight = FontWeights.SemiBold;
                if (color != null) t.Foreground = color; else t.Foreground = SystemColors.ControlTextBrush;
                return t;
            }
            if (!string.IsNullOrEmpty(S(req, "test"))) panel.Children.Add(Words("Test: " + S(req, "test"), 12, false, Brushes.Gray));
            panel.Children.Add(Words(string.IsNullOrWhiteSpace(S(req, "title")) ? (input ? "Input needed" : "Manual check") : S(req, "title"), 17, true));
            if (!string.IsNullOrWhiteSpace(S(req, "instruction"))) panel.Children.Add(Words(S(req, "instruction"), 14));

            // image of the step (a file of the test project)
            var imagePath = S(req, "image");
            if (!string.IsNullOrEmpty(imagePath))
                try
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit(); bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.UriSource = new Uri(imagePath); bmp.EndInit();
                    panel.Children.Add(new Image { Source = bmp, MaxHeight = 380, MaxWidth = 840, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 10) });
                }
                catch (Exception ex) { panel.Children.Add(Words("Image could not be shown: " + ex.Message, 12, false, Red)); }
            else if (!string.IsNullOrEmpty(S(req, "imageMissing")))
                panel.Children.Add(Words("Image not found: " + S(req, "imageMissing"), 12, false, Red));

            // input fields: checked while typing, OK only when every value is valid
            var readers = new List<Func<string>>();
            var errors = new List<TextBlock>();
            Button ok = null;
            void Recheck()
            {
                bool all = true;
                for (int i = 0; i < fields.Count; i++)
                {
                    var why = OilProtocol.Validate(fields[i], readers[i](), out _);
                    errors[i].Text = why ?? "";
                    all &= why == null;
                }
                if (ok != null) ok.IsEnabled = all;
            }
            if (input && fields.Count > 0)
            {
                var grid = new Grid { Margin = new Thickness(0, 4, 0, 8) };
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                for (int i = 0; i < fields.Count; i++)
                {
                    var f = fields[i];
                    grid.RowDefinitions.Add(new RowDefinition());
                    var label = Words(f.Label + (f.Type == OilFieldType.Number && f.Max > f.Min
                        ? $" ({f.Min.ToString(CultureInfo.InvariantCulture)} … {f.Max.ToString(CultureInfo.InvariantCulture)}{(string.IsNullOrEmpty(f.Unit) ? "" : " " + f.Unit)})" : "") + ":");
                    label.Margin = new Thickness(0, 4, 12, 4); label.VerticalAlignment = VerticalAlignment.Center;
                    Grid.SetRow(label, i); grid.Children.Add(label);
                    FrameworkElement control;
                    var def = i < defaults.Count ? defaults[i] : "";
                    switch (f.Type)
                    {
                        case OilFieldType.Selection:
                        {
                            var cb = new ComboBox { Margin = new Thickness(0, 3, 0, 3) };
                            foreach (var o in f.OptionList) cb.Items.Add(o);
                            cb.SelectedIndex = int.TryParse(def, out var di) && di >= 1 && di <= cb.Items.Count ? di - 1 : -1;
                            cb.SelectionChanged += (s, e) => Recheck();
                            readers.Add(() => (cb.SelectedIndex + 1).ToString(CultureInfo.InvariantCulture));
                            control = cb;
                            break;
                        }
                        case OilFieldType.Checkbox:
                        {
                            var ch = new CheckBox { IsChecked = def == "true", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 6, 0, 6) };
                            ch.Click += (s, e) => Recheck();
                            readers.Add(() => ch.IsChecked == true ? "true" : "false");
                            control = ch;
                            break;
                        }
                        default:
                        {
                            var tb = new TextBox { Text = def, Margin = new Thickness(0, 3, 0, 3), Padding = new Thickness(3, 2, 3, 2) };
                            if (f.Type == OilFieldType.Text) tb.MaxLength = f.MaxLength > 0 ? Math.Min(f.MaxLength, 255) : 255;
                            tb.TextChanged += (s, e) => Recheck();
                            readers.Add(() => tb.Text);
                            control = tb;
                            break;
                        }
                    }
                    Grid.SetRow(control, i); Grid.SetColumn(control, 1); grid.Children.Add(control);
                    var err = new TextBlock { Foreground = Red, Margin = new Thickness(10, 4, 0, 4), VerticalAlignment = VerticalAlignment.Center, FontSize = 12 };
                    if (f.Type == OilFieldType.Number && !string.IsNullOrEmpty(f.Unit)) err.ToolTip = f.Unit;
                    errors.Add(err);
                    Grid.SetRow(err, i); Grid.SetColumn(err, 2); grid.Children.Add(err);
                }
                panel.Children.Add(grid);
            }

            panel.Children.Add(Words("Comment (optional):", 12, false, Brushes.Gray));
            var comment = new TextBox { MaxLength = 255, AcceptsReturn = false, TextWrapping = TextWrapping.Wrap, MinHeight = 44, Margin = new Thickness(0, 0, 0, 8), Padding = new Thickness(3, 2, 3, 2) };
            panel.Children.Add(comment);

            var left = Words("", 12, false, Brushes.Gray);
            panel.Children.Add(left);
            var hint = Words("", 12, false, Red);
            panel.Children.Add(hint);

            // buttons: "Abort test run" on the left, apart from the answers
            var row = new DockPanel { Margin = new Thickness(0, 10, 0, 0), LastChildFill = false };
            var abort = new Button
            {
                Content = "Abort test run", Padding = new Thickness(12, 4, 12, 4), Foreground = Brushes.White, Background = Red, BorderBrush = Red,
                ToolTip = "Stops the whole test run now (software stop). It does NOT replace the emergency stop of the machine."
            };
            DockPanel.SetDock(abort, Dock.Left);
            row.Children.Add(abort);
            var answers = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(answers, Dock.Right);
            row.Children.Add(answers);
            bool done = false;
            void Answer(string text, bool isAbort)
            {
                done = true;
                result["answered"] = true;
                result["abort"] = isAbort;
                result["answer"] = isAbort ? OilProtocol.AbortAnswer : text;
                result["comment"] = comment.Text ?? "";
                result["values"] = new ArrayList(readers.Select(r => (object)r()).ToList());
                result.Remove("reason");
                win.Close();
            }
            abort.Click += (s, e) => Answer(null, true);
            var labels = input ? new List<string> { "OK" } : OilProtocol.Buttons(string.Join("|", L(req, "buttons").Select(b => Convert.ToString(b, CultureInfo.InvariantCulture))));
            foreach (var l in labels)
            {
                var b = new Button { Content = l, MinWidth = 96, Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(10, 4, 10, 4) };
                var text = l;
                b.Click += (s, e) => Answer(text, false);
                answers.Children.Add(b);
                if (input) ok = b;
            }
            panel.Children.Add(row);
            panel.Children.Add(Words("\"Abort test run\" is a software stop only - it never replaces the emergency stop of the machine.", 11, false, Brushes.Gray));
            win.Content = scroll;
            if (input) Recheck();

            // remaining time: the PLC counts the same time from the moment this dialog is open; at 0 the dialog closes.
            // Timeout := T#0S (0 ms) = no time limit: no countdown, the dialog stays until the person answers or aborts
            long timeoutMs = (long)D(req, "timeoutMs");
            var end = DateTime.Now.AddMilliseconds(Math.Max(0, timeoutMs));
            var clock = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            clock.Tick += (s, e) =>
            {
                var rest = end - DateTime.Now;
                if (rest <= TimeSpan.Zero) { win.Tag = "timeout"; win.Close(); return; }
                left.Text = OilProtocol.TimeLimitText(timeoutMs, rest);
            };
            if (timeoutMs > 0) clock.Start();
            left.Text = OilProtocol.TimeLimitText(timeoutMs, end - DateTime.Now);

            // the window's close button is not an answer
            win.Closing += (s, e) =>
            {
                if (done || win.Tag is string) return;
                e.Cancel = true;
                hint.Text = "Choose an answer - or \"Abort test run\" to stop the run.";
            };
            win.Closed += (s, e) => { clock.Stop(); lock (open) open.Remove(id); };
            lock (open) open[id] = win;
            ChatSounds.WaitStarted();          // no typing sound while the step waits (#533)
            try { win.ShowDialog(); }
            finally { ChatSounds.WaitEnded(); }
            if (!done) result["reason"] = win.Tag as string ?? "closed";
            return result;
        }
    }
}
