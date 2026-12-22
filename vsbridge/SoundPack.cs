// TcAgent Chat - the sound pack (sounds\sounds.json) and its rules, without any playback: which file an event or quip
// plays, in which language, and the sound mode. Playback is in ChatSounds.cs. Linked into the unit tests.
//
// Layout of a sound pack (next to TcAgentBridge.dll):
//   sounds\sounds.json         { "chime": "chime.wav", "fallbackLanguage": "en", "events": { key: { file, text, texts: { "de": ... } } },
//                                "characters": { key: { label, labels: { "de": ... }, texts: { notice: { text, texts: { "de": ... } } } } },
//                                "quips": { key: { file, text, texts: { "de": ... } } },
//                                "hoverQuips": { character: [ { text, texts: { "de": ... }, file } ] } }   (text = English)
//   sounds\chime.wav           played before every voice file
//   sounds\<language>\<character>\question.wav | confirmation.wav | done.wav
//                              the three notices in the voice of a character ("normal", "serious", "funny", "sarcastic"),
//                              one folder per neutral language ("en", "de", ...)
//   sounds\effects\*.wav      effects, language independent ("effects": { "typing": { "file": "effects/work-typing.wav" } });
//                              the typing sound while the agent works (#533)
//   sounds\<language>\quip-*.wav  quips (a listen-only teaser in the Sound settings; the agent says them with the agent
//                              character later, #520)
// Resolution of a notice: <lang>\<character>\<file> -> <fallback>\<character>\<file> -> en\<character>\<file>
//                         -> <lang>\normal\<file> -> <fallback>\normal\<file> -> en\normal\<file>
//                         (fallback = "fallbackLanguage", normally en)
// Quips are character independent for now: <lang>\<file> -> <fallback>\<file> -> en\<file>.
// Hover quips (#600, the mouse keeps coming back to the figure) have a list per character; "file" is optional, found like a quip.
//
// The voice character (chat-backends.json "voiceCharacter", else "defaultCharacter" of sounds.json, else normal) is the
// first step of the agent character (internal ticket #520); its presets may later map onto these characters. "custom" picks
// the character per notice ("voiceCustom"); "random" picks one of the real characters of the pack for every notice (#531).
// SoundCooldown: the pause between equal notices ("soundCooldownSeconds").
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace TcAgentBridge
{
    /// <summary>When the chat plays a notice: never, only when the IDE is not in focus, or on every card.</summary>
    internal enum SoundMode { Off, Unfocused, Always }

    /// <summary>One sound of the pack: the voice file and what it says (English; other languages in Texts).</summary>
    internal sealed class SoundEntry
    {
        public string File, Text;
        /// <summary>What the figure leaves in the conversation after a hover quip (sounds.json "chat", optional, #635).</summary>
        public string Chat;
        /// <summary>What it says in other languages (sounds.json "texts": { "de": "..." }), neutral language -> text.</summary>
        public readonly Dictionary<string, string> Texts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The text in a language, else the English "text".</summary>
        public string TextIn(string language) =>
            !string.IsNullOrEmpty(language) && Texts.TryGetValue(language, out var t) && !string.IsNullOrWhiteSpace(t) ? t : Text;
    }

    /// <summary>A voice character of the pack (sounds.json "characters"): its label and what it says per notice.
    /// First step of the agent character (#520).</summary>
    internal sealed class SoundCharacter
    {
        public string Key, Label;
        /// <summary>The label in other languages (sounds.json "labels": { "de": "Seriös" }), neutral language -> label.</summary>
        public readonly Dictionary<string, string> Labels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>What it says per notice, in English.</summary>
        public readonly Dictionary<string, string> Texts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>What it says per notice in other languages ("question": { "text": ..., "texts": { "de": ... } }): notice -> language -> text.</summary>
        public readonly Dictionary<string, Dictionary<string, string>> Translations = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The pause between equal notices: after a notice of one kind (question, confirmation, done) the same kind stays
    /// silent until the pause has passed since its last sound. The cards still appear; only the sound is left out.
    /// The clock is injected for the tests.</summary>
    internal sealed class SoundCooldown
    {
        readonly Func<DateTime> now;
        readonly Dictionary<string, DateTime> last = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        readonly object gate = new object();

        public SoundCooldown(Func<DateTime> clock = null) { now = clock ?? (() => DateTime.UtcNow); }

        /// <summary>Whether a notice of this kind may sound now; remaining = how long it still has to wait (zero if it may).</summary>
        public bool Allowed(string ev, TimeSpan pause, out TimeSpan remaining)
        {
            remaining = TimeSpan.Zero;
            if (pause <= TimeSpan.Zero) return true;
            lock (gate)
            {
                if (!last.TryGetValue(ev ?? "", out var t)) return true;
                var wait = t + pause - now();
                if (wait <= TimeSpan.Zero) return true;
                remaining = wait;
                return false;
            }
        }

        /// <summary>A notice of this kind has sounded now.</summary>
        public void Played(string ev) { lock (gate) last[ev ?? ""] = now(); }

        public void Reset() { lock (gate) last.Clear(); }
    }

    /// <summary>The typing sound while the agent works (chat-backends.json "workSound", "workSoundIntervalSeconds"), driven by
    /// the agent's tool calls (#581), one interval x for two rules:
    ///   spacing     a tool call starts: typing, if at least x has passed since the last typing of this timer;
    ///   long calls  a tool call still runs after x: typing again, and every x while it keeps running.
    /// x = 0: typing on every tool call, no spacing and no long-call repeat. No typing while a card or a manual step waits for
    /// the user (the running calls count again from the answer, so a tc_ask_user that waited does not type at once), none
    /// outside a turn. A typing that cannot play (another sound plays, the mode forbids it) counts as done all the same.
    /// The clock is injected for the tests.</summary>
    internal sealed class WorkSoundTimer
    {
        readonly Func<DateTime> now;
        readonly object gate = new object();
        readonly HashSet<object> turns = new HashSet<object>();
        readonly Dictionary<(object Chat, string Id), DateTime> calls = new Dictionary<(object, string), DateTime>();   // running tool calls -> start
        int waits;
        DateTime? lastTyping;   // the last typing (played or left out) of the running turns, also of a long call
        DateTime? lastCallTyping;   // the last typing at a call start: calls are spaced by this one only, so a long call in
                                    // between (a wait, a sleep) does not swallow the typing of the next call
        DateTime resumed;       // the last answer of the user: long calls count from here

        public WorkSoundTimer(Func<DateTime> clock = null) { now = clock ?? (() => DateTime.UtcNow); }

        /// <summary>Whether an agent turn runs now (of any chat).</summary>
        public bool Working { get { lock (gate) return turns.Count > 0; } }

        /// <summary>Whether the agent waits for the user now.</summary>
        public bool Waiting { get { lock (gate) return waits > 0; } }

        /// <summary>The number of tool calls that run now.</summary>
        public int RunningCalls { get { lock (gate) return calls.Count; } }

        /// <summary>A turn of this chat has started (true if it is the first running turn).</summary>
        public bool TurnStarted(object chat)
        {
            lock (gate)
            {
                if (turns.Count == 0) { lastTyping = null; lastCallTyping = null; calls.Clear(); resumed = now(); }
                return turns.Add(chat ?? this) && turns.Count == 1;
            }
        }

        /// <summary>A turn of this chat has ended (also twice: harmless); true if no turn runs any more. Its calls are over.</summary>
        public bool TurnEnded(object chat)
        {
            lock (gate)
            {
                var c = chat ?? this;
                turns.Remove(c);
                foreach (var k in calls.Keys.Where(k => Equals(k.Chat, c)).ToList()) calls.Remove(k);
                if (turns.Count == 0) calls.Clear();
                return turns.Count == 0;
            }
        }

        /// <summary>The agent waits for the user (a card, a manual step) - no typing until EndWait.</summary>
        public void BeginWait() { lock (gate) waits++; }

        /// <summary>The user has answered: running calls count from now (an extra call is harmless).</summary>
        public void EndWait()
        {
            lock (gate)
            {
                if (waits == 0) return;
                if (--waits == 0) resumed = now();
            }
        }

        /// <summary>A tool call of this chat starts: true if the typing sound is due now (spacing rule: one interval after
        /// the last typing at a call start; the typing of a long call does not count). A due typing counts as done (played
        /// or left out).</summary>
        public bool ToolStarted(object chat, string id, TimeSpan interval)
        {
            lock (gate)
            {
                var t = now();
                calls[(chat ?? this, id ?? "")] = t;
                if (turns.Count == 0 || waits > 0) return false;
                if (interval > TimeSpan.Zero && lastCallTyping is DateTime last && t - last < interval) return false;
                lastTyping = lastCallTyping = t;
                return true;
            }
        }

        /// <summary>A tool call of this chat has ended (also an unknown one: harmless).</summary>
        public void ToolEnded(object chat, string id) { lock (gate) calls.Remove((chat ?? this, id ?? "")); }

        /// <summary>The name-free check of the clock (every second while a turn runs): true if a tool call has run for at least
        /// one interval (counted from its start or the last answer) and the last typing is one interval ago (long-call rule).
        /// A due typing counts as done - call it once per check.</summary>
        public bool Due(TimeSpan interval)
        {
            lock (gate)
            {
                if (turns.Count == 0 || waits > 0 || interval <= TimeSpan.Zero || calls.Count == 0) return false;
                var t = now();
                var oldest = calls.Values.Min();
                if (oldest < resumed) oldest = resumed;
                if (t - oldest < interval) return false;
                if (lastTyping is DateTime last && t - last < interval) return false;
                lastTyping = t;
                return true;
            }
        }
    }

    /// <summary>The mouse keeps coming back to the figure of the agent (#600): true on the 3rd tooltip within 10 s, then
    /// nothing for the pause ("hoverQuipPauseSeconds"). The clock is injected for the tests.</summary>
    internal sealed class HoverQuipTrigger
    {
        public const int Times = 3;
        public static readonly TimeSpan Window = TimeSpan.FromSeconds(10);
        readonly Func<DateTime> now;
        readonly Queue<DateTime> opened = new Queue<DateTime>();
        DateTime? last;

        public HoverQuipTrigger(Func<DateTime> clock = null) { now = clock ?? (() => DateTime.UtcNow); }

        /// <summary>A tooltip of the figure opens; true if a quip is due now. pause: since the last quip (zero: none).</summary>
        public bool Opened(TimeSpan pause)
        {
            var t = now();
            if (last is DateTime l && t - l < pause) return false;
            opened.Enqueue(t);
            while (t - opened.Peek() > Window) opened.Dequeue();
            if (opened.Count < Times) return false;
            opened.Clear();
            last = t;
            return true;
        }
    }

    internal sealed class SoundPack
    {
        public const string DefaultLanguage = "en";
        public const string DefaultCharacterKey = "normal";

        public string Chime;
        public string FallbackLanguage = DefaultLanguage;
        public string DefaultCharacter = DefaultCharacterKey;
        public readonly Dictionary<string, SoundEntry> Events = new Dictionary<string, SoundEntry>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, SoundEntry> Quips = new Dictionary<string, SoundEntry>(StringComparer.OrdinalIgnoreCase);
        /// <summary>What the agent says when the mouse keeps coming back to its figure (sounds.json "hoverQuips"): per character.</summary>
        public readonly Dictionary<string, List<SoundEntry>> HoverQuips = new Dictionary<string, List<SoundEntry>>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Language independent effects (sounds.json "effects"): the file is a path inside the pack ("effects/x.wav").</summary>
        public readonly Dictionary<string, SoundEntry> Effects = new Dictionary<string, SoundEntry>(StringComparer.OrdinalIgnoreCase);
        /// <summary>The key of the typing sound in "effects".</summary>
        public const string TypingEffect = "typing";
        /// <summary>The characters in the order of sounds.json (the order of the menu).</summary>
        public readonly List<SoundCharacter> Characters = new List<SoundCharacter>();

        // ------------------------------------------------------------------ voice character (chat-backends.json "voiceCharacter")
        /// <summary>The character of the setting if the pack knows it (case ignored), else the default character of the pack,
        /// else "normal". A pack without "characters" takes any safe name, so a folder alone is enough.</summary>
        public string CharacterOf(string setting)
        {
            var s = (setting ?? "").Trim().ToLowerInvariant();
            if (s == CustomCharacterKey || s == RandomCharacterKey) return s;
            return Known(s) ?? PackDefault;
        }

        // a character of the pack (or any safe folder name if the pack lists none); null otherwise - never "custom" or "random"
        string Known(string key)
        {
            var s = (key ?? "").Trim().ToLowerInvariant();
            return s.Length > 0 && !Reserved(s) && SafeName(s) && (Characters.Count == 0 || Find(s) != null) ? s : null;
        }

        string PackDefault
        {
            get
            {
                var d = (DefaultCharacter ?? "").Trim().ToLowerInvariant();
                return d.Length > 0 && !Reserved(d) && SafeName(d) ? d : DefaultCharacterKey;
            }
        }

        // ------------------------------------------------------------------ the profile "Custom" (chat-backends.json "voiceCustom")
        /// <summary>The choice "Custom": the user picks the character per notice ("voiceCustom": { "question": "funny", ... }).</summary>
        public const string CustomCharacterKey = "custom";

        // ------------------------------------------------------------------ the choice "Random" (#531)
        /// <summary>The choice "Random": every notice in the voice of a character picked at random from the real characters
        /// of the pack (never "custom" or "random"); each pick resolves its file through the usual fallback chain.</summary>
        public const string RandomCharacterKey = "random";

        // the keys of the choices that are not characters of their own
        static bool Reserved(string key) => key == CustomCharacterKey || key == RandomCharacterKey;

        static readonly Random random = new Random();

        /// <summary>The characters "Random" picks from: the characters of the pack (in their order), else its default.</summary>
        public List<string> RandomChoices()
        {
            var list = Characters.Select(c => c.Key).Where(k => !Reserved(k) && SafeName(k)).ToList();
            if (list.Count == 0) list.Add(PackDefault);
            return list;
        }

        // a shuffle bag: every character once per round in a random order; a new round never starts with the last one
        readonly List<string> bag = new List<string>();
        string lastRandom;

        /// <summary>The next character of "Random": a shuffle bag over RandomChoices - each character once per round, the
        /// round shuffled anew when it is empty, and its first one never the last one played, so the same character never
        /// speaks twice in a row (with at least two characters). next(n) gives a number from 0 to n-1 (injected for the tests).</summary>
        public string PickRandom(Func<int, int> next = null) { lock (bag) return Draw(bag, RandomChoices(), ref lastRandom, next); }

        // the next one of a shuffle bag (the caller locks it)
        static string Draw(List<string> bag, List<string> choices, ref string last, Func<int, int> next)
        {
            int Next(int n)
            {
                if (next != null) return Math.Max(0, Math.Min(n - 1, next(n)));
                lock (random) return random.Next(n);
            }
            bag.RemoveAll(c => !choices.Contains(c));       // the pack changed: only its characters
            if (bag.Count == 0)
            {
                bag.AddRange(choices);
                for (var i = bag.Count - 1; i > 0; i--) { var j = Next(i + 1); var t = bag[i]; bag[i] = bag[j]; bag[j] = t; }
                if (bag.Count > 1 && bag[0] == last) { var j = 1 + Next(bag.Count - 1); var t = bag[0]; bag[0] = bag[j]; bag[j] = t; }
            }
            var pick = bag[0];
            bag.RemoveAt(0);
            last = pick;
            return pick;
        }

        // the hover quips of "Random" have a bag of their own: the notices in between do not break their round
        readonly List<string> hoverBag = new List<string>();
        string lastHover;

        /// <summary>A hover quip of the character of the setting, at random but not the last one again (lastText, English);
        /// "random" takes all characters, every quip once per round (a shuffle bag like PickRandom), "custom" and a character without quips from "normal". Null if there is none.</summary>
        public SoundEntry PickHoverQuip(string setting, string lastText, Func<int, int> next = null)
        {
            var c = CharacterOf(setting);
            List<SoundEntry> list;
            if (c == RandomCharacterKey)
            {
                list = HoverQuips.Values.SelectMany(x => x).ToList();
                if (list.Count == 0) return null;
                lock (hoverBag)
                {
                    lastHover = lastHover ?? lastText;
                    var text = Draw(hoverBag, list.Select(q => q.Text).Distinct().ToList(), ref lastHover, next);
                    return list.First(q => q.Text == text);
                }
            }
            if (!HoverQuips.TryGetValue(c, out list) && !HoverQuips.TryGetValue(DefaultCharacterKey, out list)) return null;
            var fresh = list.Where(q => q.Text != lastText).ToList();
            if (fresh.Count == 0) fresh = list;
            if (fresh.Count == 0) return null;
            if (next != null) return fresh[Math.Max(0, Math.Min(fresh.Count - 1, next(fresh.Count)))];
            lock (random) return fresh[random.Next(fresh.Count)];
        }

        /// <summary>The three notices in the order of the menu and the dialog.</summary>
        public static readonly string[] Notices = { "question", "confirmation", "done" };

        /// <summary>The character that speaks a notice: the setting, or with "custom" the character picked for this notice
        /// (missing or unknown: the default of the pack, normally "normal"); with "random" one picked at random for this call.</summary>
        public string CharacterFor(string ev, string setting, IDictionary<string, string> custom, Func<int, int> next = null)
        {
            var c = CharacterOf(setting);
            if (c == RandomCharacterKey) return PickRandom(next);
            if (c != CustomCharacterKey) return c;
            string picked = null;
            if (custom != null && ev != null)
                foreach (var kv in custom)
                    if (string.Equals(kv.Key, ev, StringComparison.OrdinalIgnoreCase)) { picked = kv.Value; break; }
            return Known(picked) ?? PackDefault;
        }

        /// <summary>Reads "voiceCustom" of chat-backends.json (already deserialized): notice -> character key; anything else is skipped.</summary>
        public static Dictionary<string, string> ParseCustom(object value)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (value is IDictionary<string, object> js)
                foreach (var kv in js)
                    if (Notices.Contains(kv.Key, StringComparer.OrdinalIgnoreCase) && kv.Value is string s && !string.IsNullOrWhiteSpace(s))
                        d[kv.Key.ToLowerInvariant()] = s.Trim().ToLowerInvariant();
            return d;
        }

        // ------------------------------------------------------------------ the typing sound (chat-backends.json "workSound", "workSoundIntervalSeconds")
        /// <summary>The default interval of the typing sound in seconds (#581).</summary>
        public const int DefaultWorkIntervalSeconds = 10;
        /// <summary>The largest interval: 60 minutes.</summary>
        public const int MaxWorkIntervalSeconds = 3600;

        /// <summary>The interval in seconds: "workSoundIntervalSeconds" (a whole number 0..3600, also as text); without it the
        /// old "workSoundIntervalMinutes" (1, 2, 3, 5, 10 before #581) times 60; anything else: 10 s.</summary>
        public static int ParseWorkIntervalSeconds(object seconds, object legacyMinutes = null)
        {
            if (Number(seconds) is double s) return s >= 0 && s <= MaxWorkIntervalSeconds && s == Math.Floor(s) ? (int)s : DefaultWorkIntervalSeconds;
            if (Number(legacyMinutes) is double m && m > 0 && m == Math.Floor(m)) return (int)Math.Min(MaxWorkIntervalSeconds, m * 60);
            return DefaultWorkIntervalSeconds;
        }

        /// <summary>The interval as the settings show it: whole minutes (60 s and more) as minutes, else seconds.</summary>
        public static (int Value, bool Minutes) WorkIntervalDisplay(int seconds) =>
            seconds >= 60 && seconds % 60 == 0 ? (seconds / 60, true) : (seconds, false);

        /// <summary>The input of the settings (a whole number and the unit) in seconds; null if it is not 0..60 min.</summary>
        public static int? WorkIntervalInput(string text, bool minutes)
        {
            if (!int.TryParse((text ?? "").Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var v)) return null;
            var s = minutes ? (long)v * 60 : v;
            return s >= 0 && s <= MaxWorkIntervalSeconds ? (int)s : (int?)null;
        }

        static double? Number(object value)
        {
            switch (value)
            {
                case int i: return i;
                case long l: return l;
                case decimal m: return (double)m;
                case double d: return d;
                case string s when double.TryParse(s.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var p): return p;
                default: return null;
            }
        }

        /// <summary>"workSound": true (also "true", "on") switches the typing sound on; anything else (and missing) is off.</summary>
        public static bool ParseWorkSound(object value) =>
            value is bool b ? b : value is string s && (s.Trim().Equals("true", StringComparison.OrdinalIgnoreCase) || s.Trim().Equals("on", StringComparison.OrdinalIgnoreCase));

        /// <summary>The file of an effect inside the pack ("effects/work-typing.wav"); null if the entry has none, leaves the
        /// pack or the file is missing.</summary>
        public string EffectPath(string root, string key, Func<string, bool> exists = null)
        {
            if (!Effects.TryGetValue(key ?? "", out var e) || string.IsNullOrWhiteSpace(e.File)) return null;
            var parts = e.File.Replace('\\', '/').Split('/');
            foreach (var part in parts) if (part.Length == 0 || !SafeName(part)) return null;
            var p = Path.Combine(new[] { root }.Concat(parts).ToArray());
            return (exists ?? System.IO.File.Exists)(p) ? p : null;
        }

        // ------------------------------------------------------------------ pause between hover quips (chat-backends.json "hoverQuipPauseSeconds", #600)
        public const int DefaultHoverPauseSeconds = 30;
        public const int MaxHoverPauseSeconds = 3600;

        /// <summary>The pause in seconds: a whole number (also as text) from 0 (no pause) to 3600; missing or invalid: 30.</summary>
        public static int ParseHoverPause(object value) =>
            Number(value) is double s && s >= 0 && s <= MaxHoverPauseSeconds && s == Math.Floor(s) ? (int)s : DefaultHoverPauseSeconds;

        // ------------------------------------------------------------------ pause between equal notices (chat-backends.json "soundCooldownSeconds")
        public const int DefaultCooldownSeconds = 10;
        public const int MaxCooldownSeconds = 3600;

        /// <summary>The pause in seconds: a number (also as text) from 0 (no pause) to 3600; missing or invalid: 10.</summary>
        public static int ParseCooldown(object value)
        {
            double v;
            switch (value)
            {
                case null: return DefaultCooldownSeconds;
                case int i: v = i; break;
                case long l: v = l; break;
                case decimal m: v = (double)m; break;
                case double d: v = d; break;
                case string s when double.TryParse(s.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var p): v = p; break;
                default: return DefaultCooldownSeconds;
            }
            if (double.IsNaN(v) || v < 0) return DefaultCooldownSeconds;
            return (int)Math.Min(MaxCooldownSeconds, Math.Round(v));
        }

        public SoundCharacter Find(string key) => Characters.Find(c => string.Equals(c.Key, key, StringComparison.OrdinalIgnoreCase));

        /// <summary>The label of a character for the menu and tooltips ("Funny"; with a language its label there, "Lustig");
        /// the key with a capital if the pack has none.</summary>
        public string LabelOf(string key, string language = null)
        {
            var c = Find(key ?? "");
            if (c != null)
                foreach (var lang in TextLanguages(language))
                    if (c.Labels.TryGetValue(lang, out var ll) && !string.IsNullOrWhiteSpace(ll)) return ll;
            var l = c?.Label;
            if (!string.IsNullOrWhiteSpace(l)) return l;
            return string.IsNullOrEmpty(key) ? "" : char.ToUpperInvariant(key[0]) + key.Substring(1);
        }

        /// <summary>What a notice says in the voice of the character (the dialog, tooltips, log) in a language: the text of
        /// the character in that language, the fallback language of the pack, then English; the text of the event the same way
        /// if the character has none. The language is the voice language (LanguageOf), so the line matches what is heard.</summary>
        public string TextOf(string ev, string character, string language = null)
        {
            var c = Find(character ?? "");
            if (c != null && c.Translations.TryGetValue(ev ?? "", out var tr))
                foreach (var lang in TextLanguages(language))
                    if (tr.TryGetValue(lang, out var lt) && !string.IsNullOrWhiteSpace(lt)) return lt;
            if (c != null && c.Texts.TryGetValue(ev ?? "", out var t) && !string.IsNullOrWhiteSpace(t)) return t;
            if (!Events.TryGetValue(ev ?? "", out var e)) return null;
            foreach (var lang in TextLanguages(language))
                if (e.Texts.TryGetValue(lang, out var et) && !string.IsNullOrWhiteSpace(et)) return et;
            return e.Text;
        }

        // the languages a text is looked up in before the English one: the language, then the fallback of the pack (none for
        // English: English is the plain "text")
        IEnumerable<string> TextLanguages(string language)
        {
            var a = Neutral(language);
            if (a == DefaultLanguage) yield break;
            if (a != null) yield return a;
            var b = Neutral(FallbackLanguage);
            if (b != null && b != DefaultLanguage && b != a) yield return b;
        }

        // ------------------------------------------------------------------ sound mode (chat-backends.json "soundMode")
        public static SoundMode ParseMode(string value)
        {
            switch ((value ?? "").Trim().ToLowerInvariant())
            {
                case "off": return SoundMode.Off;
                case "always": return SoundMode.Always;
                default: return SoundMode.Unfocused;       // missing or unknown: the default
            }
        }

        public static string ModeName(SoundMode mode) => mode == SoundMode.Off ? "off" : mode == SoundMode.Always ? "always" : "unfocused";

        /// <summary>The mode after a click on the speaker icon: off, unfocused, always, off ...</summary>
        public static SoundMode Next(SoundMode mode) => mode == SoundMode.Off ? SoundMode.Unfocused : mode == SoundMode.Unfocused ? SoundMode.Always : SoundMode.Off;

        /// <summary>Whether a notice for the user plays: off never, always always, unfocused only if the IDE is not in front.</summary>
        public static bool ShouldPlay(SoundMode mode, bool ideFocused) => mode == SoundMode.Always || mode == SoundMode.Unfocused && !ideFocused;

        // ------------------------------------------------------------------ taskbar flash (chat-backends.json "flashMode", #417)
        /// <summary>"flashMode": "off" (also false) switches the taskbar flash off; anything else (and missing) is the default
        /// "unfocused" - flash while the IDE is not in front.</summary>
        public static bool ParseFlash(object value)
        {
            if (value is bool b) return b;
            var s = (value as string ?? "").Trim();
            return !(s.Equals("off", StringComparison.OrdinalIgnoreCase) || s.Equals("false", StringComparison.OrdinalIgnoreCase));
        }

        public static string FlashName(bool on) => on ? "unfocused" : "off";

        /// <summary>Whether a waiting card flashes the IDE window and its taskbar button: only when it is on and the IDE is
        /// not in front (independent of the sound mode - the flash is silent).</summary>
        public static bool ShouldFlash(bool flashOn, bool ideFocused) => flashOn && !ideFocused;

        // ------------------------------------------------------------------ language
        /// <summary>The language folder of the voice: the chat's answer language (chat-backends.json "answerLanguage"),
        /// missing or "request" = the display language of Windows; always the neutral language in lower case ("de-DE" -> "de").</summary>
        public static string LanguageOf(string answerLanguage, string windowsLanguage)
        {
            var tag = string.IsNullOrWhiteSpace(answerLanguage) || string.Equals(answerLanguage.Trim(), "request", StringComparison.OrdinalIgnoreCase)
                      ? windowsLanguage : answerLanguage;
            return Neutral(tag) ?? Neutral(windowsLanguage) ?? DefaultLanguage;
        }

        static string Neutral(string tag)
        {
            if (string.IsNullOrWhiteSpace(tag)) return null;
            var first = tag.Trim().Split('-', '_')[0].ToLowerInvariant();
            if (first.Length < 2 || first.Length > 3) return null;
            foreach (var ch in first) if (ch < 'a' || ch > 'z') return null;
            return first;
        }

        // ------------------------------------------------------------------ files
        /// <summary>The voice file. With a character (a notice): its sub-folder in the language, the fallback language and
        /// English, then the same for "normal". Without a character (a quip): the language folder itself, the fallback
        /// language, English. Null if there is none.</summary>
        public string VoicePath(string root, string language, SoundEntry entry, Func<string, bool> exists = null, string character = null)
        {
            exists = exists ?? System.IO.File.Exists;
            foreach (var p in VoiceCandidates(root, language, entry, character))
                if (exists(p)) return p;
            return null;
        }

        /// <summary>The paths VoicePath tries, in this order.</summary>
        public IEnumerable<string> VoiceCandidates(string root, string language, SoundEntry entry, string character = null)
        {
            if (string.IsNullOrEmpty(entry?.File) || !SafeName(entry.File)) yield break;
            var langs = new List<string>();
            foreach (var lang in new[] { language, FallbackLanguage, DefaultLanguage })
                if (!string.IsNullOrEmpty(lang) && SafeName(lang) && !langs.Contains(lang, StringComparer.OrdinalIgnoreCase)) langs.Add(lang);
            if (character == null)
            {
                foreach (var lang in langs) yield return Path.Combine(root, lang, entry.File);
                yield break;
            }
            var chars = new List<string>();
            foreach (var c in new[] { character.Trim().ToLowerInvariant(), DefaultCharacterKey })
                if (!string.IsNullOrEmpty(c) && SafeName(c) && !chars.Contains(c, StringComparer.OrdinalIgnoreCase)) chars.Add(c);
            foreach (var c in chars)
                foreach (var lang in langs) yield return Path.Combine(root, lang, c, entry.File);
        }

        /// <summary>The chime in the root folder of the pack; null if the pack has none.</summary>
        public string ChimePath(string root, Func<string, bool> exists = null)
        {
            if (string.IsNullOrEmpty(Chime) || !SafeName(Chime)) return null;
            var p = Path.Combine(root, Chime);
            return (exists ?? System.IO.File.Exists)(p) ? p : null;
        }

        // a file or folder name of the pack, never a path out of it
        static bool SafeName(string name) => name.IndexOfAny(new[] { '\\', '/', ':' }) < 0 && name != "." && name != "..";

        // ------------------------------------------------------------------ sounds.json
        /// <summary>Reads sounds.json, already deserialized into dictionaries (JavaScriptSerializer in the extension).</summary>
        public static SoundPack FromJson(IDictionary<string, object> js)
        {
            var pack = new SoundPack();
            if (js == null) return pack;
            pack.Chime = Str(js, "chime");
            var fb = Str(js, "fallbackLanguage");
            if (!string.IsNullOrWhiteSpace(fb)) pack.FallbackLanguage = fb.Trim().ToLowerInvariant();
            var dc = Str(js, "defaultCharacter");
            if (!string.IsNullOrWhiteSpace(dc)) pack.DefaultCharacter = dc.Trim().ToLowerInvariant();
            Entries(js, "events", pack.Events);
            Entries(js, "quips", pack.Quips);
            Entries(js, "effects", pack.Effects);
            CharacterEntries(js, pack.Characters);
            HoverEntries(js, pack.HoverQuips);
            return pack;
        }

        // "hoverQuips": { "funny": [ { "text": "English", "texts": { "de": "Deutsch" }, "file": "optional.wav" } ], ... }
        static void HoverEntries(IDictionary<string, object> js, Dictionary<string, List<SoundEntry>> into)
        {
            if (!js.TryGetValue("hoverQuips", out var o) || !(o is IDictionary<string, object> d)) return;
            foreach (var kv in d)
            {
                if (Reserved((kv.Key ?? "").Trim().ToLowerInvariant()) || kv.Value is string || !(kv.Value is System.Collections.IEnumerable items)) continue;
                var list = new List<SoundEntry>();
                foreach (var v in items.OfType<IDictionary<string, object>>())
                {
                    var e = new SoundEntry { File = Str(v, "file"), Text = Str(v, "text"), Chat = Str(v, "chat") };
                    if (string.IsNullOrWhiteSpace(e.Text)) continue;
                    ReadTexts(v, e);
                    list.Add(e);
                }
                if (list.Count > 0) into[kv.Key.Trim()] = list;
            }
        }

        static void ReadTexts(IDictionary<string, object> v, SoundEntry e)
        {
            if (!v.TryGetValue("texts", out var to) || !(to is IDictionary<string, object> texts)) return;
            foreach (var t in texts)
                if (t.Value is string ts && Neutral(t.Key) is string lang) e.Texts[lang] = ts;
        }

        // "characters": { "funny": { "label": "Funny", "texts": { "question": "...", ... } }, ... }  or short  "funny": "Funny"
        static void CharacterEntries(IDictionary<string, object> js, List<SoundCharacter> into)
        {
            if (!js.TryGetValue("characters", out var o) || !(o is IDictionary<string, object> d)) return;
            foreach (var kv in d)
            {
                var key = (kv.Key ?? "").Trim().ToLowerInvariant();
                if (key.Length == 0 || !SafeName(key) || Reserved(key) || into.Exists(c => c.Key == key)) continue;
                var c = new SoundCharacter { Key = key };
                if (kv.Value is IDictionary<string, object> v)
                {
                    c.Label = Str(v, "label");
                    if (v.TryGetValue("labels", out var lo) && lo is IDictionary<string, object> labels)
                        foreach (var l in labels) if (l.Value is string ls && Neutral(l.Key) is string lang) c.Labels[lang] = ls;
                    // "question": "English"  or  "question": { "text": "English", "texts": { "de": "Deutsch" } }
                    if (v.TryGetValue("texts", out var to) && to is IDictionary<string, object> texts)
                        foreach (var t in texts)
                        {
                            if (t.Value is string s) { c.Texts[t.Key] = s; continue; }
                            if (!(t.Value is IDictionary<string, object> tv)) continue;
                            if (Str(tv, "text") is string en) c.Texts[t.Key] = en;
                            if (tv.TryGetValue("texts", out var tro) && tro is IDictionary<string, object> tr)
                                foreach (var x in tr)
                                    if (x.Value is string xs && Neutral(x.Key) is string xl)
                                    {
                                        if (!c.Translations.TryGetValue(t.Key, out var per)) c.Translations[t.Key] = per = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                                        per[xl] = xs;
                                    }
                        }
                }
                else if (kv.Value is string label) c.Label = label;
                into.Add(c);
            }
        }

        static void Entries(IDictionary<string, object> js, string key, Dictionary<string, SoundEntry> into)
        {
            if (!js.TryGetValue(key, out var o) || !(o is IDictionary<string, object> d)) return;
            foreach (var kv in d)
            {
                // "question": { "file": "question.wav", "text": "...", "texts": { "de": "..." } }  or short  "question": "question.wav"
                var e = kv.Value is IDictionary<string, object> v ? new SoundEntry { File = Str(v, "file"), Text = Str(v, "text") }
                      : kv.Value is string s ? new SoundEntry { File = s } : null;
                if (e != null && kv.Value is IDictionary<string, object> vt) ReadTexts(vt, e);
                if (e != null && !string.IsNullOrWhiteSpace(e.File)) into[kv.Key] = e;
            }
        }

        static string Str(IDictionary<string, object> d, string k) => d.TryGetValue(k, out var v) ? v as string : null;
    }
}
