// TcAgent - the string table for localised window texts (internal ticket #531). One place for every text a window shows,
// in English and German; the window asks for a key in a language: UiText.Get("sounds.title", language).
//   language   any language tag ("de-DE", "de", "fr") - German texts for German, English for everything else (UiLanguage)
//   keys       English, dotted: <window>.<part>[.<detail>] ("sounds.pause.hint"); placeholders {0}, {1} as in string.Format
// Localised so far: the Sound settings dialog, the "Sounds" submenu of the "..." menu and the speaker icon of the chat.
// Another window: add its keys here (en and de, the same placeholders - a unit test checks it) and ask UiText.Get.
// German texts use du, short and natural, like the German voice lines.
// Linked into the unit tests.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Globalization;

namespace TcAgentBridge
{
    internal static class UiText
    {
        /// <summary>The languages of the table; the first one is the fallback.</summary>
        public static readonly string[] Languages = { "en", "de" };

        // key -> { en, de } (the order of Languages)
        static readonly Dictionary<string, string[]> table = new Dictionary<string, string[]>(StringComparer.Ordinal);

        static void Add(string key, string en, string de) => table.Add(key, new[] { en, de });

        static UiText()
        {
            // ---------------------------------------------------------------- common
            Add("common.ok", "OK", "OK");
            Add("common.cancel", "Cancel", "Abbrechen");
            Add("ide.vs", "Visual Studio", "Visual Studio");
            Add("ide.xae", "the XAE Shell", "die XAE Shell");

            // ---------------------------------------------------------------- the notices
            Add("sounds.notice.question", "Question", "Frage");
            Add("sounds.notice.confirmation", "Confirmation", "Bestätigung");
            Add("sounds.notice.done", "Done", "Fertig");
            Add("sounds.character.custom", "Custom", "Benutzerdefiniert");
            Add("sounds.character.random", "Random", "Zufällig");
            Add("sounds.character.random.tip", "Every notice in the voice of a character picked at random", "Jeder Hinweis in der Stimme eines zufällig gewählten Charakters");
            Add("sounds.character.random.line", "A random character - ▶ plays one", "Ein zufälliger Charakter – ▶ spielt einen ab");

            // ---------------------------------------------------------------- the sound mode (menu, tooltip, status)
            Add("sounds.modetext.off", "off", "aus");
            Add("sounds.modetext.unfocused", "only when {0} is not in focus", "nur wenn {0} nicht im Vordergrund ist");
            Add("sounds.modetext.always", "always, on every question and confirmation in the chat", "immer, bei jeder Frage und Bestätigung im Chat");

            // ---------------------------------------------------------------- the speaker icon and the "Sounds" submenu
            Add("sounds.button.tip", "Sounds: {0}; voice: {1} (click to change the mode, right click for the sound settings)",
                                     "Sounds: {0}; Stimme: {1} (Klick wechselt den Modus, Rechtsklick öffnet die Sound-Einstellungen)");
            Add("sounds.menu", "Sounds", "Sounds");
            Add("sounds.menu.tip", "A short sound and spoken notice when the agent asks a question or needs your confirmation",
                                   "Ein kurzer Ton und ein gesprochener Hinweis, wenn der Agent eine Frage hat oder deine Bestätigung braucht");
            Add("sounds.menu.off", "Off", "Aus");
            Add("sounds.menu.unfocused", "Only when {0} is not in focus", "Nur wenn {0} nicht im Vordergrund ist");
            Add("sounds.menu.always", "Always", "Immer");
            Add("sounds.menu.mode.tip", "Sounds: {0}", "Sounds: {0}");
            Add("sounds.menu.character", "Character", "Charakter");
            Add("sounds.menu.voice.tip", "Voice: {0}", "Stimme: {0}");
            Add("sounds.menu.custom.tip", "Your own profile: a character per notice (question, confirmation, done) - pick them in Sound settings …",
                                          "Dein eigenes Profil: ein Charakter je Hinweis (Frage, Bestätigung, Fertig) – wähle sie in den Sound-Einstellungen …");
            Add("sounds.menu.test", "Play test sound", "Testsound abspielen");
            Add("sounds.menu.test.tip", "Plays the notice for a question in the chosen character and the current language, whatever the mode",
                                        "Spielt den Hinweis für eine Frage im gewählten Charakter und in der aktuellen Sprache, egal welcher Modus");
            Add("sounds.menu.settings", "Sound settings …", "Sound-Einstellungen …");
            Add("sounds.menu.settings.tip", "Mode, pause between equal notices, character and your own profile - and listen to every notice of every character",
                                            "Modus, Pause zwischen gleichen Hinweisen, Charakter und dein eigenes Profil – und jeden Hinweis jedes Charakters anhören");
            Add("sounds.status.test.failed", "No test sound: the sound files are missing or a sound is playing (see the bridge log).",
                                             "Kein Testsound: Die Sounddateien fehlen oder es läuft gerade ein Sound (siehe Bridge-Log).");
            Add("sounds.status.mode", "Sounds: {0}.", "Sounds: {0}.");
            Add("sounds.status.mode.failed", "Could not remember the sound mode: {0}", "Der Sound-Modus konnte nicht gespeichert werden: {0}");
            Add("sounds.status.character", "Voice character: {0}.", "Charakter der Stimme: {0}.");
            Add("sounds.status.character.failed", "Could not remember the voice character: {0}", "Der Charakter der Stimme konnte nicht gespeichert werden: {0}");
            Add("sounds.status.saved", "Sounds: {0}; voice: {1}; pause {2} s.", "Sounds: {0}; Stimme: {1}; Pause {2} s.");
            Add("sounds.status.save.failed", "Could not remember the sound settings: {0}", "Die Sound-Einstellungen konnten nicht gespeichert werden: {0}");

            // ---------------------------------------------------------------- the dialog "Sound settings"
            Add("sounds.title", "Sound settings", "Sound-Einstellungen");
            Add("sounds.language", "Sprache / Language:", "Sprache / Language:");
            Add("sounds.language.windows", "Language of Windows ({0})", "Sprache von Windows ({0})");
            Add("sounds.language.question", "Language of the question", "Sprache der Frage");
            Add("sounds.language.hint", "Also the language of the agent's answers (the same setting as ⋯ > Answer language).",
                                        "Gilt auch für die Antworten des Agenten (dieselbe Einstellung wie ⋯ > Answer language).");
            Add("sounds.mode.heading", "When should the chat play a notice?", "Wann soll der Chat einen Hinweis abspielen?");
            Add("sounds.mode.unfocused", "Only when {0} is not in focus (default)", "Nur wenn {0} nicht im Vordergrund ist (Standard)");
            Add("sounds.mode.always", "Always, also while I work in the IDE", "Immer, auch während ich in der IDE arbeite");
            Add("sounds.pause.heading", "Pause between equal notices", "Pause zwischen gleichen Hinweisen");
            Add("sounds.pause.seconds", "seconds", "Sekunden");
            Add("sounds.pause.hint", "After a question, confirmation or done notice the same kind stays silent for this time - the cards still appear. " +
                                     "0 = every card sounds. Default {0} s, at most {1} s.",
                                     "Nach einer Frage, Bestätigung oder Fertig-Meldung bleibt dieselbe Art so lange still – die Karten erscheinen trotzdem. " +
                                     "0 = jede Karte klingt. Standard {0} s, höchstens {1} s.");
            Add("sounds.hoverpause.heading", "Pause between hover quips", "Pause zwischen Sprüchen beim Drüberfahren");
            Add("sounds.hoverpause.hint", "Three tooltips on the TcAgent figure within 10 seconds bring a quip, then nothing for this time. 0 = no pause; default {0}, at most {1}.",
                                          "Drei Tooltips an der TcAgent-Figur in 10 Sekunden lösen einen Spruch aus, danach ist so lange Ruhe. 0 = keine Pause; Standard {0}, höchstens {1}.");
            Add("sounds.pause.invalid", "The pause must be a whole number of seconds from 0 to {0}.", "Die Pause muss eine ganze Zahl von 0 bis {0} Sekunden sein.");
            Add("sounds.character.heading", "Character", "Charakter");
            Add("sounds.character.custom.tip", "Your own profile: pick a character for each notice below", "Dein eigenes Profil: Wähle unten für jeden Hinweis einen Charakter");
            Add("sounds.voice.language", "Voice: {0} ({1}).", "Stimme: {0} ({1}).");
            Add("sounds.voice.nofiles", "Voice: {0} ({1}) has no voice files yet, so the notices speak English.",
                                        "Stimme: Für {0} ({1}) gibt es noch keine Sprachdateien – die Hinweise sprechen Englisch.");
            Add("sounds.listen.heading", "Listen", "Anhören");
            Add("sounds.info.busy", "A sound is playing - wait until it has ended.", "Gerade läuft ein Sound – warte, bis er zu Ende ist.");
            Add("sounds.info.missing", "This sound file is missing (see the bridge log).", "Diese Sounddatei fehlt (siehe Bridge-Log).");
            Add("sounds.flash.check", "Flash the taskbar button when a card waits for an answer while {0} is not in front",
                                      "Taskleistensymbol blinken lassen, wenn eine Karte auf eine Antwort wartet und {0} nicht im Vordergrund ist");
            Add("sounds.flash.tip", "Silent, also with the sounds off: the window flashes until you activate it or the card is answered.",
                                    "Lautlos, auch wenn die Sounds aus sind: Das Fenster blinkt, bis du es aktivierst oder die Karte beantwortet ist.");
            Add("sounds.work.heading", "Work sound", "Arbeitsgeräusch");
            Add("sounds.work.check", "Play a typing sound when the agent calls tools", "Tippgeräusch abspielen, wenn der Agent Tools aufruft");
            Add("sounds.work.every", "at most every", "höchstens alle");
            Add("sounds.work.seconds", "seconds", "Sekunden");
            Add("sounds.work.minutes", "minutes", "Minuten");
            Add("sounds.work.every.tip", "A tool call types only if the last typing is this long ago, and a tool call that still runs after this time " +
                                         "types again, every interval. 0 = on every tool call.",
                                         "Ein Tool-Aufruf tippt nur, wenn das letzte Tippen so lange her ist, und ein Tool-Aufruf, der nach dieser Zeit noch läuft, " +
                                         "tippt erneut, in jedem Intervall. 0 = bei jedem Tool-Aufruf.");
            Add("sounds.work.invalid", "The interval must be a whole number from 0 seconds to {0} minutes.", "Das Intervall muss eine ganze Zahl von 0 Sekunden bis {0} Minuten sein.");
            Add("sounds.work.listen.tip", "Listen to the typing sound", "Tippgeräusch anhören");
            Add("sounds.work.hint", "A quick series of tool calls types once; a long call (build, activation, test run) types again while it runs. " +
                                    "Default 10 seconds. Follows the mode above; nothing while a card or a dialog waits for you, and a notice always comes first. Off by default.",
                                    "Eine schnelle Folge von Tool-Aufrufen tippt einmal; ein langer Aufruf (Build, Aktivieren, Testlauf) tippt erneut, solange er läuft. " +
                                    "Standard 10 Sekunden. Folgt dem Modus oben; nichts, solange eine Karte oder ein Dialog auf dich wartet, und ein Hinweis hat immer Vorrang. Standardmäßig aus.");
            Add("sounds.quips.heading", "Agent quips", "Sprüche des Agenten");
            Add("sounds.quips.soon", "coming soon", "demnächst");
            Add("sounds.quips.check", "Let the agent drop a quip now and then", "Den Agenten ab und zu einen Spruch machen lassen");
            Add("sounds.quips.check.tip", "Not available yet - the quips come with the agent character", "Noch nicht verfügbar – die Sprüche kommen mit dem Agenten-Charakter");
            Add("sounds.quips.none", "No quips installed yet.", "Noch keine Sprüche installiert.");
            Add("sounds.quips.hint", "Listen to them now; the agent does not say them yet.", "Hör sie dir schon mal an; der Agent sagt sie noch nicht.");
            Add("sounds.playall", "Play all", "Alle abspielen");
            Add("sounds.playall.tip", "Every notice of every character, one after the other, in the chosen language",
                                      "Jeder Hinweis jedes Charakters nacheinander, in der gewählten Sprache");
            Add("sounds.stop", "Stop", "Stopp");
            Add("sounds.suggest", "Suggest a sound …", "Sound vorschlagen …");
            Add("sounds.suggest.tip", "Wish for a voice line, an effect or a character - opens a new issue on GitHub in the browser",
                                      "Wünsch dir einen Satz, einen Effekt oder einen Charakter – öffnet ein neues Issue auf GitHub im Browser");
            Add("sounds.suggest.title", "Suggest a sound", "Sound vorschlagen");
            Add("sounds.suggest.ask", "Open a new issue on GitHub in the browser?\n\nDescribe the sound you wish for there and send it yourself.",
                                      "Ein neues Issue auf GitHub im Browser öffnen?\n\nBeschreib dort den Sound, den du dir wünschst, und schick es selbst ab.");
            Add("sounds.suggest.long", "\n\nThe text is long: it is in the clipboard - paste it into the issue.",
                                       "\n\nDer Text ist lang: Er liegt in der Zwischenablage – füg ihn in das Issue ein.");
            Add("sounds.suggest.failed", "Could not open the browser: {0}", "Der Browser konnte nicht geöffnet werden: {0}");
        }

        /// <summary>Every key of the table (the tests check each one).</summary>
        public static IEnumerable<string> Keys => table.Keys;

        /// <summary>The language of the texts for a language tag: "de" for German ("de", "de-DE", "DE_at"), else "en".</summary>
        public static string UiLanguage(string language)
        {
            var first = (language ?? "").Trim().Split('-', '_')[0];
            return string.Equals(first, "de", StringComparison.OrdinalIgnoreCase) ? "de" : "en";
        }

        /// <summary>The raw text of a key in a table language ("en", "de"); null if the key or the language is unknown.</summary>
        public static string Raw(string key, string uiLanguage)
        {
            var i = Array.IndexOf(Languages, uiLanguage);
            return i >= 0 && key != null && table.TryGetValue(key, out var t) ? t[i] : null;
        }

        /// <summary>The text of a key in a language (UiLanguage), with its placeholders filled in. An unknown key returns the
        /// key itself, so a missing text is visible but never breaks the window.</summary>
        public static string Get(string key, string language, params object[] args)
        {
            var lang = UiLanguage(language);
            var text = Raw(key, lang);
            if (string.IsNullOrEmpty(text)) text = Raw(key, Languages[0]);
            if (text == null) return key ?? "";
            if (args == null || args.Length == 0) return text;
            try { return string.Format(CultureInfo.InvariantCulture, text, args); }
            catch (FormatException) { return text; }
        }
    }
}
