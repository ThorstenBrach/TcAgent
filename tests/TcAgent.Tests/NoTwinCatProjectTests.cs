// Unit tests: why no TwinCAT project could be bound - a TwinCAT project the 64-bit server cannot reach in a 32-bit IDE,
// or a PLC project open on its own (public #9, internal #539).
// SPDX-License-Identifier: MIT
using TcAgent;
using Xunit;

public class NoTwinCatProjectTests
{
    [Theory]
    [InlineData("{B1E792BE-AA5F-4E3C-8C82-674BF9C0715B}", null, true)]
    [InlineData("{b1e792be-aa5f-4e3c-8c82-674bf9c0715b}", "", true)]
    [InlineData(null, @"C:\Work\Machine\Machine.tsproj", true)]
    [InlineData(null, @"C:\Work\Machine\Plc.TSPPROJ", true)]
    [InlineData("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}", @"C:\Work\Tool\Tool.csproj", false)]
    [InlineData(null, @"C:\Work\Machine\Plc\Plc.plcproj", false)]
    [InlineData(null, null, false)]
    public void ATwinCatProjectIsKnownByKindOrFile(string kind, string file, bool expected) =>
        Assert.Equal(expected, ToolReports.IsTwinCatProject(kind, file));

    [Fact]
    public void NothingToExplainWhenThereIsNoTwinCatOrPlcProject() =>
        Assert.Null(ToolReports.NoTwinCatProjectReason(new List<(string, int)>(), new List<string>(), true, true));

    [Fact]
    public void AnUnreachableProjectInA32BitIdeNamesTheBitnessAndTheFix()
    {
        var text = ToolReports.NoTwinCatProjectReason(new[] { ("Machine", unchecked((int)0x80040155)) }, new List<string>(), true, true);
        Assert.Contains("'Machine'", text);
        Assert.Contains("0x80040155", text);
        Assert.Contains("64-bit", text);
        Assert.Contains("TcAgent.exe doctor", text);
        Assert.Contains("INSTALLATION.md", text);
    }

    [Fact]
    public void AnUnreachableProjectWithTheSameBitnessDoesNotBlameTheBitness()
    {
        var text = ToolReports.NoTwinCatProjectReason(new[] { ("Machine", 0) }, new List<string>(), true, false);
        Assert.Contains("'Machine'", text);
        Assert.DoesNotContain("HRESULT", text);
        Assert.DoesNotContain("32-bit", text);
    }

    [Fact]
    public void APlcProjectAloneAsksForTheTwinCatProject()
    {
        var text = ToolReports.NoTwinCatProjectReason(new List<(string, int)>(), new[] { "Plc" }, true, true);
        Assert.Contains("only a PLC project", text);
        Assert.Contains(".tsproj", text);
    }

    [Fact]
    public void AnUnreachableTwinCatProjectWinsOverAPlcProject() =>
        Assert.Contains("automation interface",
            ToolReports.NoTwinCatProjectReason(new[] { ("Machine", 0) }, new[] { "Plc" }, true, true));

    [Fact]
    public void TheReasonFitsIntoTheInstanceInfo() =>   // InstanceInfo is split at " | "
        Assert.DoesNotContain(" | ", ToolReports.NoTwinCatProjectReason(new[] { ("Machine", 1) }, new[] { "Plc" }, true, true));
}
