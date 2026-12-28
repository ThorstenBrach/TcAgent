// The Ratings tab of the Knowledge window (TcAgent-internal#597): the 👍 / 👎 of the chat answers (#579) from the feedback store -
// the counts per backend and model, the most frequent reasons of a 👎 and every rated answer. The data come with the others
// (TcAgent.exe knowledge json, "ratings"; Ratings.cs of the server). A double-click shows the answer: in the chat when its
// conversation is the one shown there, otherwise as text from the saved conversation - the running chat stays as it is. Ratings can be
// deleted, one, several or all of a model (right-click on the model).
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
        readonly ListView ratingList = new ListView { BorderThickness = new Thickness(0), SelectionMode = SelectionMode.Extended };
        static readonly string[] RatingShow = { "all", "👍 good", "👎 bad", "from operators" };
        readonly ComboBox ratingShow = new ComboBox { MinWidth = 100, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, ItemsSource = RatingShow, SelectedIndex = 0 };

        // only the answers that used one file (a double-click on its ratings in the Files tab) or of one model; a click takes the filter away
        readonly Button ratingOnly = new Button { Visibility = Visibility.Collapsed, Padding = new Thickness(8, 1, 8, 1), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Show the ratings of all answers again" };
        Func<Dictionary<string, object>, bool> ratingFilter;

        void ShowRatingsOf(Line file)
        {
            if (!(file.D.TryGetValue("ratings", out var o) && o is Dictionary<string, object> r)) return;
            var keys = Strings(r, "keys");
            Show(tRatings);
            FilterRatings("Only with " + file.C1, x => RatingKeys(x).Intersect(keys, StringComparer.OrdinalIgnoreCase).Any());
        }

        void FilterRatings(string text, Func<Dictionary<string, object>, bool> only)
        {
            ratingFilter = only;
            ratingOnly.Content = text + "  ✕";
            ratingOnly.Visibility = Visibility.Visible;
            ratingShow.SelectedIndex = 0;
            FillRatings();
        }

        // ------------------------------------------------------------------ delete
        static string ModelName(Line l) => l.C1 + (l.C2 == "–" ? "" : " / " + l.C2);
        static Func<Dictionary<string, object>, bool> OfModel(Line l) { string b = S(l.D, "backend"), m = S(l.D, "model"); return x => S(x, "backend") == b && S(x, "model") == m; }

        void DeleteRatings()
        {
            var sel = Selected(ratingList);
            if (sel.Count == 0) { Hint("Select a rating first."); return; }
            DeleteRatings(sel.Count == 1 ? "Delete this rating?\n\n" + $"{sel[0].C1}, {sel[0].C2}, {sel[0].C3}\n{sel[0].C7}" : $"Delete these {sel.Count} ratings?",
                          sel.Select(l => l.D), new Dictionary<string, object> { ["turns"] = sel.Select(l => S(l.D, "turn")).ToList() });
        }

        void DeleteModelRatings()
        {
            if (!(ratingModels.SelectedItem is Line l)) { Hint("Select a model first."); return; }
            var r = data != null && data.TryGetValue("ratings", out var ro) ? ro as Dictionary<string, object> : null;
            DeleteRatings($"Delete all {l.N4} rating(s) of {ModelName(l)}?  ({l.N1} 👍, {l.N2} 👎)", Arr(r != null && r.TryGetValue("items", out var v) ? v : null).Where(OfModel(l)),
                          new Dictionary<string, object> { ["backend"] = S(l.D, "backend"), ["model"] = S(l.D, "model") });
        }

        async void DeleteRatings(string question, IEnumerable<Dictionary<string, object>> items, Dictionary<string, object> what)
        {
            try
            {
                var others = items.Count(x => S(x, "machine") is string m && !m.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase));
                if (MessageBox.Show(question + (others > 0 ? $"\n\n{others} of them come from other computers (shared feedback folder) and are gone for everyone." : "") +
                                    "\n\nThe answers in the chat and the reports in the Feedback tab stay.", "TcAgent Knowledge",
                                    MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                var file = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "tcagent-unrate-" + Guid.NewGuid().ToString("N") + ".json");
                try
                {
                    System.IO.File.WriteAllText(file, new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(what));
                    var (ok, output) = await Cli("feedback unrate --file " + Quote(file), "Deleting ratings");
                    if (!ok) { Report(false, output, "Delete ratings"); return; }
                    var lines = output.Split('\n').Select(x => x.Trim()).ToList();
                    ChatControl.Instance?.RatingsDeleted((lines.FirstOrDefault(x => x.StartsWith("turns: ")) ?? "turns: ").Substring(7).Split(','));
                    status.Text = lines.FirstOrDefault(x => x.EndsWith("deleted")) ?? "Deleted.";
                }
                finally { try { System.IO.File.Delete(file); } catch { } }
                Load();
            }
            catch (Exception ex) { Error("Could not delete the ratings: " + ex.Message); }
        }

        static IEnumerable<string> RatingKeys(Dictionary<string, object> x) =>
            Strings(x, "skills").Select(k => "skills/" + k).Concat(Strings(x, "lessons").Select(k => "lessons/" + k)).Concat(S(x, "workflow") is string w ? new[] { "workflows/" + w } : new string[0]);

        // ------------------------------------------------------------------ the column Ratings of the Files tab (#603)
        void RatingsColumn()
        {
            var text = new FrameworkElementFactory(typeof(TextBlock));
            text.SetBinding(TextBlock.TextProperty, new Binding(nameof(Line.C8)));
            text.SetBinding(OpacityProperty, new Binding(nameof(Line.RatingOpacity)) { Mode = BindingMode.OneWay });
            text.SetBinding(ToolTipProperty, new Binding(nameof(Line.RatingTip)));
            text.SetValue(ToolTipService.ShowDurationProperty, int.MaxValue);       // there is something to read
            text.SetValue(TagProperty, "ratings");
            var col = ((GridView)entries.View).Columns[4];
            col.DisplayMemberBinding = null;
            col.CellTemplate = new DataTemplate { VisualTree = text };
        }

        /// <summary>The ratings of the answers that used the file: "3 👍 1 👎 2 🤖 (+2 older)" (🤖 = the models they come from), grey with fewer than 5. Sorted by the share of good ones.</summary>
        static void FileRatings(Line l)
        {
            l.N3 = -1;
            if (!(l.D.TryGetValue("ratings", out var o) && o is Dictionary<string, object> r)) return;
            int I(string k) => (int)(N(r, k) ?? 0);
            int up = I("up"), down = I("down"), older = I("older");
            var models = Arr(r.TryGetValue("models", out var mo) ? mo : null).ToList();
            l.C8 = $"{up} 👍 {down} 👎" + (models.Count > 0 ? $" {models.Count} 🤖" : "") + (older > 0 ? $" (+{older} older)" : "");
            l.Few = B(r, "few");
            if (up + down > 0) l.N3 = ChatTurnActions.GoodPercent(up, down);
            var why = Strings(r, "reasons");
            l.Cloud = () => RatingsCloud(l.N3, up, down, older, l.Few, models, why);
        }

        // the ratings of a file: the share of good answers, a table per model, the last reasons of a 👎 and the notes in small print
        static ToolTip RatingsCloud(int percent, int up, int down, int older, bool few, List<Dictionary<string, object>> models, List<string> why)
        {
            var p = new StackPanel { MaxWidth = 380 };
            string Count(int n, string what) => $"{n} {what}{(n == 1 ? "" : "s")}";
            p.Children.Add(new TextBlock { FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6),
                                           Text = up + down == 0 ? "No rating of the current text yet" : $"{percent} % good · {Count(up + down, "rating")} · {Count(models.Count, "model")}" });
            if (models.Count > 0)
            {
                var g = new Grid { HorizontalAlignment = HorizontalAlignment.Left };
                for (int c = 0; c < 4; c++) g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                void Cell(FrameworkElement e, int row, int col)
                {
                    while (g.RowDefinitions.Count <= row) g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    e.Margin = new Thickness(col == 0 ? 0 : 18, 2, 0, 2);
                    e.HorizontalAlignment = col == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right;
                    Grid.SetRow(e, row); Grid.SetColumn(e, col);
                    g.Children.Add(e);
                }
                Cell(new TextBlock { Text = "Model", Opacity = 0.65 }, 0, 0);
                Cell(ChatIcons.Icon(ChatIcons.ThumbUp, 14), 0, 1);
                Cell(ChatIcons.Icon(ChatIcons.ThumbDown, 14), 0, 2);
                Cell(new TextBlock { Text = "Good %", Opacity = 0.65 }, 0, 3);
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var line = new Border { Height = 1, Opacity = 0.35, Margin = new Thickness(0, 1, 0, 2) };
                line.SetResourceReference(Border.BackgroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
                Grid.SetRow(line, 1); Grid.SetColumnSpan(line, 4);
                g.Children.Add(line);
                int r = 2;
                foreach (var m in models)
                {
                    int mu = (int)(N(m, "up") ?? 0), md = (int)(N(m, "down") ?? 0);
                    Cell(new TextBlock { Text = (S(m, "backend") ?? "–") + (S(m, "model") is string n ? " / " + n : ""), MaxWidth = 230, TextTrimming = TextTrimming.CharacterEllipsis }, r, 0);
                    Cell(new TextBlock { Text = mu.ToString() }, r, 1);
                    Cell(new TextBlock { Text = md.ToString() }, r, 2);
                    Cell(new TextBlock { Text = ChatTurnActions.GoodPercent(mu, md).ToString() }, r++, 3);
                }
                p.Children.Add(g);
            }
            if (why.Count > 0)
            {
                p.Children.Add(new TextBlock { Text = "Last reasons of a bad rating", Opacity = 0.65, Margin = new Thickness(0, 7, 0, 1) });
                foreach (var w in why) p.Children.Add(new TextBlock { Text = "• " + w, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 1) });
            }
            var notes = new List<string>();
            if (few && up + down > 0) notes.Add("Fewer than 5 ratings, not meaningful yet.");
            if (older > 0) notes.Add($"{older} older: rated before the file was last changed, or with a TcAgent before 0.62.33.");
            notes.Add("A rating applies to the whole answer, not only to this file.");
            notes.Add("Double-click: show these ratings");
            p.Children.Add(new TextBlock { Text = string.Join("\n", notes), Opacity = 0.55, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 7, 0, 0) });
            return ChatControl.Cloud(p);
        }

        // a rated answer: its question and what it used, with the titles of the lessons
        static ToolTip AnswerCloud(Dictionary<string, object> x, Dictionary<string, object> titles)
        {
            string Names(string k) => Strings(x, k) is List<string> l && l.Count > 0 ? string.Join(", ", l.Select(c => c.Substring(c.IndexOf('/') + 1))) : null;
            var lines = new List<KeyValuePair<string, string>>();
            void Add(string label, string text) { if (!string.IsNullOrEmpty(text)) lines.Add(new KeyValuePair<string, string>(label, text)); }
            Add("Workflow", S(x, "workflow") is string w ? w + (S(x, "step") is string st ? " (" + st + ")" : "") : null);
            Add("Skills", Names("skills"));
            Add("Lessons", string.Join("\n", Strings(x, "lessons").Select(id => id + (S(titles, id) is string t ? "  " + t : ""))));
            if (lines.Count == 0) Add("Used", x.TryGetValue("skills", out var k0) && k0 != null ? "no skill, lesson or workflow" : "not recorded (older version)");
            Add("Loaded earlier in this chat", Names("earlier"));
            Add("Changed since", Names("changed"));
            var g = new Grid { MaxWidth = 440 };
            ChatControl.FillCloud(g, S(x, "question") ?? "The conversation of this answer was deleted or cleaned up.", lines, "Double-click: show the answer");
            return ChatControl.Cloud(g);
        }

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
                item.Setters.Add(new Setter(ToolTipProperty, new Binding(l == ratingList ? nameof(Line.RatingTip) : nameof(Line.Tip))));
                item.Setters.Add(new Setter(ToolTipService.ShowDurationProperty, int.MaxValue));
                var few = new DataTrigger { Binding = new Binding(nameof(Line.Few)), Value = true };
                few.Setters.Add(new Setter(OpacityProperty, 0.5));
                item.Triggers.Add(few);
                TcUnitControl.ThemedSelection(item, true);
                l.ItemContainerStyle = item;
            }
            bool One() => ratingList.SelectedItems.Count == 1;
            var acts = new[] { 
                               A("Open", "Shows the rated answer in the chat, or as text when its conversation is not shown there (or double-click)", OpenRatedAnswer, One, "Enter"),
                               A("Let the agent check it …", "An answer of the web Advisor an operator found bad: puts it into the input of the chat; the agent looks for what was wrong and may propose a lesson", CheckRatedAnswer,
                                 () => One() && S(((Line)ratingList.SelectedItem).D, "text") != null),
                               A("Open folder", "Show the feedback file with the rating in the Explorer", () => ShowInExplorer(S((ratingList.SelectedItem as Line)?.D, "file")), One),
                               A("Open feedback file", "Open the file the rating is stored in, at its line", () => OpenFeedbackFile(ratingList, "rating"), One),
                               DropDown("Open used file", "The skills, lessons and the workflow the answer used, in the editor", () => One() && RatingKeys(((Line)ratingList.SelectedItem).D).Any(), UsedFiles), Sep,
                               A("Delete …", "Deletes the selected ratings (Ctrl / Shift + click selects several, Ctrl+A all shown); the answers in the chat stay", DeleteRatings, () => AnySelected(ratingList), "Del"), Sep,
                               A("Copy path", "Copy the paths of the feedback files of the selected ratings", () => CopyPath(Joined(Selected(ratingList), "file")), () => AnySelected(ratingList)) };
            ratingModels.ContextMenu = MenuOf(
                A("Show these ratings", "Shows only the ratings of this model in the list below", () => { if (ratingModels.SelectedItem is Line m) FilterRatings("Only " + ModelName(m), OfModel(m)); }, () => ratingModels.SelectedItem != null), Sep,
                A("Delete all ratings of this model …", "Deletes every rating of this backend and model", DeleteModelRatings, () => ratingModels.SelectedItem != null, "Del"));
            ratingModels.PreviewKeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Delete && ratingModels.SelectedItem != null) { DeleteModelRatings(); e.Handled = true; } };
            ratingList.ContextMenu = MenuOf(acts);
            ratingList.SelectionChanged += (s, e) => UpdateGates();
            ratingList.MouseDoubleClick += (s, e) => { if (ItemsControl.ContainerFromElement(ratingList, e.OriginalSource as DependencyObject) is ListViewItem) OpenRatedAnswer(); };
            ratingList.PreviewKeyDown += (s, e) => { if (ratingList.SelectedItem == null) return;
                if (e.Key == System.Windows.Input.Key.Enter) { OpenRatedAnswer(); e.Handled = true; } else if (e.Key == System.Windows.Input.Key.Delete) { DeleteRatings(); e.Handled = true; } };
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
            ratingOnly.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            ratingOnly.Background = TileBack; ratingOnly.BorderThickness = new Thickness(0);
            ratingOnly.Click += (s, e) => { ratingFilter = null; ratingOnly.Visibility = Visibility.Collapsed; FillRatings(); };
            bar.Children.Add(ratingOnly);
            var list = WithEmpty(ratingList, "No ratings here - rate an answer with 👍 / 👎 in the bar under it in the TcAgent Chat, or in the web Advisor.");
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
                                                                    : $"{up} 👍 · {down} 👎 · {ChatTurnActions.GoodPercent(up, down)} % good");
            ratingModels.ItemsSource = Part("models").Select(m => new Line
            {
                D = m, C1 = S(m, "backend") ?? "–", C2 = S(m, "model") ?? "–", N1 = I(m, "up"), N2 = I(m, "down"), N3 = ChatTurnActions.GoodPercent(I(m, "up"), I(m, "down")), N4 = I(m, "up") + I(m, "down"),
                Few = B(m, "few"), Tip = B(m, "few") ? "fewer than 5 ratings - not meaningful yet" : null
            }).ToList();
            ratingReasons.ItemsSource = Part("reasons").Select(x => new Line { D = x, C1 = S(x, "reason"), N1 = I(x, "count") }).ToList();
            var titles = r != null && r.TryGetValue("lessonTitles", out var lt) ? lt as Dictionary<string, object> : null;
            var want = ratingShow.SelectedIndex == 1 ? "up" : ratingShow.SelectedIndex == 2 ? "down" : null;
            ratingList.ItemsSource = Part("items").Where(x => (want == null || S(x, "value") == want) && (ratingShow.SelectedIndex != 3 || S(x, "source") != null) && (ratingFilter == null || ratingFilter(x))).Select(x => new Line
            {
                D = x, C1 = S(x, "value") == "up" ? "👍 good" : "👎 bad", Mark = S(x, "value") == "up" ? Green : Red,
                C2 = RatingTime(S(x, "time")), C3 = S(x, "backend") ?? "–", C4 = S(x, "model") ?? "–",
                C5 = string.Join(", ", Strings(x, "reasons")), C6 = S(x, "comment"), C7 = S(x, "question") ?? (S(x, "source") == null ? "(conversation no longer saved)" : S(x, "value") == "up" ? "(not kept with a 👍)" : "(kept on " + S(x, "machine") + " only, 90 days)"),
                C8 = RatingUsed(x) is string used && used.Length > 0 ? used : x.TryGetValue("skills", out var known) && known != null ? "none" : "–", Cloud = () => AnswerCloud(x, titles)
            }).ToList();
            Summary();
        }

        // the workflow with its step, the skills and the lessons the answer used (#603), empty if none or not recorded. In one line
        // for the list.
        static string RatingUsed(Dictionary<string, object> x) => string.Join(" · ", RatingParts(x, l => string.Join(", ", l)));

        static IEnumerable<string> RatingParts(Dictionary<string, object> x, Func<List<string>, string> lessons)
        {
            if (S(x, "workflow") is string w) yield return "Workflow: " + w + (S(x, "step") is string st ? " (" + st + ")" : "");
            if (Strings(x, "skills") is List<string> s && s.Count > 0) yield return "Skills: " + string.Join(", ", s);
            if (Strings(x, "lessons") is List<string> l && l.Count > 0) yield return "Lessons: " + lessons(l);
        }

        static string RatingTime(string iso) =>
            DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var t) ? t.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : iso;

        // the entries of "Open used file": the files as they are here now; one that is gone or of another project only says so
        Act[] UsedFiles()
        {
            var r = data != null && data.TryGetValue("ratings", out var ro) ? ro as Dictionary<string, object> : null;
            Dictionary<string, object> Map(string k) => r != null && r.TryGetValue(k, out var v) ? v as Dictionary<string, object> : null;
            return RatingKeys((ratingList.SelectedItem as Line)?.D).Select(key =>
            {
                var name = key.Substring(key.IndexOf('/') + 1);
                var path = Map("paths")?.FirstOrDefault(kv => kv.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Value as string;
                var kind = key.StartsWith("skills/") ? "Skill: " : key.StartsWith("lessons/") ? "Lesson: " : "Workflow: ";
                return A((kind + name + (kind == "Lesson: " && S(Map("lessonTitles"), name) is string t ? "  " + t : "")).Replace("_", "__"), path,
                         () => { if (path == null) Hint($"{name} is not here any more, or belongs to another project."); else OpenInEditor(path); });
            }).ToArray();
        }

        // question and answer an operator found bad; null for others, or when they are not on this PC
        static Dictionary<string, object> RatedText(Line l) => S(l.D, "text") is string f && System.IO.File.Exists(f)
            ? new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(System.IO.File.ReadAllText(f)) as Dictionary<string, object> : null;

        // the agent checks the answer and may propose a lesson; the person reads the text in the chat input and sends it
        void CheckRatedAnswer()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (!(ratingList.SelectedItem is Line l)) return;
            try
            {
                if (!(RatedText(l) is Dictionary<string, object> kept)) { Hint(l.C7); return; }
                BridgePackage.Instance?.ShowChat(true);
                if (ChatControl.Instance == null) { Error("The TcAgent Chat could not be opened."); return; }
                ChatControl.Instance.Prefill(ChatTurnActions.OperatorPrompt(S(kept, "question"), S(kept, "answer"), Strings(l.D, "reasons"), S(l.D, "comment")));
                status.Text = "The request is in the chat input - read it, change it, send it.";
            }
            catch (Exception ex) { Error(ex.Message); }
        }

        void OpenRatedAnswer()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (!(ratingList.SelectedItem is Line l)) { Hint("Select a rating first."); return; }
            try
            {
                if (S(l.D, "source") != null)          // of the web Advisor: its texts are in a file of this PC
                {
                    if (!(RatedText(l) is Dictionary<string, object> kept)) { Hint(l.C7); return; }
                    ChatControl.TextDialog("Rated answer", string.Join(" · ", new[] { l.C1, l.C2, l.C3, l.C5, l.C6 }.Where(x => !string.IsNullOrEmpty(x))) + "\n\n" + S(kept, "question") + "\n\n" + S(kept, "answer"));
                    return;
                }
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
