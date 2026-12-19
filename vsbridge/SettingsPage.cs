// A page of settings that sits either in a dialog of its own (opened from the chat) or as a page of the TcAgent settings
// window (SettingsWindow.cs), TcAgent-internal#616. Used by the sound settings (ChatSoundsDialog.cs) and the voice input
// settings (ChatVoiceDialog.cs). In the settings window the page has no OK/Cancel of its own: the window's Save and
// Discard save or discard it together with the other settings, and its values survive switching pages.
//
// SPDX-License-Identifier: MIT
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace TcAgentBridge
{
    internal sealed class SettingsPage
    {
        /// <summary>The page; it scrolls by itself when it does not fit.</summary>
        public readonly ContentControl View = new ContentControl { Focusable = false };

        /// <summary>A value differs from the saved one.</summary>
        public Func<bool> Dirty = () => false;

        /// <summary>Saves the values: null when saved, else the message why not (a value that is not valid: nothing saved).</summary>
        public Func<string> Save = () => null;

        /// <summary>Back to the saved values.</summary>
        public Action Discard = () => { };

        /// <summary>The window closes or the page is thrown away: stop what still runs (playback, a download).</summary>
        public Action Closed = () => { };

        /// <summary>Set by the settings window: called when a value of the page may have changed.</summary>
        public Action Changed;

        public SettingsPage()
        {
            // every edit bubbles up to the page: switches, radio buttons, text boxes, lists
            RoutedEventHandler changed = (s, e) => Changed?.Invoke();
            View.AddHandler(ToggleButton.CheckedEvent, changed);
            View.AddHandler(ToggleButton.UncheckedEvent, changed);
            View.AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler((s, e) => Changed?.Invoke()));
            View.AddHandler(Selector.SelectionChangedEvent, new SelectionChangedEventHandler((s, e) => Changed?.Invoke()));
        }
    }
}
