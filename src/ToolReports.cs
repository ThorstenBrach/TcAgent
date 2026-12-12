// What the tools tell about the state of a project or a PLC - without IDE or ADS, so it can be tested.
// SPDX-License-Identifier: MIT
using System.Text.RegularExpressions;

namespace TcAgent;

public static class ToolReports
{
    /// <summary>Whether a login loaded something, from OnlineChangeCnt and AppTimestamp before and after it.</summary>
    public static string LoadReport((uint? onlineChanges, uint? timestamp)? before, (uint? onlineChanges, uint? timestamp)? after)
    {
        var (c0, t0) = before ?? (null, null);
        var (c1, t1) = after ?? (null, null);
        if (c1 == null || t1 == null) return "Loaded: unknown, OnlineChangeCnt and AppTimestamp are not readable.";
        if (c0 == null || t0 == null) return $"Loaded: unknown, there was nothing to compare with (now OnlineChangeCnt {c1}, AppTimestamp {t1}).";
        if (c1 > c0) return $"Loaded: online change (OnlineChangeCnt {c0} -> {c1}).";
        if (t1 != t0 || c1 < c0) return $"Loaded: full download (AppTimestamp {t0} -> {t1}, OnlineChangeCnt {c0} -> {c1}).";
        return $"Loaded: nothing (OnlineChangeCnt {c1} and AppTimestamp unchanged).";
    }

    /// <summary>The .hmiproj entries of a solution file, as full paths.</summary>
    public static IEnumerable<string> HmiProjectsOf(string solutionText, string solutionDir) =>
        Regex.Matches(solutionText, @"""([^""]+\.hmiproj)""", RegexOptions.IgnoreCase)
             .Select(m => Path.GetFullPath(Path.Combine(solutionDir, m.Groups[1].Value)));

    public static bool MentionsTwinCatProject(string solutionText) =>
        solutionText.Contains(".tsproj", StringComparison.OrdinalIgnoreCase) || solutionText.Contains(".tspproj", StringComparison.OrdinalIgnoreCase);

    /// <summary>Project kind (DTE Project.Kind) of a TwinCAT project (.tsproj).</summary>
    public const string TwinCatProjectKind = "{B1E792BE-AA5F-4E3C-8C82-674BF9C0715B}";

    /// <summary>Whether a DTE project is a TwinCAT project (.tsproj/.tspproj), from its kind or its file name.</summary>
    public static bool IsTwinCatProject(string kind, string fileName) =>
        string.Equals(kind, TwinCatProjectKind, StringComparison.OrdinalIgnoreCase)
        || (fileName ?? "").EndsWith(".tsproj", StringComparison.OrdinalIgnoreCase)
        || (fileName ?? "").EndsWith(".tspproj", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Why no TwinCAT project could be bound (public #9, internal #539), null = nothing to explain. unreachable: TwinCAT
    /// projects that are in the solution but whose automation interface could not be reached, with the HRESULT of the
    /// QueryInterface (0 = unknown). plcOnly: PLC projects (.plcproj) that are open without a TwinCAT project.
    /// </summary>
    public static string NoTwinCatProjectReason(IReadOnlyList<(string name, int hresult)> unreachable, IReadOnlyList<string> plcOnly,
                                                bool serverIs64Bit, bool ideIs32Bit)
    {
        if (unreachable is { Count: > 0 })
        {
            var (name, hr) = unreachable[0];
            var code = hr != 0 ? $" (HRESULT 0x{hr:X8})" : "";
            var cross = serverIs64Bit && ideIs32Bit;
            return $"the solution contains the TwinCAT project '{name}', but TcAgent cannot reach its automation interface (ITcSysManager){code}. " +
                   (cross
                       ? "TcAgent runs as a 64-bit process and the IDE is 32-bit: the TwinCAT automation interface is then only reachable " +
                         "when it is registered for 64-bit as well. Run 'TcAgent.exe doctor' and see 'TwinCAT automation interface not " +
                         "registered for 64-bit' in docs/INSTALLATION.md (troubleshooting)."
                       : "Run 'TcAgent.exe doctor'; if the project is still loading, wait and retry.");
        }
        if (plcOnly is { Count: > 0 })
            return $"only a PLC project is open ('{plcOnly[0]}'), without a TwinCAT project (.tsproj). TcAgent works with the TwinCAT " +
                   "project that contains the PLC project: open the .sln or .tsproj instead of the .plcproj alone.";
        return null;
    }
}
