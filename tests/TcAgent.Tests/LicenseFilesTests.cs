// Unit tests: TwinCAT license files (*.tclrs) and the license error of an activation (TcAgent-internal#558).
// SPDX-License-Identifier: MIT
using TcAgent;
using Xunit;

public class LicenseFilesTests
{
    // the layout of a 7-day trial as TwinCAT writes it (ids and key made up)
    static string Trial(string issue, string expire) => $"""
        <?xml version="1.0"?>
        <TcLicenseInfo xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
          <LicenseInfo>
            <SystemId>{"{00000000-0000-0000-0000-000000000001}"}</SystemId>
            <IssueTime>{issue}</IssueTime>
            <ExpireTime>{expire}</ExpireTime>
            <LicenseKey>00</LicenseKey>
            <License><LicenseId>{"{00000000-0000-0000-0000-000000000002}"}</LicenseId><Name>TC3 PLC</Name><OrderNo>TC1200</OrderNo></License>
            <License><LicenseId>{"{00000000-0000-0000-0000-000000000003}"}</LicenseId><Name>TC3 NC PTP Axis</Name><Instances>10</Instances></License>
          </LicenseInfo>
        </TcLicenseInfo>
        """;

    static readonly DateTime Now = new(2026, 12, 16, 12, 0, 0);
    const string ProgramData = @"C:\ProgramData\Beckhoff\TwinCAT\3.1\License\TrialLicense.tclrs";
    const string OldFolder = @"C:\Program Files (x86)\Beckhoff\TwinCAT\3.1\Target\License\TrialLicense.tclrs";

    [Fact]
    public void ReadsTimesNamesOrderNumbersAndInstances()
    {
        var i = LicenseFiles.Parse(ProgramData, Trial("2026-12-16T19:49:00", "2026-12-24T00:00:00"));
        Assert.Equal(new DateTime(2026, 12, 24), i.Expire);
        Assert.Equal(new DateTime(2026, 12, 16, 19, 49, 0), i.Issue);
        Assert.Equal("TC1200", i.Licenses.Single(l => l.Name == "TC3 PLC").OrderNo);
        Assert.Equal(10, i.Licenses.Single(l => l.Name == "TC3 NC PTP Axis").Instances);
    }

    [Fact]
    public void OtherXmlIsNoLicenseFile() => Assert.Null(LicenseFiles.Parse("x.tclrs", "<root/>"));

    [Fact]
    public void ANewTrialOnlyInTheOldFolderIsReported()
    {
        var files = new List<LicenseFiles.Info>
        {
            LicenseFiles.Parse(ProgramData, Trial("2026-11-18T10:00:00", "2026-11-25T00:00:00")),
            LicenseFiles.Parse(OldFolder, Trial("2026-12-15T10:00:00", "2026-12-22T00:00:00"))
        };
        var w = Assert.Single(LicenseFiles.Warnings(files, Now));
        Assert.Contains("only in the old folder", w);
        Assert.Contains("expired", w);
    }

    [Fact]
    public void AValidTrialInProgramDataGivesNoWarning()
    {
        var files = new List<LicenseFiles.Info>
        {
            LicenseFiles.Parse(ProgramData, Trial("2026-12-15T10:00:00", "2026-12-22T00:00:00")),
            LicenseFiles.Parse(OldFolder, Trial("2026-11-18T10:00:00", "2026-11-25T00:00:00"))
        };
        Assert.Empty(LicenseFiles.Warnings(files, Now));
    }

    [Fact]
    public void AllExpiredAsksForANewTrial() =>
        Assert.Contains(LicenseFiles.Warnings(new List<LicenseFiles.Info> { LicenseFiles.Parse(ProgramData, Trial("2026-11-18T10:00:00", "2026-11-25T00:00:00")) }, Now),
                        w => w.Contains("new 7-day trial"));

    [Theory]
    [InlineData(unchecked((int)0x98110724), "")]
    [InlineData(0, "Target system reports a fatal error ... Unknown error 2551252772")]
    [InlineData(0, "Error 0x98110724")]
    public void TheLicenseErrorIsRecognised(int hr, string msg) => Assert.True(LicenseFiles.IsLicenseError(hr, msg));

    [Fact]
    public void OtherErrorsAreNoLicenseError() => Assert.False(LicenseFiles.IsLicenseError(unchecked((int)0x80004005), "Unspecified error"));

    [Fact]
    public void TheMissingLicenseIsTakenFromTheRuntimeMessage()
    {
        var m = LicenseFiles.Missing(new[] { "License Violation: License 'TC3 NC PTP' not found, Requested by 'Axis 1'", "other" });
        Assert.Equal("TC3 NC PTP (requested by 'Axis 1')", Assert.Single(m));
    }

    [Fact]
    public void TheHintNamesTheMissingLicenseAndTheTrialRule()
    {
        var h = LicenseFiles.ActivationHint(new List<string> { "TC3 NC PTP" }, new List<LicenseFiles.Info>(), Now);
        Assert.Contains("0x98110724", h);
        Assert.Contains("TC3 NC PTP", h);
        Assert.Contains("new trial", h);
        Assert.Contains("Never copy", h);
    }
}
