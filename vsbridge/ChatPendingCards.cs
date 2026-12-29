// TcAgent Chat - the number of open cards (TcAgent-internal#580): a thought bubble at the bottom left of the conversation,
// next to the agent figure, says "2 cards waiting for you" (with "· thinking …" while the turn runs); the mouse on it shows the
// list (label and time), a click scrolls to the oldest open card and highlights it. The tab
// caption shows the number too ("TcAgent Chat (2)"), so it is seen when the chat is docked behind other windows. 0 = nothing.
// Only the cards the chat itself shows are counted (ChatCards.cs). The count logic: PendingCards.cs.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.VisualStudio.PlatformUI;

namespace TcAgentBridge
{
    public sealed partial class ChatControl
    {
        static readonly Brush PendingBadge = Freeze(new SolidColorBrush(Color.FromRgb(0xC8, 0x10, 0x2E)));

        readonly PendingCards openCardList = new PendingCards();
        readonly Dictionary<long, FrameworkElement> pendingElements = new Dictionary<long, FrameworkElement>();
        Border pendingBubble;
        TextBlock pendingCount, pendingText;
        // the elapsed time of the running turn (#588): a pill in the strip under the conversation, left - the agent side
        readonly TextBlock elapsedLine = new TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        Border elapsedPill;
        StackPanel agentStrip;     // right end of the chips row in the input frame: ⏱ time · open cards (never over a card)

        /// <summary>The number of open cards changed (UI thread): the pane sets its caption.</summary>
        internal event Action<int> PendingCountChanged;

        /// <summary>The strip under the conversation with the time and the open cards (called once by BuildView; it docks the
        /// right end of the chips row at the top of the input frame, so it never covers a card).</summary>
        FrameworkElement BuildAgentStrip()
        {
            pendingCount = new TextBlock { Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var badge = new Border { Background = PendingBadge, CornerRadius = new CornerRadius(8), MinWidth = 16, Height = 16, Padding = new Thickness(4, 0, 4, 0), Child = pendingCount, VerticalAlignment = VerticalAlignment.Center };
            pendingText = new TextBlock { Margin = new Thickness(5, 0, 0, 1), FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            pendingText.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(badge); row.Children.Add(pendingText);
            pendingBubble = new Border
            {
                Child = row, CornerRadius = new CornerRadius(11), BorderThickness = new Thickness(1), Padding = new Thickness(3, 1, 9, 1),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0),
                Cursor = Cursors.Hand, Visibility = Visibility.Collapsed, Focusable = false
            };
            elapsedLine.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            elapsedPill = new Border
            {
                Child = elapsedLine, CornerRadius = new CornerRadius(11), BorderThickness = new Thickness(1), Padding = new Thickness(8, 1, 9, 1),
                VerticalAlignment = VerticalAlignment.Center, BorderBrush = DimBrush, ToolTip = "Time since the question was sent", Visibility = Visibility.Collapsed
            };
            elapsedPill.SetResourceReference(Border.BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
            agentStrip = new StackPanel
            {
                Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(6, 4, 6, 0), Visibility = Visibility.Collapsed
            };
            // open cards left of the clock: the clock keeps its place at the right end when the bubble comes and goes (Thorsten)
            agentStrip.Children.Add(pendingBubble);
            agentStrip.Children.Add(elapsedPill);
            pendingBubble.BorderBrush = DimBrush;
            pendingBubble.SetResourceReference(Border.BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
            pendingBubble.ToolTip = new ToolTip();          // filled when it opens
            ToolTipService.SetInitialShowDelay(pendingBubble, 200);
            pendingBubble.ToolTipOpening += (s, e) => pendingBubble.ToolTip = PendingList();
            pendingBubble.MouseLeftButtonUp += (s, e) => { JumpToCard(openCardList.Oldest()); e.Handled = true; };
            openCardList.Changed += () => Dispatcher.BeginInvoke(new Action(UpdatePendingBubble));
            return agentStrip;
        }

        // the strip is there while the agent works, while a card waits, and after a turn (the time of the last answer, dimmed)
        void UpdateAgentStrip()
        {
            if (agentStrip == null) return;
            elapsedPill.Visibility = turnStart == default ? Visibility.Collapsed : Visibility.Visible;
            agentStrip.Visibility = elapsedPill.Visibility == Visibility.Visible || pendingBubble.Visibility == Visibility.Visible
                                    ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>The live time of the running turn (UI thread, every second and at the start and end of a turn); after the
        /// turn the line keeps the time of the last answer, dimmed, so the layout does not jump.</summary>
        void UpdateElapsed()
        {
            if (turnStart == default) return;
            var t = ChatTurnActions.Elapsed(DateTime.Now - turnStart);
            elapsedLine.Text = busy ? "⏱ " + t : "⏱ " + t + " (last answer)";
            System.Windows.Automation.AutomationProperties.SetName(elapsedLine, (busy ? "Working for " : "Last answer took ") + t);
            if (elapsedPill != null) elapsedPill.Opacity = busy ? 1 : 0.6;
            UpdateAgentStrip();
        }

        /// <summary>A card is shown (UI thread): counted until PendingRemoved.</summary>
        long PendingAdded(string label, FrameworkElement card)
        {
            var id = openCardList.Add(label, DateTime.Now);
            pendingElements[id] = card;
            return id;
        }

        /// <summary>A card is answered or cancelled (any thread; 0 = nothing).</summary>
        void PendingRemoved(long id)
        {
            if (id == 0) return;
            openCardList.Remove(id);
            Dispatcher.BeginInvoke(new Action(() =>
            {
                pendingElements.Remove(id);
                // the last card is answered: the status line no longer waits for the user (#702)
                if (openCardList.Count > 0 || !status.Text.StartsWith("Waiting for your answer")) return;
                status.Text = "Ready.";
                ShowWorking();          // while the agent works: what it does
            }));
        }

        /// <summary>The bubble, the screen-reader name and the tab caption follow the count (UI thread).</summary>
        void UpdatePendingBubble()
        {
            if (pendingBubble == null) return;
            var n = openCardList.Count;
            pendingBubble.Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed;
            pendingCount.Text = n.ToString();
            pendingText.Text = PendingCards.Summary(n) + (busy ? " · thinking …" : "");
            System.Windows.Automation.AutomationProperties.SetName(pendingBubble, PendingCards.Summary(n));
            UpdateAgentStrip();
            try { PendingCountChanged?.Invoke(n); } catch { }
        }

        /// <summary>The list in the tooltip: one line per open card, oldest first, and the keys.</summary>
        ToolTip PendingList()
        {
            var panel = new StackPanel { MaxWidth = 460 };
            var i = 0;
            foreach (var c in openCardList.Items)
                panel.Children.Add(new TextBlock { Text = $"{++i}  {c.Label} · {c.Shown:HH:mm}", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 1) });
            panel.Children.Add(new TextBlock { Text = "Click: jump to the oldest", Opacity = 0.6, FontSize = 11, Margin = new Thickness(0, 5, 0, 0) });
            return new ToolTip { Content = panel };
        }

        /// <summary>Scrolls the card into view and lets its frame light up for a moment (UI thread).</summary>
        void JumpToCard(long? id)
        {
            if (id == null || !pendingElements.TryGetValue(id.Value, out var card)) return;
            card.BringIntoView();
            if (!(card is Border b)) return;
            Flash(b);
            var primary = FindPrimary(b);
            primary?.Focus();
        }

        /// <summary>The frame of a card or bubble lights up for a moment.</summary>
        void Flash(Border b)
        {
            EndFlash();                      // a second jump must not take the highlight as the card's own frame
            flashCard = b; flashBrush = b.BorderBrush; flashThick = b.BorderThickness;
            b.BorderBrush = WarnBrush; b.BorderThickness = new Thickness(3);
            if (flashTimer == null)
            {
                flashTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1600) };
                flashTimer.Tick += (s, e) => EndFlash();
                // the next click anywhere in the chat ends the highlight at once (Thorsten)
                PreviewMouseDown += (s, e) => EndFlash();
            }
            flashTimer.Stop(); flashTimer.Start();
        }

        // ------------------------------------------------------------------ jump to a rated answer (Ratings tab, #597)
        readonly Dictionary<string, UIElement> turnQuestions = new Dictionary<string, UIElement>(StringComparer.Ordinal);   // turn id, its question in the chat

        /// <summary>Whether the question with this id is shown in the chat now (UI thread).</summary>
        internal bool HasTurn(string id) => !string.IsNullOrEmpty(id) && turnQuestions.TryGetValue(id, out var q) && msgs.Children.Contains(q);

        /// <summary>Scrolls the question to the top and lets its answer light up for a moment (UI thread).</summary>
        internal void JumpToTurn(string id)
        {
            if (!HasTurn(id)) return;
            var q = turnQuestions[id];
            Border Bubble(UIElement e) => e as Border ?? (e as Grid)?.Children.OfType<Border>().FirstOrDefault(b => b.Tag is string);
            var answer = msgs.Children.OfType<UIElement>().Skip(msgs.Children.IndexOf(q) + 1).Select(Bubble).Where(b => b != null)
                             .TakeWhile(b => b.Tag as string != "user").FirstOrDefault(b => b.Tag as string == "agent");
            // after the layout: the chat window may only just have been opened
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!msgs.Children.Contains(q)) return;
                scroller.ScrollToVerticalOffset(Math.Max(0, q.TranslatePoint(new Point(0, 0), msgs).Y - 4));
                if ((answer ?? Bubble(q)) is Border b) Flash(b);
            }), DispatcherPriority.Loaded);
        }

        Border flashCard; Brush flashBrush; Thickness flashThick; DispatcherTimer flashTimer;

        /// <summary>The card the jump highlighted gets its own frame back.</summary>
        void EndFlash()
        {
            flashTimer?.Stop();
            if (flashCard == null) return;
            flashCard.BorderBrush = flashBrush; flashCard.BorderThickness = flashThick;
            flashCard = null;
        }

        // the primary button of a card (Tag "primary"), so Enter answers after the jump
        static Button FindPrimary(DependencyObject d)
        {
            if (d is Button btn && btn.Tag as string == "primary" && btn.IsVisible && btn.IsEnabled) return btn;
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
                if (FindPrimary(VisualTreeHelper.GetChild(d, i)) is Button found) return found;
            return null;
        }
    }
}
