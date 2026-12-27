// The languages of the web Advisor (setting TCAGENT_WEB_LANGUAGES, TcAgent-internal#666). The person adds any language in the
// settings; German and English have their texts in src/diag/texts.js, those of every other one are translated once by the
// agent (DiagTexts.cs). The table here only gives a code its name. Used by the settings window of the extension, too.
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace TcAgent
{
    public static class DiagLang
    {
        /// <summary>Code, name in English (for the agent), in German and in the language itself (for the page).</summary>
        public static readonly IReadOnlyList<(string Code, string English, string German, string Own)> Names = new[]
        {
            ("de", "German", "Deutsch", "Deutsch"), ("en", "English", "Englisch", "English"),
            ("sq", "Albanian", "Albanisch", "Shqip"), ("ar", "Arabic", "Arabisch", "العربية"), ("hy", "Armenian", "Armenisch", "Հայերեն"),
            ("eu", "Basque", "Baskisch", "Euskara"), ("bs", "Bosnian", "Bosnisch", "Bosanski"), ("bg", "Bulgarian", "Bulgarisch", "Български"),
            ("ca", "Catalan", "Katalanisch", "Català"), ("zh-hans", "Chinese (simplified)", "Chinesisch (vereinfacht)", "简体中文"),
            ("zh-hant", "Chinese (traditional)", "Chinesisch (traditionell)", "繁體中文"), ("hr", "Croatian", "Kroatisch", "Hrvatski"),
            ("cs", "Czech", "Tschechisch", "Čeština"), ("da", "Danish", "Dänisch", "Dansk"), ("nl", "Dutch", "Niederländisch", "Nederlands"),
            ("et", "Estonian", "Estnisch", "Eesti"), ("fi", "Finnish", "Finnisch", "Suomi"), ("fr", "French", "Französisch", "Français"),
            ("ka", "Georgian", "Georgisch", "ქართული"), ("el", "Greek", "Griechisch", "Ελληνικά"), ("he", "Hebrew", "Hebräisch", "עברית"),
            ("hi", "Hindi", "Hindi", "हिन्दी"), ("hu", "Hungarian", "Ungarisch", "Magyar"), ("is", "Icelandic", "Isländisch", "Íslenska"),
            ("id", "Indonesian", "Indonesisch", "Bahasa Indonesia"), ("it", "Italian", "Italienisch", "Italiano"), ("ja", "Japanese", "Japanisch", "日本語"),
            ("kk", "Kazakh", "Kasachisch", "Қазақ тілі"), ("ko", "Korean", "Koreanisch", "한국어"), ("lv", "Latvian", "Lettisch", "Latviešu"),
            ("lt", "Lithuanian", "Litauisch", "Lietuvių"), ("mk", "Macedonian", "Mazedonisch", "Македонски"), ("ms", "Malay", "Malaiisch", "Bahasa Melayu"),
            ("no", "Norwegian", "Norwegisch", "Norsk"), ("fa", "Persian", "Persisch", "فارسی"), ("pl", "Polish", "Polnisch", "Polski"),
            ("pt", "Portuguese", "Portugiesisch", "Português"), ("pt-br", "Portuguese (Brazil)", "Portugiesisch (Brasilien)", "Português (Brasil)"),
            ("ro", "Romanian", "Rumänisch", "Română"), ("ru", "Russian", "Russisch", "Русский"), ("sr", "Serbian", "Serbisch", "Srpski"),
            ("sk", "Slovak", "Slowakisch", "Slovenčina"), ("sl", "Slovenian", "Slowenisch", "Slovenščina"), ("es", "Spanish", "Spanisch", "Español"),
            ("sv", "Swedish", "Schwedisch", "Svenska"), ("th", "Thai", "Thailändisch", "ไทย"), ("tr", "Turkish", "Türkisch", "Türkçe"),
            ("uk", "Ukrainian", "Ukrainisch", "Українська"), ("vi", "Vietnamese", "Vietnamesisch", "Tiếng Việt")
        };

        /// <summary>A language code: also one that is not in the table, it is shown by its code then.</summary>
        public static bool IsCode(string code) => code != null && Regex.IsMatch(code, "^[a-z]{2,3}(-[a-z0-9]{2,8})?$", RegexOptions.CultureInvariant) && !code.EndsWith("\n", StringComparison.Ordinal);

        public static string English(string code) => Names.FirstOrDefault(l => l.Code == code).English ?? code;
        public static string German(string code) => Names.FirstOrDefault(l => l.Code == code).German ?? code;
        public static string Own(string code) => Names.FirstOrDefault(l => l.Code == code).Own ?? code;

        /// <summary>All languages of the setting, like "de, en, -pl": a minus = in the list, but switched off.</summary>
        public static List<(string Code, bool On)> Entries(string list, out List<string> unknown)
        {
            var l = (list ?? "").Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim().ToLowerInvariant())
                                .Select(x => (Code: x.TrimStart('-'), On: !x.StartsWith("-", StringComparison.Ordinal))).ToList();
            unknown = l.Where(x => !IsCode(x.Code)).Select(x => x.Code).Distinct().ToList();
            return l.Where(x => IsCode(x.Code)).GroupBy(x => x.Code).Select(g => g.First()).ToList();
        }

        /// <summary>The languages to choose from, never none.</summary>
        public static List<string> Read(string list, out List<string> unknown)
        {
            var on = Entries(list, out unknown).Where(e => e.On).Select(e => e.Code).ToList();
            return on.Count > 0 ? on : new List<string> { "de", "en" };
        }

        /// <summary>The language to start with: the wanted one when it is among them, else English, else the first.</summary>
        public static string Start(string wanted, IReadOnlyList<string> among)
        {
            var w = (wanted ?? "").Trim().ToLowerInvariant();
            w = Names.FirstOrDefault(l => l.English.ToLowerInvariant() == w || l.German.ToLowerInvariant() == w).Code ?? w;
            var main = w.Split('-')[0];
            return among.Contains(w) ? w : among.Contains(main) ? main : among.Contains("en") ? "en" : among[0];
        }
    }
}
