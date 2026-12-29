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

    /// <summary>Where TwinCAT keeps the setting (Beckhoff: "transferred directly to the currently selected target system",
    /// "not saved in the TwinCAT project") - why it reads differently after a change of the target (TcAgent-internal#638).</summary>
    public const string AutostartStorage = "TwinCAT keeps this setting on the selected target system, not in the project: tc_save does not store it, every target has its own, " +
                                            "and activating in the IDE sets or removes it for all PLCs of the target (checkbox 'Autostart PLC Boot Project(s)').";

    /// <summary>After tc_activate: the PLC projects whose autostart was on for this target before and is off now; null when none.</summary>
    public static string? AutostartLost(string target, IReadOnlyDictionary<string, bool?> before, IReadOnlyDictionary<string, bool?> after)
    {
        var lost = before.Where(b => b.Value == true && after.TryGetValue(b.Key, out var now) && now == false).Select(b => b.Key).ToList();
        return lost.Count == 0 ? null
             : $"WARNING: boot project autostart of {string.Join(", ", lost)} was on for {target} before this activation and is off now. {AutostartStorage} " +
               "TcAgent did not switch it. Tell the user, and with their OK switch it on again: tc_boot_project autostart=true generate=true.";
    }

    /// <summary>Why a PLC port can end Invalid after tc_activate, and what to do (TcAgent-internal#557).
    /// autostart: boot project autostart of the PLC project (null = not readable); tmcFound: Port_NNN.tmc in the local boot folder
    /// (null = not checked, e.g. a remote target).</summary>
    public static string? InvalidPlcHint(string plcName, int port, string state, bool? autostart, bool? tmcFound)
    {
        if (!string.Equals(state, "Invalid", StringComparison.OrdinalIgnoreCase)) return null;
        var cause = tmcFound == false ? $"Port_{port}.tmc is missing in the boot folder of the runtime (LoadTMC error in the TwinCAT log)"
                  : autostart == false ? "boot project autostart is off, so the runtime loads no PLC program for this port"
                  : "the runtime could not load the PLC program (often Port_" + port + ".tmc missing / LoadTMC error in the TwinCAT log)";
        var autostartText = autostart switch { true => "on", false => "off", _ => "not readable" };
        return $"PLC port {port} ({plcName}) is Invalid: {cause}. Boot project autostart: {autostartText}. {AutostartStorage} " +
               $"Whether the boot project starts by itself is the user's choice - ask before switching it. Ways out: tc_plc_online login=true " +
               $"(loads the program; start=true runs it), or with the user's OK tc_boot_project plcPath=TIPC^{plcName} autostart=true generate=true and tc_activate again. " +
               "Check the error list (tc_errors) for LoadTMC messages if it stays Invalid.";
    }

    /// <summary>OTCID of a TIRT task from its XML: #x02010000 + Id*16 (the Id of the task, as the .tsproj stores it).</summary>
    public static string? TaskOtcid(string taskXml)
    {
        var m = Regex.Match(taskXml ?? "", @"#x0201[0-9a-fA-F]{4}\b");
        if (m.Success) return m.Value.ToLowerInvariant();
        var id = Regex.Match(taskXml ?? "", @"<Task\b[^>]*\bId=""(\d+)""");
        if (!id.Success) return null;
        var n = int.Parse(id.Groups[1].Value);
        return "#x" + (0x02010000 + n * 16).ToString("x8");
    }

    /// <summary>The task references (contexts) of PLC instances that use a TIRT task - by OTCID (when known) or by name
    /// (TcAgent-internal#556). instances: (instance path, its ProduceXml).</summary>
    public static List<string> TaskUsers(string taskName, string? taskOtcid, IEnumerable<(string Path, string Xml)> instances)
    {
        var users = new List<string>();
        foreach (var (path, xml) in instances)
            foreach (Match c in Regex.Matches(xml ?? "", @"<Context>(.*?)</Context>", RegexOptions.Singleline))
            {
                var name = Regex.Match(c.Groups[1].Value, @"<Name>([^<]*)</Name>").Groups[1].Value.Trim();
                var otcid = Regex.Match(c.Groups[1].Value, @"<OTCID>([^<]*)</OTCID>").Groups[1].Value.Trim();
                bool uses = (taskOtcid != null && string.Equals(otcid, taskOtcid, StringComparison.OrdinalIgnoreCase))
                            || string.Equals(name, taskName, StringComparison.OrdinalIgnoreCase);
                if (uses) users.Add($"{path} (task reference {(name.Length > 0 ? name : "?")})");
            }
        return users;
    }

    /// <summary>Values written with tc_xml_set that the item does not show afterwards: leaf elements of the written XML whose
    /// value is not found under the same element name in the XML read back (TcAgent-internal#556).</summary>
    public static List<string> NotApplied(string written, string after)
    {
        var missing = new List<string>();
        System.Xml.Linq.XDocument w, r;
        try { w = System.Xml.Linq.XDocument.Parse(written); r = System.Xml.Linq.XDocument.Parse(after); } catch { return missing; }
        var have = r.Descendants().Where(e => !e.HasElements)
                    .Select(e => (e.Name.LocalName.ToLowerInvariant(), e.Value.Trim().ToLowerInvariant())).ToHashSet();
        foreach (var e in w.Descendants().Where(e => !e.HasElements && e.Value.Trim().Length > 0))
            if (!have.Contains((e.Name.LocalName.ToLowerInvariant(), e.Value.Trim().ToLowerInvariant())))
                missing.Add($"{e.Name.LocalName}={e.Value.Trim()}");
        return missing;
    }

    /// <summary>Whether the runtime still runs what TcAgent downloaded last, from the saved state of that download.</summary>
    public static (bool, string?) CompareTestRunState(System.Text.Json.Nodes.JsonObject? s, string hash, uint? appTimestamp, uint? onlineChanges)
    {
        if (s == null) return (false, "TcAgent has not downloaded this project yet");
        // the last run ended with an infrastructure error (e.g. ADS 1810 right after an activation): download again (#559)
        if (s["infraError"] != null) return (false, $"the last run ended with an infrastructure error ({(string?)s["infraError"]})");
        if ((string?)s["hash"] != hash) return (false, "the code changed since the last download");
        if ((uint?)s["appTimestamp"] != appTimestamp || (uint?)s["onlineChanges"] != onlineChanges)
            return (false, "another program version was downloaded in the meantime");
        return (true, null);
    }

    /// <summary>ADS 1810 (server in invalid state): the runtime is not ready yet, e.g. right after an activation (#559).</summary>
    public static bool IsAdsNotReady(int? adsErrorCode, string message) =>
        adsErrorCode == 1810 || (adsErrorCode == null && (message ?? "").Contains("1810", StringComparison.Ordinal));

    /// <summary>The question of the IDE at login whether to create the application on the device / download it (#557).</summary>
    public static bool IsDownloadQuestion(string title, string text)
    {
        var t = (title + " " + text).ToLowerInvariant();
        return (t.Contains("download") || t.Contains("herunterladen") || t.Contains("laden"))
               && (t.Contains("does not exist") || t.Contains("existiert nicht") || t.Contains("nicht vorhanden") || t.Contains("create") || t.Contains("erzeugen")
                   || t.Contains("anlegen") || t.Contains("proceed") || t.Contains("fortfahren"));
    }

    /// <summary>The TIRT task a PLC task reference (.TcTTO) is bound to: &lt;LinkedTask&gt;TIRT^Name&lt;/LinkedTask&gt; in its XML, else null.</summary>
    public static string? BoundTaskName(string trefXml)
    {
        var m = Regex.Match(trefXml ?? "", @"<LinkedTask>\s*TIRT\^([^<]+?)\s*</LinkedTask>");
        return m.Success ? m.Groups[1].Value.Trim() : null;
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
