// Tests for the string table of localised window texts (vsbridge/UiText.cs) and the voice lines per language of the
// sound pack (vsbridge/SoundPack.cs, sounds.json) - internal ticket #531.
//
// SPDX-License-Identifier: MIT
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using TcAgentBridge;
using Xunit;

namespace TcAgent.Tests;

public sealed class UiTextTests
{
    static string Repo([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));

    [Fact]
    public void Templates_and_styles_of_the_extension_are_no_static_fields_of_one_thread()
    {
        // a static initializer runs on the thread that touches the class first (the pipe); a card that uses the object then fails
        // with "a different thread owns it" (TcAgent-internal#601): [ThreadStatic], created when needed
        foreach (var file in Directory.GetFiles(Path.Combine(Repo(), "vsbridge"), "*.cs"))
            Assert.DoesNotMatch(@"static\s+(readonly\s+)?(ControlTemplate|DataTemplate|ItemsPanelTemplate|Style)\s+\w+\s*=[^>=]", File.ReadAllText(file));
    }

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
    static SoundPack Shipped => Parse(File.ReadAllText(Path.Combine(Repo(), "vsbridge", "sounds", "sounds.json")));

    // ------------------------------------------------------------------ the string table
    static IEnumerable<string> Placeholders(string s) => Regex.Matches(s, @"\{(\d+)\}").Select(m => m.Groups[1].Value).Distinct().OrderBy(x => x);

    [Fact]
    public void Every_key_has_an_english_and_a_german_text_with_the_same_placeholders()
    {
        Assert.Equal(new[] { "en", "de" }, UiText.Languages);
        Assert.NotEmpty(UiText.Keys);
        foreach (var key in UiText.Keys)
        {
            var en = UiText.Raw(key, "en");
            var de = UiText.Raw(key, "de");
            Assert.False(string.IsNullOrWhiteSpace(en), key + ": no English text");
            Assert.False(string.IsNullOrWhiteSpace(de), key + ": no German text");
            Assert.True(Placeholders(en).SequenceEqual(Placeholders(de)), key + ": the placeholders differ");
        }
    }

    // every key the windows ask for is in the table (T("..."), ST("..."), UiText.Get("...") in vsbridge)
    [Fact]
    public void Every_key_used_in_the_extension_is_in_the_table()
    {
        var keys = new HashSet<string>(UiText.Keys);
        var used = new List<string>();
        foreach (var file in Directory.GetFiles(Path.Combine(Repo(), "vsbridge"), "*.cs"))
            foreach (Match m in Regex.Matches(File.ReadAllText(file), @"(?:\bT|\bST|UiText\.Get)\(\s*""([a-z0-9]+(?:\.[a-z0-9]+)+)"""))
            {
                used.Add(m.Groups[1].Value);
                Assert.True(keys.Contains(m.Groups[1].Value), Path.GetFileName(file) + ": unknown key " + m.Groups[1].Value);
            }
        Assert.Contains("sounds.title", used);
        Assert.Contains("sounds.menu.settings", used);
        // built keys: "sounds.notice." + the notice
        foreach (var ev in SoundPack.Notices) Assert.Contains("sounds.notice." + ev, keys);
    }

    [Theory]
    [InlineData("de", "de")]
    [InlineData("de-DE", "de")]
    [InlineData("DE_at", "de")]
    [InlineData("en", "en")]
    [InlineData("fr", "en")]
    [InlineData("", "en")]
    [InlineData(null, "en")]
    [InlineData("deu", "en")]
    public void German_texts_for_German_else_English(string? language, string expected) => Assert.Equal(expected, UiText.UiLanguage(language));

    [Fact]
    public void Get_fills_in_the_placeholders_and_never_breaks()
    {
        Assert.Equal("Sound-Einstellungen", UiText.Get("sounds.title", "de-DE"));
        Assert.Equal("Sound settings", UiText.Get("sounds.title", "fr"));
        Assert.Equal("Nur wenn die XAE Shell nicht im Vordergrund ist", UiText.Get("sounds.menu.unfocused", "de", UiText.Get("ide.xae", "de")));
        Assert.Equal("Sounds: off; voice: Funny; pause 10 s.", UiText.Get("sounds.status.saved", "en", "off", "Funny", 10));
        Assert.Equal("no.such.key", UiText.Get("no.such.key", "de"));
        Assert.Equal("Sounds: {0}.", UiText.Get("sounds.status.mode", "en"));          // no arguments: the raw text
        Assert.Null(UiText.Raw("sounds.title", "fr"));
    }

    [Fact]
    public void The_character_labels_and_custom_are_german_in_german()
    {
        var pack = Shipped;
        Assert.Equal(new[] { "Normal", "Seriös", "Lustig", "Sarkastisch" }, pack.Characters.Select(c => pack.LabelOf(c.Key, "de")));
        Assert.Equal(new[] { "Normal", "Serious", "Funny", "Sarcastic" }, pack.Characters.Select(c => pack.LabelOf(c.Key, "en")));
        Assert.Equal(new[] { "Normal", "Serious", "Funny", "Sarcastic" }, pack.Characters.Select(c => pack.LabelOf(c.Key, "fr")));
        Assert.Equal("Benutzerdefiniert", UiText.Get("sounds.character.custom", "de"));
        Assert.Equal("Custom", UiText.Get("sounds.character.custom", "en"));
    }

    // ------------------------------------------------------------------ the voice lines per language
    [Fact]
    public void Every_character_line_has_a_german_text()
    {
        var pack = Shipped;
        foreach (var c in pack.Characters)
            foreach (var ev in SoundPack.Notices)
            {
                var de = pack.TextOf(ev, c.Key, "de");
                Assert.False(string.IsNullOrWhiteSpace(de), c.Key + "/" + ev);
                Assert.NotEqual(pack.TextOf(ev, c.Key, "en"), de);
            }
        foreach (var ev in SoundPack.Notices) Assert.True(pack.Events[ev].Texts.ContainsKey("de"), ev);
    }

    [Theory]
    [InlineData("question", "funny", "de", "Ähm... Chef? Ich hätte da mal eine Frage.")]
    [InlineData("confirmation", "serious", "de", "Ich benötige deine Bestätigung, bevor ich fortfahren kann.")]
    [InlineData("done", "sarcastic", "de", "Fertig! Du kannst wieder so tun, als hättest du das selbst programmiert.")]
    [InlineData("done", "normal", "de", "Der Agent hat den Auftrag abgeschlossen.")]
    [InlineData("question", "funny", "en", "Umm... boss? Quick question for you.")]
    [InlineData("question", "funny", "fr", "Umm... boss? Quick question for you.")]    // no French text: English
    [InlineData("question", "funny", null, "Umm... boss? Quick question for you.")]
    [InlineData("done", "unknown", "de", "Der Agent hat den Auftrag abgeschlossen.")] // no character: the event in German
    [InlineData("done", "unknown", "fr", "The agent has completed the task.")]
    public void A_line_resolves_in_the_voice_language_with_english_as_fallback(string ev, string character, string? language, string expected) =>
        Assert.Equal(expected, Shipped.TextOf(ev, character, language));

    [Fact]
    public void The_fallback_language_of_the_pack_comes_before_english_for_texts_and_labels()
    {
        var pack = Parse("""
        { "fallbackLanguage": "de",
          "events": { "done": { "file": "d.wav", "text": "Done.", "texts": { "de": "Fertig." } } },
          "characters": { "calm": { "label": "Calm", "labels": { "DE": "Ruhig", "x/y": "bad" },
                                    "texts": { "question": { "text": "A question.", "texts": { "de-DE": "Eine Frage.", "nl": "Een vraag." } },
                                               "done": "Done, calmly." } } } }
        """);
        Assert.Equal("Eine Frage.", pack.TextOf("question", "calm", "de"));
        Assert.Equal("Een vraag.", pack.TextOf("question", "calm", "nl"));
        Assert.Equal("Eine Frage.", pack.TextOf("question", "calm", "fr"));      // fallback language before English
        Assert.Equal("A question.", pack.TextOf("question", "calm", "en"));      // English is the plain text
        Assert.Equal("Done, calmly.", pack.TextOf("done", "calm", "de"));        // the short form has English only
        Assert.Equal("Fertig.", pack.TextOf("done", "other", "fr"));
        Assert.Equal("Ruhig", pack.LabelOf("calm", "fr"));
        Assert.Equal("Calm", pack.LabelOf("calm", "en"));
        Assert.Single(pack.Find("calm")!.Labels);
        Assert.Equal("A question.", pack.Find("calm")!.Texts["question"]);
    }
}
