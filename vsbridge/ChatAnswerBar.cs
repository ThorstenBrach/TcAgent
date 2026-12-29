// TcAgent Chat - the action bar under every finished answer (TcAgent-internal#579): 👍 / 👎 / Regenerate / Copy / Delete,
// drawn as line icons (ChatIcons.cs); a rated thumb is shown filled.
//   👍          a rating record in the local feedback store (TcAgent.exe feedback rate, Ratings.cs); a second click takes it back
//   👎          a small picker under the answer: reasons, a comment, "Let the agent propose a lesson"; Send writes the rating and a
//              feedback entry (Knowledge > Feedback, tc_feedback list); the lesson goes through a question card, never silently
//   ↻          sends the same question again; a turn that changed something (writing tool calls) asks first - the changes stay
//   ⧉          copies the answer text (without the tool lines)
//   🗑          removes the question and the answer from the conversation and from its saved history; the agent's own session
//              still knows them
// Only ids and metadata are stored, no prompt text or code. Local only, nothing leaves the PC. Rules: ChatTurnActions.cs.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Microsoft.VisualStudio.PlatformUI;

namespace TcAgentBridge
{
    /// <summary>One question and its answer in this chat window (#579).</summary>
    sealed class ChatTurn
    {
        public string Id, Text, Ctx, Backend, Model, Effort, Workflow, Step, Rating;
        public List<string> Skills = new List<string>(), Lessons = new List<string>();      // used in the turn (#603)
        public List<string> Earlier = new List<string>();                                     // those of them an earlier question loaded (keys)
        public Dictionary<string, object> Hashes = new Dictionary<string, object>();          // key, fingerprint when loaded; lock it
        public List<Attachment> Att = new List<Attachment>();
        public List<KeyValuePair<string, string>> Calls = new List<KeyValuePair<string, string>>();   // tool, short arguments
        public List<UIElement> Elements = new List<UIElement>();                                       // question ... bar
        public KeyValuePair<string, string> Pair;                                                      // in history
        public double? Seconds, Cost; public long? In, Out;
        public string File;                                                                            // of a saved conversation that is shown (#579); null: the running one
        public bool ActionsKnown = true, HadContext, Touched;                                          // Touched: rated in this window since it is shown
    }

    public sealed partial class ChatControl
    {
        readonly List<KeyValuePair<string, string>> turnCalls = new List<KeyValuePair<string, string>>();   // the calls of the running turn
        readonly ChatTurnActions.Knowledge turnKnowledge = new ChatTurnActions.Knowledge();                // what the running turn used (#603), lock turnCalls
        readonly Dictionary<string, Action<Dictionary<string, object>>> showRating = new Dictionary<string, Action<Dictionary<string, object>>>(StringComparer.Ordinal);   // turn id: its bar shows this saved rating
        readonly Dictionary<string, Action> unmark = new Dictionary<string, Action>(StringComparer.Ordinal);      // turn id: its bar shows no rating any more
        string turnWorkflow;                    // the workflow of the running turn (also when it finished in the turn)

        /// <summary>Ratings deleted in the Ratings tab: the bars under their answers show none any more (UI thread).</summary>
        internal void RatingsDeleted(IEnumerable<string> turns) { foreach (var t in turns) if (unmark.TryGetValue(t, out var a)) a(); }

        /// <summary>The bar under the finished answer of this turn (UI thread, end of Send).</summary>
        void AddAnswerBar(ChatTurn turn, TurnStats st, KeyValuePair<string, string> pair, UIElement firstElement)
        {
            turn.Pair = pair;
            if (turn.File == null)
            {
                lock (turnCalls)
                {
                    turn.Calls = turnCalls.ToList();
                    turn.Step = turnKnowledge.Step;
                }
                turn.Workflow = turnWorkflow ?? workflowName;
            }
            turn.Model = st?.Model; turn.Effort = st?.Effort;
            turn.Seconds = st?.Seconds; turn.In = st?.In; turn.Out = st?.Out; turn.Cost = st?.Cost;

            var outer = new StackPanel { Margin = new Thickness(44, -2, 16, 4), HorizontalAlignment = HorizontalAlignment.Left };
            var bar = new StackPanel { Orientation = Orientation.Horizontal, Opacity = 0.55 };
            outer.MouseEnter += (s, e) => bar.Opacity = 1;
            outer.MouseLeave += (s, e) => bar.Opacity = 0.55;
            outer.Children.Add(bar);
            var below = new StackPanel();          // the 👎 picker, the Regenerate and Delete questions
            outer.Children.Add(below);

            var up = BarButton(ChatIcons.ThumbUp, "Good answer (saved locally; click again to take it back)");
            var down = BarButton(ChatIcons.ThumbDown, "Not a good answer: pick the reasons (saved locally as feedback)");
            var regen = BarButton(ChatIcons.Regenerate, "Regenerate: send the same question again");
            var copy = BarButton(ChatIcons.Copy, "Copy this answer");
            var del = BarButton(ChatIcons.Delete, "Delete this question and answer from the conversation and its saved history (the agent's session still knows them)");
            foreach (var b in new[] { up, down, regen, copy, del }) bar.Children.Add(b);

            void Mark()
            {
                up.Content = ChatIcons.Icon(turn.Rating == "up" ? ChatIcons.ThumbUpFilled : ChatIcons.ThumbUp);
                down.Content = ChatIcons.Icon(turn.Rating == "down" ? ChatIcons.ThumbDownFilled : ChatIcons.ThumbDown);
                up.Opacity = turn.Rating == "down" ? 0.4 : 1;
                down.Opacity = turn.Rating == "up" ? 0.4 : 1;
                up.ToolTip = turn.Rating == "up" ? "Rated good - click to take it back" : "Good answer (saved locally; click again to take it back)";
            }

            unmark[turn.Id] = () => { turn.Rating = null; turn.Touched = true; below.Children.Clear(); Mark(); };
            showRating[turn.Id] = r =>
            {
                if (turn.Touched) return;                   // clicked while the store was read: the click is newer
                string R(string k) => r.TryGetValue(k, out var v) ? v as string : null;
                List<string> L(string k) => r.TryGetValue(k, out var v) && v is System.Collections.IEnumerable l && !(v is string) ? l.Cast<object>().Select(Convert.ToString).ToList() : null;
                turn.Rating = R("value");
                // what the rating knew then: a changed rating keeps it
                turn.Model = R("model") ?? turn.Model; turn.Effort = R("effort") ?? turn.Effort; turn.Workflow = R("workflow") ?? turn.Workflow; turn.Step = R("step") ?? turn.Step;
                turn.Skills = L("skills") ?? turn.Skills; turn.Lessons = L("lessons") ?? turn.Lessons; turn.Earlier = L("earlier") ?? turn.Earlier;
                if (r.TryGetValue("hashes", out var ho) && ho is Dictionary<string, object> h) lock (turn.Hashes) foreach (var kv in h) turn.Hashes[kv.Key] = kv.Value;
                Mark();
            };
            up.Click += (s, e) =>
            {
                below.Children.Clear();
                turn.Rating = turn.Rating == "up" ? null : "up";
                Mark();
                SaveRating(turn, turn.Rating ?? "clear", null, null);
                status.Text = turn.Rating == "up" ? "Thanks - rated good (saved locally)." : "Rating taken back.";
            };
            down.Click += (s, e) => { below.Children.Clear(); ShowBelow(below, DownPicker(turn, below, Mark)); };
            regen.Click += (s, e) =>
            {
                below.Children.Clear();
                if (busy) { status.Text = "The agent is still working - Regenerate after its answer."; return; }
                var ask = SavedTurn.RegenerateQuestion(turn.Calls, turn.ActionsKnown, turn.HadContext);
                if (ask == null) { Regenerate(turn); return; }
                ShowBelow(below, Ask(ask, "Regenerate anyway", () => { below.Children.Clear(); Regenerate(turn); }, () => below.Children.Clear()));
            };
            copy.Click += (s, e) =>
            {
                try { Clipboard.SetText(turn.Pair.Value ?? ""); status.Text = "Answer copied."; }
                catch (Exception ex) { status.Text = "Could not copy: " + ex.Message; }
            };
            del.Click += (s, e) =>
            {
                below.Children.Clear();
                if (busy) { status.Text = "The agent is still working - delete after its answer."; return; }
                ShowBelow(below, Ask("Delete this question and its answer from the conversation and its saved history? The agent's own session still knows them.",
                                       "Delete", () => DeleteTurn(turn), () => below.Children.Clear()));
            };

            AddMessage(outer);
            var start = firstElement != null ? msgs.Children.IndexOf(firstElement) : -1;
            if (start < 0) start = msgs.Children.IndexOf(outer);
            for (var i = Math.Max(0, start); i < msgs.Children.Count; i++) turn.Elements.Add(msgs.Children[i]);
        }

        // the question under the answer is often below the visible part (last answer): scroll so it can be seen
        void ShowBelow(Panel below, FrameworkElement e)
        {
            below.Children.Add(e);
            Dispatcher.BeginInvoke(new Action(() => e.BringIntoView()), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        static Button BarButton(string icon, string tip)
        {
            var b = new Button
            {
                Content = ChatIcons.Icon(icon), ToolTip = tip, Padding = new Thickness(5, 3, 5, 3), Margin = new Thickness(0, 0, 2, 0), MinWidth = 26,
                Background = Brushes.Transparent, BorderThickness = new Thickness(0), FontSize = 12.5, Cursor = System.Windows.Input.Cursors.Hand,
                Focusable = true
            };
            b.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            System.Windows.Automation.AutomationProperties.SetName(b, tip);
            return b;
        }

        // a small question under the answer: text, the action button, Cancel
        FrameworkElement Ask(string text, string action, Action yes, Action no)
        {
            var p = new StackPanel { Margin = new Thickness(4, 4, 0, 4), MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left };
            var t = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 0, 0, 4) };
            t.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            p.Children.Add(t);
            var row = new WrapPanel();
            var go = CardButton(action, true); go.Click += (s, e) => yes();
            var cancel = CardButton("Cancel", no: true); cancel.Click += (s, e) => no();
            row.Children.Add(go); row.Children.Add(cancel);
            p.Children.Add(row);
            return p;
        }

        // the 👎 picker: reasons (several), a comment, "Let the agent propose a lesson", Send / Cancel
        FrameworkElement DownPicker(ChatTurn turn, Panel below, Action mark)
        {
            var p = new StackPanel { Margin = new Thickness(4, 4, 0, 4), MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left };
            var head = new TextBlock { Text = "What was not good? (several possible)", FontSize = 12, Margin = new Thickness(0, 0, 0, 4) };
            head.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            p.Children.Add(head);
            var chips = new WrapPanel();
            var toggles = new List<ToggleButton>();
            foreach (var r in ChatTurnActions.Reasons)
            {
                var tb = new ToggleButton { Content = r, Padding = new Thickness(7, 1, 7, 2), Margin = new Thickness(0, 0, 4, 4), FontSize = 11.5 };
                toggles.Add(tb); chips.Children.Add(tb);
            }
            p.Children.Add(chips);
            var comment = new TextBox { MinHeight = 24, TextWrapping = TextWrapping.Wrap, AcceptsReturn = false, Margin = new Thickness(0, 0, 0, 4),
                                        ToolTip = "Optional: what should have happened" };
            p.Children.Add(comment);
            var lesson = new CheckBox { Content = "Let the agent propose a lesson (you confirm it on a card)", Margin = new Thickness(0, 0, 0, 6) };
            lesson.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            p.Children.Add(lesson);
            var row = new WrapPanel();
            var send = CardButton("Send", true);
            var cancel = CardButton("Cancel", no: true);
            send.Click += (s, e) =>
            {
                var reasons = toggles.Where(t => t.IsChecked == true).Select(t => (string)t.Content).ToList();
                turn.Rating = "down";
                mark();
                below.Children.Clear();
                SaveRating(turn, "down", reasons, comment.Text);
                status.Text = "Thanks - rated not good" + (reasons.Count + comment.Text.Trim().Length > 0 ? " and saved as feedback (Knowledge > Feedback)." : " (saved locally).");
                if (lesson.IsChecked == true)
                {
                    if (busy) status.Text += " The agent is busy - ask for the lesson after its answer.";
                    else Send(ChatTurnActions.LessonPrompt(reasons, comment.Text));
                }
            };
            cancel.Click += (s, e) => below.Children.Clear();
            row.Children.Add(send); row.Children.Add(cancel);
            p.Children.Add(row);
            return p;
        }

        // the same question again; the old answer stays, dimmed, as "previous answer"
        void Regenerate(ChatTurn turn)
        {
            foreach (var e in turn.Elements) if (e is FrameworkElement fe) fe.Opacity = 0.55;
            if (turn.Elements.LastOrDefault() is StackPanel bar && bar.Children.Count > 0 && bar.Children[0] is Panel buttons)
            {
                buttons.IsEnabled = false;
                var note = new TextBlock { Text = "previous answer - regenerated below", FontSize = 11, Opacity = 0.8, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                note.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
                buttons.Children.Add(note);
            }
            Send(turn.Text, turn.Ctx, turn);
        }

        // out of the conversation, the history the chat sends along (non-persistent backends) and the saved file
        void DeleteTurn(ChatTurn turn)
        {
            foreach (var e in turn.Elements) msgs.Children.Remove(e);
            history.Remove(turn.Pair);
            var gone = new Dictionary<string, object> { ["turn"] = turn.Id };
            if (turn.File == null) Record("deleted", gone);
            else lock (writesLock) writes = writes.ContinueWith(_ => TcAgent.ChatHistory.Append(turn.File, "deleted", gone), TaskScheduler.Default);      // maybe not the conversation that is written now
            if (handover != null && handover.File == turn.File)
            {
                handover.Entries.Add(new TcAgent.ChatHistory.Entry { Type = "deleted", Data = gone, Time = handover.Last });
                TcAgent.ChatHistory.RemoveDeleted(handover.Entries);             // not in the summary for the agent either
            }
            ShowEmptyState();
            RefreshSidebar();
            status.Text = "Question and answer deleted from the conversation and its saved history.";
        }

        /// <summary>The end of a question: what it used, also from earlier in the chat. What it loaded is written into the conversation with
        /// the fingerprints of the texts (TcAgent.exe feedback hashes, in the background), so it is known after a restart of the IDE too.</summary>
        void EndKnowledge(ChatTurn turn, string question, string answer)
        {
            List<string> now;
            lock (turnCalls)
            {
                now = turnKnowledge.EndTurn(question, answer);
                turn.Skills = turnKnowledge.Skills.ToList(); turn.Lessons = turnKnowledge.Lessons.ToList(); turn.Earlier = turnKnowledge.Earlier.ToList();
                foreach (var k in turn.Earlier) if (turnKnowledge.Loaded.TryGetValue(k, out var h) && h != null) lock (turn.Hashes) turn.Hashes[k] = h;
            }
            if (now.Count == 0) return;
            var exe = TcUnitControl.TcAgentExe();
            string conv; lock (writesLock) conv = saveHistory ? convFile : null;
            var json = new JavaScriptSerializer().Serialize(new Dictionary<string, object> { ["turn"] = turn.Id, ["skills"] = turn.Skills, ["lessons"] = turn.Lessons, ["solution"] = SolutionDir() });
            Task.Run(() =>
            {
                var hashes = new Dictionary<string, object>();
                var file = Path.Combine(Path.GetTempPath(), "tcagent-hashes-" + Guid.NewGuid().ToString("N") + ".json");
                try
                {
                    if (exe != null)
                    {
                        File.WriteAllText(file, json);
                        var psi = new ProcessStartInfo(exe, "feedback hashes --file \"" + file + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
                        using (var pr = Process.Start(psi))
                        {
                            var o = pr.StandardOutput.ReadToEnd();
                            if (!pr.WaitForExit(30000)) { try { pr.Kill(); } catch { } }
                            else if (pr.ExitCode == 0) hashes = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(o) ?? hashes;
                        }
                    }
                }
                catch { }                        // without fingerprints: a later rating counts as older
                finally { try { File.Delete(file); } catch { } }
                string Hash(string k) => hashes.TryGetValue(k, out var v) ? v as string : null;
                lock (turn.Hashes) foreach (var k in now) if (Hash(k) is string h) turn.Hashes[k] = h;
                lock (turnCalls) foreach (var k in now) if (turnKnowledge.Loaded.ContainsKey(k)) turnKnowledge.Loaded[k] = Hash(k);
                if (conv == null) return;
                var data = new Dictionary<string, object> { ["loaded"] = string.Join(";", now.Select(k => k + "=" + Hash(k))) };
                lock (writesLock) writes = writes.ContinueWith(_ => TcAgent.ChatHistory.Append(conv, "knowledge", data), TaskScheduler.Default);
            });
        }

        /// <summary>The bar under an answer of a saved conversation (ShowConversation, ChatRecord.cs); ratings come with LoadRatings.</summary>
        void AddSavedBar(TcAgent.ChatHistory.Conversation c, SavedTurn t, TurnStats st, KeyValuePair<string, string> pair, UIElement question)
        {
            if (string.IsNullOrEmpty(t.Id) || t.Stopped) return;         // a question of an old TcAgent has no id to rate or delete it by
            var turn = new ChatTurn
            {
                Id = t.Id, Text = pair.Key, Backend = st?.Backend ?? c.Backend, File = c.File, Workflow = t.Workflow, Step = t.Step,
                Calls = t.Calls, Skills = t.Skills, Lessons = t.Lessons, Earlier = t.Earlier, Hashes = t.Hashes, ActionsKnown = t.ActionsKnown, HadContext = t.HadContext
            };
            AddAnswerBar(turn, st, pair, question);
        }

        /// <summary>The saved ratings of a conversation, read in the background (TcAgent.exe feedback ratings): the rated thumbs are filled.</summary>
        void LoadRatings(string conversation)
        {
            var exe = TcUnitControl.TcAgentExe();
            if (exe == null) return;
            Task.Run(() =>
            {
                try
                {
                    var psi = new ProcessStartInfo(exe, "feedback ratings --conversation \"" + conversation + "\"")
                    { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = System.Text.Encoding.UTF8 };
                    string o;
                    using (var pr = Process.Start(psi))
                    {
                        o = pr.StandardOutput.ReadToEnd();
                        if (!pr.WaitForExit(30000)) { try { pr.Kill(); } catch { } return; }
                        if (pr.ExitCode != 0) return;
                    }
                    var all = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(o);
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        foreach (var kv in all) if (kv.Value is Dictionary<string, object> r && showRating.TryGetValue(kv.Key, out var show)) show(r);
                    }));
                }
                catch { }                        // the thumbs stay empty, the ratings are safe in the store
            });
        }

        // TcAgent.exe feedback rate --file <json>: the store of tc_feedback (TCAGENT_FEEDBACK), in the background
        void SaveRating(ChatTurn turn, string value, IList<string> reasons, string comment)
        {
            turn.Touched = true;
            var exe = TcUnitControl.TcAgentExe();
            if (exe == null) { status.Text = "Rating not saved: TcAgent.exe not found."; return; }
            var meta = new Dictionary<string, object>
            {
                ["turn"] = turn.Id, ["value"] = value, ["conversation"] = (turn.File ?? convFile) is string cf ? Path.GetFileNameWithoutExtension(cf) : null,
                ["backend"] = turn.Backend, ["model"] = turn.Model, ["effort"] = turn.Effort, ["workflow"] = turn.Workflow, ["step"] = turn.Workflow != null ? turn.Step : null,
                ["skills"] = turn.Skills, ["lessons"] = turn.Lessons, ["earlier"] = turn.Earlier,
                ["seconds"] = turn.Seconds != null ? (object)Math.Round(turn.Seconds.Value) : null,
                ["tokensIn"] = turn.In, ["tokensOut"] = turn.Out, ["cost"] = turn.Cost,
                ["tools"] = turn.Calls.GroupBy(c => c.Key).ToDictionary(g => g.Key, g => (object)g.Count()),
                ["solution"] = SolutionDir()
            };
            if (reasons != null) meta["reasons"] = reasons.ToList();
            if (!string.IsNullOrWhiteSpace(comment)) meta["comment"] = comment.Trim();
            foreach (var k in meta.Where(kv => kv.Value == null).Select(kv => kv.Key).ToList()) meta.Remove(k);
            string json;
            lock (turn.Hashes) { meta["hashes"] = turn.Hashes; json = new JavaScriptSerializer().Serialize(meta); }
            Task.Run(() =>
            {
                var file = Path.Combine(Path.GetTempPath(), "tcagent-rating-" + Guid.NewGuid().ToString("N") + ".json");
                try
                {
                    File.WriteAllText(file, json);
                    var psi = new ProcessStartInfo(exe, "feedback rate --file \"" + file + "\"")
                    { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                    using (var pr = Process.Start(psi))
                    {
                        var err = pr.StandardError.ReadToEnd();
                        pr.StandardOutput.ReadToEnd();
                        if (!pr.WaitForExit(30000)) { try { pr.Kill(); } catch { } }
                        if (pr.ExitCode != 0)
                            Dispatcher.BeginInvoke(new Action(() => status.Text = "Rating not saved: " + (err ?? "").Trim()));
                    }
                }
                catch (Exception ex) { Dispatcher.BeginInvoke(new Action(() => status.Text = "Rating not saved: " + ex.Message)); }
                finally { try { File.Delete(file); } catch { } }
            });
        }
    }
}
