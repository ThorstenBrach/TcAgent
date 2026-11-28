// Manual test steps (PLC library TcAgent): buttons, input validation, who may write the handshake, when nobody can answer.
using TcAgent;
using Xunit;

namespace TcAgent.Tests;

public class OilProtocolTests
{
    [Fact]
    public void ButtonsAreTrimmedUniqueAndNeverContainAbort()
    {
        Assert.Equal(new[] { "OK", "Not OK", "repeat" }, OilProtocol.Buttons(" OK | Not OK|| repeat |ok|Repeat"));   // the first spelling wins
        Assert.Equal(new[] { "OK", "Not OK" }, OilProtocol.Buttons(""));
        Assert.Equal(new[] { "OK", "Not OK" }, OilProtocol.Buttons("Abort test run"));          // the dialog shows abort apart, always
        Assert.Equal(new[] { "Done" }, OilProtocol.Buttons("Done|abort TEST run"));
        Assert.Equal(8, OilProtocol.Split("1|2|3|4|5|6|7|8|9|10").Count);
    }

    [Theory]
    [InlineData("12.5", null, 12.5)]
    [InlineData("12,5", null, 12.5)]                 // a German keyboard: comma is accepted
    [InlineData("500", null, 500)]
    [InlineData("500.1", "between 0 and 500 mm", 0)]
    [InlineData("-1", "between 0 and 500 mm", 0)]
    [InlineData("12.55", "at most 1 decimal(s)", 0)]
    [InlineData("abc", "a number is needed", 0)]
    [InlineData("", "a number is needed", 0)]
    public void NumberIsCheckedForTypeRangeAndDecimals(string input, string error, double value)
    {
        var f = new OilField { Type = OilFieldType.Number, Min = 0, Max = 500, Unit = "mm", Decimals = 1 };
        Assert.Equal(error, OilProtocol.Validate(f, input, out var v));
        if (error == null) Assert.Equal(value, v.Number, 6);
    }

    [Fact]
    public void NumberWithoutRangeAcceptsAnyValueAndZeroDecimalsMeansWholeNumbers()
    {
        var f = new OilField { Type = OilFieldType.Number, Decimals = 0 };
        Assert.Null(OilProtocol.Validate(f, "-1234", out var v));
        Assert.Equal(-1234, v.Number);
        Assert.Equal("no decimals allowed", OilProtocol.Validate(f, "1.5", out _));
    }

    [Fact]
    public void TextIsCheckedForLengthAndPlcCharacters()
    {
        var f = new OilField { Type = OilFieldType.Text, MaxLength = 5 };
        Assert.Null(OilProtocol.Validate(f, "abcde", out var v));
        Assert.Equal("abcde", v.Text);
        Assert.Equal("at most 5 characters", OilProtocol.Validate(f, "abcdef", out _));
        Assert.Equal("only Latin-1 characters (the PLC string)", OilProtocol.Validate(f, "a€", out _));
        Assert.Null(OilProtocol.Validate(new OilField { Type = OilFieldType.Text }, new string('x', 255), out _));
        Assert.NotNull(OilProtocol.Validate(new OilField { Type = OilFieldType.Text }, new string('x', 256), out _));
    }

    [Fact]
    public void SelectionNeedsAnEntryOfTheList()
    {
        var f = new OilField { Type = OilFieldType.Selection, Options = "Small|Medium|Large" };
        Assert.Null(OilProtocol.Validate(f, "2", out var v));
        Assert.Equal(2, v.Selection);
        Assert.Equal("Medium", OilProtocol.Describe(f, v));
        Assert.Equal("choose an entry", OilProtocol.Validate(f, "0", out _));
        Assert.Equal("choose an entry", OilProtocol.Validate(f, "4", out _));
    }

    [Fact]
    public void DefaultsAreShownInTheFormValidateReads()
    {
        var n = new OilField { Type = OilFieldType.Number, Min = 0, Max = 500, Decimals = 2, DefaultNumber = 120 };
        Assert.Equal("120.00", OilProtocol.DefaultInput(n));
        Assert.Null(OilProtocol.Validate(n, OilProtocol.DefaultInput(n), out _));
        var s = new OilField { Type = OilFieldType.Selection, Options = "A|B", DefaultSelection = 7 };
        Assert.Equal("1", OilProtocol.DefaultInput(s));                    // a default outside the list: the first entry
        var c = new OilField { Type = OilFieldType.Checkbox, DefaultChecked = true };
        Assert.Null(OilProtocol.Validate(c, OilProtocol.DefaultInput(c), out var cv));
        Assert.True(cv.Checked);
        Assert.Equal("yes", OilProtocol.Describe(c, cv));
        Assert.Equal("120.00 mm", OilProtocol.Describe(new OilField { Type = OilFieldType.Number, Decimals = 2, Unit = "mm" }, new OilValue { Number = 120 }));
    }

    [Fact]
    public void AnswersAreFittedToThePlcStrings()
    {
        Assert.Equal("abc", OilProtocol.Fit("abcdef", 3));
        Assert.Equal("a?b", OilProtocol.Fit("a€b", 63));
        Assert.Equal("", OilProtocol.Fit(null, 10));
    }

    [Theory]
    [InlineData("TcAgentManualQueue.Handshake.AnswerId", true)]
    [InlineData("tcagentmanualqueue.Handshake.Answer", true)]
    [InlineData("TcAgent.TcAgentManualQueue.Handshake.AbortRun", true)]
    [InlineData("TcAgentManualQueue", true)]
    [InlineData("MyPlc.TcAgentManualQueue.Handshake.Heartbeat", true)]
    [InlineData("MAIN.nCounter", false)]
    [InlineData("TcAgentManualQueueCopy.x", false)]
    public void TheHandshakeIsNeverWrittenByAnAgent(string path, bool protectedSymbol) =>
        Assert.Equal(protectedSymbol, OilProtocol.IsProtectedSymbol(path));

    [Fact]
    public void TheStateOfTheLibraryFbsIsProtectedToo()
    {
        Assert.True(OilProtocol.IsProtectedSymbol("PRG_TEST.GripperTest.Check.Result", new[] { "TcAgent.ManualResultEnum", "TcAgent.ManualCheckFB", "GripperTestFB", "PRG_TEST" }));
        Assert.True(OilProtocol.IsProtectedSymbol("PRG_TEST.GripperTest.Input.Values.Number[1]", new[] { "LREAL", "ARRAY [1..8] OF LREAL", "TcAgent.UserInputValues", "UserInputFB" }));
        Assert.False(OilProtocol.IsProtectedSymbol("PRG_TEST.GripperTest.Target", new[] { "LREAL", "GripperTestFB", "PRG_TEST" }));
    }

    [Fact]
    public void ANobodyCanAnswerReasonIsGivenForEveryUnattendedCase()
    {
        Assert.Null(OilProtocol.OperatorUnavailable(null, null, true, true));
        Assert.Null(OilProtocol.OperatorUnavailable("runtime", "", true, true));
        Assert.Equal("TCAGENT_MANUAL=off", OilProtocol.OperatorUnavailable(null, "off", true, true));
        Assert.Contains("TCAGENT_CONFIRM=off", OilProtocol.OperatorUnavailable("OFF", null, true, true));
        Assert.Contains("no Visual Studio", OilProtocol.OperatorUnavailable(null, null, false, false));
        Assert.Contains("cannot show the dialog", OilProtocol.OperatorUnavailable(null, null, true, false));
    }

    [Fact]
    public void AStepBelongsToTheSuiteItsInstancePathLiesIn()
    {
        Assert.True(OilProtocol.InSuite("DemoPlc.PRG_TEST.GripperTest.Check.Client", "PRG_TEST.GripperTest"));
        Assert.True(OilProtocol.InSuite("PRG_TEST.GripperTest.Check.Client", "prg_test.grippertest"));
        Assert.False(OilProtocol.InSuite("DemoPlc.PRG_TEST.GripperTest2.Check.Client", "PRG_TEST.GripperTest"));
        Assert.False(OilProtocol.InSuite(null, "PRG_TEST.GripperTest"));
    }

    [Fact]
    public void AManualStepNobodyCouldAnswerIsRecognisedInEveryMessageForm()
    {
        Assert.True(OilProtocol.IsManualSkip("MANUAL SKIPPED: no operator - Gripper closed?"));
        Assert.True(OilProtocol.IsManualSkip("EXP: OK, ACT: , MSG: MANUAL SKIPPED: no operator - Gripper closed?"));
        Assert.False(OilProtocol.IsManualSkip("Manual check 'Gripper closed?': Not OK"));
        Assert.False(OilProtocol.IsManualSkip(null));
    }

    [Fact]
    public void ZeroTimeoutMeansNoTimeLimit()
    {
        Assert.StartsWith("No time limit", OilProtocol.TimeLimitText(0, TimeSpan.Zero));
        Assert.Equal("Time left: 4:05", OilProtocol.TimeLimitText(300_000, TimeSpan.FromSeconds(245)));
        Assert.Equal("Time left: 1:00:00", OilProtocol.TimeLimitText(3_600_000, TimeSpan.FromHours(1)));
        Assert.Equal("Time left: 0:00", OilProtocol.TimeLimitText(1000, TimeSpan.FromSeconds(-3)));
        // without a time limit TcAgent waits for the dialog as long as it is open; with one, the limit plus 2 minutes
        Assert.Equal(int.MaxValue - 1, OilProtocol.DialogWaitMs(0));
        Assert.Equal(420_000, OilProtocol.DialogWaitMs(300_000));
        Assert.Equal(int.MaxValue - 1, OilProtocol.DialogWaitMs(long.MaxValue / 2));
    }
}