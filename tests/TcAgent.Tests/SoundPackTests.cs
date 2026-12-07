// Tests for the sound pack of the chat notices (vsbridge/SoundPack.cs): sounds.json, the language of the voice with its
// fallback to English, the sound mode and the shipped files.
//
// SPDX-License-Identifier: MIT
using System.Runtime.CompilerServices;
using System.Text.Json;
using TcAgentBridge;
using Xunit;

namespace TcAgent.Tests;

public sealed class SoundPackTests
{
    static string Repo([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));
    static string Sounds => Path.Combine(Repo(), "vsbridge", "sounds");

    // the extension deserializes with JavaScriptSerializer into dictionaries - the same shape here
    static object Plain(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Object => e.EnumerateObject().ToDictionary(p => p.Name, p => Plain(p.Value)),
        JsonValueKind.Array => e.EnumerateArray().Select(Plain).ToArray(),
        JsonValueKind.String => e.GetString(),
        JsonValueKind.Number => e.GetDecimal(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => null
    };

    static SoundPack Parse(string json) => SoundPack.FromJson((Dictionary<string, object>)Plain(JsonDocument.Parse(json).RootElement));

    [Fact]
    public void The_shipped_sounds_json_names_existing_files()
    {
        var pack = Parse(File.ReadAllText(Path.Combine(Sounds, "sounds.json")));
        Assert.Equal("chime.wav", pack.Chime);
        Assert.Equal("en", pack.FallbackLanguage);
        foreach (var ev in new[] { "question", "confirmation", "done" }) Assert.True(pack.Events.ContainsKey(ev), ev);
        Assert.NotNull(pack.ChimePath(Sounds));
        foreach (var e in pack.Events.Values)
        {
            Assert.False(string.IsNullOrWhiteSpace(e.Text), e.File);
            Assert.True(File.Exists(Path.Combine(Sounds, "en", "normal", e.File)), e.File);
        }
        Assert.True(File.Exists(Path.Combine(Sounds, "SOUNDS-LICENSE.md")));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    public void Every_language_has_every_notice_of_every_character_and_resolves_to_it(string language)
    {
        var pack = Parse(File.ReadAllText(Path.Combine(Sounds, "sounds.json")));
        foreach (var c in pack.Characters)
            foreach (var e in pack.Events.Values)
            {
                var file = Path.Combine(Sounds, language, c.Key, e.File);
                Assert.True(File.Exists(file), language + "/" + c.Key + "/" + e.File);
                Assert.Equal(file, pack.VoicePath(Sounds, SoundPack.LanguageOf(language, "en-US"), e, character: c.Key));
            }
        Assert.Equal(Path.Combine(Sounds, "de", "normal", "question.wav"),
                     pack.VoicePath(Sounds, SoundPack.LanguageOf(null, "de-DE"), pack.Events["question"], character: pack.CharacterOf(null)));
    }

    // the quips: a listen-only teaser for now (#531), said by the agent with the agent character later (#520)
    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    public void Every_language_has_every_quip_with_its_text(string language)
    {
        var pack = Parse(File.ReadAllText(Path.Combine(Sounds, "sounds.json")));
        Assert.Equal(15, pack.Quips.Count);
        foreach (var q in pack.Quips)
        {
            Assert.Equal("quip-" + q.Key + ".wav", q.Value.File);
            var file = Path.Combine(Sounds, language, q.Value.File);
            Assert.True(File.Exists(file), language + "/" + q.Value.File);
            Assert.Equal(file, pack.VoicePath(Sounds, language, q.Value));
            Assert.False(string.IsNullOrWhiteSpace(q.Value.Text), q.Key);
            Assert.True(language == "en" || q.Value.Texts.ContainsKey(language), q.Key + ": no " + language + " text");
        }
        Assert.StartsWith("Alle Tests sind grün", pack.Quips["tests-green-dont-touch"].TextIn("de"));
        Assert.StartsWith("All tests are passing", pack.Quips["tests-green-dont-touch"].TextIn("en"));
    }

    [Fact]
    public void A_quip_text_falls_back_to_english()
    {
        var pack = Parse("""{ "quips": { "a": { "file": "a.wav", "text": "Hello", "texts": { "DE": "Hallo", "x/y": "skipped", "fr": 5 } }, "b": "b.wav" } }""");
        Assert.Equal("Hallo", pack.Quips["a"].TextIn("de"));
        Assert.Equal("Hello", pack.Quips["a"].TextIn("fr"));
        Assert.Equal("Hello", pack.Quips["a"].TextIn(null));
        Assert.Single(pack.Quips["a"].Texts);
        Assert.Null(pack.Quips["b"].TextIn("de"));
    }

    // ------------------------------------------------------------------ the typing sound while the agent works (#533)
    [Fact]
    public void The_shipped_pack_has_the_typing_sound()
    {
        var pack = Parse(File.ReadAllText(Path.Combine(Sounds, "sounds.json")));
        Assert.Equal(Path.Combine(Sounds, "effects", "work-typing.wav"), pack.EffectPath(Sounds, SoundPack.TypingEffect));
    }

    [Fact]
    public void An_effect_path_stays_inside_the_pack()
    {
        var pack = Parse("""{ "effects": { "a": { "file": "effects/a.wav" }, "b": "effects\\b.wav", "up": "../x.wav", "abs": "C:/x.wav", "empty": "effects//c.wav" } }""");
        var root = Path.Combine(Path.GetTempPath(), "pack");
        Assert.Equal(Path.Combine(root, "effects", "a.wav"), pack.EffectPath(root, "a", _ => true));
        Assert.Equal(Path.Combine(root, "effects", "b.wav"), pack.EffectPath(root, "B", _ => true));
        Assert.Null(pack.EffectPath(root, "up", _ => true));
        Assert.Null(pack.EffectPath(root, "abs", _ => true));
        Assert.Null(pack.EffectPath(root, "empty", _ => true));
        Assert.Null(pack.EffectPath(root, "a", _ => false));        // file missing
        Assert.Null(pack.EffectPath(root, "nothing", _ => true));
    }

    [Theory]
    [InlineData(null, 3)]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(5, 5)]
    [InlineData(10, 10)]
    [InlineData(4, 3)]          // not a choice
    [InlineData(0, 3)]
    [InlineData(-5, 3)]
    [InlineData("5", 5)]
    [InlineData("2.5", 3)]
    [InlineData("often", 3)]
    public void The_work_interval_is_one_of_the_choices(object? value, int expected)
    {
        Assert.Equal(expected, SoundPack.ParseWorkInterval(value is int i ? (decimal)i : value));    // JSON numbers come as decimal
        Assert.Contains(expected, SoundPack.WorkIntervals);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData("true", true)]
    [InlineData("on", true)]
    [InlineData("yes please", false)]
    public void The_work_sound_is_off_unless_switched_on(object? value, bool expected) => Assert.Equal(expected, SoundPack.ParseWorkSound(value));

    [Fact]
    public void The_typing_ticks_once_per_interval_only_while_a_turn_runs()
    {
        var t = new DateTime(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);
        var work = new WorkSoundTimer(() => t);
        var every = TimeSpan.FromMinutes(3);
        Assert.False(work.Due(every));                          // no turn
        var chat = new object();
        Assert.True(work.TurnStarted(chat));
        Assert.False(work.Due(every));                          // not at the start of the turn
        t = t.AddMinutes(2).AddSeconds(59);
        Assert.False(work.Due(every));
        t = t.AddSeconds(1);
        Assert.True(work.Due(every));                           // after one interval
        Assert.False(work.Due(every));                          // once per interval
        t = t.AddMinutes(3);
        Assert.True(work.Due(every));
        Assert.True(work.TurnEnded(chat));
        t = t.AddMinutes(10);
        Assert.False(work.Due(every));                          // the turn has ended
        Assert.False(work.Working);
    }

    [Fact]
    public void The_typing_pauses_while_the_user_is_asked_and_goes_on_after_the_answer()
    {
        var t = new DateTime(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);
        var work = new WorkSoundTimer(() => t);
        var every = TimeSpan.FromMinutes(1);
        work.TurnStarted("chat");
        t = t.AddSeconds(30);
        work.BeginWait();                                       // a card after 30 s of work
        t = t.AddMinutes(5);
        Assert.False(work.Due(every));                          // never while the card waits
        Assert.True(work.Waiting);
        work.EndWait();                                         // answered: the clock goes on at 30 s
        Assert.False(work.Due(every));
        t = t.AddSeconds(29);
        Assert.False(work.Due(every));
        t = t.AddSeconds(1);
        Assert.True(work.Due(every));                           // 30 s + 30 s of work - the wait did not count
        work.EndWait();                                         // an extra end is harmless
        Assert.False(work.Waiting);
        t = t.AddSeconds(59);
        Assert.False(work.Due(every));
        t = t.AddSeconds(1);
        Assert.True(work.Due(every));                           // every interval again
    }

    // the test turn of 07.12. (bridge.log, interval 1 min): cards at 15 s, 34 s and 87 s, each answered within seconds,
    // the turn ran 117 s - with the old "start anew after every answer" no stretch reached 60 s and nothing ticked
    [Fact]
    public void A_turn_with_a_card_every_minute_still_ticks()
    {
        var t0 = new DateTime(2026, 12, 7, 21, 16, 3, DateTimeKind.Utc);
        var t = t0;
        var work = new WorkSoundTimer(() => t);
        var every = TimeSpan.FromMinutes(1);
        var ticks = new List<int>();
        work.TurnStarted("chat");
        var cards = new[] { (15, 31), (34, 39), (87, 90) };     // (shown, answered) in seconds after the start
        for (var s = 0; s <= 117; s++)
        {
            t = t0.AddSeconds(s);
            foreach (var (shown, answered) in cards) { if (s == shown) work.BeginWait(); if (s == answered) work.EndWait(); }
            if (work.Due(every)) ticks.Add(s);
        }
        Assert.Equal(new[] { 81 }, ticks);                      // 15 + 3 + 42 s of work: one tick before the confirmation
        Assert.True(work.TurnEnded("chat"));
        t = t.AddMinutes(5);
        Assert.False(work.Due(every));                          // stopped at the end of the turn
    }

    [Fact]
    public void Two_chats_keep_the_typing_until_the_last_turn_ends()
    {
        var t = new DateTime(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);
        var work = new WorkSoundTimer(() => t);
        Assert.True(work.TurnStarted("a"));
        Assert.False(work.TurnStarted("b"));                    // already running: the clock goes on
        Assert.False(work.TurnStarted("a"));
        Assert.False(work.TurnEnded("a"));
        t = t.AddMinutes(2);
        Assert.True(work.Due(TimeSpan.FromMinutes(2)));
        Assert.True(work.TurnEnded("b"));
        Assert.True(work.TurnEnded("b"));                       // twice: harmless
    }

    [Fact]
    public void A_sound_request_opens_a_prefilled_issue_of_the_public_repository()
    {
        var body = GitHubIssue.SoundRequestBody("1.2.3", "de");
        foreach (var field in new[] { "What kind of sound?", "voice line / effect / character", "When should it play?", "Example wording", "Language", "TcAgent 1.2.3; voice language: de" })
            Assert.Contains(field, body);
        var link = GitHubIssue.Link("enhancement,sounds", "Sound request: ", body, out var left);
        Assert.False(left);
        Assert.StartsWith("https://github.com/ThorstenBrach/TcAgent/issues/new?labels=enhancement%2Csounds&title=Sound%20request%3A%20&body=", link);
        Assert.DoesNotContain("internal", link, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(body, Uri.UnescapeDataString(link.Substring(link.IndexOf("&body=", StringComparison.Ordinal) + 6)));

        var longLink = GitHubIssue.Link("enhancement", "x", new string('a', 8000), out left);
        Assert.True(left);                                      // too long: the body goes through the clipboard
        Assert.DoesNotContain("&body=", longLink);
    }

    // the old voice files (no clean licence) are gone for good: only the chime, the character folders, the quips and the
    // effects of sounds.json ship
    [Fact]
    public void The_pack_ships_no_voice_files_outside_the_character_folders()
    {
        var pack = Parse(File.ReadAllText(Path.Combine(Sounds, "sounds.json")));
        var exts = new[] { ".wav", ".mp3", ".ogg", ".flac", ".m4a" };
        var audio = Directory.GetFiles(Sounds, "*.*", SearchOption.AllDirectories)
                             .Where(f => exts.Contains(Path.GetExtension(f).ToLowerInvariant()))
                             .Select(f => Path.GetRelativePath(Sounds, f).Replace('\\', '/'))
                             .OrderBy(f => f, StringComparer.Ordinal).ToList();
        var expected = new[] { "de", "en" }
            .SelectMany(l => pack.Characters.SelectMany(c => pack.Events.Values.Select(e => l + "/" + c.Key + "/" + e.File))
                                 .Concat(pack.Quips.Values.Select(q => l + "/" + q.File)))
            .Concat(pack.Effects.Values.Select(e => e.File))
            .Append("chime.wav").OrderBy(f => f, StringComparer.Ordinal).ToList();
        Assert.Equal(56, expected.Count);
        Assert.Equal(expected, audio);
    }

    [Fact]
    public void Sounds_json_accepts_the_short_form_and_skips_entries_without_a_file()
    {
        var pack = Parse("""{ "events": { "question": "q.wav", "confirmation": { "text": "no file" }, "done": { "file": "d.wav" } }, "quips": 5 }""");
        Assert.Equal("q.wav", pack.Events["QUESTION"].File);
        Assert.False(pack.Events.ContainsKey("confirmation"));
        Assert.Equal("d.wav", pack.Events["done"].File);
        Assert.Empty(pack.Quips);
        Assert.Equal("en", pack.FallbackLanguage);
        Assert.Null(pack.Chime);
    }

    [Theory]
    [InlineData(null, "de-DE", "de")]          // missing: the language of Windows
    [InlineData("", "fr-FR", "fr")]
    [InlineData("request", "de-AT", "de")]     // the language of the question: the voice uses the language of Windows
    [InlineData("de", "en-US", "de")]
    [InlineData("pt-BR", "en-US", "pt")]
    [InlineData("zh-Hans-CN", "en-US", "zh")]
    [InlineData("??", "it-IT", "it")]         // nonsense: the language of Windows
    [InlineData(null, null, "en")]
    public void The_voice_follows_the_answer_language_as_a_neutral_language(string answer, string windows, string expected) =>
        Assert.Equal(expected, SoundPack.LanguageOf(answer, windows));

    [Fact]
    public void A_missing_language_or_file_falls_back_to_English()
    {
        var root = Path.Combine("C:", "pack");
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            Path.Combine(root, "en", "question.wav"), Path.Combine(root, "en", "done.wav"), Path.Combine(root, "de", "question.wav"), Path.Combine(root, "chime.wav")
        };
        var pack = new SoundPack { Chime = "chime.wav" };
        var question = new SoundEntry { File = "question.wav" };
        var done = new SoundEntry { File = "done.wav" };
        Assert.Equal(Path.Combine(root, "de", "question.wav"), pack.VoicePath(root, "de", question, files.Contains));
        Assert.Equal(Path.Combine(root, "en", "done.wav"), pack.VoicePath(root, "de", done, files.Contains));          // file missing in de
        Assert.Equal(Path.Combine(root, "en", "question.wav"), pack.VoicePath(root, "fr", question, files.Contains));  // no fr folder
        Assert.Null(pack.VoicePath(root, "de", new SoundEntry { File = "nothing.wav" }, files.Contains));
        Assert.Null(pack.VoicePath(root, "de", new SoundEntry { File = @"..\..\evil.wav" }, _ => true));               // never out of the pack
        Assert.Null(pack.VoicePath(root, "..", question, p => p.Contains("..")));
        Assert.Equal(Path.Combine(root, "chime.wav"), pack.ChimePath(root, files.Contains));
        Assert.Null(new SoundPack().ChimePath(root, _ => true));
    }

    [Fact]
    public void The_fallback_language_of_the_pack_comes_before_English()
    {
        var root = Path.Combine("C:", "pack");
        var files = new HashSet<string> { Path.Combine(root, "de", "q.wav"), Path.Combine(root, "en", "q.wav") };
        var pack = Parse("""{ "fallbackLanguage": "DE" }""");
        Assert.Equal(Path.Combine(root, "de", "q.wav"), pack.VoicePath(root, "fr", new SoundEntry { File = "q.wav" }, files.Contains));
    }

    // ------------------------------------------------------------------ voice characters (first step of the agent character, #520)
    [Fact]
    public void The_shipped_pack_has_four_characters_with_texts_and_normal_as_default()
    {
        var pack = Parse(File.ReadAllText(Path.Combine(Sounds, "sounds.json")));
        Assert.Equal(new[] { "normal", "serious", "funny", "sarcastic" }, pack.Characters.Select(c => c.Key));
        Assert.Equal(new[] { "Normal", "Serious", "Funny", "Sarcastic" }, pack.Characters.Select(c => c.Label));
        Assert.Equal("normal", pack.DefaultCharacter);
        foreach (var c in pack.Characters)
            foreach (var ev in new[] { "question", "confirmation", "done" })
                Assert.False(string.IsNullOrWhiteSpace(c.Texts.GetValueOrDefault(ev)), c.Key + "/" + ev);
        Assert.Equal("Umm... boss? Quick question for you.", pack.TextOf("question", "funny"));
        Assert.Equal("Your task is complete.", pack.TextOf("done", "serious"));
        Assert.Equal("The agent has a question.", pack.TextOf("question", "normal"));
        Assert.Equal("The agent needs your confirmation.", pack.TextOf("confirmation", "normal"));
        Assert.Equal("The agent has completed the task.", pack.TextOf("done", "normal"));
        Assert.Equal("The agent has completed the task.", pack.TextOf("done", "unknown"));   // no character: the text of the event
        // a language without its own files speaks English
        foreach (var c in pack.Characters)
            foreach (var ev in pack.Events.Values)
                Assert.Equal(Path.Combine(Sounds, "en", c.Key, ev.File), pack.VoicePath(Sounds, "fr", ev, character: c.Key));
    }

    [Theory]
    [InlineData(null, "normal")]
    [InlineData("", "normal")]
    [InlineData(" FUNNY ", "funny")]
    [InlineData("serious", "serious")]
    [InlineData("sarcastic", "sarcastic")]
    [InlineData("grumpy", "normal")]           // unknown: the default of the pack
    [InlineData(@"..\evil", "normal")]        // never a path
    public void The_voice_character_setting_resolves_against_the_pack(string setting, string expected)
    {
        var pack = Parse(File.ReadAllText(Path.Combine(Sounds, "sounds.json")));
        Assert.Equal(expected, pack.CharacterOf(setting));
    }

    [Fact]
    public void A_pack_without_characters_takes_any_folder_name_and_its_own_default()
    {
        var pack = Parse("""{ "defaultCharacter": "Calm", "characters": { "calm": "Calm", "loud": { "label": "Loud" }, "../x": "bad" } }""");
        Assert.Equal(new[] { "calm", "loud" }, pack.Characters.Select(c => c.Key));
        Assert.Equal("calm", pack.CharacterOf("serious"));
        Assert.Equal("Loud", pack.LabelOf("loud"));
        Assert.Equal("Robot", new SoundPack().LabelOf("robot"));
        Assert.Equal("robot", new SoundPack().CharacterOf("robot"));               // no "characters": a folder is enough
        Assert.Equal("normal", new SoundPack().CharacterOf(null));
    }

    [Fact]
    public void A_notice_resolves_language_character_then_English_character_then_language_normal_then_English_normal()
    {
        var root = Path.Combine("C:", "pack");
        var q = new SoundEntry { File = "question.wav" };
        var pack = new SoundPack();
        var all = new[]
        {
            Path.Combine(root, "de", "funny", "question.wav"),
            Path.Combine(root, "en", "funny", "question.wav"),
            Path.Combine(root, "de", "normal", "question.wav"),
            Path.Combine(root, "en", "normal", "question.wav"),
        };
        Assert.Equal(all, pack.VoiceCandidates(root, "de", q, "funny"));
        // take the files away one by one from the front: each next step of the chain answers
        for (var i = 0; i < all.Length; i++)
        {
            var files = new HashSet<string>(all.Skip(i), StringComparer.OrdinalIgnoreCase);
            Assert.Equal(all[i], pack.VoicePath(root, "de", q, files.Contains, "funny"));
        }
        Assert.Null(pack.VoicePath(root, "de", q, _ => false, "funny"));
        // the old top-level files are no longer a step for a notice
        Assert.Null(pack.VoicePath(root, "de", q, new HashSet<string> { Path.Combine(root, "de", "question.wav") }.Contains, "funny"));
        // English: no duplicate steps; normal itself: no second round
        Assert.Equal(new[] { Path.Combine(root, "en", "funny", "question.wav"), Path.Combine(root, "en", "normal", "question.wav") },
                     pack.VoiceCandidates(root, "en", q, "funny"));
        Assert.Equal(new[] { Path.Combine(root, "de", "normal", "question.wav"), Path.Combine(root, "en", "normal", "question.wav") },
                     pack.VoiceCandidates(root, "de", q, "NORMAL"));
        // no character (a quip): the language folders themselves
        Assert.Equal(new[] { Path.Combine(root, "de", "question.wav"), Path.Combine(root, "en", "question.wav") },
                     pack.VoiceCandidates(root, "de", q));
        // a character is never a path out of the pack: only normal is left
        Assert.Equal(new[] { Path.Combine(root, "de", "normal", "question.wav"), Path.Combine(root, "en", "normal", "question.wav") },
                     pack.VoiceCandidates(root, "de", q, @"..\.."));
    }

    [Fact]
    public void The_fallback_language_of_the_pack_also_holds_for_characters()
    {
        var root = Path.Combine("C:", "pack");
        var pack = Parse("""{ "fallbackLanguage": "de" }""");
        Assert.Equal(new[]
        {
            Path.Combine(root, "fr", "funny", "q.wav"), Path.Combine(root, "de", "funny", "q.wav"), Path.Combine(root, "en", "funny", "q.wav"),
            Path.Combine(root, "fr", "normal", "q.wav"), Path.Combine(root, "de", "normal", "q.wav"), Path.Combine(root, "en", "normal", "q.wav"),
        }, pack.VoiceCandidates(root, "fr", new SoundEntry { File = "q.wav" }, "funny"));
    }

    [Fact]
    public void The_sound_mode_defaults_to_unfocused_and_cycles_off_unfocused_always()
    {
        Assert.Equal(SoundMode.Unfocused, SoundPack.ParseMode(null));
        Assert.Equal(SoundMode.Unfocused, SoundPack.ParseMode("whatever"));
        Assert.Equal(SoundMode.Off, SoundPack.ParseMode(" OFF "));
        Assert.Equal(SoundMode.Always, SoundPack.ParseMode("always"));
        foreach (var m in new[] { SoundMode.Off, SoundMode.Unfocused, SoundMode.Always })
            Assert.Equal(m, SoundPack.ParseMode(SoundPack.ModeName(m)));
        Assert.Equal(SoundMode.Unfocused, SoundPack.Next(SoundMode.Off));
        Assert.Equal(SoundMode.Always, SoundPack.Next(SoundMode.Unfocused));
        Assert.Equal(SoundMode.Off, SoundPack.Next(SoundMode.Always));
    }

    [Theory]
    [InlineData("off", false, false)]
    [InlineData("off", true, false)]
    [InlineData("unfocused", false, true)]
    [InlineData("unfocused", true, false)]
    [InlineData("always", false, true)]
    [InlineData("always", true, true)]
    public void A_notice_plays_per_mode_and_focus(string mode, bool ideFocused, bool plays) =>
        Assert.Equal(plays, SoundPack.ShouldPlay(SoundPack.ParseMode(mode), ideFocused));

    [Fact]
    public void The_sound_pack_ships_with_the_extension()
    {
        var csproj = File.ReadAllText(Path.Combine(Repo(), "vsbridge", "TcAgentBridge.csproj"));
        Assert.Contains("<Content Include=\"sounds\\**\\*\" IncludeInVSIX=\"true\"", csproj);
        var notices = File.ReadAllText(Path.Combine(Repo(), "THIRD-PARTY-NOTICES.md"));
        Assert.Contains("ElevenLabs", notices);
        Assert.DoesNotContain("Kokoro", notices);
        Assert.Contains("SOUNDS-LICENSE.md", notices);
    }

    // ------------------------------------------------------------------ pause between equal notices ("soundCooldownSeconds")
    [Fact]
    public void Equal_notices_sound_once_per_pause_and_each_kind_has_its_own_pause()
    {
        var now = new DateTime(2026, 12, 7, 20, 0, 0, DateTimeKind.Utc);
        var cd = new SoundCooldown(() => now);
        var pause = TimeSpan.FromSeconds(10);
        Assert.True(cd.Allowed("question", pause, out _));
        cd.Played("question");
        now = now.AddSeconds(3);
        Assert.False(cd.Allowed("question", pause, out var wait));                 // the second question card: silent
        Assert.Equal(TimeSpan.FromSeconds(7), wait);
        Assert.False(cd.Allowed("QUESTION", pause, out _));                       // case ignored
        Assert.True(cd.Allowed("confirmation", pause, out _));                     // another kind sounds
        now = now.AddSeconds(6.9);
        Assert.False(cd.Allowed("question", pause, out _));
        now = now.AddSeconds(0.1);                                                 // 10 s after the last sound
        Assert.True(cd.Allowed("question", pause, out wait));
        Assert.Equal(TimeSpan.Zero, wait);
    }

    [Fact]
    public void A_left_out_notice_does_not_extend_the_pause_and_zero_means_no_pause()
    {
        var now = new DateTime(2026, 12, 7, 20, 0, 0, DateTimeKind.Utc);
        var cd = new SoundCooldown(() => now);
        var pause = TimeSpan.FromSeconds(10);
        cd.Played("done");
        now = now.AddSeconds(8);
        Assert.False(cd.Allowed("done", pause, out _));                            // left out: not recorded as played
        now = now.AddSeconds(2);
        Assert.True(cd.Allowed("done", pause, out _));                             // so 10 s after the sound, not after the card
        Assert.True(cd.Allowed("done", TimeSpan.Zero, out _));
        cd.Played("done");
        Assert.True(cd.Allowed("done", TimeSpan.Zero, out _));
        cd.Reset();
        Assert.True(cd.Allowed("done", pause, out _));
    }

    [Theory]
    [InlineData(null, 10)]
    [InlineData(0, 0)]
    [InlineData(25, 25)]
    [InlineData(-5, 10)]
    [InlineData(99999, 3600)]
    [InlineData("15", 15)]
    [InlineData(" 2.6 ", 3)]
    [InlineData("soon", 10)]
    [InlineData(true, 10)]
    public void The_pause_setting_is_read_with_a_default_of_10_seconds(object value, int expected) =>
        Assert.Equal(expected, SoundPack.ParseCooldown(value));

    [Fact]
    public void The_pause_setting_also_reads_the_numbers_of_the_json_serializer()
    {
        Assert.Equal(12, SoundPack.ParseCooldown(12m));
        Assert.Equal(12, SoundPack.ParseCooldown(12L));
        Assert.Equal(12, SoundPack.ParseCooldown(12.0));
    }

    // ------------------------------------------------------------------ the profile "Custom" ("voiceCustom")
    [Fact]
    public void Custom_picks_the_character_per_notice_and_defaults_to_normal()
    {
        var pack = Parse(File.ReadAllText(Path.Combine(Sounds, "sounds.json")));
        Assert.Equal("custom", pack.CharacterOf(" Custom "));
        Assert.Equal("Custom", pack.LabelOf("custom"));
        var custom = SoundPack.ParseCustom(new Dictionary<string, object>
        {
            ["question"] = "Funny", ["confirmation"] = "serious", ["done"] = "grumpy", ["other"] = "funny", ["x"] = 5
        });
        Assert.Equal(3, custom.Count);
        Assert.Equal("funny", pack.CharacterFor("question", "custom", custom));
        Assert.Equal("serious", pack.CharacterFor("confirmation", "custom", custom));
        Assert.Equal("normal", pack.CharacterFor("done", "custom", custom));          // unknown character: normal
        Assert.Equal("normal", pack.CharacterFor("done", "custom", null));            // nothing picked: normal
        Assert.Equal("normal", pack.CharacterFor("question", "custom", new Dictionary<string, string> { ["question"] = "custom" }));   // never itself
        Assert.Equal("sarcastic", pack.CharacterFor("question", "sarcastic", custom)); // not custom: the profile does not count
        Assert.Empty(SoundPack.ParseCustom(null));
        Assert.Empty(SoundPack.ParseCustom("funny"));
        // the custom notice resolves through the usual chain
        Assert.Equal(Path.Combine(Sounds, "de", "funny", "question.wav"),
                     pack.VoicePath(Sounds, "de", pack.Events["question"], character: pack.CharacterFor("question", "custom", custom)));
    }

    // ------------------------------------------------------------------ taskbar flash ("flashMode", #417)
    [Theory]
    [InlineData(null, true)]               // missing: the default, flash while the IDE is not in front
    [InlineData("unfocused", true)]
    [InlineData(" OFF ", false)]
    [InlineData("false", false)]
    [InlineData("anything", true)]
    public void FlashMode_is_on_unless_switched_off(string value, bool expected)
    {
        Assert.Equal(expected, SoundPack.ParseFlash(value));
        Assert.False(SoundPack.ParseFlash(false));
        Assert.True(SoundPack.ParseFlash(true));
        Assert.Equal(expected, SoundPack.ParseFlash(SoundPack.FlashName(expected)));
    }

    [Fact]
    public void The_taskbar_flashes_only_when_on_and_the_IDE_is_not_in_front()
    {
        Assert.True(SoundPack.ShouldFlash(true, ideFocused: false));
        Assert.False(SoundPack.ShouldFlash(true, ideFocused: true));
        Assert.False(SoundPack.ShouldFlash(false, ideFocused: false));
    }

    // ------------------------------------------------------------------ the choice "Random" (#531)
    [Fact]
    public void Random_picks_only_real_characters_and_covers_all_of_them()
    {
        var pack = Parse(File.ReadAllText(Path.Combine(Sounds, "sounds.json")));
        Assert.Equal("random", pack.CharacterOf(" Random "));
        var all = pack.Characters.Select(c => c.Key).ToList();
        Assert.Equal(all, pack.RandomChoices());
        Assert.DoesNotContain("random", all);
        Assert.DoesNotContain("custom", all);
        // the pick resolves its file through the usual chain
        var picked = pack.CharacterFor("question", "random", null);
        Assert.Equal(Path.Combine(Sounds, "de", picked, "question.wav"), pack.VoicePath(Sounds, "de", pack.Events["question"], character: picked));
    }

    [Fact]
    public void Random_is_a_shuffle_bag_every_character_once_per_round_never_twice_in_a_row()
    {
        var all = Parse(File.ReadAllText(Path.Combine(Sounds, "sounds.json"))).Characters.Select(c => c.Key).OrderBy(x => x).ToList();
        Assert.True(all.Count >= 2);
        foreach (var source in new Func<int, int>[] { null, n => 0, n => n - 1 })     // the real random source and two extreme ones
        {
            var pack = Parse(File.ReadAllText(Path.Combine(Sounds, "sounds.json")));
            var picks = Enumerable.Range(0, 100 * all.Count).Select(_ => pack.CharacterFor("done", "random", null, source)).ToList();
            for (var i = 1; i < picks.Count; i++) Assert.NotEqual(picks[i - 1], picks[i]);
            for (var r = 0; r < 100; r++) Assert.Equal(all, picks.Skip(r * all.Count).Take(all.Count).OrderBy(x => x).ToList());
        }
    }

    [Fact]
    public void Random_never_returns_reserved_keys_even_if_a_pack_lists_them()
    {
        var pack = Parse("""{ "characters": { "calm": "Calm", "random": "Random", "custom": "Custom", "loud": "Loud" } }""");
        Assert.Equal(new[] { "calm", "loud" }, pack.RandomChoices());
        for (var i = 0; i < 200; i++) Assert.Contains(pack.PickRandom(), new[] { "calm", "loud" });
        Assert.Equal(new[] { "normal" }, new SoundPack().RandomChoices());       // no characters: the default
        Assert.Equal("normal", new SoundPack().CharacterFor("question", "custom", new Dictionary<string, string> { ["question"] = "random" }));   // not per notice
    }
}
