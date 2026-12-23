// Connection to Visual Studio 2022 / TcXaeShell and access to the TwinCAT Automation Interface.
// All methods here are executed on the STA thread via StaWorker.Run.
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using EnvDTE;
using EnvDTE80;
using TCatSysManagerLib;

namespace TcAgent;

public sealed class TwinCatSession
{
    public readonly StaWorker Sta;
    public DTE2 Dte { get; private set; }
    public ITcSysManager SysMan { get; private set; }
    public string InstanceInfo { get; private set; } = "not connected";
    /// <summary>Process ID of the connected IDE (0 = unknown, e.g. after tc_open) - for the VS extension TcAgentBridge.</summary>
    public int AttachedPid { get; private set; }

    // ProgIDs in the order in which new instances are started
    static readonly string[] ProgIds = { "VisualStudio.DTE.17.0", "TcXaeShell.DTE.17.0", "TcXaeShell.DTE.15.0" };

    public TwinCatSession(StaWorker sta)
    {
        Sta = sta;
        // started by the TcAgent Chat of an IDE: this session belongs to that IDE from the start - if it is not there, the
        // calls fail instead of picking another open IDE (#421)
        if (int.TryParse(Environment.GetEnvironmentVariable("TCAGENT_VS_PID"), out var vsPid) && vsPid > 0) { bound = true; boundPid = vsPid; }
    }

    // ------------------------------------------------------------------ Binding (#421, AttachRules.cs)
    bool bound;                // connected once (tc_attach, tc_open, tc_new_solution, automatically) or asked for a target
    int boundPid;
    string boundSolution;
    volatile string connectNote;

    /// <summary>The target this session is bound to ("" = none yet).</summary>
    public string BoundTarget => bound ? AttachRules.Target(boundPid, boundSolution) : "";

    void BindTo(int pid, string solution) { bound = true; boundPid = pid; boundSolution = string.IsNullOrEmpty(solution) ? null : solution; }

    /// <summary>The note of an automatic connection, once (CallTool adds it to the answer).</summary>
    public string TakeConnectNote() { var n = connectNote; connectNote = null; return n ?? ""; }

    /// <summary>tc_attach: an explicit choice binds the session to that target - also when it is not running, so the following
    /// calls fail instead of continuing in the IDE that happened to be connected before.</summary>
    public string AttachExplicit(string solutionHint, int pid)
    {
        if (pid > 0 || !string.IsNullOrEmpty(solutionHint))
        {
            try { return Attach(solutionHint, pid); }
            catch
            {
                // not found / ambiguous: forget the previous IDE, stay bound to what was asked for
                Dte = null; SysMan = null; InstanceInfo = "not connected";
                BindTo(pid, solutionHint);
                lastSolution = null;
                throw;
            }
        }
        return Attach(null, 0);
    }

    // ------------------------------------------------------------------ Instances
    public record DteInstance(string Moniker, int Pid, string Solution, object Dte);

    public List<DteInstance> ListInstances()
    {
        var list = new List<DteInstance>();
        GetRunningObjectTable(0, out var rot);
        rot.EnumRunning(out var en);
        var monikers = new IMoniker[1];
        while (en.Next(1, monikers, IntPtr.Zero) == 0)
        {
            CreateBindCtx(0, out var ctx);
            monikers[0].GetDisplayName(ctx, null, out var name);
            if (!(name.StartsWith("!VisualStudio.DTE.") || name.StartsWith("!TcXaeShell.DTE."))) continue;
            rot.GetObject(monikers[0], out var obj);
            int pid = int.TryParse(name.Split(':').LastOrDefault(), out var p) ? p : 0;
            string sln = "";
            try { sln = ((DTE2)obj).Solution?.FullName ?? ""; } catch { }
            list.Add(new DteInstance(name, pid, sln, obj));
        }
        return list;
    }

    public string Attach(string solutionHint, int pid)
    {
        var inst = ListInstances();
        if (inst.Count == 0) throw new Exception("No running Visual Studio/XAE instance found. tc_open starts a new one.");
        // Selection rule: pid > solution hint > own IDE (TcAgent chat / terminal in VS) > TCAGENT_SOLUTION
        //                 > only instance with a solution > selection by the user. There is NO guessing.
        DteInstance pick = null;
        if (pid > 0)
            pick = inst.FirstOrDefault(i => i.Pid == pid) ?? throw new Exception($"No IDE with pid {pid}.\n" + Describe(inst));
        else if (!string.IsNullOrEmpty(solutionHint))
            pick = BySolution(inst, solutionHint);
        else
        {
            pick = HostIde(inst);
            var envSln = Environment.GetEnvironmentVariable("TCAGENT_SOLUTION");
            if (pick == null && !string.IsNullOrEmpty(envSln))
            {
                var hits = inst.Where(i => i.Solution.IndexOf(envSln, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                if (hits.Count == 1) pick = hits[0];   // if TCAGENT_SOLUTION does not match (any more), continue with normal selection
            }
            if (pick == null)
            {
                var withSln = inst.Where(i => !string.IsNullOrEmpty(i.Solution)).ToList();
                if (withSln.Count == 1) pick = withSln[0];
                else pick = AskUser(withSln.Count > 1 ? withSln : inst)
                     ?? throw new Exception((withSln.Count > 1 ? $"{withSln.Count} TwinCAT projects are open." : "No instance has a solution open.") +
                                            " Ask the user which one is meant and call tc_attach with pid (the choice is remembered for this session).\n" + Describe(inst));
            }
        }
        Bind((DTE2)pick.Dte, $"{pick.Moniker} | {pick.Solution}");
        lastSolution = pick.Solution;
        AttachedPid = pick.Pid;
        BindTo(pick.Pid, pick.Solution);
        // a solution still bound to TFS/VSS: the IDE may crash or refuse changes (SourceControlBindings.cs)
        string scc = null;
        try { scc = SourceControlBindings.Warning(pick.Solution); } catch { }
        return scc == null ? InstanceInfo : InstanceInfo + "\n" + scc;
    }

    static DteInstance BySolution(List<DteInstance> inst, string hint)
    {
        var hits = inst.Where(i => i.Solution.IndexOf(hint, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
        if (hits.Count != 1) throw new Exception($"'{hint}' matches {hits.Count} instances - please be more specific.\n" + Describe(inst));
        return hits[0];
    }

    /// <summary>The IDE from which TcAgent was (indirectly) started: TcAgent chat (TCAGENT_VS_PID) or terminal/process inside VS
    /// (devenv is an ancestor of this process). This way the chat never needs a project name.</summary>
    static DteInstance HostIde(List<DteInstance> inst)
    {
        if (int.TryParse(Environment.GetEnvironmentVariable("TCAGENT_VS_PID"), out var vsPid))
        {
            var hit = inst.FirstOrDefault(i => i.Pid == vsPid);
            if (hit != null) return hit;
        }
        try
        {
            int p = Environment.ProcessId;
            for (int depth = 0; depth < 12 && p > 4; depth++)
            {
                p = ParentPid(p);
                var hit = inst.FirstOrDefault(i => i.Pid == p);
                if (hit != null) return hit;
            }
        }
        catch { }
        return null;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PROCESS_BASIC_INFORMATION { public IntPtr ExitStatus, PebBaseAddress, AffinityMask, BasePriority, UniqueProcessId, InheritedFromUniqueProcessId; }
    [DllImport("ntdll.dll")] static extern int NtQueryInformationProcess(IntPtr h, int cls, ref PROCESS_BASIC_INFORMATION pbi, int len, out int ret);
    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(int access, bool inherit, int pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

    /// <summary>true if this process was (indirectly) started by process pid - e.g. from the TcAgent chat of this IDE.</summary>
    public static bool StartedFrom(int pid) => pid > 0 && Parents().Contains(pid);

    /// <summary>The IDE that shows a question of this process, also before the first call that attaches (AttachRules.QuestionIde).</summary>
    public static int QuestionIde(int attachedPid) =>
        attachedPid > 0 ? attachedPid
                        : AttachRules.QuestionIde(0, Environment.GetEnvironmentVariable("TCAGENT_VS_PID"), Parents(), BridgeClient.Running());

    /// <summary>The parent processes, nearest first.</summary>
    static List<int> Parents()
    {
        var list = new List<int>();
        try
        {
            int p = Environment.ProcessId;
            for (int depth = 0; depth < 12 && p > 4; depth++) list.Add(p = ParentPid(p));
        }
        catch { }
        return list;
    }

    static int ParentPid(int pid)
    {
        var h = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
        if (h == IntPtr.Zero) return 0;
        try
        {
            var pbi = new PROCESS_BASIC_INFORMATION();
            return NtQueryInformationProcess(h, 0, ref pbi, Marshal.SizeOf(pbi), out _) == 0 ? pbi.InheritedFromUniqueProcessId.ToInt32() : 0;
        }
        finally { CloseHandle(h); }
    }

    /// <summary>Selection list in the client (MCP elicitation), if the client supports it.</summary>
    static DteInstance AskUser(List<DteInstance> cands)
    {
        if (cands.Count == 0) return null;
        var enumVals = new System.Text.Json.Nodes.JsonArray();
        var enumNames = new System.Text.Json.Nodes.JsonArray();
        foreach (var i in cands)
        {
            enumVals.Add(i.Pid.ToString());
            enumNames.Add(string.IsNullOrEmpty(i.Solution) ? $"(no solution) - pid {i.Pid}" : $"{Path.GetFileNameWithoutExtension(i.Solution)}  -  {i.Solution}");
        }
        var schema = new System.Text.Json.Nodes.JsonObject
        {
            ["type"] = "object",
            ["properties"] = new System.Text.Json.Nodes.JsonObject
            {
                ["instance"] = new System.Text.Json.Nodes.JsonObject
                {
                    ["type"] = "string", ["title"] = "TwinCAT project",
                    ["description"] = "Which Visual Studio instance should TcAgent work in?",
                    ["enum"] = enumVals, ["enumNames"] = enumNames
                }
            },
            ["required"] = new System.Text.Json.Nodes.JsonArray("instance")
        };
        var answer = Mcp.Elicit("Several TwinCAT projects are open - which one should TcAgent work with?", schema);
        var sel = answer?["instance"]?.ToString();
        return int.TryParse(sel, out var pid) ? cands.FirstOrDefault(i => i.Pid == pid) : null;
    }

    string lastSolution;
    DateTime lostAt = DateTime.MinValue;

    // Check the connection and (re)establish it automatically if needed: after a server restart (never connected: the only
    // open IDE, said in the answer) or when the bound IDE was restarted (COM object dead: the same solution again).
    // A session that was connected never moves to another IDE on its own (#421).
    void EnsureConnected()
    {
        if (Dte != null)
        {
            try { _ = Dte.Solution.FullName; return; }
            catch { Log.Info("Connection to the IDE lost"); Dte = null; SysMan = null; InstanceInfo = "not connected"; lostAt = DateTime.Now; }
        }
        if (!bound)
        {
            try
            {
                Attach(null, 0);
                connectNote = AttachRules.AutoNote(AttachedPid, lastSolution);
                Log.Info("Connected automatically: " + InstanceInfo);
                return;
            }
            catch (Exception ex)
            {
                throw new Exception("Not connected, automatic connection not possible - call tc_attach with solution or pid.\n" + ex.Message);
            }
        }
        var inst = ListInstances();
        var view = inst.Select(i => (i.Pid, i.Solution)).ToList();
        var idx = AttachRules.FindBound(view, boundPid, boundSolution ?? lastSolution);
        if (idx < 0)
        {
            Log.Info("Bound IDE not running: " + AttachRules.Target(boundPid, boundSolution ?? lastSolution));
            throw new Exception(AttachRules.GoneMessage(boundPid, boundSolution ?? lastSolution, view));
        }
        var pick = inst[idx];
        // Right after the IDE went away (crash, closed) do not reconnect on our own: queued calls would otherwise continue
        // in a freshly restarted IDE (and could crash it again). An IDE the user restarted on purpose and that has been
        // running for a while is used again (the same solution).
        if (DateTime.Now - lostAt < TimeSpan.FromSeconds(30) && pick.Pid != AttachedPid)
        {
            DateTime started;
            try { started = System.Diagnostics.Process.GetProcessById(pick.Pid).StartTime; } catch { started = DateTime.Now; }
            if (!(DateTime.Now - started > TimeSpan.FromSeconds(20) && started < lostAt))
                throw new Exception("The connection to the IDE was lost just now (IDE crashed or closed). Tell the user and wait until the IDE " +
                                    "is open again, then call tc_attach - do not repeat changes blindly.");
        }
        Bind((DTE2)pick.Dte, $"{pick.Moniker} | {pick.Solution}");
        AttachedPid = pick.Pid;
        if (!string.IsNullOrEmpty(pick.Solution)) { lastSolution = pick.Solution; BindTo(pick.Pid, pick.Solution); }
        lostAt = DateTime.MinValue;
        Log.Info("Reconnected to the bound IDE: " + InstanceInfo);
    }

    static string Describe(List<DteInstance> inst) =>
        "Running instances:\n" + string.Join("\n", inst.Select(i => $"  pid={i.Pid}  {i.Solution}"));

    public string Open(string solutionPath, bool visible, string progId)
    {
        if (!File.Exists(solutionPath)) throw new FileNotFoundException("Solution not found", solutionPath);
        var ids = string.IsNullOrEmpty(progId) ? ProgIds : new[] { progId };
        Exception last = null;
        foreach (var id in ids)
        {
            var t = Type.GetTypeFromProgID(id);
            if (t == null) continue;
            try
            {
                var dte = (DTE2)Activator.CreateInstance(t);
                dte.SuppressUI = !visible;
                dte.MainWindow.Visible = visible;
                dte.UserControl = visible;
                dte.Solution.Open(solutionPath);
                Bind(dte, $"{id} (started) | {solutionPath}");
                WaitForTwinCatProject(dte, $"{id} (started) | {solutionPath}", solutionPath);
                AttachedPid = 0;
                try { AttachedPid = ListInstances().FirstOrDefault(i => string.Equals(i.Solution, solutionPath, StringComparison.OrdinalIgnoreCase))?.Pid ?? 0; } catch { }
                lastSolution = Path.GetFullPath(solutionPath);
                BindTo(AttachedPid, lastSolution);
                return InstanceInfo;
            }
            catch (Exception ex) { last = ex; }
        }
        throw new Exception("Could not start an IDE: " + (last?.Message ?? "no matching ProgID registered"));
    }

    /// <summary>Starts an IDE, creates a new solution with a TwinCAT XAE project from the Beckhoff project template and connects to it.</summary>
    public string NewSolution(string folder, string name, bool visible, string progId, string template)
    {
        template = string.IsNullOrEmpty(template) ? FindTemplate(@"Base\PrjTemplate\TwinCAT Project.tsproj") : template;
        if (template == null || !File.Exists(template))
            throw new Exception("TwinCAT project template not found (TwinCAT Project.tsproj) - pass template=<path>.");
        folder = Path.GetFullPath(folder);   // the IDE resolves relative paths against its own working directory
        var dir = Path.Combine(folder, name);
        var sln = Path.Combine(dir, name + ".sln");
        if (File.Exists(sln)) throw new Exception("Solution already exists: " + sln + " - open it with tc_open.");
        var ids = string.IsNullOrEmpty(progId) ? ProgIds : new[] { progId };
        Exception last = null;
        foreach (var id in ids)
        {
            var t = Type.GetTypeFromProgID(id);
            if (t == null) continue;
            DTE2 dte = null;
            try
            {
                dte = (DTE2)Activator.CreateInstance(t);
                dte.SuppressUI = !visible;
                dte.MainWindow.Visible = visible;
                dte.UserControl = visible;
                Directory.CreateDirectory(dir);
                dte.Solution.Create(folder, name);
                dte.Solution.SaveAs(sln);
                dte.Solution.AddFromTemplate(template, dir, name, false);
                dte.Solution.SaveAs(sln);
                Bind(dte, $"{id} (new solution) | {sln}");
                AttachedPid = 0;
                try { AttachedPid = ListInstances().FirstOrDefault(i => string.Equals(i.Solution, sln, StringComparison.OrdinalIgnoreCase))?.Pid ?? 0; } catch { }
                lastSolution = sln;
                BindTo(AttachedPid, sln);
                return InstanceInfo;
            }
            catch (Exception ex)
            {
                last = ex;
                try { dte?.Quit(); } catch { }   // do not leave a hidden IDE behind
            }
        }
        throw new Exception("Could not create the solution: " + (last?.Message ?? "no matching ProgID registered"));
    }

    /// <summary>Runs an edit of a project's files while the project is unloaded in Visual Studio, then reloads it.
    /// Designers such as TwinCAT HMI and Scope keep their files in memory and overwrite or choke on changes made from outside.
    /// Open documents of the project are saved and closed first. Must run on the STA thread.
    /// reload=false leaves the project unloaded (the user reloads it). Before the reload the 32-bit memory guard runs again;
    /// if the IDE dies during unload/reload (RPC 0x800706BE ...) an <see cref="IdeLostException"/> is thrown.</summary>
    public T EditUnloaded<T>(string projectFile, Func<T> edit, out string note, bool reload = true)
    {
        note = "";
        var dte = RequireDte();
        var proj = FindProject(dte, projectFile, out var wasUnloaded);
        if (proj == null) return edit();   // not in the solution - plain file edit
        var file = Path.GetFileName(projectFile);
        if (wasUnloaded)                   // already unloaded (an earlier reload=false, a reload whose save question got No): edit the files
        {
            var r = edit();
            if (!reload)
                note = $" ({file} is UNLOADED in Visual Studio - ask the user to reload it: Solution Explorer > right-click the project > Reload Project)";
            else
                try { LoadedProject(projectFile, out _); note = $" ({file} was already unloaded in Visual Studio; changed and reloaded)"; }
                catch (IdeLostException) { throw; }
                catch (Exception ex) { note = $" (the change is written; {ex.Message})"; }
            return r;
        }
        CheckIdeMemory("unloading and reloading " + file);
        var dir = Path.GetDirectoryName(projectFile) ?? "";
        foreach (Document d in dte.Documents.Cast<Document>().ToList())
        {
            try
            {
                if (!(d.FullName ?? "").StartsWith(dir, StringComparison.OrdinalIgnoreCase)) continue;
                if (!d.Saved) d.Save();
                d.Close(vsSaveChanges.vsSaveChangesNo);
            }
            catch (Exception ex) when (IsIdeLost(ex)) { throw Lost(ex, $"closing the documents of {file} (nothing was changed)"); }
            catch { }
        }
        // an unsaved project (e.g. just created, or a designer holding changes outside its document) makes Unload Project
        // ask "Save changes to the following items?" - a modal dialog the agent cannot answer. Save the project first.
        try { if (!proj.Saved) proj.Save(); }
        catch (Exception ex) when (IsIdeLost(ex)) { throw Lost(ex, $"saving {file} before unloading it (nothing was changed)"); }
        catch (Exception ex) { Log.Info($"saving {file} before unloading: {ex.Message}"); }
        var slnName = Path.GetFileNameWithoutExtension(dte.Solution.FullName);
        var projName = proj.Name;
        // Project.UnloadProject/ReloadProject act on the selection in the Solution Explorer - it has to be the active window,
        // otherwise (e.g. while a Scope or HMI editor has the focus) the command is not available and DTE returns E_FAIL.
        void SelectProject() => SelectInSolutionExplorer(dte, slnName, projName);
        void Run(string command)
        {
            try { dte.ExecuteCommand(command); }
            catch (Exception ex) { throw new Exception($"{command} for '{projName}' failed ({ex.Message}) - is the Solution Explorer visible?", ex); }
        }
        try { SelectProject(); Run("Project.UnloadProject"); }
        catch (Exception ex) when (IsIdeLost(ex)) { throw Lost(ex, $"unloading {projName} (nothing was changed)"); }
        T result = default;
        Exception editError = null;
        try { result = edit(); }
        catch (Exception ex) { editError = ex; }
        var written = editError == null ? "the file change was written before" : "the file change failed (" + editError.Message + ")";
        if (!reload)
            note = $" ({projName} was unloaded for the change and left UNLOADED (reload=false) - ask the user to reload it: " +
                   "Solution Explorer > right-click the project > Reload Project, or close and reopen the solution)";
        else
        {
            try
            {
                CheckIdeMemory("reloading " + file);      // the reload is the step that crashes a 32-bit IDE that is out of memory
                SelectProject();
                Run("Project.ReloadProject");
                note = $" ({projName} unloaded for the change and reloaded)";
            }
            catch (Exception ex) when (IsIdeLost(ex)) { throw Lost(ex, $"reloading {projName} - {written}"); }
            catch (Exception ex)
            {
                note = $" ({projName} NOT reloaded automatically: {ex.Message} - {(editError == null ? "the change is written; " : "")}ask the user to " +
                       "reload it: Solution Explorer > right-click the project > Reload Project (or restart the IDE and open the solution))";
            }
        }
        if (editError != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(editError).Throw();
        return result;
    }

    /// <summary>Selects a project in the Solution Explorer (Project.UnloadProject/ReloadProject act on the selection, and only
    /// while the Solution Explorer is the active window - e.g. with an HMI or Scope editor in focus DTE returns E_FAIL).</summary>
    static void SelectInSolutionExplorer(DTE2 dte, string slnName, string projName)
    {
        try { dte.Windows.Item(EnvDTE.Constants.vsWindowKindSolutionExplorer).Activate(); } catch { }
        UIHierarchyItem node = null;
        try { node = dte.ToolWindows.SolutionExplorer.GetItem(slnName + "\\" + projName); } catch { }
        node ??= FindNode(dte.ToolWindows.SolutionExplorer.UIHierarchyItems, projName)
                 ?? throw new Exception($"project '{projName}' not found in the Solution Explorer");
        node.Select(vsUISelectionType.vsUISelectionTypeSelect);
    }

    const string KindUnloaded = "{67294A52-A4F0-11D2-AA88-00C04F688DDE}";        // vsProjectKindUnmodeled: an unloaded project
    const string KindSolutionFolder = "{66A26720-8FB5-11D2-AA7E-00C04F688DDE}";  // vsProjectKindSolutionItems

    static IEnumerable<Project> AllProjects(Projects projects)
    {
        var list = new List<Project>();
        void Add(Project p, int depth)
        {
            if (p == null || depth > 6) return;
            list.Add(p);
            string kind = null;
            try { kind = p.Kind; } catch { }
            if (!string.Equals(kind, KindSolutionFolder, StringComparison.OrdinalIgnoreCase)) return;
            try { foreach (ProjectItem i in p.ProjectItems) { Project sub = null; try { sub = i.SubProject; } catch { } Add(sub, depth + 1); } } catch { }
        }
        foreach (Project p in projects) Add(p, 0);
        return list;
    }

    /// <summary>The project files of the open solution, also in solution folders and also of unloaded projects (by their
    /// UniqueName, the path relative to the solution).</summary>
    public static List<string> ProjectFiles(DTE2 dte)
    {
        var files = new List<string>();
        string slnDir = "";
        try { slnDir = Path.GetDirectoryName(dte.Solution.FullName) ?? ""; } catch { }
        foreach (var p in AllProjects(dte.Solution.Projects))
        {
            string full = null, kind = null, unique = null;
            try { full = p.FullName; } catch { }
            if (!string.IsNullOrEmpty(full)) { files.Add(full); continue; }
            try { kind = p.Kind; } catch { }
            if (!string.Equals(kind, KindUnloaded, StringComparison.OrdinalIgnoreCase)) continue;
            try { unique = p.UniqueName; } catch { }
            if (string.IsNullOrEmpty(unique)) continue;
            try { files.Add(Path.GetFullPath(Path.IsPathRooted(unique) ? unique : Path.Combine(slnDir, unique))); } catch { }
        }
        return files;
    }

    /// <summary>The project of the open solution with this project file, also in solution folders. An unloaded project has no
    /// FullName - it is found by its UniqueName (the path relative to the solution) and reported with unloaded=true.</summary>
    public static Project FindProject(DTE2 dte, string projectFile, out bool unloaded)
    {
        unloaded = false;
        string slnDir = "";
        try { slnDir = Path.GetDirectoryName(dte.Solution.FullName) ?? ""; } catch { }
        foreach (var p in AllProjects(dte.Solution.Projects))
        {
            string full = null, kind = null, unique = null;
            try { full = p.FullName; } catch { }
            if (!string.IsNullOrEmpty(full) && string.Equals(full, projectFile, StringComparison.OrdinalIgnoreCase)) return p;
            try { kind = p.Kind; } catch { }
            if (!string.Equals(kind, KindUnloaded, StringComparison.OrdinalIgnoreCase)) continue;
            try { unique = p.UniqueName; } catch { }
            if (string.IsNullOrEmpty(unique)) continue;
            string path;
            try { path = Path.GetFullPath(Path.IsPathRooted(unique) ? unique : Path.Combine(slnDir, unique)); } catch { continue; }
            if (string.Equals(path, Path.GetFullPath(projectFile), StringComparison.OrdinalIgnoreCase)) { unloaded = true; return p; }
        }
        return null;
    }

    /// <summary>The loaded project with this file. A project left unloaded (e.g. by an earlier edit with reload=false, or a
    /// reload whose save question was answered with No) is reloaded first; note says so. null = not in the solution.
    /// Must run on the STA thread.</summary>
    public Project LoadedProject(string projectFile, out string note)
    {
        note = "";
        var dte = RequireDte();
        var proj = FindProject(dte, projectFile, out var unloaded);
        if (proj == null || !unloaded) return proj;
        string projName = Path.GetFileNameWithoutExtension(projectFile);
        try { projName = proj.Name; } catch { }
        var file = Path.GetFileName(projectFile);
        Log.Info($"{file} is unloaded in the IDE - reloading it");
        CheckIdeMemory("reloading " + file);
        try
        {
            SelectInSolutionExplorer(dte, Path.GetFileNameWithoutExtension(dte.Solution.FullName), projName);
            dte.ExecuteCommand("Project.ReloadProject");
        }
        catch (Exception ex) when (IsIdeLost(ex)) { throw Lost(ex, $"reloading {projName}"); }
        catch (Exception ex)
        {
            throw new Exception($"The project {projName} is UNLOADED in Visual Studio and could not be reloaded automatically ({ex.Message}). " +
                                "Ask the user to reload it: Solution Explorer > right-click the project > Reload Project (or close and reopen the solution), then retry.", ex);
        }
        proj = FindProject(dte, projectFile, out unloaded);
        if (proj == null || unloaded)
            throw new Exception($"The project {projName} is still UNLOADED in Visual Studio after Reload Project (a dialog may have been answered). " +
                                "Ask the user to reload it: Solution Explorer > right-click the project > Reload Project, then retry.");
        note = $"{projName} was unloaded in Visual Studio (left so by an earlier change) and has been reloaded.\n";
        return proj;
    }

    static readonly int[] LostCodes =
    {
        unchecked((int)0x800706BE), unchecked((int)0x800706BA), unchecked((int)0x80010108),
        unchecked((int)0x80010007), unchecked((int)0x80010012)
    };

    /// <summary>The IDE process is gone or no longer answers: RPC_S_CALL_FAILED (0x800706BE), RPC_S_SERVER_UNAVAILABLE (0x800706BA),
    /// RPC_E_DISCONNECTED (0x80010108), RPC_E_SERVER_DIED(_DNE) or a COM object separated from its process.</summary>
    public static bool IsIdeLost(Exception ex)
    {
        for (var e = ex; e != null; e = e.InnerException)
        {
            if (e is IdeLostException or InvalidComObjectException) return true;
            if (Array.IndexOf(LostCodes, e.HResult) >= 0) return true;
            var m = e.Message ?? "";
            if (m.Contains("0x800706BE", StringComparison.OrdinalIgnoreCase) || m.Contains("0x800706BA", StringComparison.OrdinalIgnoreCase) ||
                m.Contains("0x80010108", StringComparison.OrdinalIgnoreCase)) return true;
            if (e is AggregateException ag && ag.InnerExceptions.Count > 0 && ag.InnerExceptions.Any(IsIdeLost)) return true;
        }
        return false;
    }

    /// <summary>Forget the dead IDE connection; no automatic reconnect for a short time (see EnsureConnected).</summary>
    public void MarkLost()
    {
        Log.Info("Connection to the IDE lost (RPC failure)");
        Dte = null; SysMan = null; InstanceInfo = "not connected"; lostAt = DateTime.Now;
    }

    IdeLostException Lost(Exception ex, string during)
    {
        MarkLost();
        var code = ex is COMException || ex.InnerException is COMException ? $" (0x{(ex as COMException ?? (COMException)ex.InnerException!).HResult:X8})" : "";
        return new IdeLostException($"The IDE was lost while {during}{code}: TcXaeShell/Visual Studio crashed or was closed. Tell the user to " +
                                    "restart the IDE and open the solution, then call tc_attach and check the result - do not repeat the change blindly. " +
                                    "With a 32-bit TcXaeShell and a large solution prefer reload=false (the user reloads the project).", ex);
    }

    static UIHierarchyItem FindNode(UIHierarchyItems items, string name, int depth = 0)
    {
        if (items == null || depth > 4) return null;
        foreach (UIHierarchyItem i in items)
        {
            try
            {
                if (string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase)) return i;
                var hit = FindNode(i.UIHierarchyItems, name, depth + 1);
                if (hit != null) return hit;
            }
            catch { }
        }
        return null;
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    static extern bool IsWow64Process(IntPtr process, out bool wow64);

    /// <summary>
    /// The TwinCAT XAE Shell is a 32-bit process. With a large project, HMI and Scope open it runs out of address space,
    /// and reloading a project then crashes it (OutOfMemoryException in the event log). Refuse such steps in time.
    /// </summary>
    /// <summary>Process ID of the connected IDE; after tc_open / tc_new_solution found through the running object table (0 = unknown).</summary>
    public int IdePid()
    {
        if (AttachedPid <= 0)
            try
            {
                var sln = Dte?.Solution?.FullName;
                if (!string.IsNullOrEmpty(sln))
                    AttachedPid = ListInstances().FirstOrDefault(i => string.Equals(i.Solution, sln, StringComparison.OrdinalIgnoreCase))?.Pid ?? 0;
            }
            catch { }
        return AttachedPid;
    }

    public void CheckIdeMemory(string what)
    {
        if (IdePid() <= 0) return;
        string problem = null;
        try
        {
            using var p = System.Diagnostics.Process.GetProcessById(AttachedPid);
            if (!IsWow64Process(p.Handle, out var wow64) || !wow64) return;          // 64-bit IDE (VS 2022): no limit
            long mb = p.PrivateMemorySize64 / (1024 * 1024), vmb = p.VirtualMemorySize64 / (1024 * 1024);
            Log.Info($"IDE memory (32-bit): private {mb} MB, virtual {vmb} MB");
            if (mb > 1800 || vmb > 3300)
                problem = $"The IDE is a 32-bit process and already uses {mb} MB ({vmb} MB address space) - {what} could crash it " +
                          "(out of memory). Ask the user to save and restart the IDE (or to use Visual Studio 2022, 64-bit), then retry.";
        }
        catch { }   // memory unknown - do not block
        if (problem != null) throw new Exception(problem);
    }

    /// <summary>The folder of the .tsproj of the TwinCAT project TcAgent works with (null = unknown). Must run on the STA thread.</summary>
    public string TwinCatProjectDir() => TwinCatProject() is { } p ? Path.GetDirectoryName(p.FullName) : null;

    /// <summary>The DTE project of the TwinCAT project TcAgent works with (.tsproj), null = unknown. Must run on the STA thread.</summary>
    Project TwinCatProject()
    {
        var dte = RequireDte();
        Project first = null;
        foreach (Project p in dte.Solution.Projects)
            try
            {
                if (p.Object is not ITcSysManager sm) continue;
                if (ReferenceEquals(sm, SysMan)) return p;
                first ??= p;
            }
            catch { }
        return first;
    }

    /// <summary>Saves the TwinCAT project (.tsproj) and with it its PLC projects (.plcproj) - only these, not the open
    /// documents or other projects. Returns the .tsproj, null if it could not be saved. Must run on the STA thread.</summary>
    public string SaveTwinCatProject()
    {
        var p = TwinCatProject();
        if (p == null) return null;
        p.Save();
        return p.FullName;
    }

    /// <summary>Beckhoff template below ...\TwinCAT\3.1\Components\ (TWINCAT3DIR, C:\TwinCAT, Program Files (x86)).</summary>
    public static string FindTemplate(string relative)
    {
        var roots = new List<string>();
        var env = Environment.GetEnvironmentVariable("TWINCAT3DIR");
        if (!string.IsNullOrEmpty(env)) roots.Add(Path.Combine(env, "Components"));
        roots.Add(@"C:\TwinCAT\3.1\Components");
        roots.Add(@"C:\Program Files (x86)\Beckhoff\TwinCAT\3.1\Components");
        return roots.Select(r => Path.Combine(r, relative)).FirstOrDefault(File.Exists);
    }

    public void Save()
    {
        var dte = RequireDte();
        foreach (Project p in dte.Solution.Projects) { try { p.Save(); } catch { } }
        try { dte.Solution.SaveAs(dte.Solution.FullName); } catch { }
    }

    /// <summary>After tc_open/CLI: wait until the solution is loaded and the TwinCAT project is reachable.</summary>
    public void WaitForTwinCat(int timeoutSec)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var info = InstanceInfo.Split(" | TwinCAT project")[0].Split(" | WARNING")[0];
        while (true)
        {
            try
            {
                if (Dte.Solution.IsOpen)
                {
                    Bind(Dte, info);
                    if (SysMan != null) return;
                }
            }
            catch { /* IDE still busy */ }
            if (sw.Elapsed.TotalSeconds > timeoutSec) throw new Exception($"TwinCAT project not loaded after {timeoutSec} s: {InstanceInfo}");
            System.Threading.Thread.Sleep(1000);
        }
    }

    /// <summary>Close a self-started IDE without saving (CLI).</summary>
    public void CloseIde()
    {
        if (Dte == null) return;
        try { Dte.Solution.Close(false); } catch { }
        try { Dte.Quit(); } catch { }
        Dte = null; SysMan = null; InstanceInfo = "not connected";
    }

    /// <summary>Why the last Bind found no TwinCAT project (null = nothing more to say than "none in the solution").</summary>
    string bindProblem, lastLoggedBindProblem;

    void Bind(DTE2 dte, string info)
    {
        Dte = dte;
        SysMan = null;
        bindProblem = null;
        var unreachable = new List<(string name, int hresult)>();
        var plcOnly = new List<string>();
        foreach (Project p in dte.Solution.Projects)
        {
            object obj = null;
            try { obj = p.Object; } catch { }
            if (obj is ITcSysManager sm)
            {
                SysMan = sm;
                try { info += $" | TwinCAT project: {p.Name}"; } catch { }
                break;
            }
            // the cast failed: tell "not a TwinCAT project" apart from "a TwinCAT project TcAgent cannot reach" (#9)
            string kind = null, file = null, name = null;
            try { kind = p.Kind; } catch { }
            try { file = p.FullName; } catch { }
            try { name = p.Name; } catch { }
            if (obj != null && ToolReports.IsTwinCatProject(kind, file))   // no object yet: still loading or unloaded
                unreachable.Add((name ?? Path.GetFileName(file), QueryHResult(obj, typeof(ITcSysManager).GUID)));
            else if ((file ?? "").EndsWith(".plcproj", StringComparison.OrdinalIgnoreCase)) plcOnly.Add(name ?? Path.GetFileName(file));
        }
        if (SysMan == null)
        {
            bindProblem = ToolReports.NoTwinCatProjectReason(unreachable, plcOnly, Environment.Is64BitProcess, IdeIs32Bit(dte));
            if (bindProblem != null && bindProblem != lastLoggedBindProblem) Log.Info("No TwinCAT project bound: " + bindProblem);
            lastLoggedBindProblem = bindProblem;
        }
        InstanceInfo = info + (SysMan == null ? " | WARNING: " + (bindProblem ?? "no TwinCAT project in the solution") : "");
    }

    /// <summary>HRESULT of a QueryInterface for an interface on a COM object (0 = S_OK or unknown).</summary>
    static int QueryHResult(object comObject, Guid iid)
    {
        IntPtr unk = IntPtr.Zero;
        try
        {
            unk = Marshal.GetIUnknownForObject(comObject);
            var hr = Marshal.QueryInterface(unk, ref iid, out var itf);
            if (itf != IntPtr.Zero) Marshal.Release(itf);
            return hr;
        }
        catch (Exception e) { return e.HResult; }
        finally { if (unk != IntPtr.Zero) Marshal.Release(unk); }
    }

    /// <summary>Whether the connected IDE is a 32-bit process (XAE Shell on the VS 2017 base).</summary>
    bool IdeIs32Bit(DTE2 dte)
    {
        if (AttachedPid > 0)
            try
            {
                using var p = System.Diagnostics.Process.GetProcessById(AttachedPid);
                if (IsWow64Process(p.Handle, out var wow64)) return wow64;
            }
            catch { }
        try { return (dte.Version ?? "").StartsWith("15.", StringComparison.Ordinal); } catch { return false; }
    }

    /// <summary>The solution is open before its projects are loaded: without waiting, tc_open reported "no TwinCAT project".</summary>
    void WaitForTwinCatProject(DTE2 dte, string info, string solutionPath)
    {
        if (!ToolReports.MentionsTwinCatProject(File.ReadAllText(solutionPath))) return;
        var end = DateTime.Now.AddSeconds(90);
        while (SysMan == null && DateTime.Now < end)
        {
            System.Threading.Thread.Sleep(500);
            try { Bind(dte, info); } catch { /* the IDE is busy loading */ }
        }
    }

    public ITcSysManager RequireSysMan()
    {
        EnsureConnected();
        // a project that was still loading when the IDE was connected
        if (SysMan == null && Dte != null) try { Bind(Dte, InstanceInfo.Split(" | WARNING")[0]); } catch { }
        return SysMan ?? throw new Exception(bindProblem != null
            ? "No TwinCAT project bound: " + bindProblem
            : "The connected solution contains no TwinCAT project - tc_attach to a different solution.");
    }

    public DTE2 RequireDte() { EnsureConnected(); return Dte; }

    // ------------------------------------------------------------------ Tree
    public ITcSmTreeItem Item(string path)
    {
        try { return RequireSysMan().LookupTreeItem(path); }
        catch (COMException) { throw new TreeItemNotFoundException(path); }
    }

    /// <summary>For the error text of a path that does not exist (STA thread): how far the path exists, the items below that
    /// point and the one most likely meant - so the agent takes a real path instead of guessing again.</summary>
    public string ExplainMissing(string path)
    {
        var parts = (path ?? "").Split('^');
        var sm = RequireSysMan();
        for (int n = parts.Length - 1; n >= 1; n--)
        {
            var head = string.Join("^", parts.Take(n));
            ITcSmTreeItem it;
            try { it = sm.LookupTreeItem(head); } catch { continue; }
            var names = new List<string>();
            try { foreach (var c in Children(it)) { try { names.Add(c.Name); } catch { } if (names.Count >= 200) break; } } catch { }
            var guess = names.Count > 0 ? ToolArgs.Closest(parts[n], names) : null;
            var full = guess != null ? head + "^" + guess + (n + 1 < parts.Length ? "^" + string.Join("^", parts.Skip(n + 1)) : "") : null;
            if (full != null)
                try { sm.LookupTreeItem(full); } catch { full = guess != null ? head + "^" + guess : null; }
            return $"\nThe path exists up to '{head}', which has no item '{parts[n]}'." +
                   (full != null ? $" Did you mean '{full}'?" : "") +
                   (names.Count > 0 ? $" Items below '{head}': {string.Join(", ", names.Take(40))}{(names.Count > 40 ? $" … ({names.Count})" : "")}." : " It has no items.") +
                   " Take paths from tc_tree or tc_plc_search, do not build them from names.";
        }
        return $"\nNot even '{parts[0]}' exists. Roots: TIPC (PLC), TIID (I/O), TIRC/TIRT/TIRS (real-time), TINC (NC), TISC (safety) - call tc_tree for the real paths.";
    }

    /// <summary>PathName, or a note when the IDE cannot give it: right after tc_plc_project_add an item can stay broken for COM
    /// (OverflowException) until the solution is reloaded - the rest of the tree is still shown (TcAgent-internal#546).</summary>
    public static string SafePath(ITcSmTreeItem it)
    {
        try { return it.PathName; }
        catch (Exception ex) { return $"<path not readable: {(ex.InnerException ?? ex).GetType().Name} - the IDE needs the solution reloaded (close and open it)>"; }
    }

    public static IEnumerable<ITcSmTreeItem> Children(ITcSmTreeItem item)
    {
        foreach (ITcSmTreeItem c in item) yield return c;
    }

    public string Tree(string path, int depth)
    {
        var sb = new StringBuilder();
        void Walk(ITcSmTreeItem it, int level)
        {
            sb.Append(' ', level * 2).Append(it.Name)
              .Append($"  [type={it.ItemType} sub={it.ItemSubType}]  {SafePath(it)}").AppendLine();
            if (level >= depth) return;
            foreach (var c in Children(it)) Walk(c, level + 1);
        }
        if (string.IsNullOrEmpty(path))
            foreach (var root in new[] { "TIRC", "TIRS", "TIRT", "TIPC", "TIID", "TINC", "TICC", "TIAC", "TISC" })   // TISC = SAFETY (TwinSAFE), if present
            {
                ITcSmTreeItem r = null;
                try { r = RequireSysMan().LookupTreeItem(root); } catch { }
                if (r != null) Walk(r, 0);
            }
        else Walk(Item(path), 0);
        return sb.ToString();
    }

    // ------------------------------------------------------------------ Build / error list
    public string Build(string projectHint, bool rebuild, bool checkAll = true)
    {
        var dte = RequireDte();
        var sb = dte.Solution.SolutionBuild;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        if (rebuild) sb.Clean(true);
        sb.Build(true);
        var tBuild = sw.Elapsed.TotalSeconds;
        var failed = sb.LastBuildInfo;
        // TwinCAT only compiles POUs that are used - "Check all objects" also finds errors in unused code
        var checkedInfo = "";
        var (compile, runtime) = ReadErrorList(1000);   // the check clears the messages of the build
        if (checkAll)
        {
            var (c, r) = ReadAfterEach(PlcProjects(), plc =>
                checkedInfo += CheckAllObjects(plc) ? $"All objects checked: {plc.Name}\n" : $"Check all objects not available: {plc.Name}\n", 1000);
            compile.AddRange(c.Where(e => !compile.Contains(e)));
            runtime.AddRange(r.Where(e => !runtime.Contains(e)));
        }
        var tCheck = sw.Elapsed.TotalSeconds - tBuild;
        // a failed save of an earlier write ("Writing file ... failed") stays in the error list until the IDE restarts - it is
        // not a compiler message and does not make the build fail
        var fileMessages = compile.Where(IsFileWriteMessage).ToList();
        compile = compile.Where(e => !IsFileWriteMessage(e)).ToList();
        int errs = compile.Count(e => e.Level == "ERROR"), warns = compile.Count(e => e.Level == "WARN");
        var o = new StringBuilder($"Build {(failed == 0 && errs == 0 ? "SUCCEEDED" : "FAILED")}: " +
                                  $"{failed} failed projects, {errs} compiler errors, {warns} warnings\n");
        o.Append(checkedInfo);
        o.AppendLine(System.FormattableString.Invariant($"Duration: {sw.Elapsed.TotalSeconds:0.0} s (build {tBuild:0.0} s") +
                     (checkAll ? System.FormattableString.Invariant($", check all objects {tCheck:0.0} s)") : ")"));
        // XAE lists duplicate device descriptions (ESI files of the installation) as INFO on every build - one line instead
        static bool EsiDuplicate(ErrorEntry e) => e.Level == "INFO" && (e.Text ?? "").Contains("already exists in file");
        int esiDup = compile.Count(EsiDuplicate);
        foreach (var e in compile.Where(e => !EsiDuplicate(e))) o.AppendLine(e.ToString());
        if (esiDup > 0)
            o.AppendLine($"({esiDup} INFO messages 'device ... already exists in file ...' hidden - duplicate ESI device descriptions of the TwinCAT installation, not a project problem)");
        AppendFileMessages(o, fileMessages);
        if (runtime.Count > 0)
            o.AppendLine($"({runtime.Count} runtime/TcUnit messages hidden - see tc_errors kind=runtime or tc_test_results)");
        return o.ToString();
    }

    /// <summary>"Writing file ... failed" (a save that failed, e.g. while another process held the file): an IDE message, not
    /// one of the compiler. It stays in the error list after a later successful save.</summary>
    static bool IsFileWriteMessage(ErrorEntry e) => Guards.IsFileWriteMessage(e.Text);

    static void AppendFileMessages(StringBuilder o, List<ErrorEntry> messages)
    {
        if (messages.Count == 0) return;
        o.AppendLine($"\nFile messages of the IDE ({messages.Count}, not counted as compiler errors - they stay in the error list after a later " +
                     "successful save; check the file with tc_plc_read, tc_save writes it again):");
        foreach (var e in messages.Take(10)) o.AppendLine("  " + e.Level + " " + (e.Text ?? "").Replace("\n", " "));
    }

    // The gate before tc_activate: a plain build (no "check all objects" - unused code does not break the build)
    public (bool ok, string report) BuildForActivate()
    {
        var report = Build(null, false, checkAll: false);
        return (report.StartsWith("Build SUCCEEDED"), report);
    }

    /// <summary>Runs an action per PLC project and reads the error list after each one: the next PLC project clears the
    /// messages of the one before, so a list read at the end shows only the last project.</summary>
    public (List<ErrorEntry> compile, List<ErrorEntry> runtime) ReadAfterEach(IEnumerable<ITcSmTreeItem> plcs, Action<ITcSmTreeItem> action, int max,
                                                                              bool settle = false)
    {
        var compile = new List<ErrorEntry>(); var runtime = new List<ErrorEntry>();
        foreach (var plc in plcs)
        {
            action(plc);
            var (c, r) = settle ? ReadErrorListSettled(max) : ReadErrorList(max);
            // for reports like "check 0 errors, build 51": what the list held after each PLC project
            string plcName = "?";
            try { plcName = plc.Name; } catch { }
            Log.Info($"error list after {plcName}: {c.Count(e => e.Level == "ERROR")} errors, {c.Count(e => e.Level == "WARN")} warnings, " +
                     $"{c.Count} compile entries ({c.Count(e => string.IsNullOrEmpty(e.File) && string.IsNullOrEmpty(e.Project))} without file and project), {r.Count} runtime");
            compile.AddRange(c.Where(e => !compile.Contains(e)));
            runtime.AddRange(r.Where(e => !runtime.Contains(e)));
        }
        return (compile, runtime);
    }

    // Only "Check all objects": compiler errors without a build (no executable code, no files)
    public string Check()
    {
        RequireDte();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var info = new StringBuilder();
        var plcs = PlcProjects();
        if (plcs.Count == 0) return "No PLC project found.";
        var (all, runtime) = ReadAfterEach(plcs, plc =>
        {
            if (!CheckAllObjects(plc)) info.AppendLine($"Check all objects not available: {plc.Name} - use tc_build instead");
        }, 1000, settle: true);
        // compiler messages carry a source position; entries without one (import results, device descriptions, older
        // messages of other tools) are listed separately and do not count; INFO lines are progress noise
        static bool FromCompiler(ErrorEntry e) => !string.IsNullOrEmpty(e.File) && !e.File.StartsWith(":") || !string.IsNullOrEmpty(e.Project);
        // HMI projects write their build log (nuget restore, virtual mappings ...) into the error list - not PLC messages
        static bool FromHmi(ErrorEntry e) => (e.Project ?? "").EndsWith(".hmiproj", StringComparison.OrdinalIgnoreCase) ||
                                            (e.File ?? "").EndsWith(".hmiproj", StringComparison.OrdinalIgnoreCase);
        all = all.Where(e => !FromHmi(e)).ToList();
        var fileMessages = all.Where(IsFileWriteMessage).ToList();
        all = all.Where(e => !IsFileWriteMessage(e)).ToList();
        var compile = all.Where(e => e.Level != "INFO" && FromCompiler(e)).ToList();
        var other = all.Where(e => e.Level is "ERROR" or "WARN" && !FromCompiler(e)).ToList();
        int errs = compile.Count(e => e.Level == "ERROR"), warns = compile.Count(e => e.Level == "WARN");
        var o = new StringBuilder($"Check {(errs == 0 ? "OK" : "ERRORS")}: {errs} compiler errors, {warns} warnings " +
                                  $"({string.Join(", ", plcs.Select(p => p.Name))}; " +
                                  System.FormattableString.Invariant($"{sw.Elapsed.TotalSeconds:0.0} s)") + "\n");
        o.Append(info);
        foreach (var e in compile.Where(e => e.Level == "ERROR")) o.AppendLine(e.ToString());
        var shownWarn = compile.Where(e => e.Level == "WARN").Take(40).ToList();
        foreach (var e in shownWarn) o.AppendLine(e.ToString());
        if (warns > shownWarn.Count) o.AppendLine($"... {warns - shownWarn.Count} more warnings (tc_errors kind=compile)");
        if (other.Count > 0)
        {
            o.AppendLine($"\nOther messages in the error list without source position ({other.Count}, not counted - e.g. from an import or older):");
            foreach (var e in other.Take(10)) o.AppendLine("  " + e.Level + " " + e.Text.Replace("\n", " "));
        }
        AppendFileMessages(o, fileMessages);
        if (runtime.Count > 0)
            o.AppendLine($"({runtime.Count} runtime/TcUnit messages hidden - see tc_errors kind=runtime or tc_test_results)");
        return o.ToString();
    }

    // PLC projects (type 600) under TIPC
    public List<ITcSmTreeItem> PlcProjects()
    {
        var list = new List<ITcSmTreeItem>();
        // the enumeration returns generic tree items; LookupTreeItem returns the PLC project object with its own
        // methods (CheckAllObjects ...). With Remote Manager 4020.56, calling a project interface on the enumerated item
        // crashed the IDE.
        foreach (var plc in Children(Item("TIPC")))
            foreach (var c in Children(plc))
                if (c.ItemType == 600) list.Add(Item(c.PathName));
        return list;
    }

    // All PLC objects below the PLC projects (or a start node), without library references
    public IEnumerable<ITcSmTreeItem> PlcObjects(ITcSmTreeItem root = null)
    {
        var roots = root != null ? new List<ITcSmTreeItem> { root } : PlcProjects();
        foreach (var r in roots)
            foreach (var x in WalkPlc(r)) yield return x;
    }

    static IEnumerable<ITcSmTreeItem> WalkPlc(ITcSmTreeItem it)
    {
        var kids = new List<ITcSmTreeItem>();
        try { kids.AddRange(Children(it)); } catch { }
        foreach (var c in kids)
        {
            if (c is ITcPlcLibraryManager) continue;
            yield return c;
            foreach (var g in WalkPlc(c)) yield return g;
        }
    }

    // ------------------------------------------------------------------ Editor context
    // What the user currently has open/selected in the IDE. Cursor/selection only as far as the editor exposes them via DTE.
    public string EditorContext()
    {
        var dte = RequireDte();
        var o = new StringBuilder();
        static string S(Func<string> f) { try { return f() ?? ""; } catch (Exception ex) { return "(" + ex.Message + ")"; } }

        var caption = S(() => dte.ActiveWindow.Caption);
        o.AppendLine("Active window: " + caption);
        Document doc = null;
        try { doc = dte.ActiveDocument; } catch { }
        var names = new List<string> { caption };
        if (doc != null)
        {
            o.AppendLine("Active document: " + S(() => doc.FullName));
            names.Add(S(() => doc.Name));
            // TwinCAT opens methods/properties as "<path>\\FB.TcPOU@Method" -> qualified name "FB.Method".
            // Important because the window caption is missing when the chat or another tool window has focus
            // and a plain name like "Start" can occur in several FBs.
            var full = S(() => doc.FullName);
            var at = full.LastIndexOf('@');
            if (at > 0)
            {
                var pou = System.IO.Path.GetFileNameWithoutExtension(full[..at]);
                var member = full[(at + 1)..];
                if (pou.Length > 0 && member.Length > 0) names.Insert(0, pou + "." + member);
            }
            else if (full.Length > 0) names.Insert(0, System.IO.Path.GetFileNameWithoutExtension(full));
            TextSelection ts = null;
            try { ts = doc.Selection as TextSelection; } catch { }
            if (ts == null) try { ts = (doc.Object("TextDocument") as TextDocument)?.Selection; } catch { }
            if (ts != null)
            {
                o.AppendLine($"Cursor: line {S(() => ts.ActivePoint.Line.ToString())}, column {S(() => ts.ActivePoint.LineCharOffset.ToString())}");
                var sel = S(() => ts.Text);
                if (sel.Length > 0) o.AppendLine("Selection:\n" + (sel.Length > 4000 ? sel[..4000] + "..." : sel));
                var line = S(() => { var ep = ts.ActivePoint.CreateEditPoint(); ep.StartOfLine(); return ep.GetLines(ep.Line, ep.Line + 1); });
                if (line.Length > 0) o.AppendLine("Current line: " + line.TrimEnd());
            }
            else o.AppendLine("Cursor/selection: not available from the TwinCAT editor via DTE (provided by the TcAgentBridge extension)");
        }
        else o.AppendLine("No active document");

        var selected = new List<string>();
        try { foreach (SelectedItem si in dte.SelectedItems) { var n = S(() => si.Name); if (n.Length > 0) selected.Add(n); } } catch { }
        if (selected.Count > 0) o.AppendLine("Selected in Solution Explorer: " + string.Join(", ", selected));

        // Map window/document names to TwinCAT tree paths so that tc_plc_read can be used directly.
        // The active document comes first and is resolved uniquely from its file path ("...\FB.TcPOU@Method") -
        // a plain name like "Start" can occur in several FBs.
        var docPaths = doc != null ? ResolveDocPath(S(() => doc.FullName)) : new List<string>();
        var paths = docPaths.Count > 0
            // the node selected in the Solution Explorer is usually the open object itself: its plain name ("Exchange") would
            // add every object of that name - only names that are not the open object count
            ? docPaths.Concat(ResolvePlcPaths(selected.Where(s => !docPaths.Any(d => d.EndsWith("^" + Path.GetFileNameWithoutExtension(s), StringComparison.OrdinalIgnoreCase))))
                                .Where(p => !docPaths.Contains(p))).ToList()
            : ResolvePlcPaths(names.Concat(selected));
        o.AppendLine(paths.Count > 0 ? "Tree path(s):\n  " + string.Join("\n  ", paths) : "Tree path: cannot be determined unambiguously");
        return o.ToString();
    }

    // Names + paths of all PLC objects, cached briefly. Every COM access runs on the VS UI thread -
    // a full tree walk on every context query makes the IDE (including the chat window) stutter.
    List<(string Name, string Path)> plcIndex;
    DateTime plcIndexAt;
    public void InvalidatePlcIndex() => plcIndex = null;
    public List<(string Name, string Path)> PlcIndex()
    {
        if (plcIndex != null && DateTime.UtcNow - plcIndexAt < TimeSpan.FromMinutes(2)) return plcIndex;
        var list = new List<(string, string)>();
        foreach (var it in PlcObjects())
            try { list.Add((it.Name, it.PathName)); } catch { }
        plcIndex = list; plcIndexAt = DateTime.UtcNow;
        return list;
    }

    public List<string> ResolvePlcPathsPublic(string dottedName) => ResolvePlcPaths(new[] { dottedName });

    /// <summary>
    /// Tree path(s) of an editor document: "C:\...\POUs\Sdk\SdkControlFB.TcPOU@Start" -> ...^SdkControlFB^Start.
    /// Objects with the same name (e.g. two FBs in different PLC projects) are told apart by the folder names
    /// in the file path. Empty list if the document is not a PLC object.
    /// </summary>
    public List<string> ResolveDocPath(string fullName)
    {
        var res = new List<string>();
        if (string.IsNullOrWhiteSpace(fullName) || fullName.StartsWith("(")) return res;
        var at = fullName.LastIndexOf('@');
        var file = at > 0 ? fullName[..at] : fullName;
        var member = at > 0 ? fullName[(at + 1)..] : "";
        var ext = System.IO.Path.GetExtension(file);
        if (!new[] { ".TcPOU", ".TcDUT", ".TcGVL", ".TcIO", ".TcTTO" }.Contains(ext, StringComparer.OrdinalIgnoreCase)) return res;
        var segs = new List<string> { System.IO.Path.GetFileNameWithoutExtension(file) };
        if (member.Length > 0) segs.AddRange(member.Split('.', StringSplitOptions.RemoveEmptyEntries));
        var tail = "^" + string.Join("^", segs);
        var cands = PlcIndex().Select(x => x.Path).Where(p => p.EndsWith(tail, StringComparison.OrdinalIgnoreCase)).Distinct().ToList();
        if (cands.Count <= 1) return cands;
        // ambiguous: candidate whose tree folders match the folders in the file path best
        var dirs = (System.IO.Path.GetDirectoryName(file) ?? "").Split('\\', '/').Where(d => d.Length > 0)
                   .ToHashSet(StringComparer.OrdinalIgnoreCase);
        int Score(string p) => p.Split('^').Count(dirs.Contains);
        var best = cands.Max(Score);
        return cands.Where(p => Score(p) == best).ToList();
    }

    List<string> ResolvePlcPaths(IEnumerable<string> rawNames)
    {
        var names = rawNames.ToList();
        return names.Any(n => !string.IsNullOrWhiteSpace(n) && !n.StartsWith("(")) ? PlainText.ResolveNames(names, PlcIndex()) : new List<string>();
    }

    // Calls CheckAllObjects of the PLC project by name (IDispatch, late binding). Not through the newest ITcPlcIECProject*
    // interface of the interop: the interop is generated from the type library of the newest TwinCAT build, and with an
    // older Remote Manager (e.g. 3.1.4020.56) the early-bound call crashed the IDE (access violation in
    // TwinCAT System Manager.dll) - the interface answers QueryInterface but its methods are laid out differently.
    public bool CheckAllObjects(ITcSmTreeItem plcProject)
    {
        try
        {
            plcProject.GetType().InvokeMember("CheckAllObjects", System.Reflection.BindingFlags.InvokeMethod, null, plcProject, null);
            return true;
        }
        catch (COMException ex) when ((uint)ex.ErrorCode == 0x80020006) { return false; }   // DISP_E_UNKNOWNNAME: not available
        catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException is COMException ce && (uint)ce.ErrorCode == 0x80020006) { return false; }
        catch (MissingMethodException) { return false; }
    }

    /// <param name="Stamp">Timestamp of a runtime message (local time), otherwise null</param>
    public record ErrorEntry(string Level, string Project, string File, int Line, int Column, string Text, bool Runtime, DateTime? Stamp = null)
    {
        public override string ToString() => $"{Level}\t{Project}\t{File}:{Line}:{Column}\t{Text}";
    }

    // PLC runtime messages (e.g. TcUnit, ADSLOGSTR) also appear in the error list:
    // without a file, the text starts with a timestamp and "| 'Task' (Port):".
    // Date format depends on the IDE language: 11.10.2026 / 10/11/2026 / 2026-10-11, time possibly with AM/PM.
    static readonly System.Text.RegularExpressions.Regex RuntimeMsg =
        new(@"^(?<ts>\d{1,4}[./-]\d{1,2}[./-]\d{1,4} \d{1,2}:\d{2}:\d{2}(?:\s?[AaPp][Mm])?)(?:\s+(?<ms>\d{1,3})\s*ms)?.*?\|\s*'[^']*'\s*\(\d+\):\s*", System.Text.RegularExpressions.RegexOptions.Compiled);

    static readonly string[] StampFormats =
        { "d.M.yyyy H:mm:ss", "M/d/yyyy h:mm:ss tt", "M/d/yyyy H:mm:ss", "d/M/yyyy H:mm:ss", "yyyy-MM-dd H:mm:ss", "yyyy/MM/dd H:mm:ss" };

    static DateTime? ParseStamp(string ts) =>
        DateTime.TryParseExact(ts.Trim(), StampFormats, System.Globalization.CultureInfo.InvariantCulture,
                               System.Globalization.DateTimeStyles.AllowInnerWhite, out var d) ? d : null;

    /// <summary>
    /// Reads the error list once it has settled. "Check all objects" returns before the IDE has refreshed the error list:
    /// read at once, tc_check right after tc_plc_write reported "0 errors" or the errors of the code before (#1). Waits
    /// until two reads in a row are equal (at least 0.5 s after the action, at most 10 s).
    /// </summary>
    public (List<ErrorEntry> compile, List<ErrorEntry> runtime) ReadErrorListSettled(int max)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        System.Threading.Thread.Sleep(500);
        var last = ReadErrorList(max);
        string Key((List<ErrorEntry> c, List<ErrorEntry> r) l) => string.Join("\n", l.c.Select(e => e.ToString())) + "|" + l.r.Count;
        var lastKey = Key(last);
        while (sw.Elapsed < TimeSpan.FromSeconds(10))
        {
            System.Threading.Thread.Sleep(400);
            var now = ReadErrorList(max);
            var key = Key(now);
            if (key == lastKey) return now;
            last = now; lastKey = key;
        }
        Log.Info("error list still changing after 10 s - using the last read");
        return last;
    }

    public (List<ErrorEntry> compile, List<ErrorEntry> runtime) ReadErrorList(int max)
    {
        var dte = RequireDte();
        var items = dte.ToolWindows.ErrorList.ErrorItems;
        var compile = new List<ErrorEntry>(); var runtime = new List<ErrorEntry>();
        int n = items.Count;
        for (int i = 1; i <= n && i <= max; i++)
        {
            var e = items.Item(i);
            string lvl = e.ErrorLevel switch
            {
                vsBuildErrorLevel.vsBuildErrorLevelHigh => "ERROR",
                vsBuildErrorLevel.vsBuildErrorLevelMedium => "WARN",
                _ => "INFO"
            };
            string text = e.Description ?? "";
            var m = RuntimeMsg.Match(text);
            bool rt = string.IsNullOrEmpty(e.FileName) && m.Success;
            var entry = new ErrorEntry(lvl, e.Project, e.FileName, e.Line, e.Column, rt ? text.Substring(m.Length) : text, rt,
                                       rt ? ParseStamp(m.Groups["ts"].Value)?.AddMilliseconds(m.Groups["ms"].Success ? int.Parse(m.Groups["ms"].Value) : 0) : null);
            // HMI projects log their build steps (nuget restore, virtual mappings ...) as warnings - not compiler messages
            if (!rt && lvl != "ERROR" && ((e.Project ?? "").EndsWith(".hmiproj", StringComparison.OrdinalIgnoreCase) ||
                                          (e.FileName ?? "").EndsWith(".hmiproj", StringComparison.OrdinalIgnoreCase))) continue;
            (rt ? runtime : compile).Add(entry);
        }
        return (compile, runtime);
    }

    /// <summary>Runtime messages in chronological order (the error list is not reliably sorted;
    /// equal timestamps keep their order in the list, following the list's direction).</summary>
    public static List<ErrorEntry> Chronological(List<ErrorEntry> entries)
    {
        var withStamp = entries.Where(e => e.Stamp != null).ToList();
        bool newestFirst = withStamp.Count > 1 && withStamp[0].Stamp > withStamp[^1].Stamp;
        return entries.Select((e, i) => (e, i))
                      .OrderBy(x => x.e.Stamp ?? DateTime.MinValue)
                      .ThenBy(x => newestFirst ? -x.i : x.i)
                      .Select(x => x.e).ToList();
    }

    public static string RuntimeLine(ErrorEntry e) =>
        (e.Stamp?.ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture) ?? "(no time)") + "  " + e.Text;

    public string ErrorList(int max, string kind)
    {
        var (compile, runtime) = ReadErrorList(20000);   // the list is not sorted: max means the newest, not the first ones
        var o = new StringBuilder();
        if (kind != "runtime")
        {
            o.AppendLine($"Compiler/project: {compile.Count} entries ({compile.Count(e => e.Level == "ERROR")} errors, {compile.Count(e => e.Level == "WARN")} warnings)");
            foreach (var e in compile.Take(max)) o.AppendLine(e.ToString());
        }
        if (kind != "compile")
        {
            o.AppendLine($"Runtime/TcUnit: {runtime.Count} messages (newest first, time of the target system)");
            foreach (var e in Enumerable.Reverse(Chronological(runtime)).Take(max)) o.AppendLine(RuntimeLine(e));
        }
        return o.ToString();
    }

    // TcUnit result from the runtime messages: summary + failed tests (same parser as TcAgent.exe test)
    public string TestResults()
    {
        var (_, runtime) = ReadErrorList(20000);
        var r = TcUnitResults.Parse(Chronological(runtime).Select(e => e.Text));
        var o = new StringBuilder();
        if (r.Finished)
            o.AppendLine(System.FormattableString.Invariant(
                $"TcUnit: {r.TotalCount} tests in {r.SuiteCount ?? r.Suites.Count} suites, {r.FailedCount} failed, duration {r.Duration ?? 0:0.000} s"));
        else o.AppendLine("No completed TcUnit run found in the runtime messages (tests still running or PLC not started).");
        foreach (var s in r.Suites)
        {
            var failed = s.Cases.Where(c => c.Failed).ToList();
            o.AppendLine($"  {s.Name}: {Math.Max(s.Tests ?? 0, s.Cases.Count)} tests, {Math.Max(s.Failures ?? 0, failed.Count)} failed");
            foreach (var c in failed) o.AppendLine($"    FAILED {c.Name}: {c.Failure ?? c.Status}");
        }
        if (r.Finished && r.Suites.Count == 0)
            o.AppendLine("No details per suite in the messages: tc_test_run resets the PLC before TcUnit has written them. Its own result has them.");
        else if (r.FailedCount > 0 && !r.Suites.Any(s => s.Cases.Any(c => c.Failed)))
            o.AppendLine("The messages name no failed test - see tc_errors kind=runtime.");
        return o.ToString();
    }

    [DllImport("ole32.dll")] static extern int GetRunningObjectTable(int reserved, out IRunningObjectTable prot);
    [DllImport("ole32.dll")] static extern int CreateBindCtx(int reserved, out IBindCtx ppbc);
}

/// <summary>The IDE process crashed or was closed during a call (RPC failure) - the message says what to tell the user.</summary>
public sealed class IdeLostException : Exception
{
    public IdeLostException(string message, Exception inner) : base(message, inner) { }
}

/// <summary>A tree path that does not exist (message as before: "Tree item not found: '...'"); the tool's error text adds
/// how far the path exists and what is below that point (TwinCatSession.ExplainMissing).</summary>
public sealed class TreeItemNotFoundException : Exception
{
    public string Path { get; }
    public TreeItemNotFoundException(string path) : base($"Tree item not found: '{path}'") { Path = path; }
}
