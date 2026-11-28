// Writing the audit log (one JSON line per changing or failed call). A write that fails is never silent: it is logged as
// "ERROR Audit: ..." in the daily log (tc_policy action=audit_check reads it) and counted for tc_status / tc_policy.
//
// SPDX-License-Identifier: MIT
namespace TcAgent;

public static class AuditLog
{
    static readonly object gate = new();
    static int written, failed;
    static string lastError;
    static DateTime lastErrorTime;

    /// <summary>TCAGENT_AUDIT or %LOCALAPPDATA%\TcAgent\audit.jsonl - the same for every client (chat, CLI, desktop apps).</summary>
    public static string DefaultPath()
    {
        var env = Environment.GetEnvironmentVariable("TCAGENT_AUDIT");
        return !string.IsNullOrWhiteSpace(env) ? env.Trim()
             : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TcAgent", "audit.jsonl");
    }

    /// <summary>Appends one line (shared with the other TcAgent processes). false = failed: logged as error and counted.</summary>
    public static bool Append(string path, string line)
    {
        try
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            SharedFile.Append(path, line.EndsWith('\n') ? line : line + Environment.NewLine);
            lock (gate) written++;
            return true;
        }
        catch (Exception ex) { Failed(path, ex.Message); return false; }
    }

    /// <summary>A write that did not happen (also one that failed before the file was reached).</summary>
    public static void Failed(string path, string message)
    {
        lock (gate) { failed++; lastError = message; lastErrorTime = DateTime.Now; }
        Log.Error($"Audit: writing {path} failed - {message}");
    }

    public static (int Written, int Failed, string LastError, DateTime LastErrorTime) Counts
    {
        get { lock (gate) return (written, failed, lastError, lastErrorTime); }
    }

    /// <summary>Line for tc_status and tc_policy: where the audit goes, and loudly when a write failed.</summary>
    public static string StatusLine(string path)
    {
        var c = Counts;
        var s = $"Audit log: {path} ({c.Written} entr{(c.Written == 1 ? "y" : "ies")} written by this process)";
        if (c.Failed > 0)
            s += $"\nAUDIT WRITE FAILED {c.Failed} time(s) - last at {c.LastErrorTime:HH:mm:ss}: {c.LastError}. Changing calls of this process " +
                 "may be missing in the audit log; tell the person (the daily log has the details: ERROR Audit).";
        if (PackageIdentity.FamilyName is { } pkg)
        {
            s += $"\nThis TcAgent runs inside the package {pkg}: Windows redirects %LOCALAPPDATA% for it - new files under %LOCALAPPDATA%\\TcAgent " +
                 "go to the package's private copy, existing ones are changed in place; the private copy is merged at start (logs\\package-merge.log).";
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var copy = Path.Combine(PackageIdentity.RedirectedRoot(local, pkg), "audit.jsonl");
            bool defaultFile;
            try { defaultFile = string.Equals(Path.GetFullPath(path ?? ""), Path.Combine(local, "TcAgent", "audit.jsonl"), StringComparison.OrdinalIgnoreCase); }
            catch { defaultFile = false; }
            if (defaultFile)                    // an own TCAGENT_AUDIT elsewhere is not redirected the same way
                s += File.Exists(copy)
                ? $"\nThe package has its own copy of audit.jsonl ({copy}): this process's entries land there and reach the real file at the next start."
                : "\nThe package has no own copy of audit.jsonl: this process writes the real file, and tc_policy action=audit_check sees every process.";
        }
        return s;
    }

    /// <summary>For the tests.</summary>
    public static void ResetCounts() { lock (gate) { written = 0; failed = 0; lastError = null; } }
}
