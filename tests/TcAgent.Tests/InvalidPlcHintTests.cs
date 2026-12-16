// Unit tests: tc_activate names the cause when a PLC port ends Invalid (TcAgent-internal#557).
// SPDX-License-Identifier: MIT
using TcAgent;
using Xunit;

public class InvalidPlcHintTests
{
    [Theory]
    [InlineData("Run")]
    [InlineData("Stop")]
    [InlineData("not readable (timeout)")]
    public void NoHintWhenThePortIsNotInvalid(string state) =>
        Assert.Null(ToolReports.InvalidPlcHint("Plc", 851, state, false, false));

    [Fact]
    public void AMissingTmcIsNamedFirst()
    {
        var h = ToolReports.InvalidPlcHint("Plc", 851, "Invalid", true, false)!;
        Assert.Contains("Port_851.tmc is missing", h);
        Assert.Contains("tc_boot_project plcPath=TIPC^Plc autostart=true generate=true", h);
        Assert.Contains("user's choice", h);
    }

    [Fact]
    public void AutostartOffIsNamedWhenTheBootFolderWasNotChecked()
    {
        var h = ToolReports.InvalidPlcHint("Plc", 852, "Invalid", false, null)!;
        Assert.Contains("autostart is off", h);
        Assert.Contains("PLC port 852 (Plc)", h);
    }

    [Fact]
    public void UnknownCauseStillGivesTheFix()
    {
        var h = ToolReports.InvalidPlcHint("Plc", 851, "Invalid", null, null)!;
        Assert.Contains("not readable", h);
        Assert.Contains("generate=true", h);
    }
}
