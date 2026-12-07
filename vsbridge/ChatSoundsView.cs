// TcAgent Chat - the speaker icon in the top bar and the "Sounds" submenu of the "..." menu: the sound mode
// (off / unfocused / always, chat-backends.json "soundMode"), the voice character (normal / serious / funny / sarcastic,
// "voiceCharacter" - first step of the agent character, #520) and a test sound. The notices themselves: ChatSounds.cs.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace TcAgentBridge
{
    public sealed partial class ChatControl
    {
        readonly Button soundButton = new Button { Width = 28, Padding = new Thickness(0, 1, 0, 1), Margin = new Thickness(6, 0, 0, 0) };

        // IdeName (ChatInstall.cs): Visual Studio or the XAE Shell - in the tooltips
        // Segoe MDL2 Assets: Mute, Volume1 (one wave), Volume3 (three waves)
        static string SoundGlyph(SoundMode m) => m == SoundMode.Off ? "" : m == SoundMode.Unfocused ? "" : "";

        static string SoundModeText(SoundMode m) =>
            m == SoundMode.Off ? "off"
            : m == SoundMode.Unfocused ? $"only when {IdeName} is not in focus"
            : "always, on every question and confirmation in the chat";

        static FrameworkElement SoundIcon(SoundMode m, double size) =>
            new TextBlock { Text = SoundGlyph(m), FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = size,
                            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

        /// <summary>The speaker icon left of the "..." button; called once by BuildView.</summary>
        void AddSoundButton(DockPanel top)
        {
            soundButton.Click += (s, e) => SetSoundMode(SoundPack.Next(ChatSounds.Mode));
            // right click: the dialog with every setting and the previews
            var context = new ContextMenu();
            var settings = new MenuItem { Header = "Sound settings …" };
            settings.Click += (s, e) => ShowSoundSettings();
            var test = new MenuItem { Header = "Play test sound" };
            test.Click += (s, e) => { if (!ChatSounds.PlayTest()) status.Text = "No test sound: the sound files are missing or a sound is playing (see the bridge log)."; };
            context.Items.Add(settings); context.Items.Add(test);
            soundButton.ContextMenu = context;
            Action changed = () => Dispatcher.BeginInvoke(new Action(UpdateSoundButton));
            Loaded += (s, e) => { ChatSounds.ModeChanged -= changed; ChatSounds.ModeChanged += changed; UpdateSoundButton(); };
            Unloaded += (s, e) => ChatSounds.ModeChanged -= changed;
            DockPanel.SetDock(soundButton, Dock.Right);
            top.Children.Add(soundButton);
            UpdateSoundButton();
        }

        void UpdateSoundButton()
        {
            var m = ChatSounds.Mode;
            soundButton.Content = SoundIcon(m, 13);
            soundButton.ToolTip = "Sounds: " + SoundModeText(m) + "; voice: " + ChatSounds.CharacterLabel + " (click to change the mode, right click for the sound settings)";
            AutomationProperties.SetName(soundButton, "Sounds: " + SoundPack.ModeName(m));
        }

        /// <summary>The "Sounds" submenu of the "..." menu: the three modes and a test sound.</summary>
        MenuItem SoundsMenu(Func<string, Action, string, bool?, MenuItem> item)
        {
            var current = ChatSounds.Mode;
            var sounds = new MenuItem { Header = "Sounds", Icon = SoundIcon(current, 14),
                                        ToolTip = "A short sound and spoken notice when the agent asks a question or needs your confirmation" };
            foreach (var m in new[] { SoundMode.Off, SoundMode.Unfocused, SoundMode.Always })
            {
                var mode = m;
                var header = mode == SoundMode.Off ? "Off" : mode == SoundMode.Unfocused ? $"Only when {IdeName} is not in focus" : "Always";
                sounds.Items.Add(item(header, () => SetSoundMode(mode), "Sounds: " + SoundModeText(mode), current == mode));
            }
            // the voice character - the first step of the agent character (#520)
            sounds.Items.Add(new Separator());
            sounds.Items.Add(new MenuItem { Header = "Character", IsEnabled = false, FontWeight = FontWeights.SemiBold });
            var character = ChatSounds.Character;
            foreach (var c in ChatSounds.Characters)
            {
                var key = c.Key;
                var label = string.IsNullOrWhiteSpace(c.Label) ? key : c.Label;
                c.Texts.TryGetValue("question", out var sample);
                sounds.Items.Add(item(label, () => SetVoiceCharacter(key),
                                      "Voice: " + label + (string.IsNullOrEmpty(sample) ? "" : " - \"" + sample + "\""), character == key));
            }
            sounds.Items.Add(item("Custom", () => SetVoiceCharacter(SoundPack.CustomCharacterKey),
                                  "Your own profile: a character per notice (question, confirmation, done) - pick them in Sound settings …",
                                  character == SoundPack.CustomCharacterKey));
            sounds.Items.Add(new Separator());
            sounds.Items.Add(item("Play test sound", () => { if (!ChatSounds.PlayTest()) status.Text = "No test sound: the sound files are missing or a sound is playing (see the bridge log)."; },
                                  "Plays the notice for a question in the chosen character and the current language, whatever the mode", null));
            sounds.Items.Add(item("Sound settings …", ShowSoundSettings,
                                  "Mode, pause between equal notices, character and your own profile - and listen to every notice of every character", null));
            return sounds;
        }

        /// <summary>Writes one or more sound settings to chat-backends.json. No file yet: setup-clients.ps1 writes the full
        /// template later - the settings then last until the IDE closes. Returns the error, or null.</summary>
        string SaveSoundSettings(Action<Dictionary<string, object>> change)
        {
            try
            {
                if (!File.Exists(SettingsFile)) return null;
                var ser = new JavaScriptSerializer();
                var js = ser.Deserialize<Dictionary<string, object>>(File.ReadAllText(SettingsFile)) ?? new Dictionary<string, object>();
                change(js);
                File.WriteAllText(SettingsFile, Indent(ser.Serialize(js)), new UTF8Encoding(false));
                settingsStamp = File.GetLastWriteTimeUtc(SettingsFile);     // our own change - nothing to reload
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        void SetVoiceCharacter(string key)
        {
            try
            {
                // no file yet: setup-clients.ps1 writes the full template later - the character then lasts until the IDE closes
                if (File.Exists(SettingsFile))
                {
                    var ser = new JavaScriptSerializer();
                    var js = ser.Deserialize<Dictionary<string, object>>(File.ReadAllText(SettingsFile));
                    js["voiceCharacter"] = key;
                    File.WriteAllText(SettingsFile, Indent(ser.Serialize(js)), new UTF8Encoding(false));
                    settingsStamp = File.GetLastWriteTimeUtc(SettingsFile);     // our own change - nothing to reload
                }
            }
            catch (Exception ex) { status.Text = "Could not remember the voice character: " + ex.Message; }
            ChatSounds.UseCharacter(key);
            UpdateSoundButton();
            status.Text = "Voice character: " + ChatSounds.CharacterLabel + ".";
        }

        void SetSoundMode(SoundMode m)
        {
            try
            {
                // no file yet: setup-clients.ps1 writes the full template later - the mode then lasts until the IDE closes
                if (File.Exists(SettingsFile))
                {
                    var ser = new JavaScriptSerializer();
                    var js = ser.Deserialize<Dictionary<string, object>>(File.ReadAllText(SettingsFile));
                    js["soundMode"] = SoundPack.ModeName(m);
                    File.WriteAllText(SettingsFile, Indent(ser.Serialize(js)), new UTF8Encoding(false));
                    settingsStamp = File.GetLastWriteTimeUtc(SettingsFile);     // our own change - nothing to reload
                }
            }
            catch (Exception ex) { status.Text = "Could not remember the sound mode: " + ex.Message; }
            ChatSounds.Use(m, answerLanguage);
            UpdateSoundButton();
            status.Text = "Sounds: " + SoundModeText(m) + ".";
        }
    }
}
