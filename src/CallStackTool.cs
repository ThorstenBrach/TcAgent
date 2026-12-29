// tc_callstack: call stack after an exception or at a breakpoint, and of a core dump (internal#397). Reads only: no login,
// no reset, no start. Loading a dump switches the online view of the IDE to the file, close switches it back.
//
// SPDX-License-Identifier: MIT
using System.Text;
using System.Text.Json.Nodes;

namespace TcAgent;

public sealed partial class ToolRegistry
{
    void RegisterCallStack()
    {
        Add("tc_callstack", "Call stack of the PLC like the window PLC > Window > Call Stack: POU, line, code and instance of every call. Use it after a PLC exception " +
                            "(page fault, division by zero, array bounds ...) or at a breakpoint instead of asking for a screenshot, BEFORE a reset, download or restart - they delete it. " +
                            "Changes nothing in the PLC. The IDE must be logged in to the PLC. action=dumps lists the core dumps TwinCAT wrote at exceptions (newest first), " +
                            "action=load shows the call stack of one without a PLC, also when the code has changed since: then it is read from the file, without instances. action=close ends the dump view of the IDE.",
            Schema(P("action", "string", "read (default), dumps, load or close"),
                   P("file", "string", "load: path of the .core file (default: the newest dump of this PC)"),
                   P("plcProjectPath", "string", "load: PLC project the dump belongs to (default: found by the dump itself)"),
                   P("folder", "string", "dumps, load: folder to search, e.g. a copy of Boot\\Plc\\CoreDump of another PC (default: the runtime of this PC)"),
                   P("max", "integer", "dumps: most dumps to list (default 10)")),
            a => (Str(a, "action") ?? "read").Trim().ToLowerInvariant() switch
            {
                "read" => ReadCallStack(),
                "dumps" => ListCoreDumps(Str(a, "folder"), Math.Clamp(Int(a, "max", 10), 1, 200)),
                "load" => LoadCoreDump(Str(a, "file"), Str(a, "folder"), Str(a, "plcProjectPath")),
                "close" => CloseCoreDump(),
                _ => throw new Exception("action must be read, dumps, load or close")
            });
    }

    JsonObject CallStackBridge(string command, JsonObject args = null, int timeoutMs = 45000, string tool = "tc_callstack")
    {
        var pid = tc.Sta.Run(() => { tc.RequireDte(); return tc.AttachedPid; });
        try { return BridgeClient.Call(pid, command, args, timeoutMs); }
        catch (Exception e) when (e.Message.Contains("Unknown command", StringComparison.OrdinalIgnoreCase))
        {
            throw new Exception($"The installed VS extension TcAgentBridge is too old for {tool} - update it and restart the IDE.");
        }
        catch (TimeoutException) { throw new Exception("The IDE did not answer - it may show a dialog: check tc_dialogs and ask the user to answer it."); }
    }

    string StackText(JsonObject answer) =>
        CallStacks.Text(answer, ResolveObject);

    /// <summary>Object path of the IDE -> tree path, null when unknown.</summary>
    string ResolveObject(string name) { try { return tc.Sta.Run(() => tc.ResolvePlcPathsPublic(name)).FirstOrDefault(); } catch { return null; } }

    string ReadCallStack()
    {
        var answer = CallStackBridge("callstack");
        var o = new StringBuilder(StackText(answer));
        // the message names kind, task and time of the exception - also when the IDE is not logged in
        try
        {
            var messages = tc.Sta.Run(() => TwinCatSession.Chronological(tc.ReadErrorList(20000).runtime)).Where(e => e.Text.Contains("Exception", StringComparison.OrdinalIgnoreCase)).ToList();
            if (messages.Count > 0) o.Append("Exception messages (newest first, time of the target system):\n");
            foreach (var m in Enumerable.Reverse(messages).Take(3)) o.Append("  ").Append(TwinCatSession.RuntimeLine(m)).Append('\n');
        }
        catch (Exception e) { o.Append($"(runtime messages not readable: {e.Message})\n"); }
        if (!CallStacks.HasStack(answer))
            o.Append("After an exception the IDE has to be logged in to the PLC that stopped. Ask the user to log in WITHOUT a download (a download, reset or restart deletes the call stack), " +
                     "or look for a core dump with action=dumps.\n");
        return o.ToString();
    }

    static List<CoreDump> FindCoreDumps(string folder)
    {
        if (!string.IsNullOrWhiteSpace(folder)) return Directory.Exists(folder) ? CallStacks.Find(folder) : throw new Exception("folder not found: " + folder);
        return BootFolders().Select(b => Path.Combine(b, "CoreDump")).Where(Directory.Exists).SelectMany(CallStacks.Find).OrderByDescending(d => d.Written).ToList();
    }

    static string ListCoreDumps(string folder, int max)
    {
        var dumps = FindCoreDumps(folder);
        return dumps.Count > 0 ? CallStacks.DumpList(dumps, max)
             : "No core dumps found" + (string.IsNullOrWhiteSpace(folder)
                 ? " on this PC. A PLC on another target keeps them there, in Boot\\Plc\\CoreDump of its TwinCAT folder: have the folder copied and pass it as folder." : " below " + folder);
    }

    string CloseCoreDump()
    {
        var answer = CallStackBridge("coredump_close");
        return (IsTrue(answer["closed"]) ? "Core dump closed." : "No core dump was open.") + (answer["active"] is { } plc ? $" Active PLC project: {plc}" : "");
    }

    /// <summary>Line of tc_status: the active PLC project of the IDE (internal#694). Empty when the VS extension does not answer, e.g. behind a dialog.</summary>
    static string ActivePlcLine(int pid)
    {
        try { return BridgeClient.Available(pid) && BridgeClient.Call(pid, "plc_active", null, 2000)["active"] is { } plc ? $"\nActive PLC project: {plc}" : ""; }
        catch { return ""; }
    }

    /// <summary>Call stack from the dump file, for a dump the IDE cannot open now. null and why: not possible.</summary>
    string CoreDumpFromFile(CoreDump dump, DumpState state, DumpProject project, string reason, out string why)
    {
        why = null;
        try
        {
            var frames = CallStacks.Frames(dump.File);
            if (frames.Count == 0) { why = "The dump has no call stack."; return null; }
            var (info, archive) = CallStacks.CompileInfoOf(dump, state, project);
            if (info == null && archive == null) return null;
            var answer = CallStackBridge("coredump_frames", new JsonObject
            {
                ["compileInfo"] = info ?? state.CompileInfo, ["archive"] = archive, ["frames"] = new JsonArray(frames.Select(f => (JsonNode)f).ToArray())
            }, 120_000);
            return CallStacks.FromFile(dump, project, reason, answer, ResolveObject);
        }
        catch (Exception e) when (e is not OperationCanceledException) { why = "Reading the call stack from the file failed: " + e.Message; return null; }
    }

    string LoadCoreDump(string file, string folder, string plc)
    {
        if (string.IsNullOrWhiteSpace(file))
            file = FindCoreDumps(folder).FirstOrDefault()?.File ?? throw new Exception(ListCoreDumps(folder, 1));
        if (!File.Exists(file) || !file.EndsWith(".core", StringComparison.OrdinalIgnoreCase)) throw new Exception("not a core dump file (.core): " + file);
        var dump = CallStacks.Find(Path.GetDirectoryName(Path.GetFullPath(file))!).First(d => string.Equals(Path.GetFileName(d.File), Path.GetFileName(file), StringComparison.OrdinalIgnoreCase));
        var sln = tc.Sta.Run(() => (string)tc.RequireDte().Solution.FullName);
        if (string.IsNullOrEmpty(sln)) throw new Exception("No solution is open in the IDE.");
        var state = CallStacks.State(file);
        var projects = TcUnitDiscovery.Discover(sln).Projects.Select(p => new DumpProject(p.Name, p.AmsPort, Path.GetDirectoryName(p.PlcProj))).ToList();
        var project = CallStacks.ProjectOf(dump, state, projects, plc);
        var answer = CallStackBridge("coredump_load", new JsonObject
        {
            ["path"] = Path.GetFullPath(file), ["plc"] = project.Name, ["codeId"] = state?.Code.ToString(), ["dataId"] = state?.Data.ToString()
        });
        if (!IsTrue(answer["loaded"]))
        {
            var reason = answer["reason"]?.ToString();
            string why = null;
            if (reason != null && CoreDumpFromFile(dump, state, project, reason, out why) is { } text) return text;
            return CallStacks.NotLoaded(dump, state, project, reason) + (why == null ? "" : why + "\n");
        }
        return $"Core dump {file}, written {dump.Written:yyyy-MM-dd HH:mm:ss}, PLC project {project.Name}\n{StackText(answer)}" +
               "The IDE shows the values of the dump now, not a running PLC. When done: action=close.\n" +
               "Compare the code with the version that ran: lines can have moved since then.\n";
    }
}
