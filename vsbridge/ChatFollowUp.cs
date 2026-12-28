// TcAgent Chat - messages while the agent still works (TcAgent-internal#681):
//   Claude Code     goes into the running answer: it reads the message after its current step (src/InjectedMessages.cs). The
//                   bubble shows "sent" and then "read", and the answer continues below it.
//   other clients   take no message in between (nor does an older Claude Code): it waits in the queue above the input, can be
//                   changed or removed there, and goes out as a question of its own after the answer.
// Stop holds the queue, and a message the agent has not read goes back into it: after Stop nothing is sent by itself.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Microsoft.VisualStudio.PlatformUI;
using TcAgent;

namespace TcAgentBridge
{
    /// <summary>A message sent while the agent worked, with everything that goes with it.</summary>
    sealed class FollowUp
    {
        public string Text, Ctx;
        public List<Attachment> Att = new List<Attachment>();
        public bool FromCode;           // from the inline box in the code window
        public bool Early;              // sent before it was known whether this Claude Code takes messages: tried again then
        public string Id;               // the uuid in the running answer
        public bool Read;
        public UIElement Row; public TextBlock Note;
    }

    public sealed partial class ChatControl
    {
        internal const char ReadMark = '\u0002';                     // in the output buffer: + id + "\n" where the model read a message

        readonly List<FollowUp> queue = new List<FollowUp>();        // waits for the end of the answer
        readonly List<FollowUp> injected = new List<FollowUp>();     // sent into the running answer
        readonly List<string> turnAdded = new List<string>();        // what the agent read on the way to this answer
        bool queuePaused;
        Backend turnBackend;            // the backend of the running answer (the combo box may show another one already)
        string turnCtx;

        static string ClaudeUserLine(string uuid, string prompt) => new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(new Dictionary<string, object>
        {
            ["type"] = "user", ["uuid"] = uuid,
            ["message"] = new Dictionary<string, object>
            {
                ["role"] = "user",
                ["content"] = new object[] { new Dictionary<string, object> { ["type"] = "text", ["text"] = prompt } }
            }
        }) + "\n";

        // ------------------------------------------------------------------ sending
        // Enter while the agent works
        void SendWhileBusy(string external, string externalCtx)
        {
            var text = (external ?? input.Text).Trim();
            if (text.Length == 0) return;
            var f = new FollowUp { Text = text, FromCode = external != null };
            if (contextBox.IsChecked == true) f.Ctx = external != null ? externalCtx : contextOff ? null : EditorContext();
            if (MentionPrompt(text) is string refs) f.Ctx = (f.Ctx != null ? f.Ctx + "\n\n" : "") + refs;
            if (external == null)
            {
                f.Att = TakeAttachments();
                contextOff = false;
                RememberPrompt(text);
                input.Clear();
                UpdateContextChip();
            }
            // messages that wait keep their place in front of this one
            if (!queue.Any(q => q.Early) && Inject(f)) return;
            f.Early = TakesMessages() && sess?.Injected.Supported == null && !stoppedByUser;
            queue.Add(f);
            UpdateQueue();
        }

        /// <summary>The running agent reads messages in between - as far as known (a session that starts has reported nothing yet).</summary>
        bool TakesMessages() => turnBackend != null && turnBackend.Format == "claude-stream" && IsPersistent(turnBackend) && !compacting && sess?.Injected.Supported != false;

        /// <summary>Into the running answer; false: not possible, the message has to wait.</summary>
        bool Inject(FollowUp f)
        {
            var s = sess;
            if (s == null || s.Exited || s.InputStuck || s.Turn == null || s.Interrupted || s.Be != turnBackend || !TakesMessages() || stoppedByUser) return false;
            f.Id = Guid.NewGuid().ToString();
            if (!s.Injected.Add(f.Id)) return false;
            f.Read = false; f.Early = false;
            bool card; lock (openCards) card = openCards.Count > 0;
            f.Note = new TextBlock { Text = card ? "◌ sent · read after your answer to the open card" : $"◌ sent · {AgentWord} reads it after the current step",
                                     FontSize = 11, Opacity = 0.75, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 2, 0, 0) };
            f.Note.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            f.Row = AddUserBubble(f.Text, f.Ctx, f.Att, f.FromCode, f.Note);
            injected.Add(f);
            var sb = new StringBuilder(InjectedMessages.Note).Append('\n');
            if (f.Ctx != null && turnCtx?.StartsWith(f.Ctx, StringComparison.Ordinal) != true) { sb.Append("\n[User's editor context]\n").Append(f.Ctx).Append('\n'); turnCtx = f.Ctx; }
            if (AttachmentPrompt(f.Att) is string docs) sb.Append('\n').Append(docs);
            sb.Append("\n[Message]\n").Append(f.Text);
            // a write that fails: the session has ended, the message comes back into the queue with the end of the turn
            _ = WriteIn(s, ClaudeUserLine(f.Id, sb.ToString()), "your message").ContinueWith(t => { _ = t.Exception; });
            return true;
        }

        string AgentWord => turnBackend?.Key == "claude" ? "Claude" : ShortName(turnBackend?.Name) ?? "the agent";

        // ------------------------------------------------------------------ what Claude Code reports (reader thread)
        bool InjectedEvent(Session s, string line)
        {
            if (line.IndexOf("\"command_lifecycle\"", StringComparison.Ordinal) < 0) return false;
            Dictionary<string, object> e;
            try { e = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(line); } catch { return false; }
            string S(string k) => e.TryGetValue(k, out var v) ? v as string : null;
            if (e == null || S("type") != "command_lifecycle") return false;
            var known = s.Injected.Supported != null;
            s.Injected.Lifecycle(S("command_uuid"), S("state"), out var read, out var over);
            if (!known) Dispatcher.BeginInvoke(new Action(InjectEarly));
            if (read) { claudeNote = null; AgentAppend(ReadMark + S("command_uuid") + "\n"); }
            if (over) s.Turn?.TrySetResult(s.Answer.ToString());
            return true;
        }

        // messages written while the session was still starting
        void InjectEarly()
        {
            foreach (var f in queue.Where(q => q.Early).ToList())
            {
                if (queuePaused || !busy || !Inject(f)) break;
                queue.Remove(f);
            }
            UpdateQueue();
        }

        // UI thread, from FlushAgent: everything written before is shown, what follows goes below this message
        void MessageRead(string id)
        {
            var f = injected.FirstOrDefault(x => x.Id == id && !x.Read);
            if (f == null) return;
            if (cur != null && cur.Raw.Length == 0) DropEmptyBubble(); else EndBubble();
            var first = FirstUnread();              // read in another order than sent
            if (first >= 0 && msgs.Children[first] != f.Row) { msgs.Children.Remove(f.Row); msgs.Children.Insert(first, f.Row); }
            f.Read = true;
            f.Note.Text = $"✓ read by {AgentWord} at {ChatTurnActions.Elapsed(DateTime.Now - turnStart)}";
            f.Note.Foreground = OkBrush; f.Note.Opacity = 1;
            turnAdded.Add(f.Text);
            Record("added", new Dictionary<string, object> { ["text"] = f.Text });
            StartAgent(turnBackend?.Name ?? "Agent");
        }

        /// <summary>The place of the first message the agent has not read yet, -1 if there is none.</summary>
        int FirstUnread()
        {
            foreach (var f in injected) if (!f.Read && f.Row != null && msgs.Children.IndexOf(f.Row) is int i && i >= 0) return i;
            return -1;
        }

        string QuestionWithAdded(string text) => turnAdded.Aggregate(text, ChatHistory.WithAdded);

        // ------------------------------------------------------------------ Stop, the end of the answer
        /// <summary>The lines that take back the messages Claude Code has not read.</summary>
        static string CancelUnread(Session s) => string.Concat(s.Injected.Unread().Select(id => new JavaScriptSerializer().Serialize(new Dictionary<string, object>
        {
            ["type"] = "control_request", ["request_id"] = "cancel-" + Guid.NewGuid().ToString("N"),
            ["request"] = new Dictionary<string, object> { ["subtype"] = "cancel_async_message", ["message_uuid"] = id }
        }) + "\n"));

        void HoldQueue()
        {
            if (queue.Count == 0 && injected.All(f => f.Read)) return;
            queuePaused = true;
            UpdateQueue();
        }

        // the end of a turn: what the agent has not read waits in the queue again, in front of the others
        void TakeBackUnread()
        {
            var back = injected.Where(f => !f.Read).ToList();
            injected.Clear();
            if (back.Count == 0) return;
            foreach (var f in back) { if (f.Row != null) msgs.Children.Remove(f.Row); f.Row = null; f.Note = null; }
            queue.InsertRange(0, back);
            queuePaused = true;
        }

        /// <summary>After an answer: late answers to question cards first (#680), then the next message of the queue.</summary>
        void SendNext()
        {
            if (busy || SendLateAnswers()) return;
            if (queuePaused || queue.Count == 0) { UpdateQueue(); return; }
            var f = queue[0];
            queue.RemoveAt(0);
            Send(queued: f);
        }

        /// <summary>New chat, another solution.</summary>
        void ClearFollowUps()
        {
            queue.Clear(); injected.Clear(); queuePaused = false;
            UpdateQueue();
        }

        // ------------------------------------------------------------------ the queue above the input
        readonly StackPanel queueRows = new StackPanel();
        readonly TextBlock queueHead = new TextBlock { FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        readonly Run queueSwitch = new Run();
        Border queueBar;

        FrameworkElement QueueBar()
        {
            queueHead.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            var link = new Hyperlink(queueSwitch);
            link.Click += (s, e) => { queuePaused = !queuePaused; UpdateQueue(); if (!queuePaused) SendNext(); };
            var right = new TextBlock(link) { FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
            var head = new DockPanel { Margin = new Thickness(8, 3, 8, 3) };
            DockPanel.SetDock(right, Dock.Right);
            head.Children.Add(right); head.Children.Add(queueHead);
            var all = new DockPanel();
            DockPanel.SetDock(head, Dock.Top);
            all.Children.Add(head);
            all.Children.Add(new ScrollViewer { Content = queueRows, MaxHeight = 110, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            queueBar = new Border { Child = all, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Margin = new Thickness(6, 2, 6, 2), Background = AgentBubble, Visibility = Visibility.Collapsed };
            queueBar.SetResourceReference(Border.BorderBrushProperty, EnvironmentColors.ToolWindowBorderBrushKey);
            return queueBar;
        }

        void UpdateQueue()
        {
            if (queueBar == null) return;
            queueBar.Visibility = queue.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            queueRows.Children.Clear();
            queueHead.Text = queuePaused ? "Not sent yet" : queue.All(f => f.Early) ? "Goes out as soon as the agent has started" : queue.Count == 1 ? "Goes out after this answer" : "Go out after this answer, one by one";
            queueSwitch.Text = !queuePaused ? "Pause" : busy ? "Send after this answer" : "Send";
            for (int i = 0; i < queue.Count; i++)
            {
                var f = queue[i];
                var text = new TextBlock { Text = $"{i + 1}  {Short(f.Text, 300)}" + (f.Att.Count > 0 ? $"  📎 {f.Att.Count}" : ""), ToolTip = f.Text, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
                text.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
                var row = new DockPanel { Margin = new Thickness(8, 0, 4, 1) };
                void Add(string glyph, string tip, Action click)
                {
                    var b = new Button { Template = TcUnitControl.FlatButton, Focusable = false };
                    Symbol(b, glyph, tip);
                    ((TextBlock)b.Content).FontSize = 11.5;
                    b.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
                    System.Windows.Automation.AutomationProperties.SetName(b, tip);
                    b.Click += (s, e) => click();
                    DockPanel.SetDock(b, Dock.Right);
                    row.Children.Add(b);
                }
                Add("\uE711", "Remove this message", () => { queue.Remove(f); UpdateQueue(); });
                Add("\uE70F", "Change it: back into the input", () => EditQueued(f));
                row.Children.Add(text);
                queueRows.Children.Add(row);
            }
        }

        void EditQueued(FollowUp f)
        {
            if (!queue.Remove(f)) return;
            input.Text = input.Text.Trim().Length > 0 ? f.Text + "\n" + input.Text : f.Text;
            foreach (var a in f.Att) AddAttachment(a);
            UpdateQueue();
            FocusInput();
        }

        // the input while the agent works: what Enter does
        void FollowUpHints()
        {
            var takes = TakesMessages();
            placeholder.Text = takes ? $"Add something for {AgentWord} while it works …" : "Write the next message …";
            keys.Text = (takes ? "Enter adds to the running answer" : $"Enter puts it in the queue · {(compacting ? "not while it compacts the conversation" : AgentWord + " cannot take messages in between")}") + " · Shift+Enter new line · Esc stops";
        }
    }
}
