// TcAgent Chat - usage and cost statistics (TcAgent-internal#620): tokens and cost over a period, per project, per model and
// reasoning effort, per question (= the changeset of TcAgent Changes, #625), per conversation, backend and workflow.
// Data: one record per answer in %LOCALAPPDATA%\TcAgent\usage (src/UsageStats.cs, written by RecordUsage in ChatTokens.cs);
// the conversations saved before are taken over once when the window opens. Ratings come from the feedback store.
// Opened from ⋯ > Usage and cost …, from the right-click menu of the context ring, from the token details
// and for one conversation from the bar with the conversations (ChatSidebar.cs, #570).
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

        internal void ShowUsage() => ShowUsage(null);

        /// <summary>The statistics; <paramref name="of"/>: only this conversation at first, over its whole time, per question.</summary>
        void ShowUsage(ChatHistory.Overview of)
        {
            var w = Dialog("Usage and cost", 980, 800);
            var body = new DockPanel { Margin = new Thickness(14, 10, 14, 6) };

            // ---- filter bar
            ComboBox Combo(double width) => new ComboBox { MinWidth = width, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            TextBlock Label(string text) => new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 5, 0), Opacity = 0.75 };
            var period = Combo(120); var project = Combo(170); var model = Combo(170); var by = Combo(150);
            foreach (var p in UsagePeriods) period.Items.Add(new UsagePick { Value = p[0], Name = p[1] });
            period.SelectedIndex = of == null ? 3 : Array.FindIndex(UsagePeriods, p => p[0] == "all");            // this month
            foreach (var g in UsageStats.Groupings) by.Items.Add(new UsagePick { Value = g[0], Name = g[1] });
            by.SelectedIndex = of == null ? 0 : Math.Max(0, UsageStats.Groupings.ToList().FindIndex(g => g[0] == "question"));                // per day
            var from = new DatePicker { Width = 115, Margin = new Thickness(0, 0, 4, 0), Visibility = Visibility.Collapsed, SelectedDate = DateTime.Today.AddDays(-29) };
            var to = new DatePicker { Width = 115, Margin = new Thickness(0, 0, 12, 0), Visibility = Visibility.Collapsed, SelectedDate = DateTime.Today };
            // the filters of both tabs (period, project) above the tabs; model and grouping only in the cost tab
            var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            bar.Children.Add(Label("Period")); bar.Children.Add(period); bar.Children.Add(from); bar.Children.Add(to);
            bar.Children.Add(Label("Project")); bar.Children.Add(project);
            var conversation = Combo(170);
            conversation.MaxWidth = 300;
            if (of != null)
            {
                conversation.Items.Add(new UsagePick { Value = UsageStats.ConversationKey(of.File), Name = Short(of.Title, 60) });
                conversation.Items.Add(new UsagePick { Value = "", Name = "All conversations" });
                conversation.SelectedIndex = 0;
                conversation.ToolTip = of.Title;
                bar.Children.Add(Label("Conversation")); bar.Children.Add(conversation);
            }
            string Conv() => (conversation.SelectedItem as UsagePick)?.Value;
            DockPanel.SetDock(bar, Dock.Top); body.Children.Add(bar);
            var tabs = new TabControl { Background = Brushes.Transparent, BorderThickness = new Thickness(0, 1, 0, 0) };
            body.Children.Add(tabs);
            // a tab: filters and tiles, chart, the table with its notes - a splitter above and below the chart (#690)
            (StackPanel Upper, DockPanel Lower) Page(string header, BarChart bars, double minLower, out TabItem item)
            {
                var up = new StackPanel(); var low = new DockPanel();
                item = new TabItem { Header = header, Content = new ChartRows("usage", up, bars, low, false, 40, minLower) { Margin = new Thickness(2, 8, 2, 0) },
                                     Padding = new Thickness(10, 3, 10, 3) };
                tabs.Items.Add(item);
                return (up, low);
            }
            BarChart Chart() => new BarChart { Margin = new Thickness(0, 2, 0, 2) };
            void AddTo(DockPanel p, Dock side, UIElement e) { DockPanel.SetDock(e, side); p.Children.Add(e); }

            // ---- tab: cost and tokens
            var chart = Chart();
            var (costPage, costLower) = Page("Cost and tokens", chart, 150, out var costTab);
            var costBar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            costBar.Children.Add(Label("Model")); costBar.Children.Add(model);
            costBar.Children.Add(Label("Group by")); costBar.Children.Add(by);
            costPage.Children.Add(costBar);
            var kpis = new WrapPanel { Margin = new Thickness(0, 2, 0, 6) };
            costPage.Children.Add(kpis);
            var tableHead = new TextBlock { FontSize = 11, Opacity = 0.7, Margin = new Thickness(0, 2, 0, 3) };
            AddTo(costLower, Dock.Top, tableHead);
            var tableHost = new ContentControl();
            AddTo(costLower, Dock.Bottom, new TextBlock { FontSize = 11, Opacity = 0.6, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0),
                                       Text = "Cost as the backend reports it. Claude Code reports the API price of the tokens: with a Pro/Max subscription that is the value " +
                                              "of the usage, not what was paid. Backends without a cost show only tokens. A question is one changeset in TcAgent Changes. " +
                                              "Only this PC, nothing leaves it. Double-click a question to read it." });
            costLower.Children.Add(tableHost);          // the table fills the rest

            // ---- tab: web searches of tc_docs (period and project from above, search service and grouping of its own)
            var sChart = Chart();
            var (searchPage, searchLower) = Page("Web searches", sChart, 230, out var searchTab);
            var service = Combo(170); var sBy = Combo(150);
            foreach (var g in UsageStats.SearchGroupings) sBy.Items.Add(new UsagePick { Value = g[0], Name = g[1] });
            sBy.SelectedIndex = 0;               // per day
            var searchBar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            searchBar.Children.Add(Label("Search service")); searchBar.Children.Add(service);
            searchBar.Children.Add(Label("Group by")); searchBar.Children.Add(sBy);
            searchPage.Children.Add(searchBar);
            var sKpis = new WrapPanel { Margin = new Thickness(0, 2, 0, 6) };
            searchPage.Children.Add(sKpis);
            chart.HeatmapChanged += on => sChart.Heatmap = on;      // one switch for both tabs
            sChart.HeatmapChanged += on => chart.Heatmap = on;
            var sTableHead = new TextBlock { FontSize = 11, Opacity = 0.7, Margin = new Thickness(0, 2, 0, 3) };
            AddTo(searchLower, Dock.Top, sTableHead);
            var sTableHost = new ContentControl();
            var searchHead = new TextBlock { FontSize = 11, Opacity = 0.7, Margin = new Thickness(0, 12, 0, 3), Text = "FREE SEARCHES THIS MONTH" };
            var searchHost = new ContentControl();
            AddTo(searchLower, Dock.Bottom, new TextBlock { FontSize = 11, Opacity = 0.6, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0),
                                        Text = "Requests of tc_docs to the web search service set up in Settings > Web search. Counted are only the searches TcAgent made " +
                                               "on this PC - other uses of the same API key (other PCs, other tools) are not in it, and neither are the searches an AI client makes itself. " +
                                               "Answers from the cache are no requests and are not counted." });
            AddTo(searchLower, Dock.Bottom, searchHost);
            AddTo(searchLower, Dock.Bottom, searchHead);
            searchLower.Children.Add(sTableHost);

            // ---- tab: tool calls (#687) - only what was measured: calls, failures, time to the result, result size. The backends report
            // tokens and cost per answer, not per tool call, so there is no cost per tool here.
            var tChart = Chart();
            var (toolPage, toolLower) = Page("Tools", tChart, 170, out var toolTab);
            var toolModel = Combo(170); var toolPick = Combo(170); var tBy = Combo(150);
            foreach (var g in UsageStats.ToolGroupings) tBy.Items.Add(new UsagePick { Value = g[0], Name = g[1] });
            tBy.SelectedIndex = 0;               // per tool
            var toolBar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            toolBar.Children.Add(Label("Model")); toolBar.Children.Add(toolModel);
            toolBar.Children.Add(Label("Tool")); toolBar.Children.Add(toolPick);
            toolBar.Children.Add(Label("Group by")); toolBar.Children.Add(tBy);
            toolPage.Children.Add(toolBar);
            var tKpis = new WrapPanel { Margin = new Thickness(0, 2, 0, 6) };
            toolPage.Children.Add(tKpis);
            chart.HeatmapChanged += on => tChart.Heatmap = on;
            tChart.HeatmapChanged += on => { chart.Heatmap = on; sChart.Heatmap = on; };
            var tTableHead = new TextBlock { FontSize = 11, Opacity = 0.7, Margin = new Thickness(0, 2, 0, 3) };
            AddTo(toolLower, Dock.Top, tTableHead);
            var tTableHost = new ContentControl();
            AddTo(toolLower, Dock.Bottom, new TextBlock { FontSize = 11, Opacity = 0.6, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0),
                                      Text = "Every tool call of the TcAgent Chat - TcAgent's tools and those of the client (Bash, Read ...). All measured, nothing estimated: " +
                                             "the backends report tokens and cost per answer, not per tool call, so there is no cost per tool. Time: from the call to its " +
                                             "result as the chat sees it, a confirmation you give is in it; known for answers from this version on. Result: its size in " +
                                             "characters (about 4 per token). Double-click a tool to see the questions that used it." });
            toolLower.Children.Add(tTableHost);

            // ---- data: read in the background (the import of saved conversations runs once)
            List<UsageStats.Usage> all = null;
            List<UsageStats.Search> searches = null;
            List<UsageStats.Usage> toolAnswers = null;
            Dictionary<string, int> searchFree = null; Dictionary<string, string> searchNames = null;
            string Name(string provider) => searchNames != null && searchNames.TryGetValue(provider, out var sn) ? sn : provider;
            List<UsageStats.Row> shownRows = null;
            string shownBy = "day";
            Action<int> markRow = null;          // selects a row of the table shown now (a click on its bar)
            chart.BarClicked += i => markRow?.Invoke(i);
            bool filling = false;
            var status = new TextBlock { Text = "Reading …", Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };

            void FillChoices()
            {
                filling = true;
                var keepProject = (project.SelectedItem as UsagePick)?.Value ?? (of != null ? Path.GetFileName(Path.GetDirectoryName(of.File)) : null); var keepModel = (model.SelectedItem as UsagePick)?.Value;
                project.Items.Clear(); project.Items.Add(new UsagePick { Value = "", Name = "All projects" });
                foreach (var g in all.GroupBy(u => u.SolutionKey ?? "").OrderBy(g => g.First().Solution, StringComparer.OrdinalIgnoreCase))
                    project.Items.Add(new UsagePick { Value = g.Key, Name = g.Last().Solution ?? "(no solution)" });
                foreach (var n in searches.Select(x => x.Solution).Where(x => !string.IsNullOrEmpty(x)).Distinct(StringComparer.OrdinalIgnoreCase)
                                          .Where(n => !project.Items.OfType<UsagePick>().Any(p => string.Equals(p.Name, n, StringComparison.OrdinalIgnoreCase))).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                    project.Items.Add(new UsagePick { Value = "search:" + n, Name = n });     // only web searches, no answers
                foreach (var g in (toolAnswers ?? new List<UsageStats.Usage>()).Where(u => !string.IsNullOrEmpty(u.SolutionKey)).GroupBy(u => u.SolutionKey)
                                  .Where(g => !project.Items.OfType<UsagePick>().Any(p => p.Value == g.Key)).OrderBy(g => g.First().Solution, StringComparer.OrdinalIgnoreCase))
                    project.Items.Add(new UsagePick { Value = g.Key, Name = g.Last().Solution ?? "(no solution)" });     // only tool calls (a backend without tokens)
                model.Items.Clear(); model.Items.Add(new UsagePick { Value = "", Name = "All models" });
                foreach (var m in all.Select(u => u.ModelEffort).Distinct().OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                    model.Items.Add(new UsagePick { Value = m, Name = m });
                project.SelectedItem = project.Items.OfType<UsagePick>().FirstOrDefault(p => string.Equals(p.Value, keepProject ?? "", StringComparison.OrdinalIgnoreCase)) ?? project.Items[0];
                model.SelectedItem = model.Items.OfType<UsagePick>().FirstOrDefault(p => p.Value == (keepModel ?? "")) ?? model.Items[0];
                filling = false;
            }

            List<UsageStats.Usage> shownToolAnswers = null;
            List<UsageStats.ToolRow> shownToolRows = null;
            string shownToolBy = "tool";

            void FillTools()
            {
                filling = true;
                var keepModel = (toolModel.SelectedItem as UsagePick)?.Value; var keepTool = (toolPick.SelectedItem as UsagePick)?.Value;
                toolModel.Items.Clear(); toolModel.Items.Add(new UsagePick { Value = "", Name = "All models" });
                foreach (var m in toolAnswers.Select(u => u.ModelEffort).Distinct().OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                    toolModel.Items.Add(new UsagePick { Value = m, Name = m });
                toolPick.Items.Clear(); toolPick.Items.Add(new UsagePick { Value = "", Name = "All tools" });
                foreach (var n in toolAnswers.SelectMany(u => u.Calls).Select(c => c.Name).Distinct().OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                    toolPick.Items.Add(new UsagePick { Value = n, Name = n });
                toolModel.SelectedItem = toolModel.Items.OfType<UsagePick>().FirstOrDefault(p => p.Value == (keepModel ?? "")) ?? toolModel.Items[0];
                toolPick.SelectedItem = toolPick.Items.OfType<UsagePick>().FirstOrDefault(p => p.Value == (keepTool ?? "")) ?? toolPick.Items[0];
                filling = false;
            }

            void RefreshTools(DateTime? f, DateTime? t)
            {
                var pv = (project.SelectedItem as UsagePick)?.Value;
                var toolName = (toolPick.SelectedItem as UsagePick)?.Value;
                var inRange = UsageStats.Filter(toolAnswers, f, t, pv, (toolModel.SelectedItem as UsagePick)?.Value, Conv())
                                        .Where(u => string.IsNullOrEmpty(toolName) || u.Calls.Any(c => c.Name == toolName)).ToList();
                shownToolAnswers = inRange;
                shownToolBy = (tBy.SelectedItem as UsagePick)?.Value ?? "tool";
                shownToolRows = UsageStats.GroupTools(inRange, shownToolBy, toolName);
                var total = UsageStats.GroupTools(inRange, "all", toolName).FirstOrDefault();          // one row with everything
                var calls = total?.Calls ?? 0;
                toolTab.Header = calls > 0 ? $"Tools ({calls.ToString(CultureInfo.CurrentCulture)})" : "Tools";
                var byName = ((tBy.SelectedItem as UsagePick)?.Name ?? "").ToUpperInvariant();
                string N(long? v) => v?.ToString("N0", CultureInfo.CurrentCulture) ?? "–";
                string Ms(long? v) => v == null ? "–" : v.Value >= 10000 ? (v.Value / 1000.0).ToString("0", CultureInfo.CurrentCulture) + " s"
                                                    : v.Value >= 1000 ? (v.Value / 1000.0).ToString("0.0", CultureInfo.CurrentCulture) + " s" : v.Value.ToString(CultureInfo.CurrentCulture) + " ms";
                string Ch(long? v) => v == null ? "–" : UsageStats.Tok(v.Value);

                // tiles
                tKpis.Children.Clear();
                void TTile(string head, string value, string sub = null, string tip = null)
                {
                    var sp = new StackPanel { Margin = new Thickness(0, 0, 22, 4), ToolTip = tip };
                    sp.Children.Add(new TextBlock { Text = head, FontSize = 11, Opacity = 0.65 });
                    sp.Children.Add(new TextBlock { Text = value, FontSize = 18, FontWeight = FontWeights.SemiBold });
                    if (sub != null) sp.Children.Add(new TextBlock { Text = sub, FontSize = 11, Opacity = 0.65 });
                    tKpis.Children.Add(sp);
                }
                TTile("Tool calls", calls.ToString("N0", CultureInfo.CurrentCulture), inRange.Count > 0 ? $"in {inRange.Count.ToString("N0", CultureInfo.CurrentCulture)} answers" : null,
                      "Tool calls in this range (answers without any tool call are not counted here)");
                TTile("Failed", (total?.Failed ?? 0).ToString("N0", CultureInfo.CurrentCulture), total?.FailedShare is double fs && total.Failed > 0 ? UsageStats.Pct(fs) + " of the calls" : null,
                      "Calls that ended with an error");
                TTile("Per answer", inRange.Count > 0 ? ((double)calls / inRange.Count).ToString("0.#", CultureInfo.CurrentCulture) : "–",
                      inRange.Count > 0 ? "max " + inRange.Max(u => u.Calls.Count(c => string.IsNullOrEmpty(toolName) || c.Name == toolName)).ToString(CultureInfo.CurrentCulture) : null,
                      "Tool calls per answer that used tools");
                if (string.IsNullOrEmpty(toolName))
                    TTile("Tools used", inRange.SelectMany(u => u.Calls).Select(c => c.Name).Distinct().Count().ToString(CultureInfo.CurrentCulture));
                TTile("Time to result", Ms(total?.MedianMs), total?.MaxMs != null ? "median · max " + Ms(total.MaxMs) : null,
                      "From the call to its result as the chat sees it (a confirmation you give is in it) - known for answers from this version on");
                TTile("Result size", Ch(total?.TotalChars > 0 ? total.TotalChars : (long?)null), total?.MedianChars != null ? "characters · median " + Ch(total.MedianChars) : null,
                      "The characters the tools returned to the agent (about 4 per token)");

                // chart: calls per row (time: in order; others: the 30 largest)
                var toolTime = UsageStats.IsTime(shownToolBy);
                Func<double, string> count = v => v.ToString("0", CultureInfo.CurrentCulture);
                tChart.Show("TOOL CALLS PER " + byName + (toolTime || shownToolRows.Count <= 30 ? "" : " - THE 30 MOST CALLED"),
                            (toolTime ? shownToolRows : shownToolRows.Take(30)).Select((r, i) => new BarChart.Bar
                            {
                                Value = r.Calls, Heat = r.Failed, Label = toolTime && i % 5 == 0 ? r.Key : null,
                                Tip = $"{r.Label}\n{r.Calls} calls" + (r.Failed > 0 ? $", {r.Failed} failed" : "") + (r.MedianMs != null ? $"\nmedian time {Ms(r.MedianMs)}" : "")
                                    + (r.TotalChars > 0 ? $"\nresult {Ch(r.TotalChars)} characters" : ""),
                            }).ToList(),
                            count, 1, count, 1, "Height: calls.", "Height: calls, color: failed calls.");

                // table
                tTableHead.Text = byName + $" - {shownToolRows.Count} rows";
                if (shownToolRows.Count == 0)
                {
                    tTableHost.Content = new TextBlock { Text = toolAnswers.Count == 0 ? "No tool calls recorded yet - they come with the next answers of the TcAgent Chat."
                                                                                       : "No tool calls in this range.", Opacity = 0.7, TextWrapping = TextWrapping.Wrap };
                    return;
                }
                var rows = shownToolRows.Select(r => new TokenTableRow(r.Label, r.Calls.ToString("N0", CultureInfo.CurrentCulture), r.Failed.ToString("N0", CultureInfo.CurrentCulture),
                                                    r.Answers.Count.ToString("N0", CultureInfo.CurrentCulture), Ms(r.MedianMs), Ms(r.MaxMs),
                                                    Ch(r.MedianChars), Ch(r.MaxChars), Ch(r.TotalChars > 0 ? r.TotalChars : (long?)null),
                                                    r.Last.ToString("g", CultureInfo.CurrentCulture))).ToList();
                if (total != null)
                    rows.Add(new TokenTableRow("Total", total.Calls.ToString("N0", CultureInfo.CurrentCulture), total.Failed.ToString("N0", CultureInfo.CurrentCulture),
                                               total.Answers.Count.ToString("N0", CultureInfo.CurrentCulture), Ms(total.MedianMs), Ms(total.MaxMs),
                                               Ch(total.MedianChars), Ch(total.MaxChars), Ch(total.TotalChars > 0 ? total.TotalChars : (long?)null), "") { Bold = true });
                var table = Table(rows, double.PositiveInfinity, ((tBy.SelectedItem as UsagePick)?.Name ?? "", 200, false), ("Calls", 60, true), ("Failed", 55, true), ("Answers", 60, true),
                                  ("Time median", 80, true), ("Time max", 70, true), ("Result median", 90, true), ("Result max", 75, true), ("Result total", 80, true),
                                  ("Last", 120, false));
                table.MouseDoubleClick += (s, e) =>
                {
                    var i = table.SelectedIndex;
                    if (i < 0 || i >= shownToolRows.Count) return;
                    var r = shownToolRows[i];
                    var name = shownToolBy == "tool" ? r.Key : toolName;
                    var sb = new System.Text.StringBuilder();
                    foreach (var u in r.Items.OrderByDescending(x => x.Time).Take(300))
                    {
                        var mine = u.Calls.Where(c => string.IsNullOrEmpty(name) || c.Name == name).ToList();
                        sb.Append(u.Time.ToString("g", CultureInfo.CurrentCulture)).Append("  ").Append(u.Solution ?? "").Append("  ").Append(u.Title ?? "(question)")
                          .Append("  -  ").Append(mine.Count).Append(mine.Count == 1 ? " call" : " calls");
                        if (mine.Any(c => !c.Ok)) sb.Append(", ").Append(mine.Count(c => !c.Ok)).Append(" failed");
                        sb.Append('\n');
                    }
                    if (r.Items.Count > 300) sb.Append("… and ").Append(r.Items.Count - 300).Append(" more\n");
                    TextDialog("Questions - " + r.Label, sb.ToString());
                };
                tTableHost.Content = table;
            }

            List<UsageStats.SearchGroupRow> shownSearchRows = null; List<UsageStats.Search> shownSearches = null;
            string shownSearchBy = "day";

            void FillServices()
            {
                filling = true;
                var keep = (service.SelectedItem as UsagePick)?.Value;
                service.Items.Clear(); service.Items.Add(new UsagePick { Value = "", Name = "All search services" });
                foreach (var id in searches.Select(x => x.Provider).Distinct().OrderBy(x => Name(x), StringComparer.OrdinalIgnoreCase))
                    service.Items.Add(new UsagePick { Value = id, Name = Name(id) });
                service.SelectedItem = service.Items.OfType<UsagePick>().FirstOrDefault(p => p.Value == (keep ?? "")) ?? service.Items[0];
                filling = false;
            }

            void RefreshSearches(DateTime? f, DateTime? t)
            {
                var projectName = string.IsNullOrEmpty((project.SelectedItem as UsagePick)?.Value) ? null : (project.SelectedItem as UsagePick)?.Name;
                var serviceId = (service.SelectedItem as UsagePick)?.Value;
                var inRange = UsageStats.FilterSearches(searches, f, t, projectName, serviceId);
                shownSearches = inRange;
                shownSearchBy = (sBy.SelectedItem as UsagePick)?.Value ?? "day";
                shownSearchRows = UsageStats.GroupSearches(inRange, shownSearchBy, searchNames);
                searchTab.Header = inRange.Count > 0 ? $"Web searches ({inRange.Count.ToString(CultureInfo.CurrentCulture)})" : "Web searches";
                var byName = ((sBy.SelectedItem as UsagePick)?.Name ?? "").ToUpperInvariant();

                // tiles
                sKpis.Children.Clear();
                void STile(string head, string value, string sub = null, string tip = null)
                {
                    var sp = new StackPanel { Margin = new Thickness(0, 0, 22, 4), ToolTip = tip };
                    sp.Children.Add(new TextBlock { Text = head, FontSize = 11, Opacity = 0.65 });
                    sp.Children.Add(new TextBlock { Text = value, FontSize = 18, FontWeight = FontWeights.SemiBold });
                    if (sub != null) sp.Children.Add(new TextBlock { Text = sub, FontSize = 11, Opacity = 0.65 });
                    sKpis.Children.Add(sp);
                }
                var failed = inRange.Count(x => !x.Ok);
                var days = f != null && t != null ? Math.Max(1, (Math.Min(t.Value.Ticks, DateTime.Now.Ticks) - f.Value.Ticks) / (double)TimeSpan.TicksPerDay)
                         : inRange.Count > 0 ? Math.Max(1, (DateTime.Now - inRange.Min(x => x.Time)).TotalDays) : 1;
                STile("Searches", inRange.Count.ToString(CultureInfo.CurrentCulture),
                      inRange.Count > 0 ? "≈ " + (inRange.Count / days).ToString("0.#", CultureInfo.CurrentCulture) + " per day" : null,
                      "Requests of tc_docs to a web search service in this range");
                STile("Failed", failed.ToString(CultureInfo.CurrentCulture),
                      failed > 0 ? string.Join(", ", inRange.Where(x => !x.Ok).GroupBy(x => x.Error ?? "other").OrderByDescending(g => g.Count()).Select(g => $"{g.Count()} {g.Key}")) : null,
                      "Requests the service answered with an error (quota, key, network ...) - most plans count them too");
                var withResults = inRange.Where(x => x.Results != null).ToList();
                if (withResults.Count > 0)
                    STile("Results per search", (withResults.Average(x => x.Results.Value)).ToString("0.#", CultureInfo.CurrentCulture),
                          $"{withResults.Count(x => x.Results == 0)} without results", "Average number of hits a search returned");
                STile("Projects", inRange.Select(x => (x.Solution ?? "").ToLowerInvariant()).Distinct().Count().ToString(CultureInfo.CurrentCulture), null, "Solutions the searches were made for");
                var monthStart = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
                var month = UsageStats.FilterSearches(searches, monthStart, null, projectName, serviceId).Count;
                var monthDays = (DateTime.Now - monthStart).TotalDays;
                var monthForecast = monthDays >= 1 ? month / monthDays * DateTime.DaysInMonth(monthStart.Year, monthStart.Month) : month;
                STile("This month", month.ToString(CultureInfo.CurrentCulture), "≈ " + monthForecast.ToString("0", CultureInfo.CurrentCulture) + " at this pace",
                      "Searches of this calendar month so far (project and search service filters apply) and the same pace to the end of the month - free plans count per month");

                // chart: searches per row (time: in order; others: the 30 largest)
                var searchTime = UsageStats.IsTime(shownSearchBy);
                Func<double, string> count = v => v.ToString("0", CultureInfo.CurrentCulture);
                sChart.Show("SEARCHES PER " + byName + (searchTime || shownSearchRows.Count <= 30 ? "" : " - THE 30 LARGEST"),
                            (searchTime ? shownSearchRows : shownSearchRows.Take(30)).Select((r, i) => new BarChart.Bar
                            {
                                Value = r.Count, Heat = r.Count, Label = searchTime && i % 5 == 0 ? r.Key : null,
                                Tip = $"{r.Label}\n{r.Count} searches" + (r.Failed > 0 ? $", {r.Failed} failed" : ""),
                            }).ToList(),
                            count, 1, count, 1, "Height: searches.", "Height and color: searches.");

                // table of the grouping
                sTableHead.Text = byName + $" - {shownSearchRows.Count} rows";
                if (shownSearchRows.Count == 0)
                    sTableHost.Content = new TextBlock { Text = searches.Count == 0 ? "No web searches yet. They are counted when tc_docs uses the search service set up in Settings > Web search."
                                                                                    : "No web searches in this range.", Opacity = 0.7, TextWrapping = TextWrapping.Wrap };
                else
                {
                    var sRowsT = shownSearchRows.Select(r => new TokenTableRow(r.Label, r.Count.ToString(CultureInfo.CurrentCulture), r.Failed.ToString(CultureInfo.CurrentCulture),
                                                         UsageStats.Pct(inRange.Count > 0 ? (double)r.Count / inRange.Count : (double?)null),
                                                         r.ResultsPerSearch?.ToString("0.#", CultureInfo.CurrentCulture) ?? "–",
                                                         r.Last.ToString("g", CultureInfo.CurrentCulture))).ToList();
                    sRowsT.Add(new TokenTableRow("Total", inRange.Count.ToString(CultureInfo.CurrentCulture), failed.ToString(CultureInfo.CurrentCulture), "100 %",
                                                 withResults.Count > 0 ? withResults.Average(x => x.Results.Value).ToString("0.#", CultureInfo.CurrentCulture) : "–", "") { Bold = true });
                    sTableHost.Content = Table(sRowsT, double.PositiveInfinity, ((sBy.SelectedItem as UsagePick)?.Name ?? "", 220, false), ("Searches", 70, true), ("Failed", 60, true),
                                               ("Share", 60, true), ("Results / search", 100, true), ("Last", 130, false));
                }

                // free searches of this month per search service (where the list of search services knows them)
                var sRows = UsageStats.SearchRows(inRange, searches, DateTime.Now, searchFree);
                var quota = sRows.Where(r => r.FreePerMonth > 0).ToList();
                searchHead.Visibility = searchHost.Visibility = quota.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                searchHead.Text = "FREE SEARCHES THIS MONTH - * without guarantee: plans change, check the service's own page";
                searchHead.ToolTip = "Counted: the searches TcAgent made on this PC. Other uses of the same API key (other PCs, other tools) are not in it.";
                if (quota.Count > 0)
                    searchHost.Content = Table(quota.Select(r => new TokenTableRow(Name(r.Provider), r.ThisMonth.ToString(CultureInfo.CurrentCulture),
                                                   r.FreePerMonth.Value.ToString("N0", CultureInfo.CurrentCulture) + "*", UsageStats.Pct(r.QuotaUsed))).ToList(), 0,
                                               ("Search service", 220, false), ("This month", 80, true), ("Free per month", 100, true), ("Used", 60, true));
            }

            void Refresh()
            {
                if (all == null || filling) return;
                var pv = (period.SelectedItem as UsagePick)?.Value ?? "month";
                from.Visibility = to.Visibility = pv == "custom" ? Visibility.Visible : Visibility.Collapsed;
                DateTime? f, t;
                if (pv == "custom") { f = from.SelectedDate?.Date; t = to.SelectedDate?.Date.AddDays(1); }
                else (f, t) = UsageStats.Period(pv, DateTime.Now);
                var list = UsageStats.Filter(all, f, t, (project.SelectedItem as UsagePick)?.Value, (model.SelectedItem as UsagePick)?.Value, Conv());
                // the web searches are not recorded per conversation
                searchTab.Visibility = string.IsNullOrEmpty(Conv()) ? Visibility.Visible : Visibility.Collapsed;
                if (searchTab.Visibility != Visibility.Visible && tabs.SelectedItem == searchTab) tabs.SelectedItem = costTab;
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
                var month = UsageStats.Month(UsageStats.Filter(all, null, null, (project.SelectedItem as UsagePick)?.Value, null, Conv()), DateTime.Now);
                Tile("This month", UsageStats.Money(month.SoFar), "≈ " + UsageStats.Money(month.Forecast) + " at this pace",
                     "Cost of this calendar month so far (the filters of project and conversation apply, the one of the model does not) and the same pace to the end of the month");

                RefreshSearches(f, t);
                RefreshTools(f, t);

                // chart: cost per row (time: in order; others: the 30 largest)
                var time = UsageStats.IsTime(shownBy);
                var chartRows = time ? shownRows : shownRows.Take(30).ToList();
                var useCost = chartRows.Any(r => r.Cost > 0);
                Func<double, string> number = v => useCost ? UsageStats.Money(v) : UsageStats.Tok((long)Math.Round(v));
                var unit = useCost ? 0.01 : 1;
                // the color of the heatmap: the cost of one answer, as in the tokens of a conversation (#684)
                chart.Show((useCost ? "COST" : "TOKENS") + " PER " + ((by.SelectedItem as UsagePick)?.Name ?? "").ToUpperInvariant()
                               + (time || shownRows.Count <= 30 ? "" : " - THE 30 LARGEST"),
                           chartRows.Select((r, i) => new BarChart.Bar
                           {
                               Value = useCost ? r.Cost : r.Tokens, Heat = useCost ? r.CostPerAnswer : r.Answers > 0 ? (double)r.Tokens / r.Answers : (double?)null,
                               Label = time && i % 5 == 0 ? r.Key : null,
                               Tip = $"{r.Label}\n{(r.WithCost > 0 ? UsageStats.Money(r.Cost) : "no cost")} · {r.Answers} answers · {UsageStats.Tok(r.Tokens)} tokens"
                                     + (r.CostPerAnswer != null && r.Answers > 1 ? $"\n{UsageStats.Money(r.CostPerAnswer.Value)} per answer" : ""),
                           }).ToList(),
                           number, unit, number, unit,
                           $"Height: {(useCost ? "cost" : "tokens")}. Click a row or a bar to mark it.",
                           $"Height: {(useCost ? "cost" : "tokens")}, color: {(useCost ? "cost" : "tokens")} per answer. Click a row or a bar to mark it.");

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
                var table = Table(rows, double.PositiveInfinity, ((by.SelectedItem as UsagePick)?.Name ?? "", shownBy == "question" ? 260 : 200, false), ("Project", perProject ? 120 : 0, false),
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
                table.SelectionChanged += (s, e) => chart.Select(table.SelectedIndex);
                markRow = i => { table.SelectedIndex = i; table.ScrollIntoView(rows[i]); };
                tableHost.Content = table;
                status.Text = all.Count == 0 ? "No answers recorded yet - they come with the next answers of the TcAgent Chat (if the backend reports tokens)."
                            : list.Count == 0 && !string.IsNullOrEmpty(Conv()) ? "No tokens recorded for this conversation in this range."
                            : $"{all.Count} answers recorded since {all[0].Time.ToString("d", CultureInfo.CurrentCulture)}.";
            }

            period.SelectionChanged += (s, e) => Refresh();
            // another project: the conversation of the old one would leave nothing
            project.SelectionChanged += (s, e) => { if (!filling && !string.IsNullOrEmpty(Conv())) conversation.SelectedIndex = 1; else Refresh(); };
            conversation.SelectionChanged += (s, e) => Refresh();
            model.SelectionChanged += (s, e) => Refresh();
            by.SelectionChanged += (s, e) => Refresh();
            service.SelectionChanged += (s, e) => Refresh();
            sBy.SelectionChanged += (s, e) => Refresh();
            toolModel.SelectionChanged += (s, e) => Refresh();
            toolPick.SelectionChanged += (s, e) => Refresh();
            tBy.SelectionChanged += (s, e) => Refresh();
            from.SelectedDateChanged += (s, e) => Refresh();
            to.SelectedDateChanged += (s, e) => Refresh();

            // ---- bottom: export and close
            var bottom = new DockPanel { Margin = new Thickness(14, 6, 14, 12) };
            var ok = OkButton(w); DockPanel.SetDock(ok, Dock.Right); bottom.Children.Add(ok);
            var export = new Button { Content = "Export CSV …", Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(0, 0, 8, 0), IsEnabled = false,
                                      ToolTip = "The rows of the table (e.g. per project for an invoice) or every answer as a CSV file" };
            export.Click += (s, e) =>
            {
                var menu = new ContextMenu { PlacementTarget = export, Placement = System.Windows.Controls.Primitives.PlacementMode.Top };
                void Save(string name, Func<string> csv)
                {
                    var dlg = new Microsoft.Win32.SaveFileDialog { FileName = name, Filter = "CSV|*.csv", Title = "Export the usage statistics" };
                    if (dlg.ShowDialog(w) != true) return;
                    try { File.WriteAllText(dlg.FileName, csv(), new System.Text.UTF8Encoding(true)); status.Text = "Saved: " + dlg.FileName; }
                    catch (Exception ex) { status.Text = "Not saved: " + ex.Message; }
                }
                void Item(string header, Action click) { var mi = new MenuItem { Header = header }; mi.Click += (s2, e2) => click(); menu.Items.Add(mi); }
                if (tabs.SelectedItem == toolTab)
                {
                    if (shownToolRows == null) return;
                    var tn = (toolPick.SelectedItem as UsagePick)?.Value;
                    Item("The rows of the table", () => Save($"tcagent-tool-calls-by-{shownToolBy}.csv", () => UsageStats.ToolRowsCsv(shownToolRows, shownToolBy)));
                    Item("Every tool call in this range", () => Save("tcagent-tool-calls.csv", () => UsageStats.ToolCallsCsv(shownToolAnswers.OrderBy(u => u.Time), tn)));
                }
                else if (tabs.SelectedItem == searchTab)
                {
                    if (shownSearchRows == null) return;
                    Item("The rows of the table", () => Save($"tcagent-web-searches-by-{shownSearchBy}.csv", () => UsageStats.SearchGroupsCsv(shownSearchRows, shownSearchBy)));
                    Item("Every web search in this range", () => Save("tcagent-web-searches.csv", () => UsageStats.SearchRecordsCsv(shownSearches.OrderBy(x => x.Time))));
                }
                else
                {
                    if (shownRows == null) return;
                    Item("The rows of the table", () => Save($"tcagent-usage-by-{shownBy}.csv", () => UsageStats.RowsCsv(shownRows, shownBy)));
                    Item("Every answer in this range", () => Save("tcagent-usage-answers.csv", () => UsageStats.RecordsCsv(shownRows.SelectMany(r => r.Items).OrderBy(u => u.Time))));
                }
                MenuIcons.On(menu).IsOpen = true;
            };
            DockPanel.SetDock(export, Dock.Left); bottom.Children.Add(export);
            bottom.Children.Add(status);
            var root = new DockPanel();
            DockPanel.SetDock(bottom, Dock.Bottom); root.Children.Add(bottom);
            root.Children.Add(body);
            w.Content = root;

            w.Loaded += async (s, e) =>
            {
                try
                {
                    all = await Task.Run(() =>
                    {
                        try { UsageStats.ImportChats(); } catch { }          // once: the conversations saved before this version
                        searches = UsageStats.ReadSearches();
                        toolAnswers = UsageStats.ReadTools();
                        if (searches.Count > 0) (searchFree, searchNames) = SearchServices();
                        var list = UsageStats.Read();
                        try { UsageStats.JoinRatings(list, UsageStats.Ratings(UsageStats.FeedbackLines(UsageStats.FeedbackFiles()))); } catch { }
                        return list;
                    });
                    FillChoices();
                    FillServices();
                    FillTools();
                    export.IsEnabled = true;
                    Refresh();
                }
                catch (Exception ex) { status.Text = "Not readable: " + ex.Message; }
            };
            w.ShowDialog();
        }

        /// <summary>The free searches per month and the display name of each search service: TcAgent.exe search list --json
        /// (the shipped list merged with the user's own). Nulls when TcAgent.exe is too old or not found.</summary>
        static (Dictionary<string, int> Free, Dictionary<string, string> Names) SearchServices()
        {
            try
            {
                var exe = TcUnitControl.TcAgentExe();
                if (exe == null) return (null, null);
                var root = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(PromptsCli(exe, "search list --json", null)) as Dictionary<string, object>;
                var free = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase); var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var d in Dicts(root != null && root.TryGetValue("services", out var sv) ? sv : null))
                {
                    var id = (d.TryGetValue("id", out var i) ? i as string : null)?.ToLowerInvariant();
                    if (string.IsNullOrEmpty(id)) continue;
                    if (d.TryGetValue("name", out var n) && n is string ns && ns.Length > 0) names[id] = ns;
                    if (d.TryGetValue("freePerMonth", out var fp) && fp != null) try { var v = Convert.ToInt32(fp, CultureInfo.InvariantCulture); if (v > 0) free[id] = v; } catch { }
                }
                return (free, names);
            }
            catch { return (null, null); }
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
