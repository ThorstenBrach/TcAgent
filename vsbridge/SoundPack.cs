// TcAgent Chat - the sound pack (sounds\sounds.json) and its rules, without any playback: which file an event or quip
// plays, in which language, and the sound mode. Playback is in ChatSounds.cs. Linked into the unit tests.
//
// Layout of a sound pack (next to TcAgentBridge.dll):
//   sounds\sounds.json         { "chime": "chime.wav", "fallbackLanguage": "en", "events": { key: { file, text } }, "quips": { ... } }
//   sounds\chime.wav           played before every voice file
//   sounds\<language>\*.wav    the voice files, one folder per neutral language ("en", "de", ...)
// A missing language folder or file falls back to the fallback language (English).
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.IO;

namespace TcAgentBridge
{
    /// <summary>When the chat plays a notice: never, only when the IDE is not in focus, or on every card.</summary>
    internal enum SoundMode { Off, Unfocused, Always }

    /// <summary>One sound of the pack: the voice file and what it says.</summary>
    internal sealed class SoundEntry
    {
        public string File, Text;
    }

    internal sealed class SoundPack
    {
        public const string DefaultLanguage = "en";

        public string Chime;
        public string FallbackLanguage = DefaultLanguage;
        public readonly Dictionary<string, SoundEntry> Events = new Dictionary<string, SoundEntry>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, SoundEntry> Quips = new Dictionary<string, SoundEntry>(StringComparer.OrdinalIgnoreCase);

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
        /// <summary>The voice file in the language, else in the fallback language, else in English; null if there is none.</summary>
        public string VoicePath(string root, string language, SoundEntry entry, Func<string, bool> exists = null)
        {
            if (string.IsNullOrEmpty(entry?.File) || !SafeName(entry.File)) return null;
            exists = exists ?? System.IO.File.Exists;
            foreach (var lang in new[] { language, FallbackLanguage, DefaultLanguage })
            {
                if (string.IsNullOrEmpty(lang) || !SafeName(lang)) continue;
                var p = Path.Combine(root, lang, entry.File);
                if (exists(p)) return p;
            }
            return null;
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
            Entries(js, "events", pack.Events);
            Entries(js, "quips", pack.Quips);
            return pack;
        }

        static void Entries(IDictionary<string, object> js, string key, Dictionary<string, SoundEntry> into)
        {
            if (!js.TryGetValue(key, out var o) || !(o is IDictionary<string, object> d)) return;
            foreach (var kv in d)
            {
                // "question": { "file": "question.wav", "text": "..." }  or short  "question": "question.wav"
                var e = kv.Value is IDictionary<string, object> v ? new SoundEntry { File = Str(v, "file"), Text = Str(v, "text") }
                      : kv.Value is string s ? new SoundEntry { File = s } : null;
                if (e != null && !string.IsNullOrWhiteSpace(e.File)) into[kv.Key] = e;
            }
        }

        static string Str(IDictionary<string, object> d, string k) => d.TryGetValue(k, out var v) ? v as string : null;
    }
}
