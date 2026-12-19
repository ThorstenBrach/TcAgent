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

            // ---------------------------------------------------------------- voice input (ChatVoice.cs, ChatVoiceDialog.cs, #573)
            Add("voice.title", "Voice input", "Spracheingabe");
            Add("voice.menu.settings", "Voice input settings …", "Einstellungen der Spracheingabe …");
            Add("voice.button.off", "Voice input is switched off.\nSwitch it on in Settings > Voice input (a click opens it).\nWindows dictation (Win+H) also types into the input box.",
                                    "Die Spracheingabe ist ausgeschaltet.\nSchalte sie unter Einstellungen > Spracheingabe ein (ein Klick öffnet sie).\nDas Windows-Diktat (Win+H) schreibt auch ins Eingabefeld.");
            Add("voice.button.locked", "Voice input is switched off by your {0} (voice.json).\nWindows dictation (Win+H) also types into the input box.",
                                       "Die Spracheingabe ist von deiner Ebene {0} ausgeschaltet (voice.json).\nDas Windows-Diktat (Win+H) schreibt auch ins Eingabefeld.");
            Add("voice.button.tip", "Dictate ({0})\nClick: start / stop\nHold: talk while held\nEsc: cancel · Ctrl+Shift+Alt+M\nRight click: microphone, settings",
                                    "Diktieren ({0})\nKlick: Start / Stopp\nGedrückt halten: sprechen, solange gehalten\nEsc: abbrechen · Strg+Umschalt+Alt+M\nRechtsklick: Mikrofon, Einstellungen");
            Add("voice.button.recording", "Listening - click to stop, Esc cancels", "Ich höre zu - klicken stoppt, Esc bricht ab");
            Add("voice.recording.tip", "Recording: the time and the level of the microphone. The audio stays in memory and is deleted after the recognition.",
                                       "Aufnahme: die Zeit und der Pegel des Mikrofons. Das Audio bleibt im Speicher und wird nach der Erkennung gelöscht.");
            Add("voice.engine.whisper.short", "Whisper on this PC", "Whisper auf diesem PC");
            Add("voice.button.tip.windows", "Dictate with the Windows speech recognition (online)\nClick: start / stop\nHold: talk while held\nEsc: cancel · Ctrl+Shift+Alt+M\nRight click: settings",
                "Diktieren mit der Windows-Spracherkennung (online)\nKlick: Start / Stopp\nHalten: sprechen, solange gehalten\nEsc: abbrechen · Strg+Umschalt+Alt+M\nRechtsklick: Einstellungen");
            Add("voice.status.windows", "🎙 Listening (Windows, {0}) … the text comes along; click the microphone again (or release it) to stop, Esc cancels. The audio goes to Microsoft.",
                "🎙 Ich höre zu (Windows, {0}) … der Text kommt mit; nochmal aufs Mikro klicken (oder loslassen) beendet, Esc bricht ab. Das Audio geht an Microsoft.");
            Add("voice.status.windows.done", "Dictation in the input box (Windows) - check it and send.", "Diktat im Eingabefeld (Windows) - prüfen und senden.");
            Add("voice.windows.privacy", "Windows speech recognition is off: switch on \"Online speech recognition\" in Windows Settings > Privacy > Speech (opened now), then click the microphone again.",
                "Die Windows-Spracherkennung ist aus: in den Windows-Einstellungen > Datenschutz > Spracherkennung \"Online-Spracherkennung\" einschalten (eben geöffnet), dann nochmal aufs Mikro klicken.");
            Add("voice.engine.api.short", "external service", "externer Dienst");
            Add("voice.status.listening", "🎙 Listening … click the microphone again (or release it) to stop, Esc cancels.",
                                          "🎙 Ich höre zu … Mikrofon nochmal klicken (oder loslassen) zum Stoppen, Esc bricht ab.");
            Add("voice.status.recognising", "Recognising the text …", "Erkenne den Text …");
            Add("voice.status.done", "Dictation in the input box ({0} s) - check it and send.", "Diktat im Eingabefeld ({0} s) - prüfen und senden.");
            Add("voice.status.nothing", "Nothing recognised - speak a little louder or closer to the microphone.", "Nichts erkannt - sprich etwas lauter oder näher am Mikrofon.");
            Add("voice.status.cancelled", "Dictation cancelled - nothing was kept.", "Diktat abgebrochen - nichts wurde behalten.");
            Add("voice.status.tooshort", "Too short - hold the button while you talk, or click once to start and once to stop.",
                                         "Zu kurz - halte den Knopf, solange du sprichst, oder klick einmal zum Starten und einmal zum Stoppen.");
            Add("voice.status.failed", "Voice input failed: {0}", "Spracheingabe fehlgeschlagen: {0}");
            Add("voice.status.micfailed", "Microphone: {0}", "Mikrofon: {0}");
            Add("voice.status.nomodel", "No Whisper model on this PC yet - download one in the voice input settings.",
                                        "Noch kein Whisper-Modell auf diesem PC - lade eins in den Einstellungen der Spracheingabe herunter.");
            Add("voice.status.fallback", "(The model \"{0}\" is not on this PC - \"{1}\" is used instead.)",
                                         "(Das Modell „{0}“ ist nicht auf diesem PC - stattdessen wird „{1}“ verwendet.)");
            Add("voice.status.noapi", "No address of the transcription service - enter it in the voice input settings.",
                                      "Keine Adresse des Transkriptionsdienstes - trag sie in den Einstellungen der Spracheingabe ein.");
            Add("voice.status.noexe", "TcAgent.exe was not found - set up TcAgent first (⋯ > Set up clients).",
                                      "TcAgent.exe wurde nicht gefunden - richte TcAgent zuerst ein (⋯ > Set up clients).");
            Add("voice.status.savefailed", "Could not save the voice input settings: {0}", "Die Einstellungen der Spracheingabe konnten nicht gespeichert werden: {0}");
            Add("voice.privacy.title", "Microphone blocked", "Mikrofon gesperrt");
            Add("voice.privacy.text", "Windows does not let desktop apps use the microphone (Settings > Privacy > Microphone).\n\nOpen these settings now?",
                                      "Windows erlaubt Desktop-Apps den Zugriff auf das Mikrofon nicht (Einstellungen > Datenschutz > Mikrofon).\n\nDiese Einstellungen jetzt öffnen?");
            Add("voice.privacy.blocked", "Windows blocks the microphone for desktop apps: Settings > Privacy > Microphone.",
                                         "Windows sperrt das Mikrofon für Desktop-Apps: Einstellungen > Datenschutz > Mikrofon.");
            Add("voice.enabled", "Use voice input", "Spracheingabe verwenden");
            Add("voice.privacy", "Off by default. The audio is only kept in memory and deleted after the recognition - never stored. With the built-in Whisper nothing leaves this PC.",
                                 "Standardmäßig aus. Das Audio liegt nur im Speicher und wird nach der Erkennung gelöscht - nie gespeichert. Mit dem eingebauten Whisper verlässt nichts diesen PC.");
            Add("voice.engine.heading", "Recognition", "Erkennung");
            Add("voice.engine.whisper", "Built-in Whisper - offline, on this PC (recommended)", "Eingebautes Whisper - offline, auf diesem PC (empfohlen)");
            Add("voice.engine.windows", "Windows speech recognition - online, Microsoft",
                "Windows-Spracherkennung - online, Microsoft");
            Add("voice.windows.leaves", "The audio of each dictation goes over the internet to Microsoft (Windows speech services) - not for confidential projects.",
                                        "Das Audio jedes Diktats geht über das Internet an Microsoft (Windows-Sprachdienste) - nicht für vertrauliche Projekte.");
            Add("voice.windows.hint", "Like Win+H, but without its bar: the chat's microphone starts and stops it, the text appears in the input box while you talk, the silence stop below applies. Windows uses its default microphone; language as below if Windows has it. Needs \"Online speech recognition\" on (Windows Settings > Privacy > Speech).",
                "Wie Win+H, aber ohne dessen Leiste: das Mikro im Chat startet und beendet sie, der Text erscheint beim Sprechen im Eingabefeld, der Stopp nach Stille unten gilt. Windows nimmt sein Standard-Mikrofon; die Sprache wie unten, wenn Windows sie hat. Braucht \"Online-Spracherkennung\" an (Windows-Einstellungen > Datenschutz > Spracherkennung).");
            Add("voice.test.windows", "Windows speech recognition is tested in the chat: click the microphone and speak.",
                "Die Windows-Spracherkennung testest du im Chat: aufs Mikro klicken und sprechen.");
            Add("voice.engine.api", "External service with the OpenAI-compatible API (/v1/audio/transcriptions)", "Externer Dienst mit der OpenAI-kompatiblen API (/v1/audio/transcriptions)");
            Add("voice.model", "Model", "Modell");
            Add("voice.model.own", "Own model file (ggml) …", "Eigene Modelldatei (ggml) …");
            Add("voice.model.browse", "Browse …", "Durchsuchen …");
            Add("voice.install", "Install", "Installieren");
            Add("voice.install.size", "Not on this PC yet ({0} MB, one-time download).", "Noch nicht auf diesem PC ({0} MB, einmaliger Download).");
            Add("voice.install.from", "Install from folder …", "Aus Ordner installieren …");
            Add("voice.runtime.installed", "Speech recognition (whisper.cpp) is installed.", "Spracherkennung (whisper.cpp) ist installiert.");
            Add("voice.runtime.missing", "Speech recognition (whisper.cpp, {0} MB download) is installed when you switch voice input on - it does not come with TcAgent.",
                                         "Die Spracherkennung (whisper.cpp, {0} MB Download) wird beim Einschalten installiert - sie ist nicht in TcAgent enthalten.");
            Add("voice.runtime.nogpu", "Speech recognition is installed, but not yet its graphics card part (13 MB) - Install adds it.",
                                       "Die Spracherkennung ist installiert, aber noch nicht ihr Grafikkarten-Teil (13 MB) - Installieren ergänzt ihn.");
            Add("voice.gpu", "Use the graphics card (much faster; falls back to the CPU by itself)", "Grafikkarte nutzen (deutlich schneller; fällt von selbst auf die CPU zurück)");
            Add("voice.gpu.tip", "whisper.cpp with Vulkan: works with the drivers of NVIDIA, AMD and Intel, no CUDA needed. Without a Vulkan graphics card the CPU runs. The status line shows where it ran (GPU / CPU).",
                                 "whisper.cpp mit Vulkan: läuft mit den Treibern von NVIDIA, AMD und Intel, kein CUDA nötig. Ohne Vulkan-Grafikkarte rechnet die CPU. Die Statuszeile zeigt, wo es lief (GPU / CPU).");
            Add("voice.keep", "Keep the model in memory for", "Modell im Speicher halten für");
            Add("voice.keep.minutes", "minutes after a dictation (0 = free it at once)", "Minuten nach einem Diktat (0 = sofort freigeben)");
            Add("voice.keep.tip", "While it is loaded the next dictation starts at once; it holds RAM and, on the graphics card, video memory (large-v3-turbo about 1 GB) - but no computing load. 0: freed right after each dictation, the next one loads it again (1 to 3 s). Up to 240 minutes; default 10.",
                                  "Solange es geladen ist, startet das nächste Diktat sofort; es belegt RAM und auf der Grafikkarte Grafikspeicher (large-v3-turbo etwa 1 GB) - aber keine Rechenlast. 0: nach jedem Diktat sofort freigegeben, das nächste lädt es neu (1 bis 3 s). Bis 240 Minuten; Standard 10.");
            Add("voice.runtime.installing", "Installing the speech recognition ({0} MB) …", "Installiere die Spracherkennung ({0} MB) …");
            Add("voice.remove.ask", "Remove the speech recognition and all downloaded models ({0} MB) from this PC?\n\nVoice input is switched off; switching it on installs them again.",
                                    "Spracherkennung und alle heruntergeladenen Modelle ({0} MB) von diesem PC entfernen?\n\nDie Spracheingabe wird ausgeschaltet; beim Einschalten wird alles wieder installiert.");
            Add("voice.uninstall", "Uninstall …", "Deinstallieren …");
            Add("voice.uninstall.tip", "Removes the speech recognition (whisper.cpp) and all downloaded models from this PC and switches voice input off",
                                       "Entfernt die Spracherkennung (whisper.cpp) und alle heruntergeladenen Modelle von diesem PC und schaltet die Spracheingabe aus");
            Add("voice.removed", "Removed.", "Entfernt.");
            Add("voice.policy.off", "Switched off by your {0} (voice.json).", "Von deiner Ebene {0} ausgeschaltet (voice.json).");
            Add("voice.policy.on", "Switched on by your {0} (voice.json).", "Von deiner Ebene {0} eingeschaltet (voice.json).");
            Add("voice.policy.noapi", "not allowed by your {0} (voice.json)", "von deiner Ebene {0} nicht erlaubt (voice.json)");
            Add("voice.status.noruntime", "The speech recognition is not installed yet - install it in the voice input settings.",
                                          "Die Spracherkennung ist noch nicht installiert - installiere sie in den Einstellungen der Spracheingabe.");
            Add("voice.model.fallback", "\"{0}\" is not on this PC - the dictation uses \"{1}\".", "„{0}“ ist nicht auf diesem PC - das Diktat nutzt „{1}“.");
            Add("voice.model.installed", "on this PC", "auf diesem PC");
            Add("voice.model.nofile", "The file does not exist.", "Die Datei gibt es nicht.");
            Add("voice.model.downloading", "Downloading {0} MB …", "Lade {0} MB herunter …");
            Add("voice.model.ready", "Installed and checked.", "Installiert und geprüft.");
            Add("voice.model.failed", "Failed: {0}", "Fehlgeschlagen: {0}");
            Add("voice.model.cancelled", "Cancelled.", "Abgebrochen.");
            Add("voice.model.hint", "Speech recognition (nuget.org) and model (whisper.cpp model repository) are downloaded once, through the TcAgent proxy, and checked. Without internet: \"Install from folder\" takes the same files from a folder or company share.",
                                    "Spracherkennung (nuget.org) und Modell (Modell-Repository von whisper.cpp) werden einmal über den TcAgent-Proxy geladen und geprüft. Ohne Internet: \"Aus Ordner installieren\" nimmt dieselben Dateien aus einem Ordner oder Firmenlaufwerk.");
            Add("voice.model.folder", "Open the folder", "Ordner öffnen");
            Add("voice.api.url", "Address", "Adresse");
            Add("voice.api.model", "Model name", "Modellname");
            Add("voice.api.keyvar", "Key variable", "Schlüssel-Variable");
            Add("voice.api.leaves", "This address is not on this PC: the audio of each dictation goes there over the network or the internet - not for confidential projects unless you trust the service.",
                "Diese Adresse ist nicht auf diesem PC: Das Audio jedes Diktats geht über das Netzwerk oder das Internet dorthin - nicht für vertrauliche Projekte, außer du vertraust dem Dienst.");
            Add("voice.api.leaves.any", "The audio of each dictation goes to this service - over the internet, unless it runs on this PC (e.g. http://127.0.0.1) or in your own network.",
                "Das Audio jedes Diktats geht an diesen Dienst - über das Internet, außer er läuft auf diesem PC (z. B. http://127.0.0.1) oder im eigenen Netzwerk.");
            Add("voice.api.hint", "E.g. a local whisper.cpp whisper-server http://127.0.0.1:8080 (started with --inference-path /v1/audio/transcriptions), Speaches or LocalAI. Key variable: only the NAME of a Windows environment variable that holds the key - TcAgent never stores the key. The proxy settings of TcAgent apply.",
                                  "Z. B. ein lokaler whisper.cpp-whisper-server http://127.0.0.1:8080 (gestartet mit --inference-path /v1/audio/transcriptions), Speaches oder LocalAI. Schlüssel-Variable: nur der NAME einer Windows-Umgebungsvariablen mit dem Schlüssel - TcAgent speichert den Schlüssel nie. Es gelten die Proxy-Einstellungen von TcAgent.");
            Add("voice.more.heading", "Language and microphone", "Sprache und Mikrofon");
            Add("voice.language", "Language", "Sprache");
            Add("voice.language.answer", "Like the answer language ({0})", "Wie die Antwortsprache ({0})");
            Add("voice.language.auto", "Detect automatically", "Automatisch erkennen");
            Add("voice.mic", "Microphone", "Mikrofon");
            Add("voice.mic.default", "Windows default", "Windows-Standard");
            Add("voice.mic.gone", "Device {0} (not connected)", "Gerät {0} (nicht angeschlossen)");
            Add("voice.status.mic", "Microphone for voice input: {0}", "Mikrofon für die Spracheingabe: {0}");
            Add("voice.silence.check", "Stop the recording after", "Aufnahme beenden nach");
            Add("voice.silence.seconds", "seconds without speech", "Sekunden ohne Sprache");
            Add("voice.silence.tip", "Optional: the dictation ends by itself when you have said nothing for that long (1 to 60 seconds). Without it, a click or releasing the button stops.",
                                     "Optional: Das Diktat endet von selbst, wenn du so lange nichts gesagt hast (1 bis 60 Sekunden). Ohne das stoppt ein Klick oder das Loslassen des Knopfs.");
            Add("voice.status.nothingheard", "Nothing heard for {0} s - the recording was stopped.", "{0} s lang nichts gehört - die Aufnahme wurde beendet.");
            Add("voice.autosend", "Send right after the dictation (otherwise the text waits in the input box)", "Direkt nach dem Diktat senden (sonst wartet der Text im Eingabefeld)");
            Add("voice.vocabulary", "Help the recognition with the names of the open project (POUs, DUTs, GVLs) and PLC terms", "Die Erkennung mit den Namen des offenen Projekts (POUs, DUTs, GVLs) und SPS-Begriffen unterstützen");
            Add("voice.keys", "Microphone button: click to start and stop, or hold while you talk; Esc cancels. Keyboard: Ctrl+Shift+Alt+M (command Tools.TcAgentDictation - change it under Tools > Options > Environment > Keyboard).",
                              "Mikrofon-Knopf: klicken zum Starten und Stoppen, oder gedrückt halten, solange du sprichst; Esc bricht ab. Tastatur: Strg+Umschalt+Alt+M (Befehl Tools.TcAgentDictation - änderbar unter Extras > Optionen > Umgebung > Tastatur).");
            Add("voice.test.heading", "Test", "Test");
            Add("voice.test.button", "Record 5 s and recognise", "5 s aufnehmen und erkennen");
            Add("voice.test.speak", "Speak now … {0} s", "Sprich jetzt … {0} s");
            Add("voice.test.result", "“{0}” - recognised in {1} s", "„{0}“ - erkannt in {1} s");
            Add("voice.test.nothing", "Nothing recognised ({0} s) - is the right microphone chosen and the level moving?", "Nichts erkannt ({0} s) - ist das richtige Mikrofon gewählt und bewegt sich der Pegel?");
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
