// Tests for the language of knowledge files (KnowledgeLanguage.cs): the chat answers in the chosen language, but lessons,
// skills, rules, workflows, prompts and the like are always written in English - in the chat prompt, the MCP server
// instructions, the descriptions of the writer tools, the agent guides, and a non-blocking hint after a call.
//
// SPDX-License-Identifier: MIT
using System.Runtime.CompilerServices;
using Xunit;

namespace TcAgent.Tests;

public sealed class KnowledgeLanguageTests
{
    static string Repo([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));
    static string Source(string rel) => File.ReadAllText(Path.Combine(Repo(), rel));

    [Fact]
    public void A_German_answer_language_still_asks_for_English_knowledge_files()
    {
        var rule = KnowledgeLanguage.AnswerRule("German");
        Assert.StartsWith("Answer the user in German", rule);
        Assert.Contains(KnowledgeLanguage.FileRule, rule);
        Assert.Contains("in English, regardless of the answer language", rule);
        foreach (var kind in new[] { "lessons", "skills", "coding rules", "risk rules", "workflows", "prompts", "briefs", "comments" })
            Assert.Contains(kind, KnowledgeLanguage.FileRule);
    }

    [Fact]
    public void The_language_of_the_request_keeps_the_English_file_rule()
    {
        var rule = KnowledgeLanguage.AnswerRule(null);
        Assert.Contains("language of the user's request", rule);
        Assert.Contains(KnowledgeLanguage.FileRule, rule);
        Assert.Equal(rule, KnowledgeLanguage.AnswerRule("  "));
    }

    [Fact]
    public void Writer_tools_get_the_note_once_other_tools_none()
    {
        var d = KnowledgeLanguage.Describe("tc_lessons", "Lessons learned.");
        Assert.Equal("Lessons learned. " + KnowledgeLanguage.ToolNote, d);
        Assert.Equal(d, KnowledgeLanguage.Describe("tc_lessons", d));
        Assert.Equal("Builds the project.", KnowledgeLanguage.Describe("tc_build", "Builds the project."));
        foreach (var t in new[] { "tc_lessons", "tc_skills", "tc_coding_rules_add", "tc_risk_rules", "tc_docs_add", "tc_improve", "tc_feedback" })
            Assert.True(KnowledgeLanguage.IsWriter(t), t);
    }

    [Fact]
    public void Every_writer_tool_exists_and_the_registry_applies_the_note()
    {
        var src = string.Join("\n", Directory.GetFiles(Path.Combine(Repo(), "src"), "*.cs").Select(File.ReadAllText));
        foreach (var t in KnowledgeLanguage.WriterTools)
            Assert.Contains($"Add(\"{t}\",", src);
        Assert.Contains("KnowledgeLanguage.Describe(name, desc)", Source(@"src\ToolRegistry.cs"));
        Assert.Contains("KnowledgeLanguage.Hint(name,", Source(@"src\ToolRegistry.cs"));
    }

    [Fact]
    public void The_server_instructions_and_the_chat_prompt_use_the_rule()
    {
        Assert.Contains("KnowledgeLanguage.FileRule", Source(@"src\Program.cs"));
        Assert.Contains("KnowledgeLanguage.AnswerRule(", Source(@"vsbridge\ChatWindow.cs"));
        Assert.Contains(@"..\src\KnowledgeLanguage.cs", Source(@"vsbridge\TcAgentBridge.csproj"));
    }

    [Theory]
    [InlineData("SKILL.md")]
    [InlineData(@"agents\TCAGENT_GUIDE.md")]
    public void The_agent_guides_state_the_rule(string guide)
    {
        var text = Source(guide);
        Assert.Contains("Knowledge files are always English.", text);
        // visible: before the first section
        Assert.True(text.IndexOf("Knowledge files are always English.") < text.IndexOf("## Basic workflow"), guide);
    }

    /// <summary>Claude Code reads SKILL.md, Copilot, Gemini and Codex the guide: from step 1 on both say the same.</summary>
    [Fact]
    public void The_agent_guide_and_the_skill_have_the_same_content()
    {
        static string Steps(params string[] rel)
        {
            var t = File.ReadAllText(Path.Combine(rel.Prepend(Repo()).ToArray())).Replace("\r\n", "\n");
            return t[t.IndexOf("\n1. ")..].TrimEnd();
        }
        Assert.Equal(Steps("SKILL.md"), Steps("agents", "TCAGENT_GUIDE.md"));
    }

    [Theory]
    [InlineData("Der Antrieb dreht nicht, wenn die Freigabe fehlt und das Bit nicht gesetzt ist.", true)]
    [InlineData("Fehler beim Laden", false)]                                       // two German words only, no umlaut
    [InlineData("Störung am Greifer", true)]                                   // umlaut
    [InlineData("The axis does not move when the enable is missing.", false)]
    [InlineData("The process may die if the den of the parser is full.", false)]   // English words that are German too: only 2
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Looks_non_English(string text, bool expected) => Assert.Equal(expected, KnowledgeLanguage.LooksNonEnglish(text));

    static KeyValuePair<string, string> A(string k, string v) => new(k, v);

    [Fact]
    public void The_hint_names_the_non_English_text_fields_only()
    {
        var hint = KnowledgeLanguage.Hint("tc_lessons", new[]
        {
            A("action", "add"), A("title", "EL7031: motor does not turn"),
            A("symptom", "Der Motor dreht nicht und die Achse ist nicht bereit."), A("tags", "ethercat, el7031")
        });
        Assert.NotNull(hint);
        Assert.Contains("symptom", hint);
        Assert.DoesNotContain("title", hint);
        Assert.Contains("English", hint);
    }

    [Fact]
    public void No_hint_for_English_text_search_queries_or_other_tools()
    {
        Assert.Null(KnowledgeLanguage.Hint("tc_coding_rules_add", new[] { A("rule", "Internal variables start with _.") }));
        Assert.Null(KnowledgeLanguage.Hint("tc_lessons", new[] { A("query", "Der Motor dreht nicht und die Achse ist nicht bereit.") }));
        Assert.Null(KnowledgeLanguage.Hint("tc_plc_write", new[] { A("text", "Der Motor dreht nicht und die Achse ist nicht bereit.") }));
        Assert.Null(KnowledgeLanguage.Hint("tc_lessons", null!));
    }
}
