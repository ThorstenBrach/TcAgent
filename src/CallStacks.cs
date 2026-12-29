// Pure part of tc_callstack: core dump folders of a TwinCAT runtime and the text of a call stack (no IDE, so the tests can
// check it). The tool is in CallStackTool.cs, the reading in the IDE in vsbridge\CallStack.cs.
//
// SPDX-License-Identifier: MIT
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace TcAgent;

/// <summary>One core dump file. TwinCAT writes them to Boot\Plc\CoreDump\Port_851.&lt;ms&gt;\Plc\Port_851.&lt;ms&gt;.core.</summary>
public sealed record CoreDump(string File, int Port, DateTime Written, long Size, string Project, IReadOnlyList<string> CompileInfos);

/// <summary>Compile state a dump belongs to. CompileInfo: the file in _CompileInfo of its PLC project that describes this state.</summary>
public sealed record DumpState(Guid Code, Guid Data, string CompileInfo);

/// <summary>A PLC project of the open solution: name, ADS port and folder of the .plcproj.</summary>
public sealed record DumpProject(string Name, int Port, string Dir);

public static class CallStacks
{
    /// <summary>Compile state from the header of a dump: version (2 bytes), flags (1), code ID (16), data ID (16). TwinCAT names the
    /// .compileinfo file after the MD5 of both IDs. null: not readable.</summary>
    public static DumpState State(string file)
    {
        var head = new byte[35];
        try
        {
            using var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (s.ReadAtLeast(head, head.Length, false) < head.Length) return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
        var ids = head.AsSpan(3);
        return new DumpState(new Guid(ids[..16]), new Guid(ids[16..]), new Guid(MD5.HashData(ids)) + ".compileinfo");
    }

    static bool HasCompileInfo(DumpProject p, DumpState state) =>
        state != null && p.Dir != null && File.Exists(Path.Combine(p.Dir, "_CompileInfo", state.CompileInfo));

    /// <summary>The PLC project a dump belongs to: the one named in plc, else the one that has its compile info, else by the ADS port,
    /// else by the project name saved with the dump. Throws when none or more than one fits - TwinCAT would take the wrong one.</summary>
    public static DumpProject ProjectOf(CoreDump dump, DumpState state, IReadOnlyList<DumpProject> projects, string plc)
    {
        bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        var list = string.Join(", ", projects.Select(p => $"{p.Name} (port {p.Port})"));
        if (projects.Count == 0) throw new Exception("No PLC project in the open solution.");
        if (!string.IsNullOrWhiteSpace(plc))
        {
            var parts = plc.Split('^');          // TIPC^Name^Name Project, or only the name
            var name = (parts.Length > 1 ? parts[1] : parts[0]).Trim();
            return projects.FirstOrDefault(p => Same(p.Name, name)) ?? throw new Exception($"PLC project '{name}' is not in the open solution. It has: {list}");
        }
        foreach (var fits in new Func<DumpProject, bool>[]
                 { p => HasCompileInfo(p, state), p => p.Port == dump.Port, p => dump.Project != null && dump.Project.Split(", ").Any(n => Same(n, p.Name)) })
        {
            var hits = projects.Where(fits).ToList();
            if (hits.Count > 1 && hits.Where(p => p.Port == dump.Port).ToList() is { Count: 1 } byPort) hits = byPort;
            if (hits.Count == 1) return hits[0];
        }
        throw new Exception($"The dump comes from port {dump.Port}{(string.IsNullOrEmpty(dump.Project) ? "" : $", PLC project {dump.Project}")}, and it is not clear which PLC project of the open solution that is. " +
                            $"It has: {list}. Open the solution of the dump, or name the PLC project with plcProjectPath.");
    }

    /// <summary>Why a dump was not loaded (reason: see DumpMismatch in vsbridge\CallStack.cs).</summary>
    public static string NotLoaded(CoreDump dump, DumpState state, DumpProject project, string reason)
    {
        var o = new StringBuilder($"NOT loaded: {dump.File}\nPLC project: {project.Name} (port {project.Port}). ");
        o.Append(reason switch
        {
            "compiled" => "Its code in the IDE is compiled in another state than the one that wrote the dump, and TwinCAT opens a dump only in exactly that state.",
            "missing" => "TwinCAT has no compile info of the state that wrote the dump.",
            _ => "TwinCAT did not open the dump. See tc_errors for the messages."
        }).Append('\n');
        if (state != null)
            o.Append($"The dump needs {state.CompileInfo}: {(HasCompileInfo(project, state) ? "it is" : "it is not")} in {Path.Combine(project.Dir ?? "", "_CompileInfo")}")
             .Append(dump.CompileInfos.Contains(state.CompileInfo, StringComparer.OrdinalIgnoreCase) ? ", and a copy is in the .tizip next to the dump.\n" : ".\n");
        if (reason is "compiled" or "missing")
            o.Append("To read the call stack, the PLC project has to be in the version that ran, e.g. from version control").Append(string.IsNullOrEmpty(dump.Project) ? ".\n" : " or from the .tpzip in the CurrentConfig folder of the dump.\n");
        return o.ToString();
    }

    static readonly Regex PortName = new(@"^Port_(\d+)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The core dumps below a folder, newest first. Unreadable folders are left out.</summary>
    public static List<CoreDump> Find(string folder)
    {
        var opts = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 5, MatchCasing = MatchCasing.CaseInsensitive };
        return Directory.EnumerateFiles(folder, "*.core", opts).Select(Read).OrderByDescending(d => d.Written).ToList();
    }

    static CoreDump Read(string file)
    {
        var f = new FileInfo(file);
        var m = PortName.Match(f.Name);
        string project = null;
        try
        {
            var config = Path.Combine(f.Directory?.Parent?.FullName ?? "", "CurrentConfig");
            if (Directory.Exists(config)) project = string.Join(", ", Directory.GetFiles(config, "*.tpzip").Select(Path.GetFileNameWithoutExtension));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return new CoreDump(file, m.Success && int.TryParse(m.Groups[1].Value, out var p) ? p : 0, f.LastWriteTime, f.Length, project, CompileInfos(f));
    }

    /// <summary>Names of the .compileinfo files saved next to the dump (Port_851_boot.tizip) - the IDE needs one of them.</summary>
    static List<string> CompileInfos(FileInfo dump)
    {
        var names = new List<string>();
        try
        {
            foreach (var zip in dump.Directory!.GetFiles("*.tizip"))
                try
                {
                    using var z = ZipFile.OpenRead(zip.FullName);
                    names.AddRange(z.Entries.Select(e => e.Name).Where(n => n.EndsWith(".compileinfo", StringComparison.OrdinalIgnoreCase)));
                }
                catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return names.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static string DumpList(IReadOnlyList<CoreDump> dumps, int max)
    {
        var o = new StringBuilder($"{dumps.Count} core dump(s), newest first:\n");
        foreach (var d in dumps.Take(max))
            o.Append($"  {d.Written:yyyy-MM-dd HH:mm:ss}  port {d.Port}  {(string.IsNullOrEmpty(d.Project) ? "" : d.Project + "  ")}{d.Size / 1024} KB  {d.File}\n")
             .Append(d.CompileInfos.Count == 0 ? "" : $"      compile info: {string.Join(", ", d.CompileInfos)}\n");
        if (dumps.Count > max) o.Append($"  ... {dumps.Count - max} more (max)\n");
        return o.ToString();
    }

    /// <summary>The answer of the VS extension as text. resolve: object path of the IDE -> tree path (null: unknown).</summary>
    public static string Text(JsonObject answer, Func<string, string> resolve)
    {
        var o = new StringBuilder();
        foreach (var app in (answer["applications"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
        {
            var entries = (app["entries"] as JsonArray ?? new JsonArray()).OfType<JsonObject>().ToList();
            bool dump = Is(app, "coreDump"), exception = Is(app, "exception"), online = Is(app, "loggedIn");
            o.Append($"{S(app, "name") ?? "PLC"}: ")
             .Append(dump ? "core dump loaded" : !online ? "not logged in" : exception ? "EXCEPTION" : S(app, "state") ?? "online")
             .Append(online || dump ? $" (state {S(app, "state")}, {S(app, "operatingState")})" : "").Append('\n');
            if (S(app, "error") is { } error) o.Append($"  call stack not readable: {error}\n");
            else if (entries.Count == 0) o.Append(dump ? "  The dump has no call stack.\n" : online ? "  No call stack: the PLC is not stopped by an exception or a breakpoint.\n" : "");
            else o.Append("  Call stack, innermost call first:\n");
            for (int i = 0; i < entries.Count; i++) o.Append(Entry(i, entries[i], resolve));
            if (Is(app, "truncated")) o.Append("  ... more calls left out\n");
        }
        return o.Length == 0 ? "No PLC application found in the IDE - is a PLC project loaded?\n" : o.ToString();
    }

    static string Entry(int i, JsonObject e, Func<string, string> resolve)
    {
        var path = S(e, "object") is { } obj ? resolve(obj) ?? obj : null;
        var where = path == null ? "  (no source in the project: library or generated code)"
                  : S(e, "line") is { } line ? $"  [{S(e, "part")} line {line}]"
                  : S(e, "positionText") is { } text ? $"  [{text}]" : "";
        var o = new StringBuilder($"  {i + 1}. {path ?? S(e, "pou") ?? "(unknown, address " + (S(e, "address") ?? "?") + ")"}{where}\n");
        if (S(e, "text") is { } code) o.Append($"       {code}\n");
        if (S(e, "instance") is { } instance) o.Append($"       instance: {instance}\n");
        return o.ToString();
    }

    static string S(JsonObject o, string key) => o[key]?.ToString() is { Length: > 0 } s ? s : null;
    static bool Is(JsonObject o, string key) => o[key] is JsonValue v && v.TryGetValue(out bool b) && b;

    /// <summary>true when some PLC in the answer has a call stack.</summary>
    public static bool HasStack(JsonObject answer) =>
        (answer["applications"] as JsonArray ?? new JsonArray()).OfType<JsonObject>().Any(a => a["entries"] is JsonArray { Count: > 0 });
}
