// TcAgent Chat - the dialog "Sound settings" (... > Sounds > Sound settings ..., right click on the speaker icon):
//   mode            off / only when the IDE is not in focus / always       chat-backends.json "soundMode"
//   pause           seconds between equal notices (0 = none, default 10)   "soundCooldownSeconds"
//   character       Normal / Serious / Funny / Sarcastic / Custom          "voiceCharacter"
//   Custom          a character per notice (question, confirmation, done) "voiceCustom"
//   listen          a grid: a row per character and Custom, a column per notice, a play button with the line in each cell;
//                   "Play all" plays them one after the other
//   work sound      a typing sound now and then while the agent works, interval, preview  "workSound", "workSoundIntervalMinutes" (#533)
//   suggest         "Suggest a sound ..." opens a new GitHub issue with the fields of a sound wish (GitHubIssue.cs)
//   agent quips     a teaser: the quips of sounds.json whose file is installed can be played, not switched on yet (#520)
// Playback and the rules: ChatSounds.cs, SoundPack.cs.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TcAgentBridge
{
    public sealed partial class ChatControl
    {
        static readonly string[] NoticeHeaders = { "Question", "Confirmation", "Done" };

        void ShowSoundSettings()
        {
            var pack = ChatSounds.CurrentPack;
            var w = Dialog("Sound settings", 780, 760);
            var body = new StackPanel { Margin = new Thickness(14, 10, 14, 6) };

            TextBlock Heading(string text, double top = 14)
            {
                var t = new TextBlock { Text = text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, top, 0, 4) };
                body.Children.Add(t);
                return t;
            }
            TextBlock Hint(string text) => new TextBlock { Text = text, Opacity = 0.7, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };

            // ---------------------------------------------------------------- mode
            Heading("When should the chat play a notice?", 0);
            var modes = new Dictionary<SoundMode, RadioButton>();
            var currentMode = ChatSounds.Mode;
            foreach (var m in new[] { SoundMode.Off, SoundMode.Unfocused, SoundMode.Always })
            {
                var header = m == SoundMode.Off ? "Off" : m == SoundMode.Unfocused ? $"Only when {IdeName} is not in focus (default)" : "Always, also while I work in the IDE";
                var rb = new RadioButton { Content = header, GroupName = "soundMode", IsChecked = m == currentMode, Margin = new Thickness(0, 2, 0, 2) };
                modes[m] = rb;
                body.Children.Add(rb);
            }

            // ---------------------------------------------------------------- pause
            Heading("Pause between equal notices");
            var pauseRow = new StackPanel { Orientation = Orientation.Horizontal };
            var pause = new TextBox { Text = ChatSounds.CooldownSeconds.ToString(CultureInfo.InvariantCulture), Width = 56, HorizontalContentAlignment = HorizontalAlignment.Right, VerticalContentAlignment = VerticalAlignment.Center };
            pauseRow.Children.Add(pause);
            pauseRow.Children.Add(new TextBlock { Text = "seconds", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) });
            body.Children.Add(pauseRow);
            body.Children.Add(Hint($"After a question, confirmation or done notice the same kind stays silent for this time - the cards still appear. " +
                                   $"0 = every card sounds. Default {SoundPack.DefaultCooldownSeconds} s, at most {SoundPack.MaxCooldownSeconds} s."));

            // ---------------------------------------------------------------- character
            Heading("Character");
            var characters = pack.Characters.Select(c => new KeyValuePair<string, string>(c.Key, pack.LabelOf(c.Key))).ToList();
            var currentCharacter = ChatSounds.Character;
            var charRadios = new Dictionary<string, RadioButton>();
            var charRow = new WrapPanel();
            foreach (var c in characters.Concat(new[] { new KeyValuePair<string, string>(SoundPack.CustomCharacterKey, "Custom") }))
            {
                var tip = c.Key == SoundPack.CustomCharacterKey ? "Your own profile: pick a character for each notice below"
                        : "\"" + pack.TextOf("question", c.Key) + "\"";
                var rb = new RadioButton { Content = c.Value, GroupName = "voiceCharacter", IsChecked = c.Key == currentCharacter, Margin = new Thickness(0, 2, 18, 2), ToolTip = tip };
                charRadios[c.Key] = rb;
                charRow.Children.Add(rb);
            }
            body.Children.Add(charRow);

            // the profile "Custom": a character per notice
            var custom = ChatSounds.Custom;
            var customPanel = new Grid { Margin = new Thickness(20, 6, 0, 0) };
            customPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            customPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(180) });
            var combos = new Dictionary<string, ComboBox>();
            for (var i = 0; i < SoundPack.Notices.Length; i++)
            {
                var ev = SoundPack.Notices[i];
                customPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var label = new TextBlock { Text = NoticeHeaders[i], VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 10, 2) };
                var combo = new ComboBox { Margin = new Thickness(0, 2, 0, 2), DisplayMemberPath = "Value", SelectedValuePath = "Key", ItemsSource = characters };
                combo.SelectedValue = pack.CharacterFor(ev, SoundPack.CustomCharacterKey, custom);
                Grid.SetRow(label, i); Grid.SetRow(combo, i); Grid.SetColumn(combo, 1);
                customPanel.Children.Add(label); customPanel.Children.Add(combo);
                combos[ev] = combo;
            }
            body.Children.Add(customPanel);
            Dictionary<string, string> CustomNow() =>
                combos.Where(kv => kv.Value.SelectedValue is string).ToDictionary(kv => kv.Key, kv => (string)kv.Value.SelectedValue, StringComparer.OrdinalIgnoreCase);
            string CharacterNow() => charRadios.FirstOrDefault(kv => kv.Value.IsChecked == true).Key ?? currentCharacter;

            // ---------------------------------------------------------------- language
            var lang = ChatSounds.Language;
            string langName;
            try { langName = new CultureInfo(lang).EnglishName; } catch { langName = lang; }
            body.Children.Add(Hint(ChatSounds.HasLanguageFolder
                ? $"Voice language: {langName} ({lang}) - follows the answer language of the chat."
                : $"Voice language: {langName} ({lang}) has no voice files yet, so the notices speak English. The voice follows the answer language of the chat."));

            // ---------------------------------------------------------------- listen
            Heading("Listen");
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            for (var i = 0; i < 3; i++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (var i = 0; i < 3; i++)
            {
                var h = new TextBlock { Text = NoticeHeaders[i], Opacity = 0.8, Margin = new Thickness(4, 0, 4, 2) };
                Grid.SetColumn(h, i + 1);
                grid.Children.Add(h);
            }
            var info = new TextBlock { Opacity = 0.8, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
            var customCells = new Dictionary<string, TextBlock>();
            void Played(bool ok)
            {
                info.Text = ok ? "" : ChatSounds.IsPlaying ? "A sound is playing - wait until it has ended." : "This sound file is missing (see the bridge log).";
            }
            Button Cell(string ev, string character, out TextBlock text)
            {
                text = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 11.5 };
                var inner = new DockPanel();
                var glyph = new TextBlock { Text = "▶", Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Top };
                DockPanel.SetDock(glyph, Dock.Left);
                inner.Children.Add(glyph); inner.Children.Add(text);
                var b = new Button { Content = inner, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(6, 3, 6, 3), Margin = new Thickness(3) };
                b.Click += (s, e) => Played(ChatSounds.PlayPreview(ev, character, CustomNow()));
                return b;
            }
            var rows = characters.Concat(new[] { new KeyValuePair<string, string>(SoundPack.CustomCharacterKey, "Custom") }).ToList();
            foreach (var c in rows)
            {
                var r = grid.RowDefinitions.Count;
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var label = new TextBlock { Text = c.Value, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
                Grid.SetRow(label, r);
                grid.Children.Add(label);
                for (var i = 0; i < 3; i++)
                {
                    var ev = SoundPack.Notices[i];
                    var b = Cell(ev, c.Key, out var text);
                    if (c.Key == SoundPack.CustomCharacterKey) customCells[ev] = text;
                    else text.Text = pack.TextOf(ev, c.Key);
                    b.ToolTip = c.Value + ", " + NoticeHeaders[i].ToLowerInvariant();
                    Grid.SetRow(b, r); Grid.SetColumn(b, i + 1);
                    grid.Children.Add(b);
                }
            }
            body.Children.Add(grid);
            void UpdateCustom()
            {
                var cu = CustomNow();
                foreach (var ev in SoundPack.Notices)
                {
                    var ch = pack.CharacterFor(ev, SoundPack.CustomCharacterKey, cu);
                    customCells[ev].Text = pack.LabelOf(ch) + ": " + pack.TextOf(ev, ch);
                }
                customPanel.Visibility = CharacterNow() == SoundPack.CustomCharacterKey ? Visibility.Visible : Visibility.Collapsed;
            }
            foreach (var cb in combos.Values) cb.SelectionChanged += (s, e) => UpdateCustom();
            foreach (var rb in charRadios.Values) rb.Checked += (s, e) => UpdateCustom();
            UpdateCustom();

            // ---------------------------------------------------------------- work sound (#533)
            Heading("Work sound", 16);
            var workRow = new StackPanel { Orientation = Orientation.Horizontal };
            var workOn = new CheckBox { Content = "Play a typing sound now and then while the agent works", IsChecked = ChatSounds.WorkSound, VerticalAlignment = VerticalAlignment.Center };
            workRow.Children.Add(workOn);
            workRow.Children.Add(new TextBlock { Text = "every", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 4, 0) });
            var workEvery = new ComboBox { MinWidth = 52, VerticalAlignment = VerticalAlignment.Center };
            foreach (var m in SoundPack.WorkIntervals) workEvery.Items.Add(m);
            workEvery.SelectedItem = ChatSounds.WorkIntervalMinutes;
            workRow.Children.Add(workEvery);
            workRow.Children.Add(new TextBlock { Text = "minutes", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 8, 0) });
            var workPlay = new Button { Content = "▶", Padding = new Thickness(6, 0, 6, 1), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Listen to the typing sound" };
            workPlay.Click += (s, e) => Played(ChatSounds.PlayWorkPreview());
            workRow.Children.Add(workPlay);
            void WorkEnabled() => workEvery.IsEnabled = workOn.IsChecked == true;
            workOn.Checked += (s, e) => WorkEnabled();
            workOn.Unchecked += (s, e) => WorkEnabled();
            WorkEnabled();
            if (!ChatSounds.HasWorkSound) { workOn.IsEnabled = workPlay.IsEnabled = false; }
            body.Children.Add(workRow);
            body.Children.Add(Hint("While a turn of the agent runs, the first time after one interval. Follows the mode above; never while a card " +
                                   "or a dialog waits for you, and a notice always comes first. Off by default."));

            // ---------------------------------------------------------------- agent quips (teaser, #520)
            var quipHead = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 4) };
            quipHead.Children.Add(new TextBlock { Text = "Agent quips", FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            quipHead.Children.Add(new Border
            {
                Background = CardBorder, CornerRadius = new CornerRadius(8), Padding = new Thickness(7, 0, 7, 1), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = "coming soon", Foreground = Brushes.White, FontSize = 11 }
            });
            body.Children.Add(quipHead);
            body.Children.Add(new CheckBox { Content = "Let the agent drop a quip now and then", IsEnabled = false, IsChecked = false,
                                             ToolTip = "Not available yet - the quips come with the agent character" });
            var quips = ChatSounds.InstalledQuips();
            if (quips.Count == 0) body.Children.Add(Hint("No quips installed yet."));
            else
            {
                body.Children.Add(Hint("Listen to them now; the agent does not say them yet."));
                // one quip per line, its text in the current language, wrapped (the dialog does not scroll sideways)
                var list = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
                foreach (var q in quips)
                {
                    var key = q.Key;
                    var label = new TextBlock { Text = "▶ " + (string.IsNullOrWhiteSpace(q.Value) ? key : q.Value), TextWrapping = TextWrapping.Wrap };
                    var b = new Button { Content = label, HorizontalAlignment = HorizontalAlignment.Left, HorizontalContentAlignment = HorizontalAlignment.Left,
                                         Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(0, 0, 0, 4), ToolTip = key };
                    b.Click += (s, e) => Played(ChatSounds.PlayQuipPreview(key));
                    list.Children.Add(b);
                }
                body.Children.Add(list);
            }
            body.Children.Add(info);

            // ---------------------------------------------------------------- buttons
            var playAll = CardButton("Play all");
            playAll.ToolTip = "Every notice of every character, one after the other, in the current language";
            void PlayAllEnded() { playAll.Content = "Play all"; }
            playAll.Click += (s, e) =>
            {
                if ((playAll.Content as string) == "Stop") { ChatSounds.StopPlaying(); return; }
                var seq = rows.SelectMany(c => SoundPack.Notices.Select(ev => new KeyValuePair<string, string>(ev, c.Key))).ToList();
                if (ChatSounds.PlaySequence(seq, CustomNow(), PlayAllEnded)) { playAll.Content = "Stop"; info.Text = ""; }
                else Played(false);
            };
            var ok = CardButton("OK", true);
            ok.IsDefault = true; ok.MinWidth = 76;
            ok.Click += (s, e) =>
            {
                if (!int.TryParse(pause.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var secs) || secs < 0 || secs > SoundPack.MaxCooldownSeconds)
                {
                    info.Text = $"The pause must be a whole number of seconds from 0 to {SoundPack.MaxCooldownSeconds}.";
                    pause.Focus(); pause.SelectAll();
                    return;
                }
                var mode = modes.First(kv => kv.Value.IsChecked == true).Key;
                var character = CharacterNow();
                var cu = CustomNow();
                var typing = workOn.IsChecked == true;
                var every = workEvery.SelectedItem is int wm ? wm : SoundPack.DefaultWorkIntervalMinutes;
                var err = SaveSoundSettings(js =>
                {
                    js["soundMode"] = SoundPack.ModeName(mode);
                    js["soundCooldownSeconds"] = secs;
                    js["voiceCharacter"] = character;
                    js["voiceCustom"] = cu.ToDictionary(kv => kv.Key, kv => (object)kv.Value);
                    js["workSound"] = typing;
                    js["workSoundIntervalMinutes"] = every;
                });
                ChatSounds.UseSettings(mode, secs, character, cu, typing, every);
                UpdateSoundButton();
                this.status.Text = err != null ? "Could not remember the sound settings: " + err
                                 : "Sounds: " + SoundModeText(mode) + "; voice: " + ChatSounds.CharacterLabel + "; pause " + secs + " s.";
                w.Close();
            };
            var cancel = CardButton("Cancel");
            cancel.IsCancel = true; cancel.Margin = new Thickness(0); cancel.MinWidth = 76;
            cancel.Click += (s, e) => w.Close();
            w.Closed += (s, e) => { if (ChatSounds.IsPlaying) ChatSounds.StopPlaying(); };

            var bar = new DockPanel { LastChildFill = false, Margin = new Thickness(14, 6, 14, 12) };
            playAll.MinWidth = 0; DockPanel.SetDock(playAll, Dock.Left); bar.Children.Add(playAll);
            var suggest = CardButton("Suggest a sound …");
            suggest.ToolTip = "Wish for a voice line, an effect or a character - opens a new issue on GitHub in the browser";
            suggest.Click += (s, e) => SuggestSound(w);
            suggest.MinWidth = 0; DockPanel.SetDock(suggest, Dock.Left); bar.Children.Add(suggest);
            DockPanel.SetDock(cancel, Dock.Right); bar.Children.Add(cancel);
            DockPanel.SetDock(ok, Dock.Right); bar.Children.Add(ok);
            var root = new DockPanel();
            DockPanel.SetDock(bar, Dock.Bottom);
            root.Children.Add(bar);
            root.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
            w.Content = root;
            w.ShowDialog();
        }

        // a wish for a sound as a new issue on GitHub (GitHubIssue.cs) - the user checks the text in the browser and sends it
        void SuggestSound(Window owner)
        {
            var body = GitHubIssue.SoundRequestBody(BridgePackage.BridgeVersion, ChatSounds.Language);
            var link = GitHubIssue.Link("enhancement,sounds", "Sound request: ", body, out var tooLong);
            if (tooLong) { try { Clipboard.SetText(body); } catch { } }
            if (MessageBox.Show(owner, "Open a new issue on GitHub in the browser?\n\nDescribe the sound you wish for there and send it yourself." +
                                (tooLong ? "\n\nThe text is long: it is in the clipboard - paste it into the issue." : ""),
                                "Suggest a sound", MessageBoxButton.OKCancel, MessageBoxImage.Information) != MessageBoxResult.OK) return;
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(link) { UseShellExecute = true }); }
            catch (Exception ex) { MessageBox.Show(owner, "Could not open the browser: " + ex.Message, "Suggest a sound", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }
    }
}
