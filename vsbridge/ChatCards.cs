// TcAgent Chat - questions of the agent as cards in the conversation instead of separate dialog windows. Every card says
// what it is about: Goal (what the agent wants to do), Consequence (what happens on yes), Gate (why it asks) - and has one
// primary button (focused: Enter) and Esc for "no":
//   permission card   Claude Code asks before a tool call its rules do not allow (allow once / for this session / deny)
//   question card     the agent asks with AskUserQuestion or tc_ask_user (options, several if allowed, or a free answer)
//   gate card         TcAgent asks before a runtime action (activate, PLC start/stop, ADS write - TCAGENT_CONFIRM)
// The reader thread of the session waits until the card is answered; New chat / Stop / end of the session answer an
// open card with "deny" / "not answered". After the answer the card stays in the conversation, disabled, with the decision.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Microsoft.VisualStudio.PlatformUI;

namespace TcAgentBridge
{
    public sealed partial class ChatControl
    {
        static readonly Brush CardBorder = Freeze(new SolidColorBrush(Color.FromRgb(0x00, 0x78, 0xD4)));
        static readonly Brush CardBack = Freeze(new SolidColorBrush(Color.FromArgb(0x1C, 0x00, 0x78, 0xD4)));

        // cancel actions of the open cards (New chat, Stop, end of the session)
        readonly List<Action> openCards = new List<Action>();

        void CancelOpenCards()
        {
            List<Action> all;
            lock (openCards) { all = openCards.ToList(); openCards.Clear(); }
            foreach (var a in all) a();
        }

        // Shows a card (UI thread) and waits on the calling thread (the reader of the session) for its result.
        // build gets "done": call it with the result on a click; cancelled = result if the card is closed from outside.
        // sound = the notice for the user (ChatSounds.cs: "question" or "confirmation"), played per the sound mode.
        // label = the short text of the card in the list of open cards (#580).
        // clock = how long the card is valid (CardClock.cs, #685): the countdown in its lower right corner; null = no time limit.
        // expired = called when the time is over (UI thread, before the card returns "cancelled"); its text stands on the card.
        T WaitForCard<T>(Func<Action<T>, Panel, FrameworkElement> build, T cancelled, string sound, string label = null,
                         CardClock clock = null, Func<string> expired = null, bool restartOnInput = false)
        {
            long pendingId = 0;
            var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            FrameworkElement card = null;
            Panel cardBody = null;
            void Close(T result)
            {
                if (!tcs.TrySetResult(result)) return;
                Dispatcher.BeginInvoke(new Action(() => { if (card != null) card.IsEnabled = false; }));
            }
            Action cancel = () =>
            {
                if (tcs.Task.IsCompleted) return;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    CloseCard(cardBody, "✖ Not answered (the chat was stopped or started anew)");
                }));
                Close(cancelled);
            };
            lock (openCards) openCards.Add(cancel);
            Dispatcher.Invoke(new Action(() =>
            {
                FlushAgent(); EndBubble();         // the card comes after the text so far; later text starts a new bubble
                var body = new StackPanel();
                cardBody = body;
                card = build(Close, body);
                if (clock?.Runs == true)
                    AddCountdown(body, clock, tcs.Task, restartOnInput, () =>
                    {
                        if (tcs.Task.IsCompleted) return;
                        CloseCard(body, "⌛ " + (expired?.Invoke() ?? "Expired - not answered"));
                        card.Opacity = 0.7;
                        Close(cancelled);
                    });
                AddMessage(card);
                pendingId = PendingAdded(label, card);     // the count of open cards (ChatPendingCards.cs, #580)
                scroller.ScrollToEnd();
                var shown = card;
                shown.Dispatcher.BeginInvoke(new Action(() => { scroller.ScrollToEnd(); shown.BringIntoView(); }), System.Windows.Threading.DispatcherPriority.Loaded);
                status.Text = "Waiting for your answer in the chat …";
                // the primary button gets the focus: Enter answers, Esc says no
                var primary = body.Children.OfType<WrapPanel>().SelectMany(w => w.Children.OfType<Button>()).FirstOrDefault(b => b.Tag as string == "primary");
                card.Dispatcher.BeginInvoke(new Action(() => primary?.Focus()), System.Windows.Threading.DispatcherPriority.Input);
            }));
            ChatSounds.WaitStarted();          // no typing sound while the card waits for the user (#533)
            try
            {
                ChatSounds.Notify(sound);      // on its own thread - the reader waits for the answer, not for the sound
                var value = tcs.Task.Result;
                lock (openCards) openCards.Remove(cancel);
                return value;
            }
            finally
            {
                ChatSounds.WaitEnded();
                PendingRemoved(pendingId);
            }
        }

        // what became of a card; its mark (✔ ✖ ⌛) is shown as an icon (CardIcons.cs, #703)
        CardLine ResultLine(string text)
        {
            var t = CardText("", 11.5, 0.9);
            t.Text = text;
            return new CardLine(t, 15, 5);
        }

        // the buttons go, the reason stays (UI thread)
        void CloseCard(Panel body, string reason)
        {
            if (body == null) return;
            foreach (var w in body.Children.OfType<WrapPanel>().ToList()) w.Visibility = Visibility.Collapsed;
            body.Children.Add(ResultLine(reason));
        }

        // the countdown in the lower right corner of the card (#685): a click starts the time again; with restartOnInput also
        // every key and click on the card, so that a question does not expire while somebody is answering it
        void AddCountdown(Panel body, CardClock clock, Task answered, bool restartOnInput, Action expired)
        {
            var text = CardText("", 11.5, 0.8);
            text.Margin = new Thickness(0);
            var line = new CardLine(text, 14, 4);
            var box = new Border { Child = line, Background = Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(4, 1, 0, 0),
                                   Cursor = System.Windows.Input.Cursors.Hand, Focusable = false,
                                   ToolTip = "How long this card is valid - click to start the time again" };
            body.Children.Add(box);
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            void Show()
            {
                var left = clock.Left(DateTime.UtcNow);
                line.Text = "⏱ " + CardClock.Text(left);
                if (left <= 15) { text.Foreground = WarnBrush; text.Opacity = 1; }
                else { text.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey); text.Opacity = 0.8; }
            }
            void Again() { if (answered.IsCompleted) return; clock.Restart(DateTime.UtcNow); Show(); }
            box.MouseLeftButtonUp += (s, e) => { Again(); e.Handled = true; };
            if (restartOnInput)
            {
                body.PreviewKeyDown += (s, e) => Again();
                body.PreviewMouseDown += (s, e) => Again();
            }
            timer.Tick += (s, e) =>
            {
                if (!answered.IsCompleted && !clock.Expired(DateTime.UtcNow)) { Show(); return; }
                timer.Stop();
                box.Visibility = Visibility.Collapsed;
                expired();
            };
            Show();
            timer.Start();
        }

        // Esc on the card = the "no" button (Tag "no")
        Border Card(string title, Panel body)
        {
            body.PreviewKeyDown += (s, e) =>
            {
                if (e.Key != System.Windows.Input.Key.Escape) return;
                var no = body.Children.OfType<WrapPanel>().SelectMany(w => w.Children.OfType<Button>()).FirstOrDefault(b => b.Tag as string == "no");
                if (no != null && no.IsVisible) { no.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); e.Handled = true; }
            };
            var head = new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, FontSize = 12, Margin = new Thickness(0, 0, 0, 4) };
            head.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            body.Children.Insert(0, new CardLine(head, 18, 7));          // the mark of the title as an icon (CardIcons.cs, #703)
            return TaStyle.Part(new Border      // round buttons and fields, slim scroll bars (TaStyle.cs, #698)
            {
                Tag = "card", HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 6, AgentGap, 6), Padding = new Thickness(10, 8, 10, 10),
                CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), BorderBrush = CardBorder, Background = CardBack, Child = body
            });
        }

        TextBlock CardText(string text, double size = 12.5, double opacity = 1, bool mono = false)
        {
            var t = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = size, Opacity = opacity, Margin = new Thickness(0, 1, 0, 1) };
            if (mono) t.FontFamily = new FontFamily("Consolas");
            // raw tree paths on every card (goal, question, options) as clickable breadcrumbs (ChatBreadcrumb.cs, #575)
            // file paths as links, also in monospace texts such as commands (#596)
            if ((!mono && !RawPaths && TcAgent.TreePaths.Find(text).Count > 0) || TcAgent.FilePaths.Find(text).Count > 0)
            { t.Text = ""; AddPathText(t.Inlines, text, mono); }
            t.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            return t;
        }

        // the primary button of a card: filled in the accent color; "no" is the one Esc presses
        static Button CardButton(string label, bool primary = false, bool no = false)
        {
            var b = new Button { Content = label, Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(0, 0, 6, 0), MinWidth = 70, Tag = primary ? "primary" : no ? "no" : null };
            if (primary)
            {
                b.FontWeight = FontWeights.SemiBold;
                PrimaryLook(b);
                b.IsEnabledChanged += (s, e) => PrimaryLook(b);
                b.Loaded += (s, e) => PrimaryLook(b);
            }
            if (no) b.ToolTip = "Esc";
            return b;
        }

        // Accent color with white text; disabled only an outline with the dimmed text of the theme: the button template draws a light
        // grey background when disabled, on which the white text cannot be read (#601).
        static void PrimaryLook(Button b)
        {
            if (b.IsEnabled)
            {
                b.ClearValue(Control.TemplateProperty); b.ClearValue(UIElement.OpacityProperty);
                b.Background = CardBorder; b.Foreground = Brushes.White; b.BorderBrush = CardBorder;
                if (b.TryFindResource("Ta.Accent") == null) return;      // else the accent of a window with the look (TaStyle.cs)
                b.SetResourceReference(Control.BackgroundProperty, "Ta.Accent"); b.SetResourceReference(Control.BorderBrushProperty, "Ta.Accent");
                return;
            }
            b.Template = DisabledPrimary;
            b.Opacity = 0.65;
            b.Background = Brushes.Transparent;
            b.SetResourceReference(Control.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            b.SetResourceReference(Control.BorderBrushProperty, EnvironmentColors.ToolWindowTextBrushKey);
        }

        // per thread like FlatButton: a static field can be created by the reader thread of the pipe, and the card then fails with
        // "a different thread owns it" (#601)
        [ThreadStatic] static ControlTemplate disabledPrimary;
        static ControlTemplate DisabledPrimary => disabledPrimary ?? (disabledPrimary = DisabledPrimaryTemplate());
        static ControlTemplate DisabledPrimaryTemplate()
        {
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            border.SetResourceReference(Border.CornerRadiusProperty, "Ta.Radius");      // round in a window with the look (TaStyle.cs), else square
            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            content.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(content);
            return new ControlTemplate(typeof(Button)) { VisualTree = border };
        }

        // Goal / Consequence / Gate: what the card is about, in three short lines
        void Facts(Panel body, params (string Label, string Text)[] facts)
        {
            var g = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            foreach (var (label, text) in facts.Where(f => !string.IsNullOrWhiteSpace(f.Text)))
            {
                var r = g.RowDefinitions.Count;
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var k = CardText(label, 11.5, 0.7); k.Margin = new Thickness(0, 1, 10, 1);
                var v = CardText(text, 12);
                Grid.SetRow(k, r); Grid.SetRow(v, r); Grid.SetColumn(v, 1);
                g.Children.Add(k); g.Children.Add(v);
            }
            body.Children.Add(g);
        }

        // what a tool does if it is allowed - in words
        static string Consequence(string tool)
        {
            var t = (tool ?? "").ToLowerInvariant();
            if (t is "read" or "glob" or "grep" or "ls" || t.StartsWith("tc_plc_read") || t.EndsWith("_read")) return "Reads only - nothing is changed.";
            if (t is "write" or "edit" or "multiedit" or "notebookedit") return "Changes a file on this PC.";
            if (t == "bash" || t.Contains("powershell") || t.Contains("shell")) return "Runs a command on this PC.";
            if (t.StartsWith("ads_write") || t.Contains("activate") || t.Contains("plc_state") || t.Contains("plc_online") || t.Contains("runtime")) return "Acts on the running PLC or runtime.";
            if (t.StartsWith("tc_")) return "Changes the TwinCAT project.";
            if (t.StartsWith("web")) return "Reads from the internet.";
            return "Uses a tool your rules do not allow yet.";
        }

        // ------------------------------------------------------------------ permission card
        // Returns once, session, deny or expired (the time of the setting "Confirmations valid for" was over, #685).
        string AskPermission(string tool, string what, string why, Dictionary<string, object> input, string sessionRule, string agent = "Claude")
        {
            bool expired = false;
            var asked = DateTime.UtcNow;
            var clock = CardClock.ForAgent(TcSetting("TCAGENT_CONFIRM_WAIT"), 900, asked);
            var choice = AskPermissionCard(tool, what, why, input, sessionRule, agent, clock, () => expired = true);
            if (expired) choice = "expired";
            BridgePackage.Instance?.LogLine($"Permission {tool}: {choice} after {(int)(DateTime.UtcNow - asked).TotalSeconds} s");
            return choice;
        }

        string AskPermissionCard(string tool, string what, string why, Dictionary<string, object> input, string sessionRule, string agent, CardClock clock, Action expired) =>
            WaitForCard<string>((done, body) =>
            {
                Facts(body, ("Goal", $"{ShortName(agent)} wants to use {tool}" + (what != null ? ":" : ".")),
                            ("Consequence", Consequence(tool)),
                            ("Gate", why ?? $"The permission rules of {ShortName(agent)} do not cover this call."));
                if (what != null) body.Children.Add(CardText(what));
                // the description comes from the agent: what really runs is always shown as well
                if (input != null)
                {
                    var shown = input.Where(kv => what == null || ArgText(kv.Value) != what).ToList();
                    foreach (var kv in shown.Take(8))
                    {
                        var value = ArgText(kv.Value) ?? "";
                        int max = kv.Key.ToLowerInvariant() is "command" or "script" ? 3000 : 300;
                        body.Children.Add(CardText($"{kv.Key} = {Short(value, max)}" + (value.Length > max ? $" ({value.Length - max} more characters)" : ""), 12, 1, true));
                    }
                    if (shown.Count > 8) body.Children.Add(CardText($"… and {shown.Count - 8} more: " + Short(string.Join(", ", shown.Skip(8).Select(kv => kv.Key)), 200)));
                }
                var buttons = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
                var result = ResultLine("");
                void Pick(string key, string text) { result.Text = text; buttons.Visibility = Visibility.Collapsed; done(key); }
                var once = CardButton("Allow once", true);
                once.Click += (s, e) => Pick("once", "✔ Allowed once");
                buttons.Children.Add(once);
                if (sessionRule != null)
                {
                    var session = CardButton("Allow for this session");
                    session.ToolTip = "Allows " + sessionRule + " until the chat session ends (New chat)";
                    session.Click += (s, e) => Pick("session", "✔ Allowed for this session: " + sessionRule);
                    buttons.Children.Add(session);
                }
                var deny = CardButton("Deny", no: true);
                deny.Click += (s, e) => Pick("deny", "✖ Denied");
                buttons.Children.Add(deny);
                body.Children.Add(buttons);
                body.Children.Add(result);
                return Card("\U0001F512 Permission", body);
            }, "deny", "confirmation", "Permission: " + tool, clock, () => { expired(); return "Expired - not allowed"; });

        // ------------------------------------------------------------------ gate card
        /// <summary>TcAgent asks before a runtime action (TCAGENT_CONFIRM): the card in the chat instead of a Yes/No box. Call from a
        /// background thread. ok = execute; how = what answered the card (mouse click, Esc ...), null = nobody did (chat stopped, expired).
        /// Safe by default: Execute reacts only to a mouse click on it - not to Enter, Space, Tab or UI automation (an agent driving
        /// the IDE cannot confirm it). Enter and Space do not answer the card at all: they used to press "Don't execute", so a user who
        /// confirmed with Enter, as on the permission card, had rejected the action without knowing it (TcAgent-internal#637).</summary>
        /// <param name="expired">Called when the card expired (UI thread): not executed, but not the user's "no" either.</param>
        internal (bool ok, string how) AskGate(string title, string text, string target = null, bool local = true, CardClock clock = null, Action expired = null) =>
            WaitForCard<(bool ok, string how)>((done, body) =>
            {
                var tool = Regex.Match(title ?? "", @"(tc_\w+|ads_\w+)").Value;
                // the goal with the target in bold
                var goal = CardText("", 12.5);
                var what = text ?? title ?? "";
                var at = string.IsNullOrEmpty(target) ? -1 : what.IndexOf(target, StringComparison.OrdinalIgnoreCase);
                if (at >= 0)
                {
                    AddPathText(goal.Inlines, what.Substring(0, at));
                    goal.Inlines.Add(new System.Windows.Documents.Run(what.Substring(at, target.Length)) { FontWeight = FontWeights.Bold });
                    AddPathText(goal.Inlines, what.Substring(at + target.Length));
                }
                else AddPathText(goal.Inlines, what);       // tree paths as breadcrumbs (ChatBreadcrumb.cs, #575)
                goal.Inlines.Add(new System.Windows.Documents.LineBreak());
                goal.Inlines.Add(new System.Windows.Documents.Run("Target: ") { FontSize = 11.5 });
                goal.Inlines.Add(new System.Windows.Documents.Run(local ? (string.IsNullOrEmpty(target) ? "this PC (local runtime)" : target + " (this PC)") : target)
                                     { FontWeight = FontWeights.Bold });
                body.Children.Add(goal);
                if (!local)
                {
                    var warn = CardText($"⚠ The target {target} is NOT this PC - this acts on a remote PLC and the machine it controls.", 12.5);
                    warn.Foreground = WarnBrush; warn.FontWeight = FontWeights.SemiBold;   // a warning, not an error: orange
                    warn.Margin = new Thickness(0, 4, 0, 4);
                    body.Children.Add(new CardLine(warn, 17, 6));
                }
                Facts(body, ("Consequence", Consequence(tool) + (tool.Length > 0 ? $" ({tool})" : "")),
                            ("Gate", "TcAgent asks before runtime actions (TCAGENT_CONFIRM). Only a mouse click on Execute confirms, Esc cancels; " +
                                     "when the time in the corner is over, it is not executed."));
                var buttons = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
                var result = ResultLine("");
                void Pick(bool ok, string how) { result.Text = ok ? "✔ Executed (confirmed by mouse click)" : $"✖ Not executed ({how})"; buttons.Visibility = Visibility.Collapsed; done((ok, how)); }
                // Execute: never the default, no focus, no Click event (keyboard and UI automation raise Click) - a pressed and
                // released left mouse button over it only
                var go = CardButton("Execute", true);
                go.Tag = null; go.Focusable = false; go.IsTabStop = false;
                go.ToolTip = "Confirm with a mouse click";
                bool pressed = false;
                go.PreviewMouseLeftButtonDown += (s, e) => { pressed = true; e.Handled = true; };
                go.PreviewMouseLeftButtonUp += (s, e) =>
                {
                    e.Handled = true;
                    if (pressed && go.IsMouseOver) Pick(true, "mouse click");
                    pressed = false;
                };
                go.MouseLeave += (s, e) => pressed = false;
                var no = CardButton("Don't execute", no: true);
                no.Tag = "primary";      // gets the focus, so that Esc reaches the card; Enter and Space are caught below
                no.Click += (s, e) => Pick(false, "Don't execute");
                buttons.Children.Add(go); buttons.Children.Add(no);
                body.Children.Add(buttons);
                body.Children.Add(result);
                body.PreviewKeyDown += (s, e) =>
                {
                    if (!buttons.IsVisible) return;
                    if (e.Key == System.Windows.Input.Key.Escape) { Pick(false, "Esc"); e.Handled = true; }
                    else if (e.Key == System.Windows.Input.Key.Enter || e.Key == System.Windows.Input.Key.Space)
                    {
                        result.Text = "The keyboard does not answer this card: click Execute or Don't execute (Esc = don't execute).";
                        e.Handled = true;
                    }
                };
                return Card("⛔ Confirm - " + (tool.Length > 0 ? tool : "runtime action"), body);
            }, (false, null), "confirmation", PendingCards.Label(title, text), clock, () => { expired?.Invoke(); return "Expired - not executed"; });

        // ------------------------------------------------------------------ choice card
        /// <summary>A proposal of tc_refactor apply: the change with its diff, Apply / Apply all / Reject / Cancel. Call from a
        /// background thread. Returns apply, all, reject or cancel (also when the card is closed from outside).</summary>
        internal string AskChoice(string title, string text, CardClock clock = null) =>
            WaitForCard<string>((done, body) =>
            {
                // the parts of the change set apart, the comparison colored (ProposalView.cs, #698); another text as it is
                var view = ProposalView.Build(text, EnvironmentColors.ToolWindowTextBrushKey, EnvironmentColors.ToolWindowBackgroundBrushKey, 300, (path, part, line) =>
                {
                    try { BridgePackage.Instance?.OpenInEditor(path, part, line); status.Text = "Opened " + TcAgent.TreePaths.Readable(path); }
                    catch (Exception ex) { status.Text = "Could not open " + TcAgent.TreePaths.Readable(path) + " - " + ex.Message; }
                });
                var proposal = view == null ? null : ProposalText.Parse(text);
                if (view != null) body.Children.Add(view);
                var box = new TextBox
                {
                    Text = text ?? "", IsReadOnly = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent, TextWrapping = TextWrapping.Wrap,
                    FontFamily = new FontFamily("Consolas"), FontSize = 12, MaxHeight = 360, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 2, 0, 2)
                };
                box.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
                if (view == null) body.Children.Add(box);
                var last = proposal != null && proposal.Number >= proposal.Count;
                var note = CardText("Apply changes the PLC code as shown." + (last ? "" : " Apply all also takes the following changes without asking."), 11.5, 0.7);
                note.Margin = new Thickness(0, 8, 0, 0);
                body.Children.Add(note);
                var buttons = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
                var result = ResultLine("");
                void Pick(string key, string said) { result.Text = said; buttons.Visibility = Visibility.Collapsed; done(key); }
                var apply = CardButton("Apply", true); apply.Click += (s, e) => Pick("apply", "✔ Applied");
                var all = CardButton("Apply all"); all.Click += (s, e) => Pick("all", "✔ Applied, the following changes too");
                var reject = CardButton("Reject"); reject.Click += (s, e) => Pick("reject", last ? "✖ Rejected" : "✖ Rejected - the next change follows");
                var cancel = CardButton("Cancel", no: true); cancel.Click += (s, e) => Pick("cancel", "✖ Cancelled - no further changes");
                buttons.Children.Add(apply); if (!last) buttons.Children.Add(all); buttons.Children.Add(reject); buttons.Children.Add(cancel);
                body.Children.Add(buttons);
                body.Children.Add(result);
                return Card(proposal != null ? $"✎ Refactoring · change {proposal.Number} of {proposal.Count}" : "✎ " + (title ?? "Refactoring"), body);
            }, "cancel", "confirmation", PendingCards.Label(title ?? "Refactoring", text), clock, () => "Expired - no further changes");

        /// <summary>Question of the TcAgent tool tc_ask_user (any AI client): the same card. Call from a background thread.</summary>
        /// <param name="id">The id of a question of the chat's own agent: its answer is passed on as the next message if no call
        /// waits for it any more (LateAnswers.cs, #680). null = another client, nothing is sent here.</param>
        /// <param name="clock">How long the card is valid; an answer in that time always counts (#685).</param>
        /// <param name="expired">Called when the time was over without an answer (UI thread).</param>
        internal Dictionary<string, object> AskFromTool(Dictionary<string, object> input, string id = null, CardClock clock = null, Action expired = null)
        {
            lateAnswers.Asked(id);
            Dictionary<string, object> r = null;
            try { return r = AskQuestions(input, clock, expired); }
            finally
            {
                lateAnswers.Answered(id, r);
                if (id != null && r != null) Dispatcher.BeginInvoke(new Action(() => SendLateAnswers()));
            }
        }

        readonly LateAnswers lateAnswers = new LateAnswers();

        /// <summary>tc_ask_user returned PENDING: true = the answer will reach the agent even if it does not wait for it.</summary>
        internal bool AskPending(string id) => lateAnswers.Knows(id);

        /// <summary>The agent got the answer of this question from its tool call. Without a running turn nobody listens to that call
        /// any more (the client gave it up): then the answer is sent as a message all the same.</summary>
        internal void AskTaken(string id) { if (busy) lateAnswers.Taken(id); }

        // UI thread, after a late answer and at the end of a turn. While the agent works it may still collect the answer itself
        // (tc_ask_user action=wait), so the message waits for the end of the turn.
        bool SendLateAnswers()
        {
            if (busy || lateAnswers.TakeMessage() is not string text) return false;
            Send(text, answer: true);
            return true;
        }

        // ------------------------------------------------------------------ question card
        // Questions of AskUserQuestion: {"questions":[{"question","header","options":[{"label","description"}],"multiSelect"}]}.
        // Returns question -> answer (selected labels separated by ", ", plus the free text), or null if skipped.
        Dictionary<string, object> AskQuestions(Dictionary<string, object> input, CardClock clock = null, Action expired = null)
        {
            var r = AskQuestionsCard(input, clock, expired);
            RecordCards(input, r);          // the chat history keeps question and answer (ChatRecord.cs)
            return r;
        }

        Dictionary<string, object> AskQuestionsCard(Dictionary<string, object> input, CardClock clock, Action expired)
        {
            var questions = (input.TryGetValue("questions", out var qs) ? qs as IEnumerable : null)?.OfType<Dictionary<string, object>>().ToList()
                            ?? new List<Dictionary<string, object>>();
            if (questions.Count == 0) return null;
            return WaitForCard<Dictionary<string, object>>((done, body) =>
            {
                var readers = new List<(string question, Func<string> answer)>();
                var answer = CardButton("Answer", true);
                void Check() => answer.IsEnabled = readers.All(r => r.answer().Length > 0);
                var goal = questions.Count == 1 ? questions[0].TryGetValue("header", out var h0) ? h0 as string : null : null;
                Facts(body, ("Goal", goal ?? "The agent needs a decision to go on."),
                            ("Consequence", "The agent continues with your answer."),
                            ("Gate", "Nothing changes until you answer - Skip lets the agent go on without it."));
                int n = 0;
                foreach (var q in questions)
                {
                    var text = q.TryGetValue("question", out var qt) ? qt as string : "?";
                    var header = q.TryGetValue("header", out var hd) ? hd as string : null;
                    bool multi = q.TryGetValue("multiSelect", out var ms) && ms is bool mb && mb;
                    if (n++ > 0) body.Children.Add(new Separator { Margin = new Thickness(0, 6, 0, 6), Opacity = 0.4 });
                    if (!string.IsNullOrEmpty(header) && questions.Count > 1) body.Children.Add(CardText(header, 11, 0.7));
                    var qtb = CardText(text, 13);
                    qtb.FontWeight = FontWeights.SemiBold;
                    body.Children.Add(qtb);
                    var picks = new List<(ToggleButton box, string label)>();
                    var group = "q" + Guid.NewGuid().ToString("N");
                    foreach (var o in (q.TryGetValue("options", out var op) ? op as IEnumerable : null)?.OfType<Dictionary<string, object>>() ?? Enumerable.Empty<Dictionary<string, object>>())
                    {
                        var label = o.TryGetValue("label", out var lb) ? lb as string : "";
                        var desc = o.TryGetValue("description", out var ds) ? ds as string : null;
                        var content = new StackPanel();
                        content.Children.Add(CardText(label));
                        if (!string.IsNullOrEmpty(desc)) content.Children.Add(CardText(desc, 11.5, 0.7));
                        ToggleButton box = multi ? (ToggleButton)new CheckBox { Content = content } : new RadioButton { Content = content, GroupName = group };
                        box.Margin = new Thickness(0, 3, 0, 1);
                        box.Click += (s, e) => Check();
                        picks.Add((box, label));
                        body.Children.Add(box);
                    }
                    var free = new TextBox { AcceptsReturn = false, TextWrapping = TextWrapping.Wrap, MinHeight = 22, Margin = new Thickness(0, 6, 0, 0),
                                             ToolTip = picks.Count > 0 ? "Other answer (free text)" : "Answer" };
                    free.SetResourceReference(BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
                    free.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
                    free.SetResourceReference(TextBoxBase.CaretBrushProperty, EnvironmentColors.ToolWindowTextBrushKey);
                    var freeLabel = CardText(picks.Count > 0 ? "Other answer:" : "Answer:", 11.5, 0.7);
                    freeLabel.Margin = new Thickness(0, 6, 0, 0);
                    body.Children.Add(freeLabel);
                    body.Children.Add(free);
                    // a free answer to a single choice question replaces the picked option
                    if (!multi) free.TextChanged += (s, e) => { if (free.Text.Trim().Length > 0) foreach (var p in picks) p.box.IsChecked = false; };
                    free.TextChanged += (s, e) => Check();
                    if (!multi) foreach (var p in picks) p.box.Checked += (s, e) => free.Text = "";
                    readers.Add((text, () => string.Join(", ", picks.Where(p => p.box.IsChecked == true).Select(p => p.label)
                                                              .Concat(free.Text.Trim().Length > 0 ? new[] { free.Text.Trim() } : new string[0]))));
                }
                var buttons = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
                var result = ResultLine("");
                var skip = CardButton("Skip", no: true);
                Check();
                answer.Click += (s, e) =>
                {
                    var a = readers.ToDictionary(r => r.question, r => (object)r.answer());
                    if (a.Values.Any(v => ((string)v).Length == 0)) { result.Text = "Please answer every question."; return; }
                    result.Text = "✔ " + string.Join("; ", a.Values);
                    buttons.Visibility = Visibility.Collapsed;
                    done(a);
                };
                skip.Click += (s, e) => { result.Text = "✖ Not answered"; buttons.Visibility = Visibility.Collapsed; done(null); };
                buttons.Children.Add(answer); buttons.Children.Add(skip);
                body.Children.Add(buttons);
                body.Children.Add(result);
                return Card("❓ Question", body);
            }, null, "question", PendingCards.Label(null, questions[0].TryGetValue("question", out var q0) ? q0 as string : "Question"),
               clock, () => { expired?.Invoke(); return "Expired - not answered"; }, restartOnInput: true);
        }
    }
}
