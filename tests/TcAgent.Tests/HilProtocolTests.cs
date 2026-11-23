// Manual test steps (PLC library TcAgent): buttons, input validation, who may write the handshake, when nobody can answer.
using TcAgent;
using Xunit;

namespace TcAgent.Tests;

public class HilProtocolTests
{
    [Fact]
    public void ButtonsAreTrimmedUniqueAndNeverContainAbort()
    {
        Assert.Equal(new[] { "OK", "Not OK", "repeat" }, HilProtocol.Buttons(" OK | Not OK|| repeat |ok|Repeat"));   // the first spelling wins
        Assert.Equal(new[] { "OK", "Not OK" }, HilProtocol.Buttons(""));
        Assert.Equal(new[] { "OK", "Not OK" }, HilProtocol.Buttons("Abort test run"));          // the dialog shows abort apart, always
        Assert.Equal(new[] { "Done" }, HilProtocol.Buttons("Done|abort TEST run"));
        Assert.Equal(8, HilProtocol.Split("1|2|3|4|5|6|7|8|9|10").Count);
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
        var f = new HilField { Type = HilFieldType.Number, Min = 0, Max = 500, Unit = "mm", Decimals = 1 };
        Assert.Equal(error, HilProtocol.Validate(f, input, out var v));
        if (error == null) Assert.Equal(value, v.Number, 6);
    }

    [Fact]
    public void NumberWithoutRangeAcceptsAnyValueAndZeroDecimalsMeansWholeNumbers()
    {
        var f = new HilField { Type = HilFieldType.Number, Decimals = 0 };
        Assert.Null(HilProtocol.Validate(f, "-1234", out var v));
        Assert.Equal(-1234, v.Number);
        Assert.Equal("no decimals allowed", HilProtocol.Validate(f, "1.5", out _));
    }

    [Fact]
    public void TextIsCheckedForLengthAndPlcCharacters()
    {
        var f = new HilField { Type = HilFieldType.Text, MaxLength = 5 };
        Assert.Null(HilProtocol.Validate(f, "abcde", out var v));
        Assert.Equal("abcde", v.Text);
        Assert.Equal("at most 5 characters", HilProtocol.Validate(f, "abcdef", out _));
        Assert.Equal("only Latin-1 characters (the PLC string)", HilProtocol.Validate(f, "a€", out _));
        Assert.Null(HilProtocol.Validate(new HilField { Type = HilFieldType.Text }, new string('x', 255), out _));
        Assert.NotNull(HilProtocol.Validate(new HilField { Type = HilFieldType.Text }, new string('x', 256), out _));
    }

    [Fact]
    public void SelectionNeedsAnEntryOfTheList()
    {
        var f = new HilField { Type = HilFieldType.Selection, Options = "Small|Medium|Large" };
        Assert.Null(HilProtocol.Validate(f, "2", out var v));
        Assert.Equal(2, v.Selection);
        Assert.Equal("Medium", HilProtocol.Describe(f, v));
        Assert.Equal("choose an entry", HilProtocol.Validate(f, "0", out _));
        Assert.Equal("choose an entry", HilProtocol.Validate(f, "4", out _));
    }

    [Fact]
    public void DefaultsAreShownInTheFormValidateReads()
    {
        var n = new HilField { Type = HilFieldType.Number, Min = 0, Max = 500, Decimals = 2, DefaultNumber = 120 };
        Assert.Equal("120.00", HilProtocol.DefaultInput(n));
        Assert.Null(HilProtocol.Validate(n, HilProtocol.DefaultInput(n), out _));
        var s = new HilField { Type = HilFieldType.Selection, Options = "A|B", DefaultSelection = 7 };
        Assert.Equal("1", HilProtocol.DefaultInput(s));                    // a default outside the list: the first entry
        var c = new HilField { Type = HilFieldType.Checkbox, DefaultChecked = true };
        Assert.Null(HilProtocol.Validate(c, HilProtocol.DefaultInput(c), out var cv));
        Assert.True(cv.Checked);
        Assert.Equal("yes", HilProtocol.Describe(c, cv));
        Assert.Equal("120.00 mm", HilProtocol.Describe(new HilField { Type = HilFieldType.Number, Decimals = 2, Unit = "mm" }, new HilValue { Number = 120 }));
    }

    [Fact]
    public void AnswersAreFittedToThePlcStrings()
    {
        Assert.Equal("abc", HilProtocol.Fit("abcdef", 3));
        Assert.Equal("a?b", HilProtocol.Fit("a€b", 63));
        Assert.Equal("", HilProtocol.Fit(null, 10));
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
        Assert.Equal(protectedSymbol, HilProtocol.IsProtectedSymbol(path));

    [Fact]
    public void TheStateOfTheLibraryFbsIsProtectedToo()
    {
        Assert.True(HilProtocol.IsProtectedSymbol("PRG_TEST.GripperTest.Check.Result", new[] { "TcAgent.ManualResultEnum", "TcAgent.ManualCheckFB", "GripperTestFB", "PRG_TEST" }));
        Assert.True(HilProtocol.IsProtectedSymbol("PRG_TEST.GripperTest.Input.Values.Number[1]", new[] { "LREAL", "ARRAY [1..8] OF LREAL", "TcAgent.UserInputValues", "UserInputFB" }));
        Assert.False(HilProtocol.IsProtectedSymbol("PRG_TEST.GripperTest.Target", new[] { "LREAL", "GripperTestFB", "PRG_TEST" }));
    }

    [Fact]
    public void ANobodyCanAnswerReasonIsGivenForEveryUnattendedCase()
    {
        Assert.Null(HilProtocol.OperatorUnavailable(null, null, true, true));
        Assert.Null(HilProtocol.OperatorUnavailable("runtime", "", true, true));
        Assert.Equal("TCAGENT_MANUAL=off", HilProtocol.OperatorUnavailable(null, "off", true, true));
        Assert.Contains("TCAGENT_CONFIRM=off", HilProtocol.OperatorUnavailable("OFF", null, true, true));
        Assert.Contains("no Visual Studio", HilProtocol.OperatorUnavailable(null, null, false, false));
        Assert.Contains("cannot show the dialog", HilProtocol.OperatorUnavailable(null, null, true, false));
    }

    [Fact]
    public void AStepBelongsToTheSuiteItsInstancePathLiesIn()
    {
        Assert.True(HilProtocol.InSuite("DemoPlc.PRG_TEST.GripperTest.Check.Client", "PRG_TEST.GripperTest"));
        Assert.True(HilProtocol.InSuite("PRG_TEST.GripperTest.Check.Client", "prg_test.grippertest"));
        Assert.False(HilProtocol.InSuite("DemoPlc.PRG_TEST.GripperTest2.Check.Client", "PRG_TEST.GripperTest"));
        Assert.False(HilProtocol.InSuite(null, "PRG_TEST.GripperTest"));
    }

    [Fact]
    public void AManualStepNobodyCouldAnswerIsRecognisedInEveryMessageForm()
    {
        Assert.True(HilProtocol.IsManualSkip("MANUAL SKIPPED: no operator - Gripper closed?"));
        Assert.True(HilProtocol.IsManualSkip("EXP: OK, ACT: , MSG: MANUAL SKIPPED: no operator - Gripper closed?"));
        Assert.False(HilProtocol.IsManualSkip("Manual check 'Gripper closed?': Not OK"));
        Assert.False(HilProtocol.IsManualSkip(null));
    }
}
