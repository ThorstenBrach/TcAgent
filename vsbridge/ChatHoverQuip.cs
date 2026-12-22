// TcAgent Chat - the agent reacts when the mouse keeps coming back (TcAgent-internal#600): the tooltip of a TcAgent figure
// opens for the 3rd time within 10 s - instead of the tooltip a cloud with a short quip of the sound character shows for
// about 4 s, or as long as its voice (sounds.json "hoverQuips"), then nothing for the
// pause of the Sound settings ("hoverQuipPauseSeconds", default 30 s). It is not a message of the conversation.
// A quip with "chat" in sounds.json leaves that text in the chat when its cloud closes (#635): only shown, not saved, not sent.
// When and which one: HoverQuipTrigger and SoundPack.PickHoverQuip (SoundPack.cs); the sound: ChatSounds.PlayHoverQuip.
//
// SPDX-License-Identifier: MIT
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.VisualStudio.PlatformUI;

namespace TcAgentBridge
{
    public sealed partial class ChatControl
    {
        static readonly TimeSpan QuipShown = TimeSpan.FromSeconds(4);
        readonly HoverQuipTrigger hoverTrigger = new HoverQuipTrigger();   // all figures of this chat together
        string lastHoverQuip, quipLeaves;
        ToolTip quipCloud;
        DispatcherTimer quipTimer;

        /// <summary>Counts the tooltips of a figure of the agent; the quip takes the place of the tooltip that triggers it.</summary>
        void WatchHover(FrameworkElement avatar)
        {
            avatar.ToolTipOpening += (s, e) =>
            {
                try
                {
                    if (quipCloud != null && quipCloud.IsOpen) { e.Handled = true; return; }   // never two clouds at one figure
                    if (hoverTrigger.Opened(TimeSpan.FromSeconds(ChatSounds.HoverPauseSeconds)) && ShowHoverQuip(avatar)) e.Handled = true;
                }
                catch (Exception ex) { BridgePackage.Instance?.LogLine("Chat: hover quip: " + ex.Message); }
            };
            avatar.Unloaded += (s, e) => { if (quipCloud?.PlacementTarget == avatar) CloseQuip(); };
        }

        bool ShowHoverQuip(FrameworkElement avatar)
        {
            var q = ChatSounds.HoverQuip(lastHoverQuip);
            if (q == null) return false;
            lastHoverQuip = q.Text;
            if (quipCloud == null)
            {
                quipCloud = new ToolTip { Template = CloudTemplate, Placement = PlacementMode.Top, HasDropShadow = false, BorderBrush = DimBrush };
                quipCloud.SetResourceReference(BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
                quipCloud.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
                quipTimer = new DispatcherTimer();
                quipTimer.Tick += (s, e) =>
                {
                    // an exception in a timer would end the IDE
                    try { var left = quipLeaves; CloseQuip(); if (!string.IsNullOrEmpty(left)) LeaveInChat(left); }
                    catch (Exception ex) { quipTimer.Stop(); BridgePackage.Instance?.LogLine("Chat: hover quip: " + ex); }
                };
            }
            quipCloud.Content = new TextBlock { Text = q.TextIn(ChatSounds.Language), TextWrapping = TextWrapping.Wrap, MaxWidth = 280 };
            quipLeaves = q.Chat;
            quipCloud.PlacementTarget = avatar;
            quipCloud.IsOpen = true;
            var voice = ChatSounds.PlayHoverQuip(q) + TimeSpan.FromSeconds(0.5);      // the cloud stays until it is said
            quipTimer.Stop();
            quipTimer.Interval = voice > QuipShown ? voice : QuipShown;
            quipTimer.Start();
            return true;
        }

        void LeaveInChat(string text)
        {
            var t = new TextBlock { Text = text, FontSize = 26, FontFamily = new FontFamily("Segoe UI Emoji"), Margin = new Thickness(4, 4, 20, 4),
                                    Foreground = LeftBehind, HorizontalAlignment = HorizontalAlignment.Left };
            AddMessage(t);
        }

        // WPF draws emojis in one colour: a brown that can be read on the light and the dark theme. Frozen: the static fields can
        // be created on another thread, and a brush that is not frozen then throws on the UI thread
        static readonly Brush LeftBehind = Freeze(new SolidColorBrush(Color.FromRgb(0xA0, 0x6A, 0x3C)));

        void CloseQuip()
        {
            quipTimer?.Stop();
            quipLeaves = null;
            if (quipCloud != null) { quipCloud.IsOpen = false; quipCloud.PlacementTarget = null; }
        }
    }
}
