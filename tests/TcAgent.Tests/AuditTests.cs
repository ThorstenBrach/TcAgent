// Tests for the audit log (AuditLog.cs, SharedFile.cs) and tc_policy action=audit_check (AuditCheck.cs): parallel writers,
// the file a chat-started process writes to, failed writes that are never silent, and the reasons of the check.
//
// SPDX-License-Identifier: MIT
using Xunit;

namespace TcAgent.Tests;

[Collection("audit")]
public sealed class AuditTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "tcagent-audit-" + Guid.NewGuid().ToString("N"));
    readonly string oldAudit = Environment.GetEnvironmentVariable("TCAGENT_AUDIT");
    readonly string oldClient = Environment.GetEnvironmentVariable("TCAGENT_CLIENT");

    public AuditTests() { Directory.CreateDirectory(dir); AuditLog.ResetCounts(); }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("TCAGENT_AUDIT", oldAudit);
        Environment.SetEnvironmentVariable("TCAGENT_CLIENT", oldClient);
        PackageIdentity.FamilyOverride = null;
        AuditLog.ResetCounts();
        try { Directory.Delete(dir, true); } catch { }
    }

    [Fact]
    public void TwoWritersAppendInParallelWithoutLosingLines()
    {
        var f = Path.Combine(dir, "audit.jsonl");
        // two writers with their own file handles, as two TcAgent processes have
        Parallel.For(0, 2, w =>
        {
            for (int i = 0; i < 300; i++) Assert.True(AuditLog.Append(f, $"{{\"tool\":\"tc_save\",\"w\":{w},\"i\":{i}}}"));
        });
        var lines = SharedFile.ReadLines(f);
        Assert.Equal(600, lines.Count);
        Assert.All(lines, l => Assert.Matches(@"^\{""tool"":""tc_save"",""w"":[01],""i"":\d+\}$", l));
        Assert.Equal(300, lines.Count(l => l.Contains("\"w\":0")));
        Assert.Equal(600, AuditLog.Counts.Written);
        Assert.Equal(0, AuditLog.Counts.Failed);
    }

    [Fact]
    public void AppendWhileAReaderHoldsTheFileOpen()
    {
        var f = Path.Combine(dir, "audit.jsonl");
        File.WriteAllText(f, "");
        using var reader = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);   // audit_check, the settings window
        Assert.True(AuditLog.Append(f, "{\"tool\":\"tc_save\"}"));
        Assert.Single(SharedFile.ReadLines(f));
    }

    [Fact]
    public void ChatStartedProcessWritesTheDefaultFile()
    {
        Environment.SetEnvironmentVariable("TCAGENT_CLIENT", "chat:claude");
        Environment.SetEnvironmentVariable("TCAGENT_AUDIT", null);
        Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TcAgent", "audit.jsonl"),
                     AuditLog.DefaultPath());
        // a client-specific TCAGENT_AUDIT wins, and the entry lands exactly there (folder created)
        var own = Path.Combine(dir, "sub", "audit.jsonl");
        Environment.SetEnvironmentVariable("TCAGENT_AUDIT", own);
        Assert.Equal(own, AuditLog.DefaultPath());
        Assert.True(AuditLog.Append(AuditLog.DefaultPath(), "{\"tool\":\"tc_plc_write\",\"client\":\"chat:claude\"}"));
        Assert.Contains("chat:claude", File.ReadAllText(own));
        Environment.SetEnvironmentVariable("TCAGENT_AUDIT", "  ");
        Assert.EndsWith(Path.Combine("TcAgent", "audit.jsonl"), AuditLog.DefaultPath());
    }

    [Fact]
    public void FailedWriteIsLoggedCountedAndShown()
    {
        var notAFile = Path.Combine(dir, "isadir");
        Directory.CreateDirectory(notAFile);                   // appending to a folder fails
        int before;
        lock (Log.Lines) before = Log.Lines.Count;
        Assert.False(AuditLog.Append(notAFile, "{\"tool\":\"tc_save\"}"));
        var c = AuditLog.Counts;
        Assert.Equal(1, c.Failed);
        Assert.NotNull(c.LastError);
        lock (Log.Lines) Assert.Contains(Log.Lines.Skip(before), l => l.StartsWith("ERROR Audit: writing " + notAFile));
        var status = AuditLog.StatusLine(notAFile);
        Assert.Contains("AUDIT WRITE FAILED 1 time(s)", status);
        Assert.DoesNotContain("AUDIT WRITE FAILED", AuditLogStatusAfterReset(notAFile));
    }

    static string AuditLogStatusAfterReset(string path) { AuditLog.ResetCounts(); return AuditLog.StatusLine(path); }

    [Fact]
    public void StatusNamesThePackageOfThisProcess()
    {
        PackageIdentity.FamilyOverride = "SomeClient_abc123";
        Assert.Contains("inside the package SomeClient_abc123", AuditLog.StatusLine("x"));
        Assert.Equal(Path.Combine("L", "Packages", "SomeClient_abc123", "LocalCache", "Local", "TcAgent"),
                     PackageIdentity.RedirectedRoot("L", "SomeClient_abc123"));
    }

    // ---- audit_check

    static readonly DateTime Day = new(2026, 11, 20);

    string Root(string name = "TcAgent")
    {
        var r = Path.Combine(dir, name);
        Directory.CreateDirectory(Path.Combine(r, "logs"));
        return r;
    }

    static void LogLines(string root, params string[] lines) =>
        File.WriteAllLines(Path.Combine(root, "logs", $"tcagent-{Day:yyyyMMdd}.log"), lines);

    static string Entry(string time, string tool, int pid, bool ok = true) =>
        $"{{\"time\":\"2026-11-20T{time}+01:00\",\"tool\":\"{tool}\",\"class\":\"ProjectWrite\",\"ok\":{(ok ? "true" : "false")},\"pid\":{pid}}}";

    static string[] Start(int pid, string client) => new[]
    {
        $"08:00:00.000 [{pid} {client}] TcAgent 0.57.0 started (pid {pid})",
        $"08:00:00.010 [{pid} {client}] Policy: targets=[127.0.0.1.1.1] mode=Agent audit=AUDIT",
    };

    [Fact]
    public void AuditedCallsAreNotMissing()
    {
        var r = Root();
        var audit = Path.Combine(r, "audit.jsonl");
        LogLines(r, Start(100, "chat:claude").Select(l => l.Replace("AUDIT", audit)).Concat(new[]
        {
            "09:00:00.000 [100 chat:claude] tc_save started",
            "09:00:00.200 [100 chat:claude] tc_save done (200 ms)",
            "09:00:01.000 [100 chat:claude] tc_tree started",
            "09:00:01.100 [100 chat:claude] tc_tree done (100 ms)",
        }).ToArray());
        File.WriteAllLines(audit, new[] { Entry("09:00:00.2100000", "tc_save", 100) });
        var report = AuditCheck.Run(audit, "2026-11-20", 100, new[] { r }, "");
        Assert.Contains("No changing or failed call is missing in the audit.", report);
        Assert.Contains("1 audit entries", report);
        Assert.DoesNotContain("NOTE: this check runs inside the package", report);
    }

    [Fact]
    public void FailedReadOnlyCallsAreNotListedAsMissing()
    {
        var r = Root();
        var audit = Path.Combine(r, "audit.jsonl");
        LogLines(r, Start(100, "chat:claude").Select(l => l.Replace("AUDIT", audit)).Concat(new[]
        {
            "09:00:00.000 [100 chat:claude] tc_plc_read started",
            "09:00:00.200 [100 chat:claude] ERROR tc_plc_read: item not found",
            "09:00:01.000 [100 chat:claude] ads_read started",
            "09:00:01.200 [100 chat:claude] ERROR ads_read: target not reachable",
            "09:00:02.000 [100 chat:claude] tc_task started [action=list]",
            "09:00:02.200 [100 chat:claude] ERROR tc_task: no TwinCAT project",
        }).ToArray());
        File.WriteAllText(audit, "");
        var report = AuditCheck.Run(audit, "2026-11-20", 100, new[] { r }, "");
        Assert.Contains("No changing or failed call is missing in the audit.", report);
    }

    [Fact]
    public void FailedChangingCallWithoutEntryIsMissing()
    {
        var r = Root();
        var audit = Path.Combine(r, "audit.jsonl");
        LogLines(r, Start(100, "chat:claude").Select(l => l.Replace("AUDIT", audit)).Concat(new[]
        {
            "09:00:00.000 [100 chat:claude] tc_save started",
            "09:00:00.200 [100 chat:claude] tc_save done (200 ms)",
            "09:00:01.000 [100 chat:claude] tc_plc_write started",
            "09:00:01.200 [100 chat:claude] ERROR tc_plc_write: item not found",
        }).ToArray());
        File.WriteAllLines(audit, new[] { Entry("09:00:00.2100000", "tc_save", 100) });
        var report = AuditCheck.Run(audit, "2026-11-20", 100, new[] { r }, "");
        Assert.Contains("MISSING in the audit: 1", report);
        Assert.Contains("tc_plc_write ERROR item not found", report);
        Assert.Contains("although this process wrote 1 other entries that day", report);
        Assert.DoesNotContain("write conflict", report);
    }

    [Fact]
    public void ProcessWithoutAnyEntrySaysSoInsteadOfGuessingAConflict()
    {
        var r = Root();
        var audit = Path.Combine(r, "audit.jsonl");
        LogLines(r, Start(200, "chat:claude").Select(l => l.Replace("AUDIT", audit)).Concat(new[]
        {
            "09:00:00.000 [200 chat:claude] tc_save started",
            "09:00:00.200 [200 chat:claude] tc_save done (200 ms)",
            "09:00:01.000 [200 chat:claude] tc_scope_new started",
            "09:00:01.300 [200 chat:claude] tc_scope_new done (300 ms)",
        }).ToArray());
        File.WriteAllLines(audit, new[] { Entry("07:00:00.0000000", "tc_save", 999) });
        var report = AuditCheck.Run(audit, "2026-11-20", 100, new[] { r }, "");
        Assert.Contains("MISSING in the audit: 2", report);
        Assert.Contains("no audit entries at all that day for this process (pid 200)", report);
        Assert.DoesNotContain("write conflict", report);
    }

    [Fact]
    public void AuditWriteErrorsOfTheProcessAreTheReason()
    {
        var r = Root();
        var audit = Path.Combine(r, "audit.jsonl");
        LogLines(r, Start(300, "chat:claude").Select(l => l.Replace("AUDIT", audit)).Concat(new[]
        {
            "09:00:00.000 [300 chat:claude] tc_save started",
            "09:00:00.200 [300 chat:claude] tc_save done (200 ms)",
            $"09:00:00.250 [300 chat:claude] ERROR Audit: writing {audit} failed - access denied",
        }).ToArray());
        File.WriteAllText(audit, "");
        var report = AuditCheck.Run(audit, "2026-11-20", 100, new[] { r }, "");
        Assert.Contains("writing the audit failed: writing", report);
        Assert.Contains("Audit write errors in the log (1)", report);
    }

    [Fact]
    public void InsideAPackageCallsOfOutsideProcessesAreNotReportedMissing()
    {
        // the check runs inside a package: the real path and the private copy show the same file
        var r = Root();
        var copy = Root(Path.Combine("Packages", "SomeClient_abc123", "LocalCache", "Local", "TcAgent"));
        var audit = Path.Combine(r, "audit.jsonl");
        LogLines(r, Start(400, "chat:claude").Select(l => l.Replace("AUDIT", audit))
            .Concat(Start(500, "").Select(l => l.Replace("[500 ]", "[500]").Replace("AUDIT", audit)))
            .Concat(new[]
            {
                "08:00:00.020 [500] Package: SomeClient_abc123 - %LOCALAPPDATA% is redirected for this process",
                "09:00:00.000 [400 chat:claude] tc_save started",
                "09:00:00.200 [400 chat:claude] tc_save done (200 ms)",
                "09:00:01.000 [500] tc_plc_write started",
                "09:00:01.200 [500] tc_plc_write done (200 ms)",
                "09:00:02.000 [500] tc_save started",
                "09:00:02.200 [500] tc_save done (200 ms)",
            }).ToArray());
        var lines = new[] { Entry("09:00:01.2100000", "tc_plc_write", 500) };
        File.WriteAllLines(audit, lines);
        File.WriteAllLines(Path.Combine(copy, "audit.jsonl"), lines);
        var report = AuditCheck.Run(audit, "2026-11-20", 100, new[] { r, copy }, "SomeClient_abc123");
        Assert.Contains("NOTE: this check runs inside the package SomeClient_abc123", report);
        Assert.Contains("the same content as", report);
        Assert.Contains("Not checked: 1 changing/failed calls of 1 process(es) outside the package (pids 400)", report);
        Assert.Contains("inside package SomeClient_abc123", report);
        // the packaged process itself is still checked: its tc_save has no entry
        Assert.Contains("MISSING in the audit: 1", report);
        Assert.Contains("pid 500 tc_save", report);
    }

    [Fact]
    public void InsideAPackageWithoutPrivateCopyTheRealFileIsCheckedCompletely()
    {
        // after the start-up merge the package has no own audit.jsonl: Windows reads the real file, nothing is hidden
        var r = Root();
        var copy = Root(Path.Combine("Packages", "SomeClient_abc123", "LocalCache", "Local", "TcAgent"));
        var audit = Path.Combine(r, "audit.jsonl");
        LogLines(r, Start(400, "chat:claude").Select(l => l.Replace("AUDIT", audit))
            .Concat(Start(500, "").Select(l => l.Replace("[500 ]", "[500]").Replace("AUDIT", audit)))
            .Concat(new[]
            {
                "08:00:00.020 [500] Package: SomeClient_abc123 - %LOCALAPPDATA% is redirected for this process",
                "09:00:00.000 [400 chat:claude] tc_save started",
                "09:00:00.200 [400 chat:claude] tc_save done (200 ms)",
                "09:00:01.000 [500] tc_plc_write started",
                "09:00:01.200 [500] tc_plc_write done (200 ms)",
            }).ToArray());
        File.WriteAllLines(audit, new[] { Entry("09:00:01.2100000", "tc_plc_write", 500) });
        var report = AuditCheck.Run(audit, "2026-11-20", 100, new[] { r, copy }, "SomeClient_abc123");
        Assert.Contains("The package has no private copy of audit.jsonl", report);
        Assert.DoesNotContain("cannot be read from here", report);
        Assert.DoesNotContain("Not checked:", report);
        // the outside process really has no entry - reported, not hidden
        Assert.Contains("MISSING in the audit: 1", report);
        Assert.Contains("pid 400 chat:claude tc_save", report);
    }
}
