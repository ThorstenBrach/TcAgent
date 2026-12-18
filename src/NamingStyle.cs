// Naming style of new identifiers (internal#594): with or without type prefixes ("Hungarian notation").
//
//   auto      as in the project (default): TcAgent counts the names of the PLC project (POUs, DUTs, GVLs, interfaces and their
//             variables) and follows what most of them use; with a mixed or almost empty project the agent asks the user once
//   plain     without prefixes: MotorFB, AxisStateEnum, Speed, Ready (the style of the TcAgent PLC library)
//   prefixed  with prefixes (Beckhoff style): FB_Motor, E_AxisState, ST_Data, GVL_IO; fSpeed, bReady, nCount, stData, fbTimer
//
// Where the setting comes from (later wins): default auto · TCAGENT_NAMING_STYLE (settings window, page "Code style") ·
// <solution>\.tcagent\config.json "namingStyle" (per project, versioned with Git). Existing names are never renamed because of
// the setting - only new or changed identifiers follow it. tc_coding_rules shows the effective style, tc_test_skeleton names
// the TcUnit enable bools with it (RunSuite / Run_<Test> or bRunSuite / bRun_<Test>).
//
// SPDX-License-Identifier: MIT
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace TcAgent;

public static class NamingStyle
{
    public enum Style { Auto, Plain, Prefixed }

    public const string EnvKey = "TCAGENT_NAMING_STYLE", ConfigKey = "namingStyle";

    /// <summary>Share of prefixed names from which a project counts as "with prefixes" (and 1 - it as "without").</summary>
    public const double Threshold = 0.7;
    /// <summary>Fewer counted names than this: the project is too empty to decide.</summary>
    public const int MinNames = 10;

    /// <summary>auto | plain | prefixed (also: without/none/off, with/on/hungarian, empty = null).</summary>
    public static Style? Parse(string v) => (v ?? "").Trim().ToLowerInvariant() switch
    {
        "" => null,
        "auto" or "project" or "detect" => Style.Auto,
        "plain" or "without" or "none" or "off" or "noprefix" or "no-prefix" or "no prefixes" => Style.Plain,
        "prefixed" or "with" or "on" or "prefix" or "prefixes" or "hungarian" or "beckhoff" => Style.Prefixed,
        _ => throw new ArgumentException($"naming style '{v}': auto, plain or prefixed")
    };

    public static string Name(Style s) => s switch { Style.Plain => "plain", Style.Prefixed => "prefixed", _ => "auto" };

    // ------------------------------------------------------------------ detection (pure, unit-tested)
    public sealed class Detection
    {
        public int Prefixed, Plain, Files;
        public readonly List<string> PrefixedExamples = new(), PlainExamples = new();
        public int Total => Prefixed + Plain;
        public double Share => Total == 0 ? 0 : (double)Prefixed / Total;
        /// <summary>The style most names use, or null if the project is mixed or has too few names.</summary>
        public Style? Result => Total < MinNames ? null : Share >= Threshold ? Style.Prefixed : Share <= 1 - Threshold ? Style.Plain : null;

        public void Add(bool prefixed, string name)
        {
            if (prefixed) { Prefixed++; if (PrefixedExamples.Count < 5 && !PrefixedExamples.Contains(name)) PrefixedExamples.Add(name); }
            else { Plain++; if (PlainExamples.Count < 5 && !PlainExamples.Contains(name)) PlainExamples.Add(name); }
        }

        public string Summary() =>
            Total == 0 ? "no names found" :
            $"{Prefixed} of {Total} names with prefixes{(PrefixedExamples.Count > 0 ? " (e.g. " + string.Join(", ", PrefixedExamples) + ")" : "")}, " +
            $"{Plain} without{(PlainExamples.Count > 0 ? " (e.g. " + string.Join(", ", PlainExamples) + ")" : "")}";
    }

    static readonly Regex ObjectPrefix = new(@"^(FB|FC|F|FUN|PRG|P|ST|DUT|E|T|U|I|ITF|GVL|GL|PL|PRM)_[A-Za-z0-9]", RegexOptions.Compiled);

    /// <summary>Names TwinCAT, IEC or libraries give and that say nothing about the project's own style.</summary>
    static readonly HashSet<string> Neutral = new(StringComparer.OrdinalIgnoreCase)
    {
        "MAIN", "GVL", "Global_Version", "Parameters", "ParameterList", "FB_init", "FB_exit", "FB_reinit", "FB_postinit",
        "bInitRetains", "bInCopyCode", "Constants", "TaskInfo"
    };

    /// <summary>Is an object name (POU, DUT, GVL, interface) prefixed? null = does not count.</summary>
    public static bool? IsPrefixedObject(string name)
    {
        if (string.IsNullOrEmpty(name) || name.Length < 3 || Neutral.Contains(name)) return null;
        return ObjectPrefix.IsMatch(name);
    }

    static readonly string[] Elementary =
    {
        "BOOL", "BYTE", "WORD", "DWORD", "LWORD", "SINT", "USINT", "INT", "UINT", "DINT", "UDINT", "LINT", "ULINT", "REAL", "LREAL",
        "TIME", "LTIME", "DATE", "TOD", "TIME_OF_DAY", "DT", "DATE_AND_TIME", "LDATE", "LTOD", "LDT", "STRING", "WSTRING", "BIT"
    };

    static bool Is(string type, params string[] names) => names.Any(n => type.Equals(n, StringComparison.OrdinalIgnoreCase));

    /// <summary>Is a variable name prefixed? The prefix must fit the type (bReady : BOOL, nCount : INT, fbTimer : TON ...), so a
    /// plain name that happens to start with a lower-case letter (isReady, speed) does not count as prefixed. null = does not
    /// count (one or two letters, a name TwinCAT gives).</summary>
    public static bool? IsPrefixedVariable(string name, string type)
    {
        if (string.IsNullOrEmpty(name)) return null;
        var n = name.TrimStart('_');
        if (n.Length < 3 || Neutral.Contains(n)) return null;
        var t = Regex.Replace((type ?? "").Trim(), @"\s*\(.*$|\s*\[.*$|\s*:=.*$", "").Trim();
        var tu = t.ToUpperInvariant();
        bool elementary = Elementary.Contains(tu) || tu.StartsWith("STRING") || tu.StartsWith("WSTRING");
        var m = Regex.Match(n, @"^([a-z]+)([A-Z0-9_].*)$");
        if (!m.Success) return false;
        var p = m.Groups[1].Value;
        bool? fits = p switch
        {
            "b" or "x" => Is(tu, "BOOL", "BIT"),
            "n" or "i" or "di" or "ui" or "udi" or "si" or "usi" or "li" or "uli" or "w" or "dw" or "lw" or "by" or "u" =>
                Is(tu, "SINT", "USINT", "INT", "UINT", "DINT", "UDINT", "LINT", "ULINT", "BYTE", "WORD", "DWORD", "LWORD"),
            "f" or "r" or "lr" => Is(tu, "REAL", "LREAL"),
            "s" or "ws" => tu.StartsWith("STRING") || tu.StartsWith("WSTRING") || tu.StartsWith("T_MAXSTRING"),
            "t" or "tim" => Is(tu, "TIME", "LTIME") || tu is "TON" or "TOF" or "TP",
            "d" or "dt" or "tod" => Is(tu, "DATE", "DT", "DATE_AND_TIME", "TOD", "TIME_OF_DAY", "LDATE", "LDT", "LTOD"),
            "a" or "arr" => tu.StartsWith("ARRAY"),
            "p" or "ptr" => tu.StartsWith("POINTER"),
            "ref" => tu.StartsWith("REFERENCE"),
            "e" or "st" or "fb" or "ip" or "itf" or "h" => !elementary && !tu.StartsWith("ARRAY") && !tu.StartsWith("POINTER"),
            _ => (bool?)null
        };
        // an unknown lower-case start (isReady, maxSpeed) is a plain name; a known prefix on a type it does not fit
        // (nState : E_State) is neither - it does not count
        return fits switch { null => false, true => true, false => null };
    }

    static readonly Regex Head = new(@"^\s*(?:\{[^}]*\}\s*)*(FUNCTION_BLOCK|FUNCTION|PROGRAM|INTERFACE|TYPE|METHOD|PROPERTY)\b(?:\s+(?:PUBLIC|PRIVATE|PROTECTED|INTERNAL|FINAL|ABSTRACT))*\s+(\w+)",
                                     RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.Compiled);

    /// <summary>Counts the names of one declaration (a POU, DUT, GVL or interface; methods and properties count only by their
    /// variables, since they have no prefix in either style). objectName: the name from the file (a GVL has no header).</summary>
    public static void Count(Detection d, string declaration, string objectName = null, bool isObject = true)
    {
        var decl = declaration ?? "";
        var h = Head.Match(decl);
        var kind = h.Success ? h.Groups[1].Value.ToUpperInvariant() : null;
        if (isObject && kind is not ("METHOD" or "PROPERTY"))
        {
            var name = h.Success && kind != "TYPE" ? h.Groups[2].Value : objectName ?? (h.Success ? h.Groups[2].Value : null);
            if (IsPrefixedObject(name) is bool po) d.Add(po, name);
        }
        // members of a STRUCT count like variables; enum values do not
        var text = Regex.Replace(decl, @"^\s*STRUCT\b.*$", "VAR", RegexOptions.IgnoreCase | RegexOptions.Multiline);
        text = Regex.Replace(text, @"^\s*END_STRUCT\b.*$", "END_VAR", RegexOptions.IgnoreCase | RegexOptions.Multiline);
        foreach (var v in TestSkeleton.ParseVars(text))
            if (IsPrefixedVariable(v.Name, v.Type) is bool pv) d.Add(pv, v.Name);
    }

    /// <summary>Counts the names in the PLC source files of the enabled PLC projects below the solution folder (.TcPOU, .TcDUT,
    /// .TcGVL, .TcIO; not the libraries).</summary>
    public static Detection Detect(string solutionDir, int maxFiles = 3000)
    {
        var d = new Detection();
        if (string.IsNullOrEmpty(solutionDir) || !Directory.Exists(solutionDir)) return d;
        var opt = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 12, IgnoreInaccessible = true };
        var roots = KnowledgeLayers.PlcProjects(solutionDir).Where(p => !p.Disabled).Select(p => Path.GetDirectoryName(p.File)!)
                                   .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var root in roots)
        {
            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(root, "*.*", opt).ToList(); } catch { continue; }
            foreach (var f in files)
            {
                if (d.Files >= maxFiles) return d;
                var ext = Path.GetExtension(f).ToLowerInvariant();
                if (ext is not (".tcpou" or ".tcdut" or ".tcgvl" or ".tcio")) continue;
                var rel = f[root.Length..];
                if (Regex.IsMatch(rel, @"[\\/](_Libraries|_Boot|_CompileInfo|bin|obj)[\\/]", RegexOptions.IgnoreCase)) continue;
                try { CountFile(d, File.ReadAllText(f), Path.GetFileNameWithoutExtension(f)); d.Files++; } catch { }
            }
        }
        return d;
    }

    /// <summary>Counts one PLC source file (XML): the object's declaration and those of its methods and properties.</summary>
    public static void CountFile(Detection d, string xml, string fileName)
    {
        bool first = true;
        foreach (Match m in Regex.Matches(xml ?? "", @"<Declaration><!\[CDATA\[(.*?)\]\]></Declaration>", RegexOptions.Singleline))
        {
            Count(d, m.Groups[1].Value, first ? fileName : null, first);
            first = false;
        }
    }

    // ------------------------------------------------------------------ effective style
    public sealed record Effective(Style Style, string Source, Detection Detection)
    {
        /// <summary>auto and the project did not decide: the agent asks the user once.</summary>
        public bool Undecided => Style == Style.Auto;
    }

    public static Style? ProjectSetting(string solutionDir)
    {
        try { return Parse(KnowledgeLayers.ReadConfig(solutionDir)?[ConfigKey]?.ToString()); } catch { return null; }
    }

    public static Style? UserSetting()
    {
        try { return Parse(Environment.GetEnvironmentVariable(EnvKey)); } catch { return null; }
    }

    /// <summary>The style for new names: project setting, then the user's setting, then detection (auto). Undecided stays Auto.</summary>
    public static Effective Resolve(string solutionDir, Func<string, Detection> detect = null)
    {
        var proj = ProjectSetting(solutionDir);
        var user = UserSetting();
        if (proj is Style ps && ps != Style.Auto) return new Effective(ps, "project setting (.tcagent\\config.json \"namingStyle\")", null);
        if (proj == null && user is Style us && us != Style.Auto) return new Effective(us, $"your setting ({EnvKey})", null);
        var d = (detect ?? (s => Detect(s)))(solutionDir);
        return d.Result is Style r ? new Effective(r, "detected in the project: " + d.Summary(), d)
                                   : new Effective(Style.Auto, (d.Total < MinNames ? "too few names to decide: " : "mixed project: ") + d.Summary(), d);
    }

    /// <summary>Saves the style of the project in .tcagent\config.json (auto removes the key). Returns the file.</summary>
    public static string SetProject(string solutionDir, Style style)
    {
        var root = KnowledgeLayers.ProjectRoot(solutionDir) ?? throw new Exception("No solution open - the project's naming style is stored in <solution>\\.tcagent\\config.json");
        var f = Path.Combine(root, "config.json");
        var cfg = KnowledgeLayers.ReadConfig(solutionDir) ?? new JsonObject();
        if (style == Style.Auto) cfg.Remove(ConfigKey); else cfg[ConfigKey] = Name(style);
        Directory.CreateDirectory(root);
        File.WriteAllText(f, cfg.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        return f;
    }

    // ------------------------------------------------------------------ command line
    /// <summary>TcAgent.exe naming [--solution &lt;sln or folder&gt;] [--json] - the effective naming style of a solution (for
    /// the extension, e.g. the inline completions, and pipelines). JSON: {"style":"plain|prefixed|auto","undecided":bool,
    /// "source":"...","project":..,"user":..,"detected":{"prefixed":n,"plain":n,"files":n,"examples":{...}}}.</summary>
    public static int RunCli(string[] args)
    {
        string solution = null; bool json = false;
        for (int i = 1; i < args.Length; i++)
            switch (args[i].ToLowerInvariant())
            {
                case "--solution" when i + 1 < args.Length: solution = args[++i]; break;
                case "--json": json = true; break;
                default:
                    Console.Error.WriteLine("Error: unknown option " + args[i]);
                    Console.Error.WriteLine("TcAgent.exe naming [--solution <sln or folder>] [--json]");
                    return 2;
            }
        string dir = solution == null ? null : Directory.Exists(solution) ? Path.GetFullPath(solution) : Path.GetDirectoryName(Path.GetFullPath(solution));
        var e = Resolve(dir);
        if (!json) { Console.WriteLine(Text(e)); return 0; }
        var o = new JsonObject
        {
            ["style"] = Name(e.Style), ["undecided"] = e.Undecided, ["source"] = e.Source,
            ["project"] = ProjectSetting(dir) is Style p ? Name(p) : null, ["user"] = UserSetting() is Style u ? Name(u) : null
        };
        if (e.Detection is { } d)
            o["detected"] = new JsonObject
            {
                ["prefixed"] = d.Prefixed, ["plain"] = d.Plain, ["files"] = d.Files,
                ["examples"] = new JsonObject
                {
                    ["prefixed"] = new JsonArray(d.PrefixedExamples.Select(x => (JsonNode)x).ToArray()),
                    ["plain"] = new JsonArray(d.PlainExamples.Select(x => (JsonNode)x).ToArray())
                }
            };
        Console.WriteLine(o.ToJsonString());
        return 0;
    }

    // ------------------------------------------------------------------ TcUnit enable bools
    /// <summary>The enable bool of a suite: RunSuite (plain) or bRunSuite (prefixed, and auto as before).</summary>
    public static string RunSuiteVar(Style s) => s == Style.Plain ? "RunSuite" : "bRunSuite";
    public static string RunTestVar(Style s, string test) => (s == Style.Plain ? "Run_" : "bRun_") + test;

    // ------------------------------------------------------------------ text for the agent (tc_coding_rules)
    public static string Text(Effective e)
    {
        var sb = new StringBuilder();
        string head = e.Style switch
        {
            Style.Plain => "Naming style: WITHOUT prefixes",
            Style.Prefixed => "Naming style: WITH prefixes",
            _ => "Naming style: not decided"
        };
        sb.AppendLine($"{head} ({e.Source}).");
        switch (e.Style)
        {
            case Style.Plain:
                sb.AppendLine("- New POUs/DUTs/GVLs without type prefixes (no FB_, ST_, E_, I_, GVL_ ...): function blocks end in FB (MotorFB), " +
                              "enums in Enum (AxisStateEnum); structs, interfaces and lists get a plain descriptive name.");
                sb.AppendLine("- New variables without type prefixes: Speed, Ready, Count, Data, Timer - not fSpeed, bReady, nCount, stData, fbTimer.");
                break;
            case Style.Prefixed:
                sb.AppendLine("- New POUs/DUTs/GVLs with prefixes: FB_, F_ (function), PRG_, ST_ (struct), E_ (enum), I_ (interface), T_/U_ (alias/union), GVL_.");
                sb.AppendLine("- New variables with type prefixes: b BOOL, n integer, f REAL/LREAL, s STRING, t TIME, a ARRAY, p POINTER, ref REFERENCE, " +
                              "e enum, st struct, fb FB instance, ip interface. Methods and properties have no prefix.");
                break;
            default:
                sb.AppendLine("- Before you write the first new name: ask the user once with tc_ask_user whether new names get type prefixes " +
                              "(options: \"Without prefixes (MotorFB, Speed)\" / \"With prefixes (FB_Motor, fSpeed)\"), then save the answer for this " +
                              "project with tc_coding_rules_add namingStyle=plain|prefixed. Until then follow the code you are changing.");
                break;
        }
        sb.AppendLine("- Never rename existing names because of this style; only new or changed identifiers follow it (a rename to the other " +
                      "style only on request, with tc_refactor). Names given by TwinCAT, IEC or libraries stay as they are (FB_init, bInCopyCode, " +
                      "F_TRIG, TcUnit.FB_TestSuite, library types).");
        sb.AppendLine($"- TcUnit enable bools: {(e.Style == Style.Prefixed ? "bRunSuite / bRun_<TestMethod>" : "RunSuite / Run_<TestMethod>")}; " +
                      "a suite that already has its enable bools keeps their spelling (both are recognized).");
        sb.Append("- Coding guidelines below win in details (e.g. a different prefix table). The user changes the style in the TcAgent settings " +
                  $"(page Code style, {EnvKey}) or per project in .tcagent\\config.json \"{ConfigKey}\" (auto | plain | prefixed).");
        return sb.ToString();
    }
}
