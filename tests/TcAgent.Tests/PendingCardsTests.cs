// The count of open cards in the TcAgent Chat (TcAgent-internal#580)
using TcAgentBridge;
using Xunit;

namespace TcAgent.Tests;

public class PendingCardsTests
{
    static readonly DateTime T = new DateTime(2026, 12, 17, 22, 41, 0);

    [Fact]
    public void The_count_follows_shown_and_answered_cards()
    {
        var p = new PendingCards();
        var changes = 0;
        p.Changed += () => changes++;
        Assert.Equal(0, p.Count);
        var a = p.Add("Delete 3 POUs?", T);
        var b = p.Add("Rename FB_Conveyor?", T.AddMinutes(1));
        Assert.Equal(2, p.Count);
        Assert.Equal(new[] { "Delete 3 POUs?", "Rename FB_Conveyor?" }, p.Items.Select(i => i.Label));
        Assert.True(p.Remove(a));
        Assert.False(p.Remove(a));                      // twice: harmless, no change
        Assert.Equal(1, p.Count);
        Assert.True(p.Remove(b));
        Assert.Equal(0, p.Count);
        Assert.Equal(4, changes);
    }

    [Fact]
    public void Click_goes_to_the_oldest_and_next_cycles()
    {
        var p = new PendingCards();
        Assert.Null(p.Oldest());
        Assert.Null(p.Next());
        var a = p.Add("a", T); var b = p.Add("b", T); var c = p.Add("c", T);
        Assert.Equal(a, p.Oldest());
        Assert.Equal(b, p.Next());
        Assert.Equal(c, p.Next());
        Assert.Equal(a, p.Next());                      // from the oldest again
        p.Remove(b);
        Assert.Equal(c, p.Next());                      // the answered one is skipped
        p.Remove(c);
        Assert.Equal(a, p.Next());
    }

    [Theory]
    [InlineData(0, "")]
    [InlineData(1, "1 card waiting for you")]
    [InlineData(2, "2 cards waiting for you")]
    public void The_bubble_text(int n, string text) => Assert.Equal(text, PendingCards.Summary(n));

    [Theory]
    [InlineData(0, "TcAgent Chat")]
    [InlineData(2, "TcAgent Chat (2)")]
    public void The_tab_caption(int n, string caption) => Assert.Equal(caption, PendingCards.Caption("TcAgent Chat", n));

    [Theory]
    [InlineData("TcAgent - tc_delete", null, "tc_delete")]
    [InlineData(null, "\n  Delete F_A from POUs\nBackup: x", "Delete F_A from POUs")]
    [InlineData("", "", "")]
    public void A_short_label(string? title, string? text, string label) => Assert.Equal(label, PendingCards.Label(title, text));

    [Fact]
    public void A_long_label_is_cut()
    {
        var l = PendingCards.Label(new string('x', 100), null);
        Assert.Equal(60, l.Length);
        Assert.EndsWith("…", l);
    }
}
