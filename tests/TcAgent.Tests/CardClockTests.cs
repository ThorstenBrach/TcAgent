// The countdown of the cards in the TcAgent Chat (TcAgent-internal#685)
using TcAgentBridge;
using Xunit;

namespace TcAgent.Tests;

public class CardClockTests
{
    static readonly DateTime T = new(2026, 12, 29, 1, 30, 0);

    [Fact]
    public void It_counts_down_and_a_restart_begins_again()
    {
        var c = new CardClock(90, 0, T);
        Assert.True(c.Runs);
        Assert.Equal(90, c.Left(T));
        Assert.Equal(30, c.Left(T.AddSeconds(60)));
        c.Restart(T.AddSeconds(60));
        Assert.Equal(90, c.Left(T.AddSeconds(60)));
        Assert.False(c.Expired(T.AddSeconds(149)));
        Assert.True(c.Expired(T.AddSeconds(150)));
        Assert.Equal(0, c.Left(T.AddSeconds(500)));
    }

    [Fact]
    public void Zero_never_expires()
    {
        var c = new CardClock(0, 0, T);
        Assert.False(c.Runs);
        Assert.False(c.Expired(T.AddYears(1)));
    }

    [Fact]   // confirmations: neither 0 nor a restart goes beyond the limit
    public void The_limit_holds_for_zero_and_for_restarts()
    {
        Assert.Equal(1500, new CardClock(0, 1500, T).Left(T));
        Assert.Equal(1500, new CardClock(9999, 1500, T).Left(T));
        var c = new CardClock(900, 1500, T);
        c.Restart(T.AddSeconds(800));
        Assert.Equal(700, c.Left(T.AddSeconds(800)));
        c.Restart(T.AddSeconds(1500));
        Assert.True(c.Expired(T.AddSeconds(1500)));
    }

    [Theory]
    [InlineData(7, "0:07")]
    [InlineData(754, "12:34")]
    [InlineData(3723, "1:02:03")]
    public void Text(int s, string text) => Assert.Equal(text, CardClock.Text(s));
}
