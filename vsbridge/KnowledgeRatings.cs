// The Ratings tab of the Knowledge window (TcAgent-internal#597): the 👍 / 👎 of the chat answers (#579) from the feedback store -
// the counts per backend and model, the most frequent reasons of a 👎 and every rated answer. The data come with the others
// (TcAgent.exe knowledge json, "ratings"; Ratings.cs of the server). A double-click shows the answer: in the chat when its
// conversation is the one shown there, otherwise as text from the saved conversation - the running chat stays as it is.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;

namespace TcAgentBridge
{
    public sealed partial class KnowledgeControl
    {
        FrameworkElement ratingsPage;
        readonly TextBlock ratingsHeading = Heading("");
        readonly ListView ratingModels = new ListView { BorderThickness = new Thickness(0), SelectionMode = SelectionMode.Single };
        readonly ListView ratingReasons = new ListView { BorderThickness = new Thickness(0), SelectionMode = SelectionMode.Single };
        readonly ListView ratingList = new ListView { BorderThickness = new Thickness(0), SelectionMode = SelectionMode.Single };
        static readonly string[] RatingShow = { "all", "👍 good", "👎 bad" };
        readonly ComboBox ratingShow = new ComboBox { MinWidth = 100, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, ItemsSource = RatingShow, SelectedIndex = 0 };

        FrameworkElement RatingsPage()
        {
            if (ratingsPage != null) return ratingsPage;
            Columns(ratingModels, ("Backend", 150, nameof(Line.C1)), ("Model", 130, nameof(Line.C2)), ("👍", 50, nameof(Line.N1)), ("👎", 50, nameof(Line.N2)), ("Good %", 80, nameof(Line.N3)), ("Ratings", 75, nameof(Line.N4)));
            SortBy(ratingModels, nameof(Line.N3), System.ComponentModel.ListSortDirection.Descending, nameof(Line.N4));      // the best first
            Columns(ratingReasons, ("Reason", 210, nameof(Line.C1)), ("Count", 60, nameof(Line.N1)));
            Columns(ratingList, ("Rating", 75, "!" + nameof(Line.C1)), ("Time", 125, nameof(Line.C2)), ("Backend", 120, nameof(Line.C3)), ("Model", 90, nameof(Line.C4)), ("Used", 230, nameof(Line.C8)),
                    ("Reasons", 190, nameof(Line.C5)), ("Comment", 200, nameof(Line.C6)), ("Question", 420, nameof(Line.C7)));
            foreach (var l in new[] { ratingModels, ratingReasons, ratingList })
            {
                l.SetResourceReference(BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
                l.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
                var item = new Style(typeof(ListViewItem));
                item.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension(EnvironmentColors.ToolWindowTextBrushKey)));
                item.Setters.Add(new Setter(ToolTipProperty, new Binding(nameof(Line.Tip))));
                var few = new DataTrigger { Binding = new Binding(nameof(Line.Few)), Value = true };
                few.Setters.Add(new Setter(OpacityProperty, 0.5));
                item.Triggers.Add(few);
                TcUnitControl.ThemedSelection(item, true);
                l.ItemContainerStyle = item;
            }
            var acts = new[] { A("Open answer", "Shows the rated answer in the chat, or as text when its conversation is not shown there (or double-click)", OpenRatedAnswer, () => ratingList.SelectedItem != null) };
            ratingList.ContextMenu = MenuOf(acts);
            ratingList.SelectionChanged += (s, e) => UpdateGates();
            ratingList.MouseDoubleClick += (s, e) => { if (ItemsControl.ContainerFromElement(ratingList, e.OriginalSource as DependencyObject) is ListViewItem) OpenRatedAnswer(); };
            ratingList.PreviewKeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Enter && ratingList.SelectedItem != null) { OpenRatedAnswer(); e.Handled = true; } };
            ratingShow.SelectionChanged += (s, e) => FillRatings();
            System.Windows.Automation.AutomationProperties.SetName(ratingShow, "Ratings to show");

            var tables = new Grid();
            tables.ColumnDefinitions.Add(new ColumnDefinition { Width = Star(3) });
            tables.ColumnDefinitions.Add(new ColumnDefinition { Width = Star(2) });
            var models = WithEmpty(ratingModels, "No rating yet.");
            var reasons = WithEmpty(ratingReasons, "No 👎 with a reason yet.");
            Grid.SetColumn(reasons, 1);
            tables.Children.Add(models); tables.Children.Add(reasons);

            var bar = new WrapPanel { Margin = new Thickness(6, 6, 6, 0) };
            bar.Children.Add(Label("Show:"));
            bar.Children.Add(ratingShow);
            var list = WithEmpty(ratingList, "No ratings here - rate an answer with 👍 / 👎 in the bar under it in the TcAgent Chat.");
            var answers = Rows((bar, AutoH, 0), (Bar(acts), AutoH, 0), (list, Star(1), 50));
            FillRatings();
            return ratingsPage = Remember(Rows((ratingsHeading, AutoH, 0), (tables, Star(1), 80), (Splitter(), AutoH, 0), (answers, Star(2), 130)), "ratings");
        }

        void FillRatings()
        {
            var r = data != null && data.TryGetValue("ratings", out var ro) ? ro as Dictionary<string, object> : null;
            IEnumerable<Dictionary<string, object>> Part(string k) => Arr(r != null && r.TryGetValue(k, out var v) ? v : null);
            int I(Dictionary<string, object> d, string k) => (int)(N(d, k) ?? 0);
            int up = I(r, "up"), down = I(r, "down");
            Heading(ratingsHeading, "Answer ratings", up + down == 0 ? "the 👍 / 👎 of the chat answers, kept on this PC or in your team folder"
                                                                    : $"{up} 👍 · {down} 👎 · {100 * up / (up + down)} % good");
            ratingModels.ItemsSource = Part("models").Select(m => new Line
            {
                D = m, C1 = S(m, "backend") ?? "–", C2 = S(m, "model") ?? "–", N1 = I(m, "up"), N2 = I(m, "down"), N3 = 100 * I(m, "up") / Math.Max(1, I(m, "up") + I(m, "down")), N4 = I(m, "up") + I(m, "down"),
                Few = B(m, "few"), Tip = B(m, "few") ? "fewer than 5 ratings - not meaningful yet" : null
            }).ToList();
            ratingReasons.ItemsSource = Part("reasons").Select(x => new Line { D = x, C1 = S(x, "reason"), N1 = I(x, "count") }).ToList();
            var titles = r != null && r.TryGetValue("lessonTitles", out var lt) ? lt as Dictionary<string, object> : null;
            var want = ratingShow.SelectedIndex == 1 ? "up" : ratingShow.SelectedIndex == 2 ? "down" : null;
            ratingList.ItemsSource = Part("items").Where(x => want == null || S(x, "value") == want).Select(x => new Line
            {
                D = x, C1 = S(x, "value") == "up" ? "👍 good" : "👎 bad", Mark = S(x, "value") == "up" ? Green : Red,
                C2 = RatingTime(S(x, "time")), C3 = S(x, "backend") ?? "–", C4 = S(x, "model") ?? "–",
                C5 = string.Join(", ", Strings(x, "reasons")), C6 = S(x, "comment"), C7 = S(x, "question") ?? "(conversation no longer saved)",
                C8 = RatingUsed(x) is string used && used.Length > 0 ? used : x.TryGetValue("skills", out var known) && known != null ? "none" : "–", Tip = (S(x, "question") ?? "The conversation of this answer was deleted or cleaned up.") + (RatingUsed(x, titles) is string u && u.Length > 0 ? "\n\n" + u
                    : x.TryGetValue("skills", out var k) && k != null ? "\n\nNo skill, lesson or workflow used." : "\n\nUsed skills and lessons: not recorded (older version).")
            }).ToList();
            Summary();
        }

        // the workflow with its step, the skills and the lessons the answer used (#603), empty if none or not recorded. In one line
        // for the list; with the titles of the lessons (null allowed) one below the other for the tooltip.
        static string RatingUsed(Dictionary<string, object> x) => string.Join(" · ", RatingParts(x, l => string.Join(", ", l)));
        static string RatingUsed(Dictionary<string, object> x, Dictionary<string, object> titles) =>
            string.Join("\n", RatingParts(x, l => string.Concat(l.Select(id => "\n    " + id + (S(titles, id) is string t ? "  " + t : "")))));

        static IEnumerable<string> RatingParts(Dictionary<string, object> x, Func<List<string>, string> lessons)
        {
            if (S(x, "workflow") is string w) yield return "Workflow: " + w + (S(x, "step") is string st ? " (" + st + ")" : "");
            if (Strings(x, "skills") is List<string> s && s.Count > 0) yield return "Skills: " + string.Join(", ", s);
            if (Strings(x, "lessons") is List<string> l && l.Count > 0) yield return "Lessons: " + lessons(l);
        }

        static string RatingTime(string iso) =>
            DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var t) ? t.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : iso;

        void OpenRatedAnswer()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (!(ratingList.SelectedItem is Line l)) { Hint("Select a rating first."); return; }
            try
            {
                var turn = S(l.D, "turn");
                if (ChatControl.Instance?.HasTurn(turn) == true)
                {
                    BridgePackage.Instance?.ShowChat(true);
                    ChatControl.Instance.JumpToTurn(turn);
                    return;
                }
                var text = TcAgent.ChatHistory.TurnText(S(l.D, "conversation"), turn);
                if (text == null) { Hint("The conversation of this answer is no longer saved."); return; }
                var about = string.Join(" · ", new[] { l.C1, l.C2, l.C3, l.C4, l.C5, l.C6, RatingUsed(l.D) }.Where(x => !string.IsNullOrEmpty(x)));
                ChatControl.TextDialog("Rated answer", about + "\n\n" + text);
            }
            catch (Exception ex) { Error("Could not show the answer: " + ex.Message); }
        }
    }
}
