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
    [InlineData(null, null, 10)]            // default
    [InlineData(10, null, 10)]
    [InlineData(0, null, 0)]                // every tool call
    [InlineData(45, 3, 45)]                 // the new setting wins over the old one
    [InlineData(3600, null, 3600)]
    [InlineData(3601, null, 10)]            // more than 60 min
    [InlineData(-5, null, 10)]
    [InlineData("30", null, 30)]
    [InlineData("2.5", null, 10)]
    [InlineData("often", null, 10)]
    [InlineData(null, 3, 180)]              // migrated from "workSoundIntervalMinutes" (before #581)
    [InlineData(null, 10, 600)]
    [InlineData(null, "5", 300)]
    [InlineData(null, 0, 10)]
    [InlineData(null, 90, 3600)]            // capped at 60 min
    public void The_work_interval_is_in_seconds_and_migrates_the_old_minutes(object? seconds, object? minutes, int expected) =>
        Assert.Equal(expected, SoundPack.ParseWorkIntervalSeconds(seconds is int i ? (decimal)i : seconds, minutes is int m ? (decimal)m : minutes));   // JSON numbers come as decimal

    [Theory]
    [InlineData(10, 10, false)]
    [InlineData(0, 0, false)]
    [InlineData(59, 59, false)]
    [InlineData(60, 1, true)]
    [InlineData(90, 90, false)]
    [InlineData(600, 10, true)]
    public void The_settings_show_whole_minutes_as_minutes(int seconds, int value, bool minutes) =>
        Assert.Equal((value, minutes), SoundPack.WorkIntervalDisplay(seconds));

    [Theory]
    [InlineData("10", false, 10)]
    [InlineData(" 0 ", false, 0)]
    [InlineData("5", true, 300)]
    [InlineData("60", true, 3600)]
    [InlineData("61", true, null)]
    [InlineData("3601", false, null)]
    [InlineData("-1", false, null)]
    [InlineData("1.5", true, null)]
    [InlineData("", false, null)]
    [InlineData("abc", false, null)]
    public void The_interval_input_is_a_whole_number_up_to_an_hour(string text, bool minutes, int? expected) =>
        Assert.Equal(expected, SoundPack.WorkIntervalInput(text, minutes));

    [Theory]
    [InlineData(null, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData("true", true)]
    [InlineData("on", true)]
    [InlineData("yes please", false)]
    public void The_work_sound_is_off_unless_switched_on(object? value, bool expected) => Assert.Equal(expected, SoundPack.ParseWorkSound(value));

    static readonly TimeSpan Ten = TimeSpan.FromSeconds(10);

    [Fact]
    public void A_quick_series_of_tool_calls_types_once_per_interval()
    {
        var t = new DateTime(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);
        var work = new WorkSoundTimer(() => t);
        Assert.False(work.ToolStarted("chat", "x", Ten));        // no turn
        Assert.True(work.TurnStarted("chat"));
        Assert.True(work.ToolStarted("chat", "1", Ten));         // the first call types at once
        work.ToolEnded("chat", "1");
        t = t.AddSeconds(2);
        Assert.False(work.ToolStarted("chat", "2", Ten));        // read calls in a row: spaced
        work.ToolEnded("chat", "2");
        t = t.AddSeconds(7);
        Assert.False(work.ToolStarted("chat", "3", Ten));
        work.ToolEnded("chat", "3");
        t = t.AddSeconds(1);
        Assert.True(work.ToolStarted("chat", "4", Ten));         // 10 s after the last typing
        work.ToolEnded("chat", "4");
        t = t.AddMinutes(5);
        Assert.False(work.Due(Ten));                             // nothing runs: no long-call typing
        Assert.True(work.TurnEnded("chat"));
        Assert.False(work.ToolStarted("chat", "5", Ten));        // the turn has ended
        Assert.False(work.Working);
    }

    [Fact]
    public void A_long_tool_call_types_again_every_interval()
    {
        var t = new DateTime(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);
        var work = new WorkSoundTimer(() => t);
        work.TurnStarted("chat");
        Assert.True(work.ToolStarted("chat", "build", Ten));
        var ticks = new List<int>();
        for (var s = 1; s <= 35; s++) { t = t.AddSeconds(1); if (work.Due(Ten)) ticks.Add(s); }
        Assert.Equal(new[] { 10, 20, 30 }, ticks);
        work.ToolEnded("chat", "build");
        t = t.AddSeconds(30);
        Assert.False(work.Due(Ten));                             // the call has ended
        Assert.Equal(0, work.RunningCalls);
    }

    [Fact]
    public void A_long_call_counts_from_its_own_start_not_from_an_earlier_typing()
    {
        var t = new DateTime(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);
        var work = new WorkSoundTimer(() => t);
        work.TurnStarted("chat");
        Assert.True(work.ToolStarted("chat", "read", Ten));
        work.ToolEnded("chat", "read");
        t = t.AddSeconds(5);
        Assert.False(work.ToolStarted("chat", "build", Ten));    // spaced: 5 s after the typing
        t = t.AddSeconds(6);
        Assert.False(work.Due(Ten));                             // 11 s after the typing, but the build runs only 6 s
        t = t.AddSeconds(4);
        Assert.True(work.Due(Ten));                              // the build runs 10 s
    }

    [Fact]
    public void Calls_one_interval_apart_all_type_even_with_a_long_wait_call_between_them()
    {
        // the agent spaces five reads 11 s apart with a sleep call between them: every read types, the sleep types
        // once as a long call (the typing of a long call does not swallow the next call's typing)
        var t = new DateTime(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);
        var work = new WorkSoundTimer(() => t);
        work.TurnStarted("chat");
        var reads = 0;
        for (var i = 0; i < 5; i++)
        {
            if (work.ToolStarted("chat", "read" + i, Ten)) reads++;
            work.ToolEnded("chat", "read" + i);
            t = t.AddMilliseconds(500);
            Assert.False(work.ToolStarted("chat", "sleep" + i, Ten));   // 0.5 s after the read
            for (var s = 0; s < 10; s++) { t = t.AddSeconds(1); work.Due(Ten); }
            work.ToolEnded("chat", "sleep" + i);
            t = t.AddMilliseconds(500);
        }
        Assert.Equal(5, reads);
    }

    [Fact]
    public void Zero_types_on_every_call_and_never_repeats_a_long_call()
    {
        var t = new DateTime(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);
        var work = new WorkSoundTimer(() => t);
        work.TurnStarted("chat");
        Assert.True(work.ToolStarted("chat", "1", TimeSpan.Zero));
        Assert.True(work.ToolStarted("chat", "2", TimeSpan.Zero));
        t = t.AddMinutes(5);
        Assert.False(work.Due(TimeSpan.Zero));
    }

    [Fact]
    public void No_typing_while_a_card_waits_and_a_waiting_call_counts_from_the_answer()
    {
        var t = new DateTime(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);
        var work = new WorkSoundTimer(() => t);
        work.TurnStarted("chat");
        t = t.AddSeconds(30);
        work.ToolStarted("chat", "ask", Ten);                    // tc_ask_user: types, then its card waits
        work.BeginWait();
        Assert.True(work.Waiting);
        t = t.AddMinutes(2);
        Assert.False(work.Due(Ten));                             // never while the card waits
        Assert.False(work.ToolStarted("chat", "other", Ten));    // also no call start
        work.ToolEnded("chat", "other");
        work.EndWait();
        Assert.False(work.Due(Ten));                             // answered: the call counts from now
        t = t.AddSeconds(9);
        Assert.False(work.Due(Ten));
        t = t.AddSeconds(1);
        Assert.True(work.Due(Ten));                              // still running 10 s after the answer
        work.EndWait();                                          // an extra end is harmless
        Assert.False(work.Waiting);
    }

    [Fact]
    public void Two_chats_keep_the_typing_until_the_last_turn_ends()
    {
        var t = new DateTime(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);
        var work = new WorkSoundTimer(() => t);
        Assert.True(work.TurnStarted("a"));
        Assert.False(work.TurnStarted("b"));                    // already running: the spacing goes on
        Assert.False(work.TurnStarted("a"));
        Assert.True(work.ToolStarted("a", "1", Ten));
        Assert.False(work.ToolStarted("b", "1", Ten));          // spaced across the chats, same id in another chat is its own call
        Assert.Equal(2, work.RunningCalls);
        Assert.False(work.TurnEnded("a"));                      // its calls are over
        Assert.Equal(1, work.RunningCalls);
        t = t.AddSeconds(10);
        Assert.True(work.Due(Ten));                             // b's call still runs
        Assert.True(work.TurnEnded("b"));
        Assert.Equal(0, work.RunningCalls);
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

    // the old voice files (no clean licence) are gone for good: only the chime, the character folders, the quips (also
    // the hover quips) and the effects of sounds.json ship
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
                                 .Concat(pack.Quips.Values.Concat(pack.HoverQuips.Values.SelectMany(x => x)).Where(q => q.File != null).Select(q => l + "/" + q.File)))
            .Concat(pack.Effects.Values.Select(e => e.File))
            .Append("chime.wav").OrderBy(f => f, StringComparer.Ordinal).ToList();
        Assert.Equal(64, expected.Count);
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

    // ------------------------------------------------------------------ the mouse keeps coming back to the figure (#600)
    [Fact]
    public void Hover_quips_ship_for_every_character_in_English_and_German()
    {
        var pack = Parse(File.ReadAllText(Path.Combine(Sounds, "sounds.json")));
        Assert.Equal(pack.Characters.Select(c => c.Key).OrderBy(x => x), pack.HoverQuips.Keys.OrderBy(x => x));
        foreach (var q in pack.HoverQuips.Values.SelectMany(x => x))
        {
            Assert.False(string.IsNullOrWhiteSpace(q.Text));
            Assert.NotEqual(q.Text, q.TextIn("de"));
            Assert.Equal(q.Text, q.TextIn("fr"));                                  // no such language: English
            Assert.NotNull(q.File);                                                 // every quip is spoken, in both languages
            foreach (var lang in new[] { "en", "de" }) Assert.Equal(Path.Combine(Sounds, lang, q.File), pack.VoicePath(Sounds, lang, q));
        }
        Assert.All(pack.HoverQuips.Values, l => Assert.Single(l));                  // one per character
    }

    [Fact]
    public void Only_the_quip_about_the_chat_window_leaves_something_in_the_chat()
    {
        var pack = Parse(File.ReadAllText(Path.Combine(Sounds, "sounds.json")));
        var q = Assert.Single(pack.HoverQuips.Values.SelectMany(x => x), x => x.Chat != null);
        Assert.Equal("hover-mouse-out-of-my-face.wav", q.File);
        Assert.Equal("\U0001F4A9\U0001F4A9\U0001F4A9", q.Chat);
    }

    [Fact]
    public void A_hover_quip_fits_the_character_and_random_never_repeats_the_last_one()
    {
        var pack = Parse(File.ReadAllText(Path.Combine(Sounds, "sounds.json")));
        foreach (var (setting, expected) in new[] { ("funny", "funny"), ("Sarcastic", "sarcastic"), ("custom", "normal"), ("grumpy", "normal"), (null, "normal") })
        {
            string last = null;
            for (var i = 0; i < 3; i++)                                            // the only one of its character: again
            {
                var q = pack.PickHoverQuip(setting, last);
                Assert.Contains(q, pack.HoverQuips[expected]);
                last = q.Text;
            }
        }
        string before = null;
        for (var i = 0; i < 200; i++)
        {
            var q = pack.PickHoverQuip("random", before);
            Assert.NotEqual(before, q.Text);
            before = q.Text;
        }
        // "Random": every quip once per round, the notices in between do not count, a new round never starts with the last one
        var all = pack.HoverQuips.Values.SelectMany(x => x).Select(q => q.Text).OrderBy(x => x).ToList();
        var round = Parse(File.ReadAllText(Path.Combine(Sounds, "sounds.json")));
        string end = null;
        for (var r = 0; r < 50; r++)
        {
            var said = all.Select(_ => { round.PickRandom(); return round.PickHoverQuip("random", null).Text; }).ToList();
            Assert.Equal(all, said.OrderBy(x => x));
            Assert.NotEqual(end, said[0]);
            end = said[^1];
        }
        Assert.Null(new SoundPack().PickHoverQuip("random", null));
        Assert.Null(new SoundPack().PickHoverQuip("funny", null));
        var one = Parse("{ \"hoverQuips\": { \"normal\": [ { \"text\": \"Hi\" }, { \"file\": \"x.wav\" } ], \"random\": [ { \"text\": \"No\" } ] } }");
        Assert.Equal("Hi", one.PickHoverQuip("normal", "Hi").Text);                 // the only one: again
        Assert.Single(one.HoverQuips);
    }

    [Fact]
    public void The_third_tooltip_within_10_s_triggers_a_quip_then_nothing_for_the_pause()
    {
        var t = new DateTime(2026, 1, 1);
        var h = new HoverQuipTrigger(() => t);
        var pause = TimeSpan.FromSeconds(120);
        bool At(double s) { t = new DateTime(2026, 1, 1).AddSeconds(s); return h.Opened(pause); }
        Assert.False(At(0)); Assert.False(At(6)); Assert.False(At(11));             // the first one is older than 10 s
        Assert.True(At(15));
        Assert.False(At(16)); Assert.False(At(17)); Assert.False(At(18)); Assert.False(At(134));
        Assert.False(At(135)); Assert.False(At(136)); Assert.True(At(145));          // the pause is over: counted anew
        pause = TimeSpan.Zero;                                                      // no pause: every third tooltip
        Assert.False(At(146)); Assert.False(At(147)); Assert.True(At(148)); Assert.False(At(149)); Assert.False(At(150)); Assert.True(At(151));
    }

    [Theory]
    [InlineData(null, 30)]
    [InlineData("0", 0)]
    [InlineData(" 45 ", 45)]
    [InlineData("3600", 3600)]
    [InlineData("3601", 30)]
    [InlineData("-1", 30)]
    [InlineData("1.5", 30)]
    [InlineData("x", 30)]
    public void The_pause_between_hover_quips_is_0_to_3600_s_default_30(string value, int expected)
    {
        Assert.Equal(expected, SoundPack.ParseHoverPause(value));
        Assert.Equal(12, SoundPack.ParseHoverPause(12m));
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
