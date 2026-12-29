using System.Linq;
using TcAgentBridge;
using Xunit;

namespace TcAgent.Tests;

// the text of a refactoring proposal taken apart for the card (TcAgent-internal#698)
public class ProposalTextTests
{
    static string Text(string code = null) =>
        "Change 1 of 2: Rename dut MotionEntry -> MotionInfo\n\nMotionEntry -> MotionInfo\nAffected: MotionEntry (decl), Axis (decl), Axis (impl)\n\n" +
        "Reason: Used by more than the HMI\nin two places.\r\nWARNING: other projects are not changed\r\n\r\n" +
        "--- TIPC^Station^Station Project^DUTs^MotionEntry (declaration)\n" +
        LineDiff.Unified("/// One motion\nTYPE MotionEntry :\nSTRUCT\n\n  -- x\nEND_STRUCT", code ?? "/// One motion\nTYPE MotionInfo :\nSTRUCT\n\nEND_STRUCT", "declaration");

    [Fact]
    public void The_parts_of_a_change_are_set_apart()
    {
        var p = ProposalText.Parse(Text());
        Assert.Equal((1, 2), (p.Number, p.Count));
        Assert.Equal(("Rename DUT", "MotionEntry", "MotionInfo"), (p.What, p.From, p.To));
        Assert.Empty(p.Notes);              // "old -> new" only repeats the title
        Assert.Equal("Used by more than the HMI\nin two places.", p.Reason);
        Assert.Equal(new[] { "MotionEntry (decl)", "Axis (decl)", "Axis (impl)" }, p.Affected);
        Assert.Equal(new[] { "other projects are not changed" }, p.Warnings);
        Assert.False(p.Cut);
    }

    [Fact]
    public void The_comparison_has_signs_and_line_numbers()
    {
        var part = Assert.Single(ProposalText.Parse(Text()).Parts);
        Assert.Equal(("TIPC^Station^Station Project^DUTs^MotionEntry", "declaration"), (part.Path, part.Name));
        Assert.Equal(" -+  - ", string.Concat(part.Lines.Select(l => l.Sign)));
        Assert.Equal(new[] { 1, 2, 2, 3, 4, 5, 5 }, part.Lines.Select(l => l.No));
        Assert.Equal("TYPE MotionInfo :", part.Lines[2].Text);
        Assert.Equal("  -- x", part.Lines[5].Text);
        Assert.Equal("", part.Lines[4].Text);
    }

    [Fact]
    public void Several_objects_and_a_cut_text()
    {
        var p = ProposalText.Parse(Text() + "--- TIPC^Station^Station Project^POUs^Axis (implementation)\n" + LineDiff.Unified("a := 1;", "a := 2;", "implementation") + "\n... (7 objects)\n");
        Assert.Equal(new[] { "declaration", "implementation" }, p.Parts.Select(x => x.Name));
        Assert.Equal("-+", string.Concat(p.Parts[1].Lines.Select(l => l.Sign)));
        Assert.True(p.Cut);
    }

    [Fact]
    public void A_comment_keeps_its_title_and_text()
    {
        var p = ProposalText.Parse("Change 2 of 2: Comment for Axis.speed\n\nspeed  // in mm/s\n");
        Assert.Equal("Comment for Axis.speed", p.What);
        Assert.Null(p.To);
        Assert.Equal(new[] { "speed  // in mm/s" }, p.Notes);
        Assert.Empty(p.Parts);
    }

    [Fact]
    public void Another_text_is_not_a_proposal() { Assert.Null(ProposalText.Parse("Delete Axis?")); Assert.Null(ProposalText.Parse(null)); }
}
