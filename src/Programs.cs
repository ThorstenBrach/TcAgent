// Full paths of the programs TcAgent starts. A bare name such as "git" would also be looked up in the working directory of the
// process, and that is often a folder that came from somebody else (a solution). Pure logic, so the unit tests link this file.
//
// SPDX-License-Identifier: MIT
namespace TcAgent;

public static class Programs
{
    /// <summary>git from PATH, always with its full path (absolute PATH entries only).</summary>
    public static string Git => FindOnPath(Environment.GetEnvironmentVariable("PATH"), OperatingSystem.IsWindows() ? "git.exe" : "git", Path.PathSeparator)
                                ?? throw new InvalidOperationException("git not found - install Git for Windows");

    /// <summary>cmd.exe of the Windows folder.</summary>
    public static string Cmd => Path.Combine(Environment.SystemDirectory, "cmd.exe");

    /// <summary>The first absolute folder of path that contains file, as a full path; null when there is none.</summary>
    public static string FindOnPath(string path, string file, char separator)
    {
        foreach (var d in (path ?? "").Split(separator, StringSplitOptions.RemoveEmptyEntries))
            try
            {
                var f = Path.Combine(d.Trim().Trim('"'), file);
                if (Path.IsPathFullyQualified(f) && File.Exists(f)) return f;
            }
            catch (ArgumentException) { }
        return null;
    }
}
