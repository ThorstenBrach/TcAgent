// Unit tests: runtime messages of a test as its Output (TcAgent-internal#411).
// SPDX-License-Identifier: MIT
using TcAgent;
using Xunit;

public class TcUnitOutputTests
{
    static readonly DateTime T0 = new(2026, 12, 16, 12, 0, 0);
    static readonly List<TcUnitOutput.Window> Tests = new()
    {
        new("PRG_TcUnitRun.fbCounter", "TestIncrement", T0, T0.AddSeconds(4)),
        new("PRG_TcUnitRun.fbCounter", "TestReset", T0.AddSeconds(6), T0.AddSeconds(9))
    };

    [Fact]
    public void AMessageNamingTheTestGoesToIt()
    {
        var o = TcUnitOutput.Assign(new (DateTime?, string)[] { (null, "fbCounter.TestReset: counter cleared") }, Tests, byTime: true);
        Assert.Equal("fbCounter.TestReset: counter cleared", Assert.Single(o["PRG_TcUnitRun.fbCounter@TestReset"]));
    }

    [Fact]
    public void AMessageWithoutNameGoesToTheTestThatRanThen()
    {
        var o = TcUnitOutput.Assign(new (DateTime?, string)[] { (T0.AddSeconds(2), "value 42"), (T0.AddSeconds(7), "value 0") }, Tests, byTime: true);
        Assert.Equal("value 42", Assert.Single(o["PRG_TcUnitRun.fbCounter@TestIncrement"]));
        Assert.Equal("value 0", Assert.Single(o["PRG_TcUnitRun.fbCounter@TestReset"]));
    }

    [Fact]
    public void WithoutTimeMatchingOnlyNamesCount()
    {
        var o = TcUnitOutput.Assign(new (DateTime?, string)[] { (T0.AddSeconds(2), "value 42") }, Tests, byTime: false);
        Assert.Empty(o);
    }

    [Fact]
    public void TcUnitsOwnLinesAreNoOutput()
    {
        var o = TcUnitOutput.Assign(new (DateTime?, string)[]
        {
            (T0.AddSeconds(2), "| Test name=TestIncrement, test status=SUCCESS"),
            (T0.AddSeconds(2), "FAILED TEST 'PRG_TcUnitRun.fbCounter@TestIncrement', EXP: 1, ACT: 2"),
            (T0.AddSeconds(9), "| ==========TESTS FINISHED RUNNING==========")
        }, Tests, byTime: true);
        Assert.Empty(o);
    }

    [Fact]
    public void AMessageBetweenTwoTestsOrOutsideStaysUnassigned()
    {
        var o = TcUnitOutput.Assign(new (DateTime?, string)[] { (T0.AddSeconds(30), "later"), (T0.AddSeconds(-30), "earlier") }, Tests, byTime: true);
        Assert.Empty(o);
    }

    [Fact]
    public void ATestNameInsideAnotherWordDoesNotCount() =>
        Assert.Empty(TcUnitOutput.Assign(new (DateTime?, string)[] { (null, "MyTestResetHelper done") }, Tests, byTime: false));
}
