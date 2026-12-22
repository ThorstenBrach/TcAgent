// TcAgent Chat - usage and cost statistics (TcAgent-internal#620): tokens and cost over a period, per project, per model and
// reasoning effort, per question (= the changeset of TcAgent Changes, #625), per conversation, backend and workflow.
// Data: one record per answer in %LOCALAPPDATA%\TcAgent\usage (src/UsageStats.cs, written by RecordUsage in ChatTokens.cs);
// the conversations saved before are taken over once when the window opens. Ratings come from the feedback store.
// Opened from ⋯ > Usage and cost …, from the right-click menu of the context ring and from the token details.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.VisualStudio.PlatformUI;
using TcAgent;

namespace TcAgentBridge
{
    public sealed partial class ChatControl
    {
        static readonly string[][] UsagePeriods =
        {
            new[] { "today", "Today" }, new[] { "7d", "Last 7 days" }, new[] { "30d", "Last 30 days" }, new[] { "month", "This month" },
            new[] { "lastmonth", "Last month" }, new[] { "90d", "Last 90 days" }, new[] { "year", "This year" }, new[] { "all", "All" },
            new[] { "custom", "From … to …" },
        };

        sealed class UsagePick
        {
            public string Value, Name;
            public override string ToString() => Name;
        }

        internal void ShowUsage()
        {
            var w = Dialog("Usage and cost", 980, 700);
            var body = new StackPanel { Margin = new Thickness(14, 10, 14, 6) };

            // ---- filter bar
            ComboBox Combo(double width) => new ComboBox { MinWidth = width, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            TextBlock Label(string text) => new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 5, 0), Opacity = 0.75 };
            var period = Combo(120); var project = Combo(170); var model = Combo(170); var by = Combo(150);
            foreach (var p in UsagePeriods) period.Items.Add(new UsagePick { Value = p[0], Name = p[1] });
            period.SelectedIndex = 3;            // this month
            foreach (var g in UsageStats.Groupings) by.Items.Add(new UsagePick { Value = g[0], Name = g[1] });
            by.SelectedIndex = 0;                // per day
            var from = new DatePicker { Width = 115, Margin = new Thickness(0, 0, 4, 0), Visibility = Visibility.Collapsed, SelectedDate = DateTime.Today.AddDays(-29) };
            var to = new DatePicker { Width = 115, Margin = new Thickness(0, 0, 12, 0), Visibility = Visibility.Collapsed, SelectedDate = DateTime.Today };
            var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            bar.Children.Add(Label("Period")); bar.Children.Add(period); bar.Children.Add(from); bar.Children.Add(to);
            bar.Children.Add(Label("Project")); bar.Children.Add(project);
            bar.Children.Add(Label("Model")); bar.Children.Add(model);
            bar.Children.Add(Label("Group by")); bar.Children.Add(by);
            body.Children.Add(bar);

            var kpis = new WrapPanel { Margin = new Thickness(0, 2, 0, 6) };
            body.Children.Add(kpis);
            var chartHead = new TextBlock { FontSize = 11, Opacity = 0.7, Margin = new Thickness(0, 10, 0, 3) };
            body.Children.Add(chartHead);
            var chart = new StackPanel { Orientation = Orientation.Horizontal, Height = 70 };
            var chartScroll = new ScrollViewer { Content = chart, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
            body.Children.Add(chartScroll);
            var tableHead = new TextBlock { FontSize = 11, Opacity = 0.7, Margin = new Thickness(0, 12, 0, 3) };
            body.Children.Add(tableHead);
            var tableHost = new ContentControl();
            body.Children.Add(tableHost);
            var hint = new TextBlock { FontSize = 11, Opacity = 0.6, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0),
                                       Text = "Cost as the backend reports it. Claude Code reports the API price of the tokens: with a Pro/Max subscription that is the value " +
                                              "of the usage, not what was paid. Backends without a cost show only tokens. A question is one changeset in TcAgent Changes. " +
                                              "Only this PC, nothing leaves it. Double-click a question to read it." };
            body.Children.Add(hint);

            // ---- data: read in the background (the import of saved conversations runs once)
            List<UsageStats.Usage> all = null;
            List<UsageStats.Row> shownRows = null;
            string shownBy = "day";
            bool filling = false;
            var status = new TextBlock { Text = "Reading …", Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };

            void FillChoices()
            {
                filling = true;
                var keepProject = (project.SelectedItem as UsagePick)?.Value; var keepModel = (model.SelectedItem as UsagePick)?.Value;
                project.Items.Clear(); project.Items.Add(new UsagePick { Value = "", Name = "All projects" });
                foreach (var g in all.GroupBy(u => u.SolutionKey ?? "").OrderBy(g => g.First().Solution, StringComparer.OrdinalIgnoreCase))
                    project.Items.Add(new UsagePick { Value = g.Key, Name = g.Last().Solution ?? "(no solution)" });
                model.Items.Clear(); model.Items.Add(new UsagePick { Value = "", Name = "All models" });
                foreach (var m in all.Select(u => u.ModelEffort).Distinct().OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                    model.Items.Add(new UsagePick { Value = m, Name = m });
                project.SelectedItem = project.Items.OfType<UsagePick>().FirstOrDefault(p => p.Value == (keepProject ?? "")) ?? project.Items[0];
                model.SelectedItem = model.Items.OfType<UsagePick>().FirstOrDefault(p => p.Value == (keepModel ?? "")) ?? model.Items[0];
                filling = false;
            }

            void Refresh()
            {
                if (all == null || filling) return;
                var pv = (period.SelectedItem as UsagePick)?.Value ?? "month";
                from.Visibility = to.Visibility = pv == "custom" ? Visibility.Visible : Visibility.Collapsed;
                DateTime? f, t;
                if (pv == "custom") { f = from.SelectedDate?.Date; t = to.SelectedDate?.Date.AddDays(1); }
                else (f, t) = UsageStats.Period(pv, DateTime.Now);
                var list = UsageStats.Filter(all, f, t, (project.SelectedItem as UsagePick)?.Value, (model.SelectedItem as UsagePick)?.Value);
                shownBy = (by.SelectedItem as UsagePick)?.Value ?? "day";
                var total = UsageStats.Total(list);
                shownRows = UsageStats.Group(list, shownBy);

                // KPI tiles
                kpis.Children.Clear();
                void Tile(string head, string value, string sub = null, string tip = null)
                {
                    var sp = new StackPanel { Margin = new Thickness(0, 0, 22, 4), ToolTip = tip };
                    sp.Children.Add(new TextBlock { Text = head, FontSize = 11, Opacity = 0.65 });
                    sp.Children.Add(new TextBlock { Text = value, FontSize = 18, FontWeight = FontWeights.SemiBold });
                    if (sub != null) sp.Children.Add(new TextBlock { Text = sub, FontSize = 11, Opacity = 0.65 });
                    kpis.Children.Add(sp);
                }
                Tile("Cost", total.WithCost > 0 ? UsageStats.Money(total.Cost) : "–",
                     total.WithCost < total.Answers ? $"{total.Answers - total.WithCost} answers without cost" : null,
                     "The sum of the cost the backends reported for the answers in this range");
                Tile("Answers", total.Answers.ToString(CultureInfo.CurrentCulture), total.Answers > 0 ? $"{total.Items.Select(u => u.Conversation).Distinct().Count()} conversations" : null);
                Tile("Per answer", total.CostPerAnswer != null ? UsageStats.Money(total.CostPerAnswer.Value) : "–",
                     MedianCost(total.Items) is double med ? "median " + UsageStats.Money(med) : null, "Average and median cost of an answer with a reported cost");
                Tile("Tokens read", UsageStats.Tok(total.In + total.CacheRead + total.CacheWrite), "written " + UsageStats.Tok(total.Out),
                     "Read: input + cache read + cache write. Written: output tokens (incl. thinking)");
                Tile("Cache hit", UsageStats.Pct(total.CacheHit), null,
                     "Share of the read tokens that came from the prompt cache - cheaper. Drops after a model change or a long pause.");
                Tile("👍 rate", UsageStats.Pct(total.GoodShare), total.Up + total.Down > 0 ? $"{total.Up} 👍 · {total.Down} 👎" : "no ratings",
                     "The share of 👍 among the rated answers in this range");
                var month = UsageStats.Month(all.Where(u => string.IsNullOrEmpty((project.SelectedItem as UsagePick)?.Value) || u.SolutionKey == (project.SelectedItem as UsagePick)?.Value), DateTime.Now);
                Tile("This month", UsageStats.Money(month.SoFar), "≈ " + UsageStats.Money(month.Forecast) + " at this pace",
                     "Cost of this calendar month so far (project filter applies, model filter not) and the same pace to the end of the month");

                // chart: cost per row (time: in order; others: the 30 largest)
                chart.Children.Clear();
                var chartRows = UsageStats.IsTime(shownBy) ? shownRows : shownRows.Take(30).ToList();
                var useCost = chartRows.Any(r => r.Cost > 0);
                var max = chartRows.Select(r => useCost ? r.Cost : r.Tokens).DefaultIfEmpty(0).Max();
                chartHead.Text = (useCost ? "COST" : "TOKENS") + " PER " + ((by.SelectedItem as UsagePick)?.Name ?? "").ToUpperInvariant()
                               + (UsageStats.IsTime(shownBy) || shownRows.Count <= 30 ? "" : " - THE 30 LARGEST");
                if (max > 0)
                    foreach (var r in chartRows)
                    {
                        var v = useCost ? r.Cost : r.Tokens;
                        var col = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 3, 0), Background = Brushes.Transparent,
                                                   ToolTip = $"{r.Label}\n{(r.WithCost > 0 ? UsageStats.Money(r.Cost) : "no cost")} · {r.Answers} answers · {UsageStats.Tok(r.Tokens)} tokens" };
                        col.Children.Add(new Rectangle { Width = 14, Height = Math.Max(1, 66.0 * v / max), Fill = AccentBrush });
                        chart.Children.Add(col);
                    }

                // table
                tableHead.Text = ((by.SelectedItem as UsagePick)?.Name ?? "").ToUpperInvariant() + $" - {shownRows.Count} rows";
                var perProject = shownBy == "question" || shownBy == "conversation";
                var rows = shownRows.Select(r => new TokenTableRow(
                    r.Label, perProject ? r.Project ?? "" : "", r.Answers.ToString(CultureInfo.CurrentCulture),
                    r.WithCost > 0 ? UsageStats.Money(r.Cost) : "–", r.CostPerAnswer != null ? UsageStats.Money(r.CostPerAnswer.Value) : "–",
                    UsageStats.Tok(r.In + r.CacheRead + r.CacheWrite), UsageStats.Tok(r.Out), UsageStats.Pct(r.CacheHit),
                    r.Up + r.Down > 0 ? $"{r.Up} / {r.Down}" : "–",
                    shownBy == "question" ? (r.Items[0].ModelEffort) : TimeOf(r.Seconds),
                    shownBy == "question" || shownBy == "conversation" ? r.Last.ToString("g", CultureInfo.CurrentCulture) : "")).ToList();
                rows.Add(new TokenTableRow("Total", "", total.Answers.ToString(CultureInfo.CurrentCulture), total.WithCost > 0 ? UsageStats.Money(total.Cost) : "–",
                                           total.CostPerAnswer != null ? UsageStats.Money(total.CostPerAnswer.Value) : "–", UsageStats.Tok(total.In + total.CacheRead + total.CacheWrite),
                                           UsageStats.Tok(total.Out), UsageStats.Pct(total.CacheHit), total.Up + total.Down > 0 ? $"{total.Up} / {total.Down}" : "–",
                                           shownBy == "question" ? "" : TimeOf(total.Seconds), "") { Bold = true });
                var table = Table(rows, 330, ((by.SelectedItem as UsagePick)?.Name ?? "", shownBy == "question" ? 260 : 200, false), ("Project", perProject ? 120 : 0, false),
                                  ("Answers", 60, true), ("Cost", 68, true), ("Per answer", 74, true), ("Read", 62, true), ("Written", 62, true),
                                  ("Cache hit", 66, true), ("👍 / 👎", 58, true), (shownBy == "question" ? "Model" : "Agent time", shownBy == "question" ? 130 : 80, shownBy != "question"),
                                  ("Last", perProject ? 120 : 0, false));
                table.MouseDoubleClick += (s, e) =>
                {
                    var i = table.SelectedIndex;
                    if (shownBy != "question" || i < 0 || i >= shownRows.Count) return;
                    var u = shownRows[i].Items[0];
                    var text = u.Turn != null && u.Conversation != null ? ChatHistory.TurnText(u.Conversation, u.Turn) : null;
                    TextDialog("Question - " + (u.Title ?? ""), text ?? (u.Title ?? "") + "\n\n(The conversation is no longer saved - conversations are removed after 90 days or beyond 50 per project. The numbers stay here.)");
                };
                tableHost.Content = table;
                status.Text = all.Count == 0 ? "No answers recorded yet - they come with the next answers of the TcAgent Chat (if the backend reports tokens)."
                            : $"{all.Count} answers recorded since {all[0].Time.ToString("d", CultureInfo.CurrentCulture)}.";
            }

            period.SelectionChanged += (s, e) => Refresh();
            project.SelectionChanged += (s, e) => Refresh();
            model.SelectionChanged += (s, e) => Refresh();
            by.SelectionChanged += (s, e) => Refresh();
            from.SelectedDateChanged += (s, e) => Refresh();
            to.SelectedDateChanged += (s, e) => Refresh();

            // ---- bottom: export and close
            var bottom = new DockPanel { Margin = new Thickness(14, 6, 14, 12) };
            var ok = OkButton(w); DockPanel.SetDock(ok, Dock.Right); bottom.Children.Add(ok);
            var export = new Button { Content = "Export CSV …", Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(0, 0, 8, 0), IsEnabled = false,
                                      ToolTip = "The rows of the table (e.g. per project for an invoice) or every answer as a CSV file" };
            export.Click += (s, e) =>
            {
                if (shownRows == null) return;
                var menu = new ContextMenu { PlacementTarget = export, Placement = System.Windows.Controls.Primitives.PlacementMode.Top };
                void Save(string name, Func<string> csv)
                {
                    var dlg = new Microsoft.Win32.SaveFileDialog { FileName = name, Filter = "CSV|*.csv", Title = "Export the usage statistics" };
                    if (dlg.ShowDialog(w) != true) return;
                    try { File.WriteAllText(dlg.FileName, csv(), new System.Text.UTF8Encoding(true)); status.Text = "Saved: " + dlg.FileName; }
                    catch (Exception ex) { status.Text = "Not saved: " + ex.Message; }
                }
                var rowsItem = new MenuItem { Header = "The rows of the table" };
                rowsItem.Click += (s2, e2) => Save($"tcagent-usage-by-{shownBy}.csv", () => UsageStats.RowsCsv(shownRows, shownBy));
                var allItem = new MenuItem { Header = "Every answer in this range" };
                allItem.Click += (s2, e2) => Save("tcagent-usage-answers.csv", () => UsageStats.RecordsCsv(shownRows.SelectMany(r => r.Items).OrderBy(u => u.Time)));
                menu.Items.Add(rowsItem); menu.Items.Add(allItem);
                menu.IsOpen = true;
            };
            DockPanel.SetDock(export, Dock.Left); bottom.Children.Add(export);
            bottom.Children.Add(status);
            var root = new DockPanel();
            DockPanel.SetDock(bottom, Dock.Bottom); root.Children.Add(bottom);
            root.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            w.Content = root;

            w.Loaded += async (s, e) =>
            {
                try
                {
                    all = await Task.Run(() =>
                    {
                        try { UsageStats.ImportChats(); } catch { }          // once: the conversations saved before this version
                        var list = UsageStats.Read();
                        try { UsageStats.JoinRatings(list, UsageStats.Ratings(UsageStats.FeedbackLines(UsageStats.FeedbackFiles()))); } catch { }
                        return list;
                    });
                    FillChoices();
                    export.IsEnabled = true;
                    Refresh();
                }
                catch (Exception ex) { status.Text = "Not readable: " + ex.Message; }
            };
            w.ShowDialog();
        }

        static double? MedianCost(List<UsageStats.Usage> items)
        {
            var c = items.Where(u => u.Cost != null).Select(u => u.Cost.Value).OrderBy(x => x).ToList();
            if (c.Count == 0) return null;
            return c.Count % 2 == 1 ? c[c.Count / 2] : (c[c.Count / 2 - 1] + c[c.Count / 2]) / 2;
        }

        static string TimeOf(double seconds)
        {
            if (seconds <= 0) return "–";
            var t = TimeSpan.FromSeconds(seconds);
            return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00} h" : $"{t.Minutes}:{t.Seconds:00} min";
        }
    }
}
