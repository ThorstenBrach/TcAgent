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
                            "those of a remote target are read from it over ADS. action=load shows the call stack of one without a PLC, also when the code has changed since: then it is read from the file, without instances. action=close ends the dump view of the IDE.",
            Schema(P("action", "string", "read (default), dumps, load or close"),
                   P("file", "string", "load: path of the .core file, or the folder of a dump on the target as dumps lists it (default: the newest dump of the PLC project on the target)"),
                   P("plcProjectPath", "string", "load: PLC project the dump belongs to (default: found by the dump itself; without file: the active one)"),
                   P("port", "integer", "load without file: ADS port of the PLC project instead of plcProjectPath, e.g. 852 for the newest dump of port 852"),
                   P("folder", "string", "dumps, load: folder to search, e.g. a copy of Boot\\Plc\\CoreDump of another PC (default: the target of the project and the runtime of this PC)"),
                   P("max", "integer", "dumps: most dumps to list (default 10)")),
            a => (Str(a, "action") ?? "read").Trim().ToLowerInvariant() switch
            {
                "read" => ReadCallStack(),
                "dumps" => ListDumps(Str(a, "folder"), Math.Clamp(Int(a, "max", 10), 1, 200)),
                "load" => LoadCoreDump(Str(a, "file"), Str(a, "folder"), Str(a, "plcProjectPath"), Int(a, "port", 0)),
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
                     "or look for a core dump with action=dumps, also of a remote target.\n");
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

    /// <summary>AmsNetId of the target when it is another device, else null.</summary>
    string RemoteTarget()
    {
        string net = null;
        try { net = tc.Sta.Run(() => (string)((dynamic)tc.RequireSysMan()).GetTargetNetId()); } catch { }
        return IsLocalTarget(net) ? null : net;
    }

    /// <summary>action=dumps: the dumps of a remote target first, then those of this PC.</summary>
    string ListDumps(string folder, int max)
    {
        var net = string.IsNullOrWhiteSpace(folder) ? RemoteTarget() : null;
        if (net == null) return ListCoreDumps(folder, max);
        var local = FindCoreDumps(null);
        return TargetText(net, max) + "\n" + (local.Count == 0 ? "This PC: no core dumps.\n" : "This PC, not the target of the project: " + CallStacks.DumpList(local, max));
    }

    static string TargetText(string net, int max)
    {
        try
        {
            using var files = new AdsTargetFiles(net);
            var dumps = TargetDumps.List(files, max, out int total);
            return TargetDumps.Text(net, dumps, total);
        }
        catch (Exception e) when (e is not OperationCanceledException) { return $"Target {net}: {NotReadable(e)}\n"; }
    }

    static string NotReadable(Exception e) =>
        $"its core dumps could not be read over ADS ({e.Message}). They are on the target in Boot\\Plc\\CoreDump of its TwinCAT folder: have the folder copied and pass it as folder.";

    /// <summary>The dump for action=load, as a local .core file. Without file: the newest of the named or active PLC project - on the target of
    /// the project when that is another device, else on this PC. A project named by the caller is also looked for on this PC when the target has no
    /// dump of it or cannot be read; the answer says so. Never one of another project without saying so (TcAgent-internal#704).</summary>
    string DumpFile(string file, string folder, string plc, int port, List<DumpProject> projects, ref string note)
    {
        var net = string.IsNullOrWhiteSpace(folder) ? RemoteTarget() : null;
        if (!string.IsNullOrWhiteSpace(file))
        {
            if (File.Exists(file) || net == null) return file;
            using var files = new AdsTargetFiles(net);
            return CopyDump(files, net, TargetDumps.At(files, file.Trim())
                                        ?? throw new Exception($"{file}: not found, neither on this PC nor as a core dump on the target {net}"), ref note);
        }
        bool named = port > 0 || !string.IsNullOrWhiteSpace(plc);
        if (port > 0 && string.IsNullOrWhiteSpace(plc))
            plc = projects.FirstOrDefault(p => p.Port == port)?.Name ?? throw new Exception($"No PLC project with port {port} in the open solution. It has: {string.Join(", ", projects.Select(p => $"{p.Name} (port {p.Port})"))}");
        var name = !named ? CallStackBridge("plc_active")["active"]?.ToString() : plc.Split('^') is { Length: > 1 } parts ? parts[1] : plc.Trim();
        var project = projects.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                      ?? throw new Exception(name == null ? "No active PLC project - name one with plcProjectPath or a dump with file." : $"PLC project '{name}' is not in the open solution. It has: {string.Join(", ", projects.Select(p => $"{p.Name} (port {p.Port})"))}");
        var which = $"{(named ? "" : "active ")}PLC project {project.Name} (port {project.Port})";
        const string other = "For a dump of another PLC project pass port (e.g. port=852) or plcProjectPath, for a certain dump file.\n";
        string LocalDump() => CallStacks.NewestOf(FindCoreDumps(folder), project, d => (d.Port, d.Project, d.Written))?.File;
        if (net != null)
        {
            var here = "This PC, not the target of the project: " + ListCoreDumps(null, 5);
            string missing;
            try
            {
                using var files = new AdsTargetFiles(net);
                var dumps = TargetDumps.List(files, 10, out _, project.Port);
                if (CallStacks.NewestOf(dumps.Where(d => d.Core != null), project, d => (d.Port, d.Project, d.Written)) is { } hit) return CopyDump(files, net, hit, ref note);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                missing = $"Target {net}: {NotReadable(e)}\n";
                if (named && LocalDump() is { } local) { note = missing + "The dump below is from this PC, NOT from the target.\n"; return local; }
                throw new Exception(missing + other + here);
            }
            missing = $"No core dump of the {which} on the target {net}. ";
            if (named && LocalDump() is { } mine) { note = missing + "The dump below is from this PC, NOT from the target.\n"; return mine; }
            throw new Exception($"{missing}{other}{TargetText(net, 5)}{here}");
        }
        return LocalDump()
               ?? throw new Exception($"No core dump of the {which}. {other}{ListCoreDumps(folder, 5)}");
    }

    static string CopyDump(ITargetFiles files, string net, TargetDump dump, ref string note)
    {
        // the temp folder: the IDE opens the copy too
        var root = Path.Combine(Path.GetTempPath(), "tcagent-dumps");
        if (Directory.Exists(root))
            foreach (var old in Directory.GetDirectories(root).SelectMany(Directory.GetDirectories).Where(d => Directory.GetCreationTimeUtc(d) < DateTime.UtcNow.AddDays(-7)))
                try { Directory.Delete(old, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        var file = TargetDumps.Copy(files, dump, Path.Combine(root, net));
        note = $"Read from the target {net}: {dump.Folder}\n";
        return file;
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

    string LoadCoreDump(string file, string folder, string plc, int port)
    {
        var sln = tc.Sta.Run(() => (string)tc.RequireDte().Solution.FullName);
        if (string.IsNullOrEmpty(sln)) throw new Exception("No solution is open in the IDE.");
        var projects = TcUnitDiscovery.Discover(sln).Projects.Select(p => new DumpProject(p.Name, p.AmsPort, Path.GetDirectoryName(p.PlcProj))).ToList();
        string note = "";
        file = DumpFile(file, folder, plc, port, projects, ref note);
        if (!File.Exists(file) || !file.EndsWith(".core", StringComparison.OrdinalIgnoreCase)) throw new Exception("not a core dump file (.core): " + file);
        var dump = CallStacks.Find(Path.GetDirectoryName(Path.GetFullPath(file))!).First(d => string.Equals(Path.GetFileName(d.File), Path.GetFileName(file), StringComparison.OrdinalIgnoreCase));
        var state = CallStacks.State(file);
        var project = CallStacks.ProjectOf(dump, state, projects, plc);
        var answer = CallStackBridge("coredump_load", new JsonObject
        {
            ["path"] = Path.GetFullPath(file), ["plc"] = project.Name, ["codeId"] = state?.Code.ToString(), ["dataId"] = state?.Data.ToString()
        });
        if (!IsTrue(answer["loaded"]))
        {
            var reason = answer["reason"]?.ToString();
            string why = null;
            if (reason != null && CoreDumpFromFile(dump, state, project, reason, out why) is { } text) return note + text;
            return note + CallStacks.NotLoaded(dump, state, project, reason) + (why == null ? "" : why + "\n");
        }
        return note + $"Core dump {file}, written {dump.Written:yyyy-MM-dd HH:mm:ss}, PLC project {project.Name}\n{StackText(answer)}" +
               "The IDE shows the values of the dump now, not a running PLC. When done: action=close.\n" +
               "Compare the code with the version that ran: lines can have moved since then.\n";
    }
}
