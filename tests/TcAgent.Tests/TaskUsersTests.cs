// Unit tests: tc_delete warns before a TIRT task that PLC task references use is deleted, tc_xml_set reports values that
// did not stick (TcAgent-internal#556).
// SPDX-License-Identifier: MIT
using TcAgent;
using Xunit;

public class TaskUsersTests
{
    // as the .tsproj stores the task context of a PLC instance: the reference is named PlcTask but bound to the task with Id 4
    const string Instance = """
        <TreeItem><TcPlcObjectDef><Contexts><Context><Id>0</Id><Name>PlcTask</Name>
        <ManualConfig><OTCID>#x02010040</OTCID></ManualConfig><Priority>20</Priority></Context></Contexts></TcPlcObjectDef></TreeItem>
        """;

    [Theory]
    [InlineData("<TreeItem><Task Id=\"4\" Priority=\"21\"><Name>PlcTask1</Name></Task></TreeItem>", "#x02010040")]
    [InlineData("<TreeItem><TaskDef><ObjectId>#x02010040</ObjectId></TaskDef></TreeItem>", "#x02010040")]
    [InlineData("<TreeItem><TaskDef><Priority>20</Priority></TaskDef></TreeItem>", null)]
    public void TheTaskOtcidComesFromItsXml(string xml, string? expected) => Assert.Equal(expected, ToolReports.TaskOtcid(xml));

    [Fact]
    public void AReferenceBoundByOtcidIsFoundEvenWithAnotherName()
    {
        var users = ToolReports.TaskUsers("PlcTask1", "#x02010040", new[] { ("TIPC^Plc2^Plc2 Instance", Instance) });
        Assert.Equal("TIPC^Plc2^Plc2 Instance (task reference PlcTask)", Assert.Single(users));
    }

    [Fact]
    public void WithoutOtcidTheNameDecides()
    {
        Assert.Single(ToolReports.TaskUsers("PlcTask", null, new[] { ("TIPC^Plc^Plc Instance", Instance) }));
        Assert.Empty(ToolReports.TaskUsers("OtherTask", "#x02010050", new[] { ("TIPC^Plc^Plc Instance", Instance) }));
    }

    [Fact]
    public void AContextThatDidNotStickIsReported()
    {
        var written = "<TreeItem><Contexts><Context><ManualConfig><OTCID>#x02010030</OTCID></ManualConfig></Context></Contexts></TreeItem>";
        Assert.Equal(new[] { "OTCID=#x02010030" }, ToolReports.NotApplied(written, Instance));
    }

    [Fact]
    public void AppliedValuesAreNotReported()
    {
        var written = "<TreeItem><Contexts><Context><Priority>20</Priority></Context></Contexts></TreeItem>";
        Assert.Empty(ToolReports.NotApplied(written, Instance));
        Assert.Empty(ToolReports.NotApplied("not xml", Instance));
    }
}

public class BoundTaskTests
{
    [Theory]
    [InlineData("<TreeItem><ItemName>PlcTask</ItemName><PlcTaskDef><LinkedTask>TIRT^PlcTask1</LinkedTask></PlcTaskDef></TreeItem>", "PlcTask1")]
    [InlineData("<TreeItem><PlcTaskDef><LinkedTask> TIRT^Fast Task </LinkedTask></PlcTaskDef></TreeItem>", "Fast Task")]
    [InlineData("<TreeItem><PathName>TIRT^PlcTask</PathName></TreeItem>", null)]
    public void TheLinkedTaskComesFromTheReference(string xml, string? expected) => Assert.Equal(expected, ToolReports.BoundTaskName(xml));
}
