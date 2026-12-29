using System.IO;
using System.Linq;
using TcAgentBridge;
using Xunit;

namespace TcAgent.Tests;

// the formatted previews of the Knowledge window (TcAgent-internal#683)
public class PreviewTextTests
{
    static string Kinds(string text, bool breaks = false) => string.Join(" ", PreviewText.Parse(text, breaks).Select(p => p.Kind));

    [Fact]
    public void A_skill_shows_its_front_matter_as_facts_and_joins_wrapped_lines()
    {
        var p = PreviewText.Parse("---\r\nname: motion\r\ndescription: >\r\n  Use it for\r\n  axes\r\n---\r\n# Motion\r\n\r\nFirst line\r\nsecond line.\r\n\r\n- one\r\n  more\r\n  - inner\r\n1. first");
        Assert.Equal(new[] { PreviewKind.Facts, PreviewKind.Heading, PreviewKind.Text, PreviewKind.Item, PreviewKind.Item, PreviewKind.Item }, p.Select(x => x.Kind));
        Assert.Equal("name=motion|description=Use it for axes", string.Join("|", p[0].Facts.Select(f => f.Key + "=" + f.Value)));
        Assert.Equal("First line second line.", p[2].Text);
        Assert.Equal(("•", 0, "one more"), (p[3].Mark, p[3].Level, p[3].Text));
        Assert.Equal(("•", 1, "inner"), (p[4].Mark, p[4].Level, p[4].Text));
        Assert.Equal("1.", p[5].Mark);
    }

    [Fact]
    public void An_issue_text_has_a_title_headings_and_readable_details()
    {
        var p = PreviewText.ParseIssue("[TcAgent] Build fails\n\n- **Type:** bug\n- **Tool:** tc_build\n\n**Details**\n\n```text\nIt says no.\nTwice.\n```\n");
        Assert.Equal(new[] { PreviewKind.Heading, PreviewKind.Item, PreviewKind.Item, PreviewKind.Heading, PreviewKind.Prose }, p.Select(x => x.Kind));
        Assert.Equal("Details", p[3].Text);
        Assert.Equal("It says no.\nTwice.", p[4].Text);
    }

    [Fact]
    public void Aligned_text_and_code_keep_the_code_font()
    {
        Assert.Equal("Code", Kinds("```text\na    b\n```"));
        Assert.Equal("Code", Kinds("```\nfolder\n```"));
        Assert.Equal("Code", Kinds("```st\nIF (a)\nTHEN"));       // cut off after 60 lines: no closing fence
    }

    [Fact]
    public void A_diff_with_a_fence_in_it_stays_one_block()
    {
        var p = PreviewText.Parse(PreviewText.CodeBlock("+```st\n+x := 1;\n```", "diff"));
        Assert.Equal("+```st\n+x := 1;\n```", Assert.Single(p).Text);
    }

    [Fact]
    public void Tables_quotes_rules_and_line_breaks()
    {
        Assert.Equal("Table Quote Rule Text", Kinds("| a | b |\n|---|---|\n| `x|y` | 1 \\| 2 |\n\n> note\n\n---\nend"));
        Assert.Equal(new[] { "`x|y`", "1 | 2" }, PreviewText.Parse("| a | b |\n|---|---|\n| `x|y` | 1 \\| 2 |")[0].Rows[1]);
        Assert.Equal("a\nb", PreviewText.Parse("a\nb", true)[0].Text);
        Assert.Empty(PreviewText.Parse(""));
        Assert.Empty(PreviewText.Parse(null));
    }

    [Fact]
    public void The_contents_of_a_backup_are_grouped_by_folder()
    {
        var p = PreviewText.Contents(@"%X%\a.zip", new[] { "coding-rules.md", "coding-rules/st.md", "skills/motion/SKILL.md", "skills/motion/references/a.md", "skills/io/SKILL.md" });
        Assert.Equal(new[] { "Top level (1)", "coding-rules.md", "Coding rules (1)", "st.md", "Skills (3)", "**motion** – SKILL.md, references/a.md", "**io** – SKILL.md" },
                     p.Skip(1).Select(x => x.Text));
        Assert.Equal(@"%X%\a.zip", p[0].Facts[0].Value);
        Assert.Single(PreviewText.Contents("a.zip", null));
    }

    [Theory]
    [InlineData(@"C:\x\SKILL.md", true)]
    [InlineData("rules.MD", true)]
    [InlineData("formatting.json", false)]
    [InlineData(null, false)]
    public void Only_markdown_files_are_formatted(string file, bool formatted) => Assert.Equal(formatted, PreviewText.IsMarkdown(file));
}
