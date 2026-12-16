// Unit tests: tc_test_run downloads again after an infrastructure error and waits for ADS 1810 (TcAgent-internal#559).
// SPDX-License-Identifier: MIT
using System.Text.Json.Nodes;
using TcAgent;
using Xunit;

public class TestRunStateTests
{
    static JsonObject Saved(string? infra = null)
    {
        var s = new JsonObject { ["hash"] = "H", ["appTimestamp"] = 7u, ["onlineChanges"] = 2u };
        if (infra != null) s["infraError"] = infra;
        return s;
    }

    [Fact]
    public void TheSameDownloadNeedsNoNewOne() => Assert.True(ToolReports.CompareTestRunState(Saved(), "H", 7, 2).Item1);

    [Fact]
    public void AfterAnInfrastructureErrorTheNextRunDownloads()
    {
        var (ok, why) = ToolReports.CompareTestRunState(Saved("PLC did not stop"), "H", 7, 2);
        Assert.False(ok);
        Assert.Contains("infrastructure error (PLC did not stop)", why);
    }

    [Theory]
    [InlineData(null, "H", 7u, 2u, "not downloaded")]
    [InlineData("x", "Other", 7u, 2u, "code changed")]
    [InlineData("x", "H", 8u, 2u, "another program version")]
    [InlineData("x", "H", 7u, 3u, "another program version")]
    public void OtherReasonsForADownload(string? saved, string hash, uint ts, uint oc, string reason)
    {
        var (ok, why) = ToolReports.CompareTestRunState(saved == null ? null : Saved(), hash, ts, oc);
        Assert.False(ok);
        Assert.Contains(reason, why);
    }

    [Theory]
    [InlineData(1810, "", true)]
    [InlineData(null, "Server is in invalid state (AdsErrorCode 1810)", true)]
    [InlineData(1861, "timeout", false)]
    [InlineData(1861, "1810 in the text of another code", false)]
    public void Ads1810MeansNotReadyYet(int? code, string message, bool expected) =>
        Assert.Equal(expected, ToolReports.IsAdsNotReady(code, message));
}
