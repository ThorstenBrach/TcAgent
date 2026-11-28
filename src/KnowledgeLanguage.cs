// The language of what the agent WRITES as knowledge or configuration: always English, whatever language the chat answers in.
//
// Lessons, skills, coding and risk rules, workflows, prompts, briefs, knowledge sources and feedback reports are shared and merged
// by teams in several countries - a knowledge base in mixed languages is hard to read, search and review. The answer language of
// the TcAgent Chat (chat-backends.json "answerLanguage") is for the replies to the person only.
//
// The rule text is defined once here and used by the TcAgent Chat prompt (vsbridge links this file, .NET Framework), the MCP
// server instructions, the descriptions of the tools that write such files and a non-blocking hint after such a call. No
// dependencies besides the base library: the unit tests link this file too.

using System;
using System.Collections.Generic;
using System.Linq;

static class KnowledgeLanguage
{
    /// <summary>The rule for the agent: files for knowledge or configuration in English, regardless of the answer language.</summary>
    public const string FileRule =
        "Write ALL files you create or change for knowledge or configuration (lessons, skills, coding rules, risk rules, workflows, " +
        "prompts, briefs, knowledge sources, feedback reports, and the comments in these files) in English, regardless of the answer " +
        "language - teams in several countries share and merge them.";

    /// <summary>Appended to the description of every tool that writes such a file.</summary>
    public const string ToolNote = "Write the saved text in English, regardless of the chat language (shared knowledge is always English).";

    /// <summary>The tools whose arguments end up in knowledge or configuration files.</summary>
    public static readonly string[] WriterTools =
        { "tc_lessons", "tc_skills", "tc_coding_rules_add", "tc_risk_rules", "tc_docs_add", "tc_improve", "tc_feedback" };

    /// <summary>The arguments of those tools that hold free text (not ids, names, paths, regular expressions or search queries).</summary>
    public static readonly string[] TextFields =
        { "title", "symptom", "cause", "solution", "avoid", "description", "body", "rule", "message", "why", "text",
          "summary", "details", "expected", "workaround", "note" };

    public static bool IsWriter(string tool) => Array.IndexOf(WriterTools, tool) >= 0;

    /// <summary>The tool description with the English note for the writer tools (once).</summary>
    public static string Describe(string tool, string description) =>
        IsWriter(tool) && description != null && !description.Contains(ToolNote) ? description.TrimEnd() + " " + ToolNote : description;

    /// <summary>The language rule of the TcAgent Chat prompt. <paramref name="language"/> = English name of the answer language
    /// ("German"), null or empty = the language of the user's request.</summary>
    public static string AnswerRule(string language)
    {
        if (string.IsNullOrWhiteSpace(language)) return "Answer the user in the language of the user's request. " + FileRule;
        return $"Answer the user in {language}, also when the request or a prepared prompt is written in another language. " +
               "Code, identifiers and tool arguments stay as they are; comments in code follow the coding rules. " +
               $"Texts a person reads in the chat are written in {language} too, also when they are tool arguments: the questions of " +
               "tc_ask_user, the note of tc_workflow (a specification), the finding, proposal and order of tc_advisor. " + FileRule;
    }

    // ------------------------------------------------------------------ a hint when a text to be saved looks clearly non-English
    // German is the case seen so far: umlauts/sharp s, or several of its most frequent short words. Only a hint - nothing is blocked.
    static readonly char[] Umlauts = { 'ä', 'ö', 'ü', 'Ä', 'Ö', 'Ü', 'ß' };

    static readonly HashSet<string> GermanWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "und", "der", "die", "das", "nicht", "ist", "mit", "wenn", "auf", "eine", "einen", "wird", "werden", "oder", "bei",
        "nach", "kein", "keine", "auch", "sich", "dem", "des", "zum", "zur", "muss", "beim", "wurde", "durch", "immer", "dann"
    };

    /// <summary>True when the text is clearly not English: a German umlaut or sharp s, or at least three different frequent
    /// German words.</summary>
    public static bool LooksNonEnglish(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        if (text.IndexOfAny(Umlauts) >= 0) return true;
        var words = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var start = -1;
        for (int i = 0; i <= text.Length; i++)
        {
            bool letter = i < text.Length && char.IsLetter(text[i]);
            if (letter && start < 0) start = i;
            else if (!letter && start >= 0)
            {
                var w = text.Substring(start, i - start);
                if (GermanWords.Contains(w)) words.Add(w);
                start = -1;
            }
        }
        return words.Count >= 3;
    }

    /// <summary>The hint after a call of a writer tool whose text arguments look non-English, otherwise null.
    /// <paramref name="args"/> = argument name and its string value.</summary>
    public static string Hint(string tool, IEnumerable<KeyValuePair<string, string>> args)
    {
        if (!IsWriter(tool) || args == null) return null;
        var fields = args.Where(a => Array.IndexOf(TextFields, a.Key) >= 0 && LooksNonEnglish(a.Value)).Select(a => a.Key).Distinct().ToList();
        if (fields.Count == 0) return null;
        return $"\n\nNote: the text of {string.Join(", ", fields)} does not look like English. Knowledge and configuration files are " +
               "always written in English, regardless of the chat language - please write it in English and save it again " +
               "(quoted error texts or identifiers may stay as they are).";
    }
}
