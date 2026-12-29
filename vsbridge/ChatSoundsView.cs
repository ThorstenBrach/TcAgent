// TcAgent Chat - the speaker icon in the top bar and the "Sounds" submenu of the "..." menu: the sound mode
// (off / unfocused / always, chat-backends.json "soundMode"), the voice character (normal / serious / funny / sarcastic,
// "voiceCharacter" - first step of the agent character, #520; also Random and Custom) and a test sound. The notices themselves: ChatSounds.cs.
// The texts follow the language of the voice (German for German, else English; UiText.cs).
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
        readonly Button soundButton = new Button { Width = 28, Padding = new Thickness(0, 1, 0, 1), Margin = new Thickness(4, 0, 0, 0) };

        // IdeName (ChatInstall.cs): Visual Studio or the XAE Shell - in the tooltips
        // Segoe MDL2 Assets: Mute, Volume1 (one wave), Volume3 (three waves)
        static string SoundGlyph(SoundMode m) => m == SoundMode.Off ? "" : m == SoundMode.Unfocused ? "" : "";

        // the texts of the sounds in the language of the voice (UiText.cs: German for German, else English)
        static string ST(string key, params object[] args) => UiText.Get(key, ChatSounds.Language, args);

        // the name of the IDE in a sentence of that language ("the XAE Shell" / "die XAE Shell")
        static string IdeNameIn(string language) => UiText.Get(InXaeShell ? "ide.xae" : "ide.vs", language);

        static string SoundModeText(SoundMode m, string language = null)
        {
            language = language ?? ChatSounds.Language;
            return m == SoundMode.Off ? UiText.Get("sounds.modetext.off", language)
                 : m == SoundMode.Unfocused ? UiText.Get("sounds.modetext.unfocused", language, IdeNameIn(language))
                 : UiText.Get("sounds.modetext.always", language);
        }

        static FrameworkElement SoundIcon(SoundMode m, double size) =>
            new TextBlock { Text = SoundGlyph(m), FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = size,
                            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

        /// <summary>The speaker icon left of the "..." button; called once by BuildView.</summary>
        void AddSoundButton(DockPanel top)
        {
            HeadButton(soundButton);
            soundButton.Click += (s, e) => SetSoundMode(SoundPack.Next(ChatSounds.Mode));
            // right click: the dialog with every setting and the previews
            var context = new ContextMenu();
            var settings = new MenuItem();
            settings.Click += (s, e) => ShowSoundSettings();
            var test = new MenuItem();
            test.Click += (s, e) => { if (!ChatSounds.PlayTest()) status.Text = ST("sounds.status.test.failed"); };
            context.Items.Add(settings); context.Items.Add(test);
            // in the language of the voice as it is when the menu opens
            context.Opened += (s, e) => { settings.Header = ST("sounds.menu.settings"); test.Header = ST("sounds.menu.test"); };
            soundButton.ContextMenu = MenuIcons.On(context);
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
            soundButton.Content = SoundIcon(m, 14);
            soundButton.ToolTip = ST("sounds.button.tip", SoundModeText(m), ChatSounds.CharacterLabel);
            AutomationProperties.SetName(soundButton, "Sounds: " + SoundPack.ModeName(m));
        }

        /// <summary>The "Sounds" submenu of the "..." menu: the three modes and a test sound.</summary>
        MenuItem SoundsMenu(Func<string, Action, string, bool?, MenuItem> item)
        {
            var current = ChatSounds.Mode;
            var lang = ChatSounds.Language;         // the texts and the samples in the language of the voice
            var pack = ChatSounds.CurrentPack;
            var sounds = new MenuItem { Header = ST("sounds.menu"), Icon = SoundIcon(current, 14), ToolTip = ST("sounds.menu.tip") };
            foreach (var m in new[] { SoundMode.Off, SoundMode.Unfocused, SoundMode.Always })
            {
                var mode = m;
                var header = mode == SoundMode.Off ? ST("sounds.menu.off") : mode == SoundMode.Unfocused ? ST("sounds.menu.unfocused", IdeNameIn(lang)) : ST("sounds.menu.always");
                sounds.Items.Add(item(header, () => SetSoundMode(mode), ST("sounds.menu.mode.tip", SoundModeText(mode, lang)), current == mode));
            }
            // the voice character - the first step of the agent character (#520)
            sounds.Items.Add(new Separator());
            sounds.Items.Add(new MenuItem { Header = ST("sounds.menu.character"), IsEnabled = false, FontWeight = FontWeights.SemiBold });
            var character = ChatSounds.Character;
            foreach (var c in ChatSounds.Characters)
            {
                var key = c.Key;
                var label = pack.LabelOf(key, lang);
                var sample = pack.TextOf("question", key, lang);
                sounds.Items.Add(item(label, () => SetVoiceCharacter(key),
                                      ST("sounds.menu.voice.tip", label) + (string.IsNullOrEmpty(sample) ? "" : " – \"" + sample + "\""), character == key));
            }
            sounds.Items.Add(item(ST("sounds.character.random"), () => SetVoiceCharacter(SoundPack.RandomCharacterKey),
                                  ST("sounds.character.random.tip"), character == SoundPack.RandomCharacterKey));
            sounds.Items.Add(item(ST("sounds.character.custom"), () => SetVoiceCharacter(SoundPack.CustomCharacterKey),
                                  ST("sounds.menu.custom.tip"), character == SoundPack.CustomCharacterKey));
            sounds.Items.Add(new Separator());
            sounds.Items.Add(item(ST("sounds.menu.test"), () => { if (!ChatSounds.PlayTest()) status.Text = ST("sounds.status.test.failed"); },
                                  ST("sounds.menu.test.tip"), null));
            sounds.Items.Add(item(ST("sounds.menu.settings"), ShowSoundSettings, ST("sounds.menu.settings.tip"), null));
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
            catch (Exception ex) { status.Text = ST("sounds.status.character.failed", ex.Message); }
            ChatSounds.UseCharacter(key);
            UpdateSoundButton();
            status.Text = ST("sounds.status.character", ChatSounds.CharacterLabel);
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
            catch (Exception ex) { status.Text = ST("sounds.status.mode.failed", ex.Message); }
            ChatSounds.Use(m, answerLanguage);
            UpdateSoundButton();
            status.Text = ST("sounds.status.mode", SoundModeText(m));
        }
    }
}
