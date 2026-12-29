// TwinCAT Scope (TE130x Scope View). A Scope configuration is a "TwinCAT Measurement" project (.tcmproj) in the solution;
// the configuration itself is a .tcscopex file - plain XML of the Scope model:
//   ScopeProject/SubMember/{ DataPool/SubMember/AdsAcquisition*, YTChart/SubMember/AxisGroup/SubMember/Channel*, TriggerModule }
//   Channel/SubMember/AcquisitionInterpreter/AcquisitionGUID -> AdsAcquisition/Guid
// Charts, axes and channels are therefore edited in the file (like the HMI tools), then the measurement project is reloaded
// in Visual Studio. Recording and export use the Scope's automation object in Visual Studio (IMeasurementScope, late-bound).
// Format taken from the Scope templates installed with TwinCAT (Functions\TwinCAT Measurement\Templates).
//
// Paths: "<measurement project>/<file.tcscopex>/<chart>/<axis group>" by name; empty parts = the first one.
//
// SPDX-License-Identifier: MIT
using System.Text;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using EnvDTE;
using TwinCAT.Ads;
using TwinCAT.Ads.TypeSystem;

namespace TcAgent;

public sealed partial class ToolRegistry
{
    const string ScopeAsm = "TwinCAT.Measurement.Scope.API.Model";

    void RegisterScope()
    {
        Add("tc_scope_new", "Adds a TwinCAT Scope configuration (Measurement project, TE130x Scope View) to the solution. Then add charts and " +
                            "channels with tc_scope.",
            Schema(Req(P("name", "string", "Name of the measurement project")),
                   P("template", "string", "Path of a .tcmproj template (default: 'YT Scope Project' of the installation)"),
                   P("folder", "string", "Folder (default: next to the solution)")),
            a => tc.Sta.Run(() => ScopeNew(a), 300_000));

        Add("tc_scope", "TwinCAT Scope: list (configurations, charts, axes, channels with their PLC variables), add_config (.tcscopex from the YT template into an empty measurement project), add_chart, add_axis, " +
                        "add_channel (channel for a PLC variable: type and size read via ADS, sampled with the task cycle), remove_channel, " +
                        "record_start, record_stop, export (file by extension: .csv, .svdx/.svd, .bin, .tdms, .dat - TDMS/DAT need a Scope license), " +
                        "remove_config (a .tcscopex out of its project and off the disk), remove_project (a measurement project out of the solution, " +
                        "deleteFiles=true also deletes its folder) - both always ask the user and keep a backup first. " +
                        "Configuration changes are written to the .tcscopex file and the measurement project is reloaded in Visual Studio. " +
                        "Paths: '<project>/<file.tcscopex>/<chart>/<axis>' by name, missing parts = the first one (not for remove_config).",
            Schema(Req(P("action", "string", "list, add_config, add_chart, add_axis, add_channel, remove_channel, record_start, record_stop, export, remove_config, remove_project")),
                   P("path", "string", "e.g. 'TcAgentScope/YT Scope Project.tcscopex/Chart 1/Axis 1' (empty = the first scope/chart/axis); remove_config: '<project>/<file.tcscopex>'"),
                   P("name", "string", "add_config: file name (default YT Scope Project); add_chart/add_axis: name; add_channel: channel name (default: the symbol); remove_channel: channel name; remove_project: the measurement project"),
                   P("deleteFiles", "boolean", "remove_project: also delete the project's folder (only a folder that holds just this project; default false)"),
                   P("dryRun", "boolean", "remove_config/remove_project: only say what would be removed and backed up - nothing is asked or changed"),
                   P("symbol", "string", "add_channel: PLC variable, e.g. MAIN.fSine"),
                   P("netId", "string", "add_channel: AmsNetId (default 127.0.0.1.1.1)"),
                   P("port", "integer", "add_channel: ADS port (default 851)"),
                   P("dataType", "string", "add_channel: Scope data type if the PLC is not reachable: BIT, INT8, UINT8, INT16, UINT16, INT32, UINT32, INT64, UINT64, REAL32, REAL64"),
                   P("file", "string", "export: target file"),
                   P("template", "string", "add_config: .tcscopex to copy (default: YT Scope Project of the installation)")),
            a => tc.Sta.Run(() => Scope(a), 300_000));
    }

    // ================================================================== projects and files
    List<Project> MeasurementProjects()
    {
        var list = new List<Project>();
        foreach (Project p in tc.RequireDte().Solution.Projects)
        {
            string file = "";
            try { file = p.FullName ?? ""; } catch { }
            if (file.EndsWith(".tcmproj", StringComparison.OrdinalIgnoreCase)) list.Add(p);
        }
        return list;
    }

    sealed record ScopeRef(Project Project, string File, string Chart, string Axis);

    ScopeRef ResolveScope(string path)
    {
        var projects = MeasurementProjects();
        if (projects.Count == 0) throw new Exception("No TwinCAT Measurement (Scope) project in the solution - create one with tc_scope_new.");
        var parts = (path ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        Project proj;
        if (parts.Count > 0 && projects.FirstOrDefault(p => p.Name.Equals(parts[0], StringComparison.OrdinalIgnoreCase)) is { } named) { proj = named; parts.RemoveAt(0); }
        else if (projects.Count == 1) proj = projects[0];
        else throw new Exception("Several measurement projects - start the path with one of: " + string.Join(", ", projects.Select(p => p.Name)));
        var dir = Path.GetDirectoryName(proj.FullName)!;
        var files = Directory.GetFiles(dir, "*.tcscopex", SearchOption.AllDirectories);
        string file;
        if (parts.Count > 0 && files.FirstOrDefault(f => Path.GetFileName(f).Equals(parts[0], StringComparison.OrdinalIgnoreCase)
                                                        || Path.GetFileNameWithoutExtension(f).Equals(parts[0], StringComparison.OrdinalIgnoreCase)) is { } f1)
        { file = f1; parts.RemoveAt(0); }
        else file = files.FirstOrDefault() ?? throw new Exception($"{proj.Name} contains no .tcscopex file.");
        return new ScopeRef(proj, file, parts.ElementAtOrDefault(0), parts.ElementAtOrDefault(1));
    }

    static XElement Sub(XElement e)
    {
        var s = e.Element("SubMember");
        if (s == null) { s = new XElement("SubMember"); e.AddFirst(s); }
        return s;
    }

    static string NameOf(XElement e) => (string)e.Element("Name") ?? (string)e.Element("Title") ?? e.Name.LocalName;

    static IEnumerable<XElement> Charts(XDocument d) => Sub(d.Root!).Elements().Where(e => e.Name.LocalName.EndsWith("Chart"));

    static XElement Pick(IEnumerable<XElement> items, string name, string what)
    {
        var list = items.ToList();
        if (string.IsNullOrEmpty(name)) return list.FirstOrDefault() ?? throw new Exception($"no {what} - add one first");
        return list.FirstOrDefault(e => NameOf(e).Equals(name, StringComparison.OrdinalIgnoreCase))
               ?? throw new Exception($"{what} '{name}' not found. Available: {string.Join(", ", list.Select(NameOf))}");
    }

    static XElement El(string name, params object[] content) => new(name, content);
    static XElement Model(string name, params object[] content) => new(name, new XAttribute("AssemblyName", ScopeAsm), content);

    /// <summary>Writes the configuration while the measurement project is unloaded in Visual Studio, then reloads it.</summary>
    string SaveScope(ScopeRef r, XDocument d)
    {
        var projFile = r.Project.FullName;
        var backupDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TcAgent", "backup", "scope");
        Directory.CreateDirectory(backupDir);
        // Unloading a scope that holds recorded data makes Visual Studio ask "Save dataset? Save data to local file?".
        // Keep the data: save it to the backup folder first, then answer that one question with "No" while unloading.
        string dataNote = "";
        var ops = FindScopeOps(r, out _);
        if (ops != null)
        {
            var svdx = Path.Combine(backupDir, $"{DateTime.Now:yyyyMMdd-HHmmss-fff}_{Path.GetFileNameWithoutExtension(r.File)}.svdx");
            try { ops.SaveSVD(svdx); if (File.Exists(svdx)) dataNote = $"\nRecorded data saved before unloading: {svdx}"; } catch { }
        }
        using var watcher = dataNote.Length > 0 ? AnswerSaveDatasetNo() : null;
        tc.EditUnloaded(projFile, () =>
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TcAgent", "backup", "scope");
            Directory.CreateDirectory(dir);
            File.Copy(r.File, Path.Combine(dir, $"{DateTime.Now:yyyyMMdd-HHmmss-fff}_{Path.GetFileName(r.File)}"), true);
            d.Save(r.File);
            return 0;
        }, out var note);
        return note + dataNote;
    }

    static string ScopeBackupDir()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TcAgent", "backup", "scope");
        Directory.CreateDirectory(dir);
        return dir;
    }

    /// <summary>Recorded data of a configuration saved to the backup folder (Visual Studio would ask "Save dataset?" when the
    /// configuration goes away). Returns the note for the output, "" when there was nothing to save.</summary>
    string KeepRecordedData(ScopeRef r)
    {
        var ops = FindScopeOps(r, out _);
        if (ops == null) return "";
        var svdx = Path.Combine(ScopeBackupDir(), $"{DateTime.Now:yyyyMMdd-HHmmss-fff}_{Path.GetFileNameWithoutExtension(r.File)}.svdx");
        try { ops.SaveSVD(svdx); } catch { }
        return File.Exists(svdx) ? $"\nRecorded data saved first: {svdx}" : "";
    }

    /// <summary>The measurement project named by name= or the first part of path=, or the only one.</summary>
    Project MeasurementProjectArg(JsonObject a)
    {
        var projects = MeasurementProjects();
        if (projects.Count == 0) throw new Exception("No TwinCAT Measurement (Scope) project in the solution.");
        var wanted = Str(a, "name") ?? (Str(a, "path") ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
        if (!string.IsNullOrEmpty(wanted))
            return projects.FirstOrDefault(p => p.Name.Equals(wanted, StringComparison.OrdinalIgnoreCase))
                   ?? throw new Exception($"Measurement project '{wanted}' not found. The solution has: {string.Join(", ", projects.Select(p => p.Name))}");
        return projects.Count == 1 ? projects[0] : throw new Exception("Several measurement projects - pass name=: " + string.Join(", ", projects.Select(p => p.Name)));
    }

    /// <summary>What a remove_project / remove_config would remove - the text of the confirmation (no IDE changes).</summary>
    string ScopeRemoveDescription(JsonObject a)
    {
        var action = (Str(a, "action") ?? "").Trim().ToLowerInvariant();
        if (action == "remove_config")
        {
            var r = ResolveScopeFile(Str(a, "path"));
            return $"Remove the Scope configuration {Path.GetFileName(r.File)} from the measurement project {r.Project.Name} and delete the file " +
                   "(a copy goes to %LOCALAPPDATA%\\TcAgent\\backup\\scope).";
        }
        var p = MeasurementProjectArg(a);
        return $"Remove the measurement project {p.Name} from the solution" +
               (Bool(a, "deleteFiles", false) ? $" and delete its folder {Path.GetDirectoryName(p.FullName)}" : " (its files stay on disk)") +
               " - a ZIP of the folder goes to %LOCALAPPDATA%\\TcAgent\\backup\\scope.";
    }

    bool IsScopeRemoval(string tool, JsonObject a) =>
        tool == "tc_scope" && (Str(a, "action") ?? "").Trim().ToLowerInvariant() is "remove_config" or "remove_project" && !DryRun(a);

    /// <summary>The confirmation of a removal: asked at every TCAGENT_CONFIRM level except off, like tc_delete. Throws on a no.</summary>
    void ConfirmScopeRemove(JsonObject args)
    {
        if (Confirm.Configured == Confirm.Level.Off) return;
        var what = tc.Sta.Run(() => ScopeRemoveDescription(args));
        var ok = Confirm.Ask("tc_scope", what, tc.AttachedPid);
        if (Guards.ConfirmRefusal(ok, Confirm.LastNotShown, what, Confirm.LastExpired) is { } refused)
        {
            if (ok == false && !Confirm.LastNotShown && !Confirm.LastExpired && run != null) run.Corrections++;
            if (ok == null) Log.Info("No confirmation possible (no channel), refused - " + what);
            throw new OperationCanceledException(refused);
        }
    }

    /// <summary>Like ResolveScope, but the path must name the .tcscopex - a removal never falls back to "the first one".</summary>
    ScopeRef ResolveScopeFile(string path)
    {
        var r = ResolveScope(path);
        var parts = (path ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (!parts.Any(x => x.Equals(Path.GetFileName(r.File), StringComparison.OrdinalIgnoreCase) ||
                            x.Equals(Path.GetFileNameWithoutExtension(r.File), StringComparison.OrdinalIgnoreCase)))
            throw new Exception("path must name the configuration: '<project>/<file.tcscopex>' (tc_scope action=list shows them)");
        return r;
    }

    /// <summary>tc_scope action=remove_config: the .tcscopex leaves the measurement project and the disk (backup first).</summary>
    string ScopeRemoveConfig(JsonObject a)
    {
        var r = ResolveScopeFile(Str(a, "path"));
        var projFile = r.Project.FullName;
        var backup = Path.Combine(ScopeBackupDir(), $"{DateTime.Now:yyyyMMdd-HHmmss-fff}_{Path.GetFileName(r.File)}");
        File.Copy(r.File, backup, true);
        File.Copy(projFile, Path.Combine(ScopeBackupDir(), $"{DateTime.Now:yyyyMMdd-HHmmss-fff}_{Path.GetFileName(projFile)}"), true);
        var dataNote = KeepRecordedData(r);
        var rel = Path.GetRelativePath(Path.GetDirectoryName(projFile)!, r.File);
        int removed = 0;
        using (dataNote.Length > 0 ? AnswerSaveDatasetNo() : null)
            tc.EditUnloaded(projFile, () =>
            {
                var pd = XDocument.Load(projFile, LoadOptions.PreserveWhitespace);
                foreach (var e in pd.Descendants().Where(e => e.Attribute("Include") is { } inc &&
                                                              string.Equals(inc.Value.Replace('/', '\\'), rel, StringComparison.OrdinalIgnoreCase)).ToList())
                {
                    var group = e.Parent;
                    e.Remove(); removed++;
                    if (group != null && !group.HasElements && group.Name.LocalName == "ItemGroup") group.Remove();
                }
                pd.Save(projFile);
                File.Delete(r.File);
                return 0;
            }, out var note);
        return $"Scope configuration removed: {r.Project.Name}/{Path.GetFileName(r.File)} ({removed} project entr{(removed == 1 ? "y" : "ies")}, file deleted). " +
               $"Backup: {backup}" + dataNote;
    }

    /// <summary>tc_scope action=remove_project: the measurement project leaves the solution (a ZIP of its folder first);
    /// deleteFiles=true deletes its folder too - only a folder that holds just this project.</summary>
    string ScopeRemoveProject(JsonObject a)
    {
        var dte = tc.RequireDte();
        var p = MeasurementProjectArg(a);
        var name = p.Name;
        var projFile = p.FullName;
        var dir = Path.GetDirectoryName(projFile)!;
        var slnDir = Path.GetDirectoryName(dte.Solution.FullName) ?? "";
        bool deleteFiles = Bool(a, "deleteFiles", false);
        if (deleteFiles)
        {
            // never the solution folder or a folder with other projects in it
            if (string.Equals(Path.GetFullPath(dir).TrimEnd('\\'), Path.GetFullPath(slnDir).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                throw new Exception($"NOT removed: the measurement project lies in the solution folder itself ({dir}) - its folder is not deleted. Remove it without deleteFiles.");
            var others = Directory.GetFiles(dir, "*.*", SearchOption.AllDirectories)
                .Where(f => Path.GetExtension(f).ToLowerInvariant() is ".sln" or ".tsproj" or ".plcproj" or ".hmiproj" or ".csproj" or ".tcmproj"
                            && !string.Equals(f, projFile, StringComparison.OrdinalIgnoreCase)).ToList();
            if (others.Count > 0)
                throw new Exception($"NOT removed: the folder {dir} also holds {string.Join(", ", others.Select(Path.GetFileName))} - it is not deleted. Remove the project without deleteFiles.");
        }
        var zip = Path.Combine(ScopeBackupDir(), $"{DateTime.Now:yyyyMMdd-HHmmss-fff}_{name}.zip");
        System.IO.Compression.ZipFile.CreateFromDirectory(dir, zip, System.IO.Compression.CompressionLevel.Optimal, includeBaseDirectory: true);
        var dataNote = "";
        foreach (var f in Directory.GetFiles(dir, "*.tcscopex", SearchOption.AllDirectories))
            try { dataNote += KeepRecordedData(new ScopeRef(p, f, null, null)); } catch { }
        // its documents first (a scope with data or unsaved changes would ask while the project goes away)
        foreach (Document d in dte.Documents.Cast<Document>().ToList())
            try { if ((d.FullName ?? "").StartsWith(dir, StringComparison.OrdinalIgnoreCase)) d.Close(vsSaveChanges.vsSaveChangesNo); } catch { }
        using (dataNote.Length > 0 ? AnswerSaveDatasetNo() : null)
            dte.Solution.Remove(p);
        try { dte.Solution.SaveAs(dte.Solution.FullName); } catch (Exception ex) { Log.Info("saving the solution after removing a measurement project: " + ex.Message); }
        var o = new StringBuilder($"Measurement project removed from the solution: {name}. Backup: {zip}");
        if (deleteFiles)
            try { Directory.Delete(dir, true); o.Append($"\nFolder deleted: {dir}"); }
            catch (Exception ex) { o.Append($"\nFolder NOT deleted ({ex.Message}) - delete {dir} by hand when Visual Studio has let go of it."); }
        else o.Append($"\nIts files stay in {dir} (deleteFiles=true deletes them).");
        return o.Append(dataNote).ToString();
    }

    /// <summary>While disposed-not: answers Visual Studio's "Save dataset?" question of the Scope with "No" (the data was saved before).</summary>
    IDisposable AnswerSaveDatasetNo()
    {
        var cts = new CancellationTokenSource();
        int pid = tc.AttachedPid;
        var t = new System.Threading.Thread(() =>
        {
            while (!cts.IsCancellationRequested)
            {
                foreach (var dlg in IdeDialogs.Find(pid))
                    if (dlg.Title.StartsWith("Save dataset", StringComparison.OrdinalIgnoreCase) || dlg.Text.Contains("Save data to local file", StringComparison.OrdinalIgnoreCase))
                        IdeDialogs.Click(dlg, "No", "Nein");
                cts.Token.WaitHandle.WaitOne(200);
            }
        }) { IsBackground = true, Name = "scope-save-dataset" };
        t.Start();
        return new Disposer(() => { cts.Cancel(); t.Join(2000); cts.Dispose(); });
    }

    sealed class Disposer(Action a) : IDisposable { public void Dispose() => a(); }

    // ================================================================== tools
    static readonly string[] ScopeTemplateRoots =
    {
        @"C:\Program Files (x86)\Beckhoff\TwinCAT\Functions\TwinCAT Measurement\Templates",
        @"C:\TwinCAT\Functions\TwinCAT Measurement\Templates",
        @"C:\Program Files (x86)\Beckhoff\TwinCAT\Functions\TE130X-Scope-View\Templates",
        @"C:\TwinCAT\Functions\TE130X-Scope-View\Templates"
    };

    /// <summary>A file of the installed Scope templates, 'YT Scope Project' preferred.</summary>
    static string ScopeTemplate(string pattern)
    {
        foreach (var root in ScopeTemplateRoots)
        {
            if (!Directory.Exists(root)) continue;
            var files = Directory.GetFiles(root, pattern, SearchOption.AllDirectories);
            var t = files.FirstOrDefault(f => Path.GetFileNameWithoutExtension(f).Equals("YT Scope Project", StringComparison.OrdinalIgnoreCase))
                    ?? files.FirstOrDefault(f => Path.GetFileNameWithoutExtension(f).StartsWith("YT", StringComparison.OrdinalIgnoreCase))
                    ?? files.FirstOrDefault(f => Path.GetFileNameWithoutExtension(f).Contains("Scope", StringComparison.OrdinalIgnoreCase));
            if (t != null) return t;
        }
        return null;
    }

    /// <summary>Adds a Scope configuration (.tcscopex from the YT template) to an existing measurement project, e.g. one created empty in VS.</summary>
    string ScopeAddConfig(JsonObject a)
    {
        var projects = MeasurementProjects();
        if (projects.Count == 0) throw new Exception("No TwinCAT Measurement (Scope) project in the solution - create one with tc_scope_new.");
        var first = (Str(a, "path") ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
        var proj = (first != null ? projects.FirstOrDefault(p => p.Name.Equals(first, StringComparison.OrdinalIgnoreCase)) : null)
                   ?? (projects.Count == 1 ? projects[0] : throw new Exception("Several measurement projects - pass path=<project>: " + string.Join(", ", projects.Select(p => p.Name))));
        var template = Str(a, "template") ?? ScopeTemplate("*.tcscopex")
                       ?? throw new Exception("Scope template (*.tcscopex) not found - is TE130x Scope View installed? Pass template=<path of a .tcscopex>.");
        var name = Str(a, "name") ?? "YT Scope Project";
        if (!name.EndsWith(".tcscopex", StringComparison.OrdinalIgnoreCase)) name += ".tcscopex";
        var projFile = proj.FullName;
        var projName = proj.Name;
        var target = Path.Combine(Path.GetDirectoryName(projFile)!, name);
        if (File.Exists(target)) throw new Exception($"{name} already exists in {proj.Name}.");

        // fresh GUIDs, so two configurations from the same template do not share identities
        var d = XDocument.Load(template);
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in d.Descendants().Where(e => !e.HasElements && Guid.TryParse(e.Value, out _)))
        {
            if (!map.TryGetValue(e.Value, out var n)) map[e.Value] = n = Guid.NewGuid().ToString();
            e.Value = n;
        }

        tc.EditUnloaded(projFile, () =>
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TcAgent", "backup", "scope");
            Directory.CreateDirectory(dir);
            File.Copy(projFile, Path.Combine(dir, $"{DateTime.Now:yyyyMMdd-HHmmss-fff}_{Path.GetFileName(projFile)}"), true);
            d.Save(target);
            var pd = XDocument.Load(projFile, LoadOptions.PreserveWhitespace);
            XNamespace ns = pd.Root!.Name.Namespace;
            var group = new XElement(ns + "ItemGroup",
                new XElement(ns + "Content", new XAttribute("Include", name), new XElement(ns + "SubType", "Content")));
            pd.Root.Add(group);
            pd.Save(projFile);
            return 0;
        }, out var note);
        return $"Scope configuration added: {projName}/{name} (from {Path.GetFileName(template)})" + note +
               "\nNext: tc_scope action=list, then add_channel symbol=MAIN.x.";
    }

    string ScopeNew(JsonObject a)
    {
        var dte = tc.RequireDte();
        var name = Str(a, "name");
        var template = Str(a, "template");
        if (string.IsNullOrEmpty(template))
        {
            template = ScopeTemplate("*.tcmproj");
            if (template == null) throw new Exception("Scope project template (*.tcmproj) not found - is TE130x Scope View installed (TwinCAT 4026: workload TE1300.ScopeViewProfessional.XAE)? Pass template=<path>.");
        }
        var folder = Str(a, "folder") ?? Path.Combine(Path.GetDirectoryName(dte.Solution.FullName) ?? ".", name);
        Directory.CreateDirectory(folder);
        dte.Solution.AddFromTemplate(template, folder, name, false);
        var o = new StringBuilder($"Measurement project created: {name} ({folder}), template {Path.GetFileName(template)}");
        foreach (var f in Directory.GetFiles(folder, "*.tcscopex")) o.Append("\n  ").Append(name).Append('/').Append(Path.GetFileName(f));
        o.Append("\nNext: tc_scope action=add_channel symbol=MAIN.x (the template already has a chart and an axis), then record_start.");
        return o.ToString();
    }

    string Scope(JsonObject a)
    {
        var action = (Str(a, "action") ?? "").ToLowerInvariant();
        switch (action)
        {
            case "list":
            {
                var o = new StringBuilder();
                foreach (var p in MeasurementProjects())
                {
                    o.AppendLine($"{p.Name}  ({p.FullName})");
                    foreach (var f in Directory.GetFiles(Path.GetDirectoryName(p.FullName)!, "*.tcscopex", SearchOption.AllDirectories))
                    {
                        o.AppendLine($"  {Path.GetFileName(f)}");
                        var d = XDocument.Load(f);
                        var acqs = Sub(d.Root!).Element("DataPool") is { } dp ? Sub(dp).Elements("AdsAcquisition").ToDictionary(x => (string)x.Element("Guid") ?? "", x => x) : new();
                        foreach (var c in Charts(d))
                        {
                            o.AppendLine($"    {NameOf(c)} ({c.Name.LocalName})");
                            foreach (var ag in Sub(c).Elements("AxisGroup"))
                            {
                                o.AppendLine($"      {NameOf(ag)}");
                                foreach (var ch in Sub(ag).Elements("Channel"))
                                {
                                    var guid = (string)ch.Descendants("AcquisitionGUID").FirstOrDefault();
                                    var acq = guid != null && acqs.TryGetValue(guid, out var x) ? x : null;
                                    o.AppendLine($"        {NameOf(ch)}" + (acq != null ? $"  <- {(string)acq.Element("SymbolName")} ({(string)acq.Element("DataType")}, {(string)acq.Element("AmsNetId")}:{(string)acq.Element("TargetPort")})" : ""));
                                }
                            }
                        }
                    }
                }
                return o.Length > 0 ? o.ToString() : "No TwinCAT Measurement (Scope) project in the solution.";
            }
            case "add_config":
                return ScopeAddConfig(a);
            case "remove_config" or "remove_project" when DryRun(a):
                return "PROPOSAL (nothing removed, nothing asked): " + ScopeRemoveDescription(a);
            case "remove_config":
                return ScopeRemoveConfig(a);
            case "remove_project":
                return ScopeRemoveProject(a);
            case "add_chart":
            {
                var r = ResolveScope(Str(a, "path"));
                var d = XDocument.Load(r.File);
                var name = Str(a, "name") ?? $"Chart {Charts(d).Count() + 1}";
                var chart = Model("YTChart", El("SubMember", Model("AxisGroup", El("SubMember"), El("Title", "Axis 1"), El("Name", "Axis 1"))),
                                  El("Title", name), El("Name", name));
                var root = Sub(d.Root!);
                var trigger = root.Element("TriggerModule");
                if (trigger != null) trigger.AddBeforeSelf(chart); else root.Add(chart);
                return $"chart added: {name} (with axis 'Axis 1')" + SaveScope(r, d);
            }
            case "add_axis":
            {
                var r = ResolveScope(Str(a, "path"));
                var d = XDocument.Load(r.File);
                var chart = Pick(Charts(d), r.Chart, "chart");
                var name = Str(a, "name") ?? $"Axis {Sub(chart).Elements("AxisGroup").Count() + 1}";
                Sub(chart).Add(Model("AxisGroup", El("SubMember"), El("Title", name), El("Name", name)));
                return $"axis added: {NameOf(chart)}/{name}" + SaveScope(r, d);
            }
            case "add_channel":
                return ScopeAddChannel(a);
            case "remove_channel":
            {
                var r = ResolveScope(Str(a, "path"));
                var d = XDocument.Load(r.File);
                var name = Str(a, "name") ?? throw new Exception("name (channel) is required");
                var ch = d.Descendants("Channel").FirstOrDefault(c => NameOf(c).Equals(name, StringComparison.OrdinalIgnoreCase))
                         ?? throw new Exception($"channel '{name}' not found");
                var guid = (string)ch.Descendants("AcquisitionGUID").FirstOrDefault();
                ch.Remove();
                if (guid != null && !d.Descendants("AcquisitionGUID").Any(g => (string)g == guid))
                    d.Descendants("AdsAcquisition").FirstOrDefault(x => (string)x.Element("Guid") == guid)?.Remove();
                return $"channel removed: {name}" + SaveScope(r, d);
            }
            case "record_start":
            case "record_stop":
            case "export":
                return ScopeRuntime(a, action);
            default:
                throw new Exception("unknown action: " + action);
        }
    }

    // ------------------------------------------------------------------ channels
    static readonly Dictionary<string, (string type, int size)> ScopeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["BOOL"] = ("BIT", 1), ["BIT"] = ("BIT", 1), ["SINT"] = ("INT8", 1), ["USINT"] = ("UINT8", 1), ["BYTE"] = ("UINT8", 1),
        ["INT"] = ("INT16", 2), ["UINT"] = ("UINT16", 2), ["WORD"] = ("UINT16", 2), ["DINT"] = ("INT32", 4), ["UDINT"] = ("UINT32", 4),
        ["DWORD"] = ("UINT32", 4), ["LINT"] = ("INT64", 8), ["ULINT"] = ("UINT64", 8), ["LWORD"] = ("UINT64", 8),
        ["REAL"] = ("REAL32", 4), ["LREAL"] = ("REAL64", 8), ["TIME"] = ("UINT32", 4),
        ["INT8"] = ("INT8", 1), ["UINT8"] = ("UINT8", 1), ["INT16"] = ("INT16", 2), ["UINT16"] = ("UINT16", 2), ["INT32"] = ("INT32", 4),
        ["UINT32"] = ("UINT32", 4), ["INT64"] = ("INT64", 8), ["UINT64"] = ("UINT64", 8), ["REAL32"] = ("REAL32", 4), ["REAL64"] = ("REAL64", 8),
    };

    static (string iec, long group, long offset)? AdsSymbolInfo(string net, int port, string symbol)
    {
        try
        {
            using var c = new AdsClient();
            c.Connect(AmsNetId.Parse(net), port);
            var loader = SymbolLoaderFactory.Create(c, new TwinCAT.SymbolLoaderSettings(TwinCAT.SymbolsLoadMode.VirtualTree));
            if (!loader.Symbols.TryGetInstance(symbol, out var s)) return null;
            long g = 0, off = 0;
            if (s is IAdsSymbol ads) { g = ads.IndexGroup; off = ads.IndexOffset; }
            return (Elementary(s.DataType) ?? s.TypeName, g, off);
        }
        catch { return null; }
    }

    // an ENUM or an alias (TYPE X : INT) is recorded as its base type - the name of the elementary type, else null
    static string Elementary(TwinCAT.TypeSystem.IDataType t)
    {
        for (int i = 0; t != null && i < 8; i++)
        {
            if (ScopeTypes.ContainsKey(t.Name ?? "")) return t.Name;
            t = t switch
            {
                TwinCAT.TypeSystem.IEnumType e => e.BaseType,
                TwinCAT.TypeSystem.IAliasType al => al.BaseType,
                _ => null
            };
        }
        return null;
    }

    string ScopeAddChannel(JsonObject a)
    {
        var symbol = Str(a, "symbol") ?? throw new Exception("symbol is required, e.g. MAIN.fSine");
        var net = Str(a, "netId") ?? "127.0.0.1.1.1";
        int port = Int(a, "port", 851);
        var info = AdsSymbolInfo(net, port, symbol);
        string iec = info?.iec ?? Str(a, "dataType") ?? throw new Exception($"PLC symbol {symbol} not readable via ADS ({net}:{port}) - pass dataType (e.g. REAL64).");
        // dataType overrides a type that is not elementary (e.g. a struct member read as raw bytes)
        if (!ScopeTypes.ContainsKey(iec.Trim()) && Str(a, "dataType") is { } given && ScopeTypes.ContainsKey(given.Trim())) iec = given;
        if (!ScopeTypes.TryGetValue(iec.Trim(), out var st))
            throw new Exception($"Type {iec} cannot be recorded as one channel - choose a member with an elementary type (BOOL, INT, DINT, REAL, LREAL ...).");

        var r = ResolveScope(Str(a, "path"));
        var d = XDocument.Load(r.File);
        var chart = Pick(Charts(d), r.Chart, "chart");
        var axis = Pick(Sub(chart).Elements("AxisGroup"), r.Axis, "axis");
        var root = Sub(d.Root!);
        var pool = root.Element("DataPool");
        if (pool == null) { pool = Model("DataPool"); root.AddFirst(pool); }
        var guid = Guid.NewGuid().ToString();
        var name = Str(a, "name") ?? symbol;

        var acq = Model("AdsAcquisition",
            info is { } i && i.group != 0 ? new object[] { El("IndexGroup", i.group), El("IndexOffset", i.offset) } : Array.Empty<object>(),
            El("SymbolName", symbol), El("SymbolBased", "true"), El("TargetPort", port), El("IsHistorical", "false"), El("Enabled", "true"),
            El("AmsNetId", net), El("DataType", st.type), El("UseTaskSampleTime", "true"), El("ContextMask", -1), El("VariableSize", st.size),
            El("DataAccess", El("DataAccessMode", El("Source", "TwinCAT"), El("Protocoll", "ADS"), El("Format", "TcBinary"), El("TimeContext", "Present"))),
            El("Area", "None"), El("Guid", guid), El("Name", symbol), El("SortPriority", 10), El("ChannelStyleInformation"));
        Sub(pool).Add(acq);

        int[] colors = { -14774017, -16776961, -65536, -16744448, -23296, -8388480, -16711681, -5952982 };
        var color = colors[d.Descendants("Channel").Count() % colors.Length];
        var channel = Model("Channel",
            El("SubMember",
                Model("AcquisitionInterpreter", El("BitMask", "18446744073709551615"), El("Usage", "Y"), El("AcquisitionGUID", guid), El("SubMember"),
                      El("Name", "Y: " + symbol), El("SortPriority", 2)),
                Model("ChannelStyle", El("Visible", "true"),
                      El("SubMember", Model("SeriesStyle", El("MarkColor", color), El("FillColor", 853385437), El("SeriesType", "Line"), El("LineWidth", 2),
                                            El("Antialias", "true"), El("DisplayColor", color), El("SortPriority", 100))),
                      El("SortPriority", 100))),
            El("Title", name), El("Name", name), El("SortPriority", -1));
        Sub(axis).Add(channel);
        return $"channel added: {NameOf(chart)}/{NameOf(axis)}/{name} <- {symbol} ({iec} as {st.type}, {net}:{port}, task cycle)" +
               (info == null ? " - type from dataType, PLC not reachable" : "") + SaveScope(r, d) +
               "\nStart a recording with tc_scope action=record_start (PLC must be running).";
    }

    // ------------------------------------------------------------------ recording / export via Visual Studio
    string ScopeRuntime(JsonObject a, string action)
    {
        var r = ResolveScope(Str(a, "path"));
        var s = FindScopeOps(r, out var problem) ?? throw new Exception(problem);
        switch (action)
        {
            case "record_start":
                s.StartRecord();
                return "recording started (whole scope configuration). Stop with action=record_stop, then export.";
            case "record_stop":
                s.StopRecord();
                return "recording stopped. Export with action=export file=<.csv|.svdx|.bin|.tdms|.dat>.";
            default:
            {
                var file = Path.GetFullPath(Str(a, "file") ?? throw new Exception("file is required"));
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                switch (Path.GetExtension(file).ToLowerInvariant())
                {
                    case ".csv": s.ExportCSV(file); break;
                    case ".svd": case ".svdx": s.SaveSVD(file); break;
                    case ".bin": s.ExportBinary(file); break;
                    case ".tdms": s.ExportTDMS(file); break;
                    case ".dat": s.ExportDAT(file); break;
                    default: throw new Exception("file extension: .csv, .svdx/.svd, .bin, .tdms or .dat");
                }
                return $"exported: {file}" + (File.Exists(file) ? $" ({new FileInfo(file).Length / 1024} KB)" : " (file not written yet - recording stopped?)");
            }
        }
    }

    /// <summary>The project item of a file, also in sub folders - by its full path, else by its name.</summary>
    static ProjectItem FindItem(Project p, string file) => FindItem(p, file, out _);

    /// <param name="elsewhere">the item has the same name but another path in Visual Studio - the project file was changed
    /// on disk (moved file) and Visual Studio has not reloaded it yet; then no item is returned</param>
    static ProjectItem FindItem(Project p, string file, out string elsewhere)
    {
        ProjectItem byName = null;
        string other = null;
        ProjectItem Walk(ProjectItems items, int depth)
        {
            if (items == null || depth > 8) return null;
            foreach (ProjectItem pi in items)
            {
                string full = null, name = null;
                try { full = pi.FileNames[1]; } catch { }
                try { name = pi.Name; } catch { }
                if (!string.IsNullOrEmpty(full) && string.Equals(SafeFull(full), SafeFull(file), StringComparison.OrdinalIgnoreCase)) return pi;
                if (string.Equals(name, Path.GetFileName(file), StringComparison.OrdinalIgnoreCase))
                {
                    if (string.IsNullOrEmpty(full)) byName ??= pi;      // no path readable: the name has to do
                    else other ??= full;
                }
                ProjectItems sub = null;
                try { sub = pi.ProjectItems; } catch { }
                if (Walk(sub, depth + 1) is { } hit) return hit;
            }
            return null;
        }
        ProjectItem hit;
        try { hit = Walk(p?.ProjectItems, 0) ?? byName; } catch { hit = byName; }
        elsewhere = hit == null ? other : null;
        return hit;
    }

    static string SafeFull(string p) { try { return Path.GetFullPath(p); } catch { return p; } }

    static string SafeName(Project p) { try { return p?.Name ?? "?"; } catch { return "?"; } }

    /// <summary>The .tcmproj in the folder of a scope file or above it.</summary>
    static string MeasurementProjectFileOf(string file)
    {
        for (var d = Path.GetDirectoryName(file); !string.IsNullOrEmpty(d); d = Path.GetDirectoryName(d))
            if (Directory.GetFiles(d, "*.tcmproj").FirstOrDefault() is { } f) return f;
        return null;
    }

    /// <summary>The Scope automation object of a configuration, or null with the reason.</summary>
    IScopeOps FindScopeOps(ScopeRef r, out string problem)
    {
        problem = null;
        var item = FindItem(r.Project, r.File);
        if (item == null)
        {
            // the editing actions unload and reload the project: the Project object of an earlier lookup can be stale, so
            // look the project up again (and reload it when an earlier change left it unloaded)
            string projFile = null, note = "";
            try { projFile = r.Project.FullName; } catch { }
            if (string.IsNullOrEmpty(projFile)) projFile = MeasurementProjectFileOf(r.File);
            Project fresh = null;
            if (projFile != null)
                try { fresh = tc.LoadedProject(projFile, out note); }
                catch (IdeLostException) { throw; }
                catch (Exception ex) { problem = ex.Message; return null; }
            string elsewhere = null;
            item = fresh != null ? FindItem(fresh, r.File, out elsewhere) : null;
            if (item == null)
            {
                problem = elsewhere != null
                    ? $"Visual Studio still has {Path.GetFileName(r.File)} at {elsewhere}, but on disk it is {r.File}: the project file of " +
                      $"{SafeName(fresh ?? r.Project)} was changed outside Visual Studio and is not reloaded yet. Visual Studio asks about it " +
                      "when its window is activated (reload, save data) - ask the user to switch to Visual Studio and answer, then retry. " +
                      "Change scope configurations with tc_scope instead of on disk."
                    : $"{Path.GetFileName(r.File)} is not part of the measurement project {SafeName(fresh ?? r.Project)} in Visual Studio " +
                      $"(the file is on disk: {r.File}) - add it to the project or reload the project, then retry.";
                return null;
            }
            if (note.Length > 0) Log.Info(note.Trim());
            r = r with { Project = fresh };
        }
        // candidates: the item's object, its child items, the project object
        var candidates = new List<(string where, object o)>();
        void AddCand(string where, Func<object> get) { try { var o = get(); if (o != null) candidates.Add((where, o)); } catch { } }
        AddCand("item", () => item.Object);
        try { foreach (ProjectItem c in item.ProjectItems) { var cc = c; AddCand("child " + cc.Name, () => cc.Object); } } catch { }
        AddCand("project", () => r.Project.Object);
        if (candidates.Count == 0)
        { problem = "The Scope configuration is not loaded in Visual Studio - open it once (double-click the .tcscopex), then retry."; return null; }
        // 1) the IMeasurementScope dispinterface (TwinCAT.Measurement.AutomationInterface.tlb, DISPIDs 0x60020000 ...)
        IScopeOps s = candidates.Select(c => c.o as IMeasurementScopeDisp).Where(x => x != null).Select(x => (IScopeOps)new DispOps(x)).FirstOrDefault();
        // 2) late bound by name through IDispatch, if the object's type info has StartRecord
        if (s == null)
            foreach (var c in candidates)
                if (ComTypeInfo.Members(c.o).Contains("StartRecord")) { s = new NamedOps(c.o); break; }
        if (s == null)
            problem = "No Scope automation object found (IMeasurementScope / StartRecord). Seen: " +
                      string.Join("; ", candidates.Select(c => $"{c.where}: {ComTypeInfo.Describe(c.o)}"));
        return s;
    }

}

interface IScopeOps { void StartRecord(); void StopRecord(); void SaveSVD(string f); void ExportCSV(string f); void ExportBinary(string f); void ExportTDMS(string f); void ExportDAT(string f); }

sealed class DispOps(IMeasurementScopeDisp d) : IScopeOps
{
    public void StartRecord() => d.StartRecord();
    public void StopRecord() => d.StopRecord();
    public void SaveSVD(string f) => d.SaveSVD(f);
    public void ExportCSV(string f) => d.ExportCSV(f);
    public void ExportBinary(string f) => d.ExportBinary(f);
    public void ExportTDMS(string f) => d.ExportTDMS(f);
    public void ExportDAT(string f) => d.ExportDAT(f);
}

/// <summary>Calls by name through IDispatch (GetIDsOfNames + Invoke).</summary>
sealed class NamedOps(object o) : IScopeOps
{
    void Call(string m, params object[] args)
    {
        try { o.GetType().InvokeMember(m, System.Reflection.BindingFlags.InvokeMethod, null, o, args); }
        catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException != null) { throw ex.InnerException; }
    }
    public void StartRecord() => Call("StartRecord");
    public void StopRecord() => Call("StopRecord");
    public void SaveSVD(string f) => Call("SaveSVD", f);
    public void ExportCSV(string f) => Call("ExportCSV", f);
    public void ExportBinary(string f) => Call("ExportBinary", f);
    public void ExportTDMS(string f) => Call("ExportTDMS", f);
    public void ExportDAT(string f) => Call("ExportDAT", f);
}

/// <summary>Reads the type information of a COM object (IDispatch.GetTypeInfo) - only reads, never calls members.</summary>
static class ComTypeInfo
{
    [System.Runtime.InteropServices.ComImport, System.Runtime.InteropServices.Guid("00020400-0000-0000-C000-000000000046"),
     System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsIUnknown)]
    interface IDispatchInfo
    {
        [System.Runtime.InteropServices.PreserveSig] int GetTypeInfoCount(out uint count);
        [System.Runtime.InteropServices.PreserveSig] int GetTypeInfo(uint index, uint lcid, out System.Runtime.InteropServices.ComTypes.ITypeInfo info);
    }

    static System.Runtime.InteropServices.ComTypes.ITypeInfo Info(object o)
    {
        try
        {
            if (o is not IDispatchInfo d || d.GetTypeInfoCount(out var n) != 0 || n == 0) return null;
            return d.GetTypeInfo(0, 0, out var ti) == 0 ? ti : null;
        }
        catch { return null; }
    }

    static string Name(System.Runtime.InteropServices.ComTypes.ITypeInfo ti)
    {
        try { ti.GetDocumentation(-1, out var name, out _, out _, out _); return name; } catch { return "?"; }
    }

    public static HashSet<string> Members(object o)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        var ti = Info(o);
        if (ti == null) return set;
        try
        {
            ti.GetTypeAttr(out var pAttr);
            var attr = System.Runtime.InteropServices.Marshal.PtrToStructure<System.Runtime.InteropServices.ComTypes.TYPEATTR>(pAttr);
            ti.ReleaseTypeAttr(pAttr);
            for (int i = 0; i < attr.cFuncs; i++)
            {
                ti.GetFuncDesc(i, out var pFunc);
                var fd = System.Runtime.InteropServices.Marshal.PtrToStructure<System.Runtime.InteropServices.ComTypes.FUNCDESC>(pFunc);
                ti.ReleaseFuncDesc(pFunc);
                var names = new string[1];
                ti.GetNames(fd.memid, names, 1, out var got);
                if (got > 0 && names[0] != null) set.Add(names[0]);
            }
        }
        catch { }
        return set;
    }

    public static string Describe(object o)
    {
        var ti = Info(o);
        if (ti == null) return "no type info";
        var m = Members(o).Where(x => !x.StartsWith("get_") && !x.StartsWith("set_")).Take(40);
        return $"{Name(ti)} [{string.Join(", ", m)}]";
    }
}

/// <summary>IMeasurementScope from TwinCAT.Measurement.AutomationInterface.tlb (dispinterface, DISPIDs from the type library).</summary>
[System.Runtime.InteropServices.ComImport, System.Runtime.InteropServices.Guid("8fbf6b86-2b51-4b09-8045-d071f2663878"),
 System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsIDispatch)]
public interface IMeasurementScopeDisp
{
    [System.Runtime.InteropServices.DispId(0x60020000)] void StartRecord();
    [System.Runtime.InteropServices.DispId(0x60020001)] void StopRecord();
    [System.Runtime.InteropServices.DispId(0x60020002)] void Disconnect();
    [System.Runtime.InteropServices.DispId(0x60020003)] void SaveSVD([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.BStr)] string file);
    [System.Runtime.InteropServices.DispId(0x60020004)] void ExportCSV([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.BStr)] string file);
    [System.Runtime.InteropServices.DispId(0x60020005)] void ExportBinary([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.BStr)] string file);
    [System.Runtime.InteropServices.DispId(0x60020006)] void ExportTDMS([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.BStr)] string file);
    [System.Runtime.InteropServices.DispId(0x60020007)] void ExportDAT([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.BStr)] string file);
}
