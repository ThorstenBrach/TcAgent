// TcAgent Chat - the sound settings: the page Sounds of the TcAgent settings window (Settings > Sounds; ... > Sounds > Sound
// settings ... and a right click on the speaker icon open the window on that page; the window saves it, #616; SettingsPage.cs):
//   language        "Sprache / Language": the answer language of the chat (Windows / language of the question / an
//                   installed language) - changes the dialog live (texts, lines, previews); OK writes chat-backends.json
//                   "answerLanguage", the same setting as ... > Answer language, so the agent answers in it too
//   mode            off / only when the IDE is not in focus / always       chat-backends.json "soundMode"
//   flash           flash the taskbar button for a waiting card while the IDE is not in front  "flashMode" (#417)
//   pause           seconds between equal notices (0 = none, default 10)   "soundCooldownSeconds"
//   hover pause     seconds between two quips of the figure (0 = none, default 30)  "hoverQuipPauseSeconds" (#600)
//   character       Normal / Serious / Funny / Sarcastic / Random / Custom "voiceCharacter" (Random: a character per notice at random, #531)
//   Custom          a character per notice (question, confirmation, done) "voiceCustom"
//   listen          a grid: a row per character and Custom, a column per notice, a play button with the line in each cell
//                   (the line in the voice language); "Play all" plays them one after the other
//   work sound      a typing sound now and then while the agent works, interval, preview  "workSound", "workSoundIntervalSeconds" (#533, #581)
//   suggest         "Suggest a sound ..." opens a new GitHub issue with the fields of a sound wish (GitHubIssue.cs)
//   agent quips     a teaser: the quips of sounds.json whose file is installed can be played, not switched on yet (#520)
// The texts of the dialog: UiText.cs (German for German, else English). Playback and the rules: ChatSounds.cs, SoundPack.cs.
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
        static string NoticeHeader(string ev, string language) => UiText.Get("sounds.notice." + ev, language);

        // the name of a voice language in the language of the texts ("German" / "Deutsch")
        static string LanguageName(string tag, string uiLanguage)
        {
            try
            {
                var c = new CultureInfo(tag);
                return UiText.UiLanguage(uiLanguage) == "de" ? c.TextInfo.ToTitleCase(c.NativeName) : c.EnglishName;
            }
            catch { return tag; }
        }

        /// <summary>The sound settings: the TcAgent settings window on its page Sounds (#616); a dialog of its own only when the
        /// settings window cannot open (no extension package).</summary>
        internal void ShowSoundSettings()
        {
            if (BridgePackage.Instance != null)
            {
                try { BridgePackage.Instance.ShowSettings("sounds"); return; }
                catch (Exception ex) { BridgePackage.Instance.LogLine("Sound settings: " + ex.Message); }
            }
            var w = Dialog(UiText.Get("sounds.title", ChatSounds.Language), 780, 760);
            var page = SoundSettingsPage(w, false, () => w.Close(), t => w.Title = t);
            w.Content = page.View;
            w.Closed += (s, e) => page.Closed();
            w.ShowDialog();
        }

        /// <summary>The sound settings as a page: in its own dialog (embedded false: OK and Cancel, close is called after OK)
        /// or in the TcAgent settings window (embedded true: no OK/Cancel, the window calls Save/Discard, #616).</summary>
        internal SettingsPage SoundSettingsPage(Window owner, bool embedded, Action close, Action<string> title)
        {
            var page = new SettingsPage();
            var host = page.View;

            // the state of the page: kept when the language switch builds it again
            string langSetting = null;                             // null = Windows, "request" = language of the question, else a tag
            var stMode = SoundMode.Off;
            string stPause = null, stHoverPause = null, stCharacter = null, stEvery = null;
            Dictionary<string, string> stCustom = null;
            bool stWork = false, stEveryMinutes = false, stFlash = false;
            void LoadState()                                       // the saved values
            {
                langSetting = answerLanguage;
                stMode = ChatSounds.Mode;
                stPause = ChatSounds.CooldownSeconds.ToString(CultureInfo.InvariantCulture);
                stHoverPause = ChatSounds.HoverPauseSeconds.ToString(CultureInfo.InvariantCulture);
                stCharacter = ChatSounds.Character;
                stCustom = ChatSounds.Custom;
                stWork = ChatSounds.WorkSound;
                var (everyValue, everyMinutes) = SoundPack.WorkIntervalDisplay(ChatSounds.WorkIntervalSeconds);
                stEvery = everyValue.ToString(CultureInfo.InvariantCulture);  // the number as typed and its unit (#581)
                stEveryMinutes = everyMinutes;
                stFlash = ChatSounds.Flash;
            }
            LoadState();
            var sequence = false;                                  // "Play all" runs
            Button playAllNow = null;
            Action capture = null;                                 // reads the controls of the current build into the state
            Func<string> saveNow = null;                           // null: saved; else why not (the page shows it)
            var invalid = false;                                   // the last save stopped at a value that is not valid
            string Signature()                                     // the state as one text, to see a change
            {
                capture?.Invoke();
                var custom = string.Join(",", (stCustom ?? new Dictionary<string, string>()).OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase).Select(kv => kv.Key + "=" + kv.Value));
                return string.Join("\u0001", (langSetting ?? "").ToLowerInvariant(), stMode, (stPause ?? "").Trim(), (stHoverPause ?? "").Trim(), stCharacter, custom,
                                   stWork, (stEvery ?? "").Trim(), stEveryMinutes, stFlash);
            }
            string baseline = null;

            void PlayAllEnded()
            {
                sequence = false;
                if (playAllNow != null) playAllNow.Content = UiText.Get("sounds.playall", ChatSounds.LanguageFor(langSetting));
            }

            void Build()
            {
                var pack = ChatSounds.CurrentPack;
                var lang = ChatSounds.LanguageFor(langSetting);    // the voice language - and the language of the texts
                string T(string key, params object[] args) => UiText.Get(key, lang, args);
                title?.Invoke(T("sounds.title"));
                var body = new StackPanel { Margin = embedded ? new Thickness(0, 0, 6, 0) : new Thickness(14, 10, 14, 6) };

                TextBlock Heading(string text, double top = 14)
                {
                    var t = new TextBlock { Text = text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, top, 0, 4) };
                    body.Children.Add(TaStyle.Section(t));
                    return t;
                }
                TextBlock Hint(string text) => new TextBlock { Text = text, Opacity = 0.7, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };

                // ------------------------------------------------------------ language (the general answer language)
                var langRow = new StackPanel { Orientation = Orientation.Horizontal };
                langRow.Children.Add(new TextBlock { Text = T("sounds.language"), FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
                var langBox = new ComboBox { MinWidth = 220, VerticalAlignment = VerticalAlignment.Center };
                void LangItem(string value, string label) => langBox.Items.Add(new ComboBoxItem { Content = label, Tag = value });
                LangItem(null, T("sounds.language.windows", Title(WindowsLanguage)));
                LangItem(AnswerRequest, T("sounds.language.question"));
                var installed = InstalledLanguages();
                foreach (var c in installed) LangItem(c.Name, Title(c));
                // a setting the list does not offer (written by hand, "de-AT"): keep it as a choice of its own
                if (!string.IsNullOrEmpty(langSetting) && langSetting != AnswerRequest && !installed.Any(c => string.Equals(c.Name, langSetting, StringComparison.OrdinalIgnoreCase)))
                    LangItem(langSetting, langSetting);
                langBox.SelectedItem = langBox.Items.Cast<ComboBoxItem>().FirstOrDefault(i => string.Equals(i.Tag as string ?? "", langSetting ?? "", StringComparison.OrdinalIgnoreCase));
                langBox.SelectionChanged += (s, e) =>
                {
                    if (!(langBox.SelectedItem is ComboBoxItem item)) return;
                    capture?.Invoke();
                    langSetting = item.Tag as string;
                    if (ChatSounds.IsPlaying) ChatSounds.StopPlaying();
                    // build again after this event: texts, lines and previews in the new language
                    Dispatcher.BeginInvoke(new Action(Build));
                };
                langRow.Children.Add(langBox);
                body.Children.Add(langRow);
                body.Children.Add(Hint(T("sounds.language.hint")));
                var langName = LanguageName(lang, lang);
                body.Children.Add(Hint(ChatSounds.HasLanguageFolderFor(lang) ? T("sounds.voice.language", langName, lang) : T("sounds.voice.nofiles", langName, lang)));

                // ------------------------------------------------------------ mode
                Heading(T("sounds.mode.heading"));
                var modes = new Dictionary<SoundMode, RadioButton>();
                foreach (var m in new[] { SoundMode.Off, SoundMode.Unfocused, SoundMode.Always })
                {
                    var header = m == SoundMode.Off ? T("sounds.menu.off") : m == SoundMode.Unfocused ? T("sounds.mode.unfocused", IdeNameIn(lang)) : T("sounds.mode.always");
                    var rb = new RadioButton { Content = header, GroupName = "soundMode", IsChecked = m == stMode, Margin = new Thickness(0, 2, 0, 2) };
                    modes[m] = rb;
                    body.Children.Add(rb);
                }
                // the silent part of the notice: the taskbar button flashes until the IDE is activated (#417)
                var flashOn = new CheckBox { Content = T("sounds.flash.check", IdeNameIn(lang)), IsChecked = stFlash, Margin = new Thickness(0, 8, 0, 0), ToolTip = T("sounds.flash.tip") };
                body.Children.Add(flashOn);

                // ------------------------------------------------------------ pause
                Heading(T("sounds.pause.heading"));
                var pauseRow = new StackPanel { Orientation = Orientation.Horizontal };
                var pause = new TextBox { Text = stPause, Width = 56, HorizontalContentAlignment = HorizontalAlignment.Right, VerticalContentAlignment = VerticalAlignment.Center };
                pauseRow.Children.Add(pause);
                pauseRow.Children.Add(new TextBlock { Text = T("sounds.pause.seconds"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) });
                body.Children.Add(pauseRow);
                body.Children.Add(Hint(T("sounds.pause.hint", SoundPack.DefaultCooldownSeconds, SoundPack.MaxCooldownSeconds)));

                // ------------------------------------------------------------ pause between hover quips (#600)
                Heading(T("sounds.hoverpause.heading"));
                var hoverRow = new StackPanel { Orientation = Orientation.Horizontal };
                var hoverPause = new TextBox { Text = stHoverPause, Width = 56, HorizontalContentAlignment = HorizontalAlignment.Right, VerticalContentAlignment = VerticalAlignment.Center };
                hoverRow.Children.Add(hoverPause);
                hoverRow.Children.Add(new TextBlock { Text = T("sounds.pause.seconds"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) });
                body.Children.Add(hoverRow);
                body.Children.Add(Hint(T("sounds.hoverpause.hint", SoundPack.DefaultHoverPauseSeconds, SoundPack.MaxHoverPauseSeconds)));

                // ------------------------------------------------------------ character
                Heading(T("sounds.character.heading"));
                var characters = pack.Characters.Select(c => new KeyValuePair<string, string>(c.Key, pack.LabelOf(c.Key, lang))).ToList();
                var customLabel = T("sounds.character.custom");
                var randomLabel = T("sounds.character.random");
                // the choices after the characters: Random (a character per notice at random) and Custom (your own profile)
                var choices = new[] { new KeyValuePair<string, string>(SoundPack.RandomCharacterKey, randomLabel), new KeyValuePair<string, string>(SoundPack.CustomCharacterKey, customLabel) };
                var charRadios = new Dictionary<string, RadioButton>();
                var charRow = new WrapPanel();
                foreach (var c in characters.Concat(choices))
                {
                    var tip = c.Key == SoundPack.CustomCharacterKey ? T("sounds.character.custom.tip")
                            : c.Key == SoundPack.RandomCharacterKey ? T("sounds.character.random.tip")
                            : "\"" + pack.TextOf("question", c.Key, lang) + "\"";
                    var rb = new RadioButton { Content = c.Value, GroupName = "voiceCharacter", IsChecked = c.Key == stCharacter, Margin = new Thickness(0, 2, 18, 2), ToolTip = tip };
                    charRadios[c.Key] = rb;
                    charRow.Children.Add(rb);
                }
                body.Children.Add(charRow);

                // the profile "Custom": a character per notice
                var customPanel = new Grid { Margin = new Thickness(20, 6, 0, 0) };
                customPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                customPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(180) });
                var combos = new Dictionary<string, ComboBox>();
                for (var i = 0; i < SoundPack.Notices.Length; i++)
                {
                    var ev = SoundPack.Notices[i];
                    customPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    var label = new TextBlock { Text = NoticeHeader(ev, lang), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 10, 2) };
                    var combo = new ComboBox { Margin = new Thickness(0, 2, 0, 2), DisplayMemberPath = "Value", SelectedValuePath = "Key", ItemsSource = characters };
                    combo.SelectedValue = pack.CharacterFor(ev, SoundPack.CustomCharacterKey, stCustom);
                    Grid.SetRow(label, i); Grid.SetRow(combo, i); Grid.SetColumn(combo, 1);
                    customPanel.Children.Add(label); customPanel.Children.Add(combo);
                    combos[ev] = combo;
                }
                body.Children.Add(customPanel);
                Dictionary<string, string> CustomNow() =>
                    combos.Where(kv => kv.Value.SelectedValue is string).ToDictionary(kv => kv.Key, kv => (string)kv.Value.SelectedValue, StringComparer.OrdinalIgnoreCase);
                string CharacterNow() => charRadios.FirstOrDefault(kv => kv.Value.IsChecked == true).Key ?? stCharacter;

                // ------------------------------------------------------------ listen
                Heading(T("sounds.listen.heading"));
                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                for (var i = 0; i < 3; i++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                for (var i = 0; i < 3; i++)
                {
                    var h = new TextBlock { Text = NoticeHeader(SoundPack.Notices[i], lang), Opacity = 0.8, Margin = new Thickness(4, 0, 4, 2) };
                    Grid.SetColumn(h, i + 1);
                    grid.Children.Add(h);
                }
                var info = new TextBlock { Opacity = 0.8, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
                var customCells = new Dictionary<string, TextBlock>();
                void Played(bool ok)
                {
                    info.Text = ok ? "" : ChatSounds.IsPlaying ? T("sounds.info.busy") : T("sounds.info.missing");
                }
                Button Cell(string ev, string character, out TextBlock text)
                {
                    text = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 11.5 };
                    var inner = new DockPanel();
                    var glyph = new TextBlock { Text = "▶", Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Top };
                    DockPanel.SetDock(glyph, Dock.Left);
                    inner.Children.Add(glyph); inner.Children.Add(text);
                    var b = new Button { Content = inner, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(6, 3, 6, 3), Margin = new Thickness(3) };
                    b.Click += (s, e) => Played(ChatSounds.PlayPreview(ev, character, CustomNow(), lang));
                    return b;
                }
                var rows = characters.Concat(choices).ToList();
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
                        else if (c.Key == SoundPack.RandomCharacterKey) text.Text = T("sounds.character.random.line");     // ▶ plays a random line
                        else text.Text = pack.TextOf(ev, c.Key, lang);
                        b.ToolTip = c.Value + ", " + NoticeHeader(ev, lang);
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
                        customCells[ev].Text = pack.LabelOf(ch, lang) + ": " + pack.TextOf(ev, ch, lang);
                    }
                    customPanel.Visibility = CharacterNow() == SoundPack.CustomCharacterKey ? Visibility.Visible : Visibility.Collapsed;
                }
                foreach (var cb in combos.Values) cb.SelectionChanged += (s, e) => UpdateCustom();
                foreach (var rb in charRadios.Values) rb.Checked += (s, e) => UpdateCustom();
                UpdateCustom();

                // ------------------------------------------------------------ work sound (#533)
                Heading(T("sounds.work.heading"), 16);
                var workRow = new StackPanel { Orientation = Orientation.Horizontal };
                var workOn = new CheckBox { Content = T("sounds.work.check"), IsChecked = stWork, VerticalAlignment = VerticalAlignment.Center };
                workRow.Children.Add(workOn);
                workRow.Children.Add(new TextBlock { Text = T("sounds.work.every"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 4, 0) });
                var workEvery = new TextBox { Text = stEvery, Width = 48, HorizontalContentAlignment = HorizontalAlignment.Right, VerticalContentAlignment = VerticalAlignment.Center,
                                              VerticalAlignment = VerticalAlignment.Center, ToolTip = T("sounds.work.every.tip") };
                workRow.Children.Add(workEvery);
                var workUnit = new ComboBox { MinWidth = 70, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 8, 0), ToolTip = T("sounds.work.every.tip") };
                workUnit.Items.Add(T("sounds.work.seconds"));
                workUnit.Items.Add(T("sounds.work.minutes"));
                workUnit.SelectedIndex = stEveryMinutes ? 1 : 0;
                workRow.Children.Add(workUnit);
                var workPlay = new Button { Content = "▶", Padding = new Thickness(6, 0, 6, 1), VerticalAlignment = VerticalAlignment.Center, ToolTip = T("sounds.work.listen.tip") };
                workPlay.Click += (s, e) => Played(ChatSounds.PlayWorkPreview());
                workRow.Children.Add(workPlay);
                void WorkEnabled() => workEvery.IsEnabled = workUnit.IsEnabled = workOn.IsChecked == true;
                workOn.Checked += (s, e) => WorkEnabled();
                workOn.Unchecked += (s, e) => WorkEnabled();
                WorkEnabled();
                if (!ChatSounds.HasWorkSound) { workOn.IsEnabled = workPlay.IsEnabled = false; }
                body.Children.Add(workRow);
                body.Children.Add(Hint(T("sounds.work.hint")));

                // ------------------------------------------------------------ agent quips (teaser, #520)
                var quipHead = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 4) };
                quipHead.Children.Add(new TextBlock { Text = T("sounds.quips.heading"), FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
                quipHead.Children.Add(new Border
                {
                    Background = CardBorder, CornerRadius = new CornerRadius(8), Padding = new Thickness(7, 0, 7, 1), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock { Text = T("sounds.quips.soon"), Foreground = Brushes.White, FontSize = 11 }
                });
                body.Children.Add(TaStyle.Section(quipHead));
                body.Children.Add(new CheckBox { Content = T("sounds.quips.check"), IsEnabled = false, IsChecked = false, ToolTip = T("sounds.quips.check.tip") });
                var quips = ChatSounds.InstalledQuips(lang);
                if (quips.Count == 0) body.Children.Add(Hint(T("sounds.quips.none")));
                else
                {
                    body.Children.Add(Hint(T("sounds.quips.hint")));
                    // one quip per line, its text in the voice language, wrapped (the dialog does not scroll sideways)
                    var list = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
                    foreach (var q in quips)
                    {
                        var key = q.Key;
                        var label = new TextBlock { Text = "▶ " + (string.IsNullOrWhiteSpace(q.Value) ? key : q.Value), TextWrapping = TextWrapping.Wrap };
                        var b = new Button { Content = label, HorizontalAlignment = HorizontalAlignment.Left, HorizontalContentAlignment = HorizontalAlignment.Left,
                                             Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(0, 0, 0, 4), ToolTip = key };
                        b.Click += (s, e) => Played(ChatSounds.PlayQuipPreview(key, lang));
                        list.Children.Add(b);
                    }
                    body.Children.Add(list);
                }
                if (!embedded) body.Children.Add(info);        // embedded: next to the buttons below
                TaStyle.Cards(body);

                capture = () =>
                {
                    stMode = modes.FirstOrDefault(kv => kv.Value.IsChecked == true).Key;
                    stPause = pause.Text;
                    stCharacter = CharacterNow();
                    stCustom = CustomNow();
                    stWork = workOn.IsChecked == true;
                    stEvery = workEvery.Text;
                    stEveryMinutes = workUnit.SelectedIndex == 1;
                    stFlash = flashOn.IsChecked == true;
                    stHoverPause = hoverPause.Text;
                };

                // ------------------------------------------------------------ buttons
                var playAll = CardButton(sequence ? T("sounds.stop") : T("sounds.playall"));
                playAllNow = playAll;
                playAll.ToolTip = T("sounds.playall.tip");
                playAll.Click += (s, e) =>
                {
                    if (sequence) { ChatSounds.StopPlaying(); return; }
                    var seq = rows.SelectMany(c => SoundPack.Notices.Select(ev => new KeyValuePair<string, string>(ev, c.Key))).ToList();
                    if (ChatSounds.PlaySequence(seq, CustomNow(), PlayAllEnded, lang)) { sequence = true; playAll.Content = T("sounds.stop"); info.Text = ""; }
                    else Played(false);
                };
                saveNow = () =>
                {
                    if (!int.TryParse(pause.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var secs) || secs < 0 || secs > SoundPack.MaxCooldownSeconds)
                    {
                        info.Text = T("sounds.pause.invalid", SoundPack.MaxCooldownSeconds);
                        pause.Focus(); pause.SelectAll();
                        invalid = true; return info.Text;
                    }
                    if (!int.TryParse(hoverPause.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var hoverSecs) || hoverSecs > SoundPack.MaxHoverPauseSeconds)
                    {
                        info.Text = T("sounds.pause.invalid", SoundPack.MaxHoverPauseSeconds);
                        hoverPause.Focus(); hoverPause.SelectAll();
                        invalid = true; return info.Text;
                    }
                    invalid = false;
                    capture();
                    var everySecs = SoundPack.WorkIntervalInput(stEvery, stEveryMinutes);
                    if (everySecs == null)
                    {
                        info.Text = T("sounds.work.invalid", SoundPack.MaxWorkIntervalSeconds / 60);
                        workEvery.Focus(); workEvery.SelectAll();
                        invalid = true; return info.Text;
                    }
                    // the general answer language first (also the voice): the same setting as ... > Answer language
                    if (!string.Equals(langSetting ?? "", answerLanguage ?? "", StringComparison.OrdinalIgnoreCase)) SetAnswerLanguage(langSetting);
                    var err = SaveSoundSettings(js =>
                    {
                        js["soundMode"] = SoundPack.ModeName(stMode);
                        js["soundCooldownSeconds"] = secs;
                        js["voiceCharacter"] = stCharacter;
                        js["voiceCustom"] = stCustom.ToDictionary(kv => kv.Key, kv => (object)kv.Value);
                        js["workSound"] = stWork;
                        js["workSoundIntervalSeconds"] = everySecs.Value;
                        js.Remove("workSoundIntervalMinutes");          // the old setting (before #581), migrated
                        js["hoverQuipPauseSeconds"] = hoverSecs;
                        js["flashMode"] = SoundPack.FlashName(stFlash);
                    });
                    ChatSounds.UseSettings(stMode, secs, stCharacter, stCustom, stWork, everySecs.Value, stFlash, hoverSecs);
                    UpdateSoundButton();
                    this.status.Text = err != null ? ST("sounds.status.save.failed", err)
                                     : ST("sounds.status.saved", SoundModeText(stMode), ChatSounds.CharacterLabel, secs);
                    baseline = Signature();
                    if (err != null) return this.status.Text;
                    info.Text = "";
                    return null;
                };

                var bar = new DockPanel { LastChildFill = embedded, Margin = embedded ? new Thickness(0, 8, 0, 0) : new Thickness(14, 6, 14, 12) };
                playAll.MinWidth = 0; DockPanel.SetDock(playAll, Dock.Left); bar.Children.Add(playAll);
                var suggest = CardButton(T("sounds.suggest"));
                suggest.ToolTip = T("sounds.suggest.tip");
                suggest.Click += (s, e) => SuggestSound(owner, lang);
                suggest.MinWidth = 0; DockPanel.SetDock(suggest, Dock.Left); bar.Children.Add(suggest);
                if (embedded)
                {
                    // the settings window has Save and Discard; the messages of the page (a value not valid) stay in sight here
                    info.VerticalAlignment = VerticalAlignment.Center; info.Margin = new Thickness(10, 0, 0, 0);
                    bar.Children.Add(info);
                }
                else
                {
                    var ok = CardButton(T("common.ok"), true);
                    ok.IsDefault = true; ok.MinWidth = 76;
                    ok.Click += (s, e) => { saveNow(); if (!invalid) close?.Invoke(); };   // a save that failed closes too, the chat status says why
                    var cancel = CardButton(T("common.cancel"));
                    cancel.IsCancel = true; cancel.Margin = new Thickness(0); cancel.MinWidth = 76;
                    cancel.Click += (s, e) => close?.Invoke();
                    DockPanel.SetDock(cancel, Dock.Right); bar.Children.Add(cancel);
                    DockPanel.SetDock(ok, Dock.Right); bar.Children.Add(ok);
                }
                var root = new DockPanel();
                DockPanel.SetDock(bar, Dock.Bottom);
                root.Children.Add(bar);
                root.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
                host.Content = root;
            }

            Build();
            baseline = Signature();
            page.Dirty = () => Signature() != baseline;
            page.Save = () => saveNow();
            page.Discard = () =>
            {
                if (ChatSounds.IsPlaying) ChatSounds.StopPlaying();
                capture = null;
                LoadState();
                Build();
                baseline = Signature();
            };
            page.Closed = () => { if (ChatSounds.IsPlaying) ChatSounds.StopPlaying(); };
            return page;
        }

        // a wish for a sound as a new issue on GitHub (GitHubIssue.cs) - the user checks the text in the browser and sends it;
        // the issue text stays English (a public repository), the questions around it are in the language of the dialog
        void SuggestSound(Window owner, string language)
        {
            string T(string key, params object[] args) => UiText.Get(key, language, args);
            var body = GitHubIssue.SoundRequestBody(BridgePackage.BridgeVersion, language);
            var link = GitHubIssue.Link("enhancement,sounds", "Sound request: ", body, out var tooLong);
            if (tooLong) { try { Clipboard.SetText(body); } catch { } }
            if (MessageBox.Show(owner, T("sounds.suggest.ask") + (tooLong ? T("sounds.suggest.long") : ""),
                                T("sounds.suggest.title"), MessageBoxButton.OKCancel, MessageBoxImage.Information) != MessageBoxResult.OK) return;
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(link) { UseShellExecute = true }); }
            catch (Exception ex) { MessageBox.Show(owner, T("sounds.suggest.failed", ex.Message), T("sounds.suggest.title"), MessageBoxButton.OK, MessageBoxImage.Warning); }
        }
    }
}
