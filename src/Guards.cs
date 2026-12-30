// Checks of values that reach processes, the HTML report or a confirmation decision. Pure logic (no TwinCAT, no IDE),
// so the unit tests link this file.
//
//   tcpkg arguments    package ids, versions, feed names and options from a fixed set; feed sources as http(s) URL or
//                      folder; no quotes or shell characters (tcpkg is started without cmd.exe, these checks come on top)
//   confirmations      nobody could be asked = refused (running without a question needs TCAGENT_CONFIRM=off)
//   report links       only absolute http(s) links become clickable
//   report command     approval per solution and command text (the command of "report" in .tcagent\tcunit.json)
//
// SPDX-License-Identifier: MIT
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace TcAgent;

public static class Guards
{
    // IEC 61131-3 keywords, operators, standard functions and elementary types - TwinCAT refuses them as object names
    // (method "Add" -> "Name mismatch")
    static readonly HashSet<string> IecReserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "IF", "THEN", "ELSE", "ELSIF", "END_IF", "CASE", "OF", "END_CASE", "FOR", "TO", "BY", "DO", "END_FOR", "WHILE", "END_WHILE", "REPEAT",
        "UNTIL", "END_REPEAT", "EXIT", "RETURN", "CONTINUE", "JMP", "VAR", "VAR_INPUT", "VAR_OUTPUT", "VAR_IN_OUT", "VAR_GLOBAL", "VAR_TEMP",
        "VAR_STAT", "VAR_INST", "VAR_EXTERNAL", "END_VAR", "CONSTANT", "RETAIN", "PERSISTENT", "TYPE", "END_TYPE", "STRUCT", "END_STRUCT",
        "UNION", "END_UNION", "FUNCTION", "END_FUNCTION", "FUNCTION_BLOCK", "END_FUNCTION_BLOCK", "PROGRAM", "END_PROGRAM", "METHOD",
        "END_METHOD", "PROPERTY", "END_PROPERTY", "INTERFACE", "END_INTERFACE", "ACTION", "END_ACTION", "EXTENDS", "IMPLEMENTS", "THIS",
        "SUPER", "TRUE", "FALSE", "ARRAY", "POINTER", "REFERENCE", "AT", "NOT", "AND", "OR", "XOR", "MOD", "AND_THEN", "OR_ELSE",
        "ADD", "SUB", "MUL", "DIV", "MOVE", "SEL", "MAX", "MIN", "LIMIT", "MUX", "SHL", "SHR", "ROL", "ROR", "GT", "GE", "EQ", "NE", "LE", "LT",
        "ABS", "SQRT", "LN", "LOG", "EXP", "EXPT", "SIN", "COS", "TAN", "ASIN", "ACOS", "ATAN", "TRUNC", "SIZEOF", "ADR", "BITADR", "INDEXOF",
        "BOOL", "BYTE", "WORD", "DWORD", "LWORD", "SINT", "USINT", "INT", "UINT", "DINT", "UDINT", "LINT", "ULINT", "REAL", "LREAL", "TIME",
        "LTIME", "DATE", "TOD", "TIME_OF_DAY", "DT", "DATE_AND_TIME", "STRING", "WSTRING"
    };

    /// <summary>Why TwinCAT refused a name: an IEC keyword, operator, standard function or type - with a name that works
    /// (null if the name is not reserved).</summary>
    public static string ReservedNameHint(string name)
    {
        var n = (name ?? "").Trim();
        if (!IecReserved.Contains(n)) return null;
        var other = char.ToUpperInvariant(n[0]) + n.Substring(1).ToLowerInvariant() + "Value";
        return $"'{n}' is a reserved word of IEC 61131-3 (keyword, operator, standard function or type) and cannot be an object name - " +
               $"use another name, e.g. '{other}' or 'Do{char.ToUpperInvariant(n[0]) + n.Substring(1).ToLowerInvariant()}'.";
    }

    static readonly Regex Token = new(@"^[A-Za-z0-9._-]+$");
    // feed names of tcpkg may contain blanks ("Beckhoff Stable Feed"): words of [A-Za-z0-9._-] separated by one blank
    static readonly Regex FeedName = new(@"^[A-Za-z0-9._-]+( [A-Za-z0-9._-]+)*$");
    static readonly char[] ShellChars = { '"', '%', '^', '&', '|', '<', '>', '!', '`' };

    /// <summary>A package id, a version, "all": only [A-Za-z0-9._-].</summary>
    public static string TcpkgToken(string value, string what)
    {
        var v = value?.Trim() ?? "";
        if (v.Length == 0 || v.Length > 200 || !Token.IsMatch(v))
            throw new ArgumentException($"{what}: only letters, digits and . _ - are allowed, not '{value}'");
        return v;
    }

    /// <summary>A package with an optional version: id or id=version.</summary>
    public static string PackageSpec(string spec)
    {
        var parts = (spec ?? "").Trim().Split('=');
        if (parts.Length > 2) throw new ArgumentException($"package: id or id=version expected, not '{spec}'");
        return parts.Length == 1 ? TcpkgToken(parts[0], "package")
                                 : TcpkgToken(parts[0], "package") + "=" + TcpkgToken(parts[1], "package version");
    }

    /// <summary>The name of a feed: words of [A-Za-z0-9._-], separated by single blanks.</summary>
    public static string FeedNameOf(string name, string what = "feed name")
    {
        var v = name?.Trim() ?? "";
        if (v.Length == 0 || v.Length > 100 || !FeedName.IsMatch(v))
            throw new ArgumentException($"{what}: only letters, digits, . _ - and single blanks are allowed, not '{name}'");
        return v;
    }

    /// <summary>The source of a feed: an absolute http(s) URL or a folder (local or UNC), without quotes and shell characters.</summary>
    public static string FeedSource(string source)
    {
        var v = source?.Trim() ?? "";
        if (v.Length == 0 || v.Length > 500 || v.IndexOfAny(ShellChars) >= 0 || v.Any(char.IsControl))
            throw new ArgumentException($"source: an http(s) URL or a folder without the characters \" % ^ & | < > ! ` expected, not '{source}'");
        if (Uri.TryCreate(v, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps)) return v;
        if (Regex.IsMatch(v, @"^([A-Za-z]:\\|\\\\[^\\]+\\[^\\]+)")) return v;
        throw new ArgumentException($"source: an http(s) URL or an absolute folder (C:\\... or \\\\server\\share) expected, not '{source}'");
    }

    static readonly HashSet<string> TcpkgVerbs = new(StringComparer.Ordinal)
    {
        "list", "show", "install", "upgrade", "uninstall", "repair", "source", "config", "add", "edit", "remove", "verify"
    };
    static readonly HashSet<string> TcpkgFlags = new(StringComparer.Ordinal)
    {
        "-i", "-o", "-y", "--exact", "--all-versions", "--pre", "--allow-downgrade", "--include-dependencies"
    };
    // options followed by a value, and the check of that value
    static readonly Dictionary<string, Func<string, string>> TcpkgValueOptions = new(StringComparer.Ordinal)
    {
        ["-n"] = v => FeedNameOf(v), ["--new-name"] = v => FeedNameOf(v, "newName"), ["-s"] = FeedSource,
        ["-t"] = v => TcpkgToken(v, "type"),
        ["--priority"] = v => int.TryParse(v, out var n) && n >= 0 && n < 100000 ? v : throw new ArgumentException($"priority: a number expected, not '{v}'"),
        ["--enabled"] = v => v is "true" or "false" ? v : throw new ArgumentException($"enabled: true or false expected, not '{v}'")
    };

    /// <summary>Checks a whole tcpkg command line (verb first). Throws on the first argument that is not allowed.</summary>
    public static void TcpkgArgs(IReadOnlyList<string> args)
    {
        if (args == null || args.Count == 0 || !TcpkgVerbs.Contains(args[0])) throw new ArgumentException("tcpkg: unknown command " + (args?.FirstOrDefault() ?? "(none)"));
        // "source remove <name>" has no options at all (tcpkg 2.1: "Unrecognized command or argument '-y'", feedback FB-03965DDF)
        if (args.Count > 1 && args[0] == "source" && args[1] == "remove" && args.Skip(2).Any(x => x.StartsWith("-")))
            throw new ArgumentException("tcpkg: source remove takes only the feed name, no options");
        for (int i = 1; i < args.Count; i++)
        {
            var a = args[i];
            if (TcpkgFlags.Contains(a)) continue;
            if (TcpkgValueOptions.TryGetValue(a, out var check))
            {
                if (i + 1 >= args.Count) throw new ArgumentException($"tcpkg: {a} needs a value");
                check(args[++i]);
                continue;
            }
            if (a.StartsWith("-")) throw new ArgumentException("tcpkg: option not allowed: " + a);
            // positional: sub command (source add|edit|remove|list|verify, config list), package, feed name
            if (TcpkgVerbs.Contains(a)) continue;
            if (args[0] == "source") FeedNameOf(a);
            else PackageSpec(a);
        }
    }

    /// <summary>One argument for a Windows command line (rules of CommandLineToArgvW). Arguments with quotes are refused.</summary>
    public static string QuoteArg(string s)
    {
        if (s.Contains('"') || s.Any(char.IsControl)) throw new ArgumentException("argument with quotes or control characters: " + s);
        if (s.Length > 0 && s.IndexOfAny(new[] { ' ', '\t' }) < 0) return s;
        // backslashes at the end would escape the closing quote: double them
        var trailing = s.Length - s.TrimEnd('\\').Length;
        return "\"" + s + new string('\\', trailing) + "\"";
    }

    /// <summary>Hint for an OverflowException ("Value was either too large or too small for a UInt32") from the Automation
    /// Interface while a tool walks the PLC tree: seen on a PLC project added in the same IDE session, gone after the
    /// solution was reopened (ThorstenBrach/TcAgent-internal#403). Empty for other errors and tools.</summary>
    /// <summary>An error list text of a failed save ("Writing file ... failed") - an IDE message, not a compiler message.</summary>
    public static bool IsFileWriteMessage(string t) =>
        t != null && (t.Contains("Writing file", StringComparison.OrdinalIgnoreCase) && t.Contains("failed", StringComparison.OrdinalIgnoreCase)
                      || t.Contains("Schreiben der Datei", StringComparison.OrdinalIgnoreCase) && t.Contains("fehlgeschlagen", StringComparison.OrdinalIgnoreCase));

    public static string TreeOverflowHint(string tool, Exception ex)
    {
        // every tc_* tool walks the project tree of the Automation Interface (check, build, search, export, refactor ...);
        // ads_* convert PLC values themselves, an overflow there is about the value
        if (tool == null || !tool.StartsWith("tc_", StringComparison.Ordinal)) return "";
        for (var e = ex; e != null; e = e.InnerException)
            if (e is OverflowException)
                return " - the IDE has probably not settled a newly added PLC project yet (a known state of the Automation Interface " +
                       "right after the project was created). Ask the user to save all and reopen the solution (or restart the IDE), then retry.";
        return "";
    }

    /// <summary>TwinCAT refuses to add or change an object while a PLC of the solution is logged in ("Cannot add an object because
    /// it affects a device you are currently logged into"). Seen also after the user had logged out (TcAgent-internal#483,
    /// FB-FD4346BA): the login that blocks can be another PLC project of the solution or another IDE with the same solution.</summary>
    public static string LoggedInHint(Exception ex)
    {
        for (var e = ex; e != null; e = e.InnerException)
            if (e.Message != null && (e.Message.Contains("currently logged in", StringComparison.OrdinalIgnoreCase)
                                      || e.Message.Contains("aktuell eingeloggt", StringComparison.OrdinalIgnoreCase)
                                      || e.Message.Contains("derzeit eingeloggt", StringComparison.OrdinalIgnoreCase)))
                return " - TwinCAT still sees an online login. Log out of EVERY PLC project of the solution (tc_plc_online logout=true per " +
                       "PLC project, or Online > Logout in the IDE for each), and check with tc_instances whether another IDE has the same " +
                       "solution open and logged in. Then retry; if it still fails, ask the user to save and reopen the solution.";
        return "";
    }

    /// <summary>tc_xml_set changes the project. XML that would act on the target through the same door (login, start, stop,
    /// boot project, routes) is refused with the tool that asks for it; null = fine.</summary>
    public static string XmlRefusal(string xml)
    {
        const string use = " - nothing was changed. Use tc_plc_online, tc_boot_project or tc_route_add: they check the target and ask the user.";
        if (string.IsNullOrWhiteSpace(xml)) return null;
        System.Xml.Linq.XElement root;
        try
        {
            using var r = System.Xml.XmlReader.Create(new StringReader(xml.TrimStart('\uFEFF', ' ', '\r', '\n', '\t')), new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Prohibit, XmlResolver = null });
            root = System.Xml.Linq.XDocument.Load(r).Root;
        }
        catch (System.Xml.XmlException ex) { return "NOT executed: the XML is not readable (" + ex.Message + ") - nothing was changed."; }
        static bool Is(System.Xml.Linq.XElement e, string name) => e.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase);
        foreach (var e in root!.DescendantsAndSelf())
        {
            if (Is(e, "AddRoute") || Is(e, "AddProjectRoute")) return "NOT executed: this XML adds a route" + use;
            // tc_xml_get shows the commands with the value false: writing that back is no command
            if (Is(e, "Commands") && e.AncestorsAndSelf().Any(x => Is(x, "OnlineSettings")) &&
                e.Descendants().FirstOrDefault(c => !c.HasElements && c.Value.Trim().ToLowerInvariant() is not ("" or "false" or "0")) is { } cmd)
                return $"NOT executed: this XML gives an online command ({cmd.Name.LocalName})" + use;
        }
        return null;
    }

    /// <summary>Decision after a confirmation question: null = go ahead, otherwise the reason why the action is not executed.
    /// ok == null means nobody could be asked - that is refused too. noAnswer: asked, but nobody chose Yes or No; expired: the time of
    /// the card was over.</summary>
    public static string ConfirmRefusal(bool? ok, bool notShown, string what, bool noAnswer = false, bool expired = false) => ok switch
    {
        true => null,
        false when notShown => "NOT executed: the confirmation could not be shown (the AI client cannot ask in this mode " +
                               "and no TcAgentBridge dialog is reachable in the IDE). Ask the user in the chat; nothing was changed: " + what,
        false when expired => "NOT executed: the confirmation expired, the user did not answer it in time. Nothing was changed: " + what +
                              " - do not ask again by yourself; say in your reply what is waiting, and repeat the call when the user is back.",
        false when noAnswer => "NOT executed: the confirmation question got no answer (neither Yes nor No was chosen in time). This is not a rejection; " +
                               "nothing was changed: " + what + " - Ask the user in the chat whether to try again.",
        false => "Rejected by the user: " + what + " - do not retry without asking.",
        null => "NOT executed: this action needs a confirmation, but nobody can be asked (the AI client has no question dialog and no " +
                "TcAgentBridge dialog is reachable in the IDE). Nothing was changed: " + what + " - Ask the user in the chat. " +
                "To run such actions without a question (pipeline, unattended agent) the user sets TCAGENT_CONFIRM=off deliberately."
    };

    /// <summary>The link if it is an absolute http(s) URL, otherwise null (not clickable).</summary>
    public static string SafeHref(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps) ? u.AbsoluteUri : null;

    /// <summary>Id of an approved report command: solution path and command text (a changed command needs a new approval).</summary>
    public static string ReportApprovalId(string sln, string command) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(sln).ToLowerInvariant() + "\n" + (command ?? "").Trim())))[..16].ToLowerInvariant();
}
