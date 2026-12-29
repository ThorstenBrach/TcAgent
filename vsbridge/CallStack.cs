// Call stack of the PLC after an exception or at a breakpoint, and of a loaded core dump - the same data as the window
// PLC > Window > Call Stack, read from the online manager of the IDE (pipe commands callstack, coredump_load, coredump_close;
// tool tc_callstack in the TcAgent server).
//
// Reading never talks to the PLC in a changing way: no login, no reset, no start. Loading a dump only switches the online
// view of the IDE to the dump file; coredump_close switches it back. TwinCAT loads a dump into the active PLC project of the
// IDE, so with several PLC projects the one of the dump is made active before (internal#692).
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace TcAgentBridge
{
    public sealed partial class BridgePackage
    {
        // the commands "Load core dump" and "Close core dump" of the PLC menu
        static readonly Guid LoadCoreDumpCommand = new Guid("09378F3A-5156-4EF1-85AE-9D06B5E5A6EF");
        static readonly Guid CloseCoreDumpCommand = new Guid("7B3BD753-4E10-4DFA-A71A-A4B2E640A5BC");

        /// <summary>Online manager of the PLC environment (null: no PLC project loaded yet).</summary>
        static object OnlineMgr()
        {
            foreach (var t in AppDomain.CurrentDomain.GetAssemblies().Where(a => Rx(a.GetName().Name, "^SystemInstances$|^OnlineCommands\\.plugin$|^CoreDump\\.plugin$"))
                                       .SelectMany(SafeTypes).Where(t => t.Name == "SystemInstances" || t.Name == "APEnvironment")
                                       .OrderBy(t => t.Name == "SystemInstances" ? 0 : 1))
                foreach (var name in new[] { "OnlineMgrOrNull", "OnlineMgr" })
                {
                    var p = t.GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                    try { if (p?.GetValue(null, null) is object o) return o; } catch { }
                }
            return null;
        }

        /// <summary>The PLC applications with something online: logged in, or the active one of a project (it holds a loaded dump).</summary>
        List<object> OnlineApplications()
        {
            var om = OnlineMgr() ?? throw new Exception("Online manager of the IDE not available - is a PLC project loaded?");
            var list = new List<object>();
            var seen = new HashSet<Guid>();
            void Add(object app)
            {
                if (app != null && SafeGet(app, "ApplicationGuid") is Guid g && seen.Add(g)) list.Add(app);
            }
            foreach (var hidden in new[] { false, true })
                if (SafeCall(om, "GetLoggedInApplications", hidden) is IEnumerable apps) foreach (var a in apps) Add(a);
            var projects = SafeGet(SafeGet(EnvProp("Engine"), "Projects"), "Projects") as IEnumerable;
            if (projects != null)
                foreach (var p in projects)
                    if (!(SafeGet(p, "Library") is bool lib && lib) && SafeGet(p, "ActiveApplication") is Guid g && g != Guid.Empty && !seen.Contains(g))
                        Add(SafeCall(om, "GetApplication", g));
            if (dumpApp != Guid.Empty && !seen.Contains(dumpApp)) Add(SafeCall(om, "GetApplication", dumpApp));
            return list;
        }

        static bool HasState(object app, string flag) =>
            Convert.ToString(SafeGet(app, "OperatingState")).Split(',').Any(s => s.Trim().Equals(flag, StringComparison.OrdinalIgnoreCase));

        Dictionary<string, object> CallStack()
        {
            var apps = new List<object>();
            foreach (var app in OnlineApplications()) apps.Add(AppCallStack(app));
            return new Dictionary<string, object> { ["applications"] = apps };
        }

        Dictionary<string, object> AppCallStack(object app)
        {
            var guid = (Guid)SafeGet(app, "ApplicationGuid");
            var lm = EnvProp("LanguageModelMgr");
            var r = new Dictionary<string, object>
            {
                ["name"] = Convert.ToString(SafeCall(lm, "GetApplicationNameByGuid", guid)),
                ["loggedIn"] = SafeGet(app, "IsLoggedIn") is bool l && l,
                ["state"] = Convert.ToString(SafeGet(app, "ApplicationState")),
                ["operatingState"] = Convert.ToString(SafeGet(app, "OperatingState")),
                ["exception"] = HasState(app, "exception"),
                ["coreDump"] = HasState(app, "core_dump_loaded"),
                ["instancePath"] = Convert.ToString(SafeGet(app, "CurrentInstancePath"))
            };
            var entries = new List<object>();
            r["entries"] = entries;
            Array stack;
            try { stack = Get(app, "CallStack") as Array; }
            catch (Exception ex) { r["error"] = Inner(ex); return r; }
            if (stack == null) return r;
            // the code the PLC runs: the context of the download, the current one only as a fallback
            var context = SafeCall(lm, "GetReferenceContextIfAvailable", guid) ?? SafeCall(lm, "GetCompileContext", guid);
            foreach (var e in stack)
            {
                if (entries.Count >= 200) { r["truncated"] = true; break; }
                try { entries.Add(StackEntry(e, context)); }
                catch (Exception ex) { entries.Add(new Dictionary<string, object> { ["error"] = Inner(ex) }); }
            }
            return r;
        }

        Dictionary<string, object> StackEntry(object entry, object context)
        {
            var d = new Dictionary<string, object>();
            var info = SafeGet(entry, "LocationInformation");
            var pou = SafeGet(info, "CompiledPOU");
            var pos = SafeGet(info, "SourcePosition");
            var instance = Convert.ToString(SafeGet(info, "InstancePath"));
            var loc = SafeGet(entry, "LocationPOU");
            if (loc != null) d["address"] = $"{SafeGet(loc, "Area")}:{SafeGet(loc, "Offset")}";
            if ((pou == null || pos == null) && loc != null && context != null)
            {
                // the location was not resolved by the IDE: look it up by the code position
                var m = AllMethods(context.GetType()).FirstOrDefault(x => x.Name == "GetBreakpointByCodePosition" && x.GetParameters().Length == 3);
                if (m != null)
                    try
                    {
                        var a = new object[] { Convert.ToUInt16(SafeGet(loc, "Area")), unchecked((uint)Convert.ToInt32(SafeGet(loc, "Offset"))), null };
                        var bp = m.Invoke(context, a);
                        pou = pou ?? a[2];
                        pos = pos ?? (pou != null && bp != null ? SafeCall(pou, "GetSourcePositionOfBreakpoint", bp) : null) ?? SafeGet(bp, "Position");
                    }
                    catch (Exception ex) { d["lookupError"] = Inner(ex); }
            }
            if (!string.IsNullOrEmpty(instance)) d["instance"] = instance;
            return StackPlace(d, pou, pos);
        }

        /// <summary>POU, object and line of a code position.</summary>
        Dictionary<string, object> StackPlace(Dictionary<string, object> d, object pou, object pos)
        {
            d["pou"] = Convert.ToString(SafeGet(pou, "Name"));
            var g = SafeGet(pos, "ObjectGuid") is Guid pg && pg != Guid.Empty ? pg : SafeGet(pou, "ObjectGuid") is Guid og ? og : Guid.Empty;
            if (SafeGet(pou, "LibraryPath") is string library && library.Length > 0) d["library"] = library;
            if (g != Guid.Empty) d["guid"] = g.ToString();
            if (SafeGet(pos, "Position") is long at) d["position"] = at;       // the server looks both up in the project saved with a dump
            if (g == Guid.Empty || !(SafeGet(pos, "ProjectHandle") is int ph)) return d;
            var path = ObjectPath(ph, g);
            if (path.Length == 0) return d;      // compiled library: no source in the IDE
            d["object"] = path;
            if (SafeGet(pos, "Position") is long raw) SourceLine(d, ph, g, raw);
            return d;
        }

        /// <summary>Part, line (from 1 within the part, like tc_plc_read) and text of a source position.</summary>
        void SourceLine(Dictionary<string, object> d, int ph, Guid g, long raw)
        {
            const long DeclFlag = 1L << 47;      // set = declaration part, the rest is the ID of the line
            const long End = (1L << 48) - 1;     // the code after the last line of the object
            if ((raw & End) == End) { d["positionText"] = "end of the object"; return; }
            bool decl = (raw & DeclFlag) != 0;
            long id = raw & (DeclFlag - 1);
            d["part"] = decl ? "declaration" : "implementation";
            var obj = SafeGet(SafeCall(EnvProp("ObjectMgr"), "GetObjectToRead", ph, g), "Object");
            if (SafeCall(obj, "GetPositionText", raw) is string text && text.Length > 0) d["positionText"] = text;
            var doc = SafeGet(SafeGet(obj, decl ? "Interface" : "Implementation"), "TextDocument");
            if (doc == null) return;             // SFC, FBD, CFC: positionText names the step or network
            foreach (var x in new[] { id, raw })
                if (SafeCall(doc, "FindLineById", x) is int line && line >= 0)
                {
                    d["line"] = line + 1;
                    d["text"] = Short(Convert.ToString(SafeCall(doc, "GetLineText", line)).Trim(), 200);
                    return;
                }
        }

        // ------------------------------------------------------------------ Core dump
        /// <summary>The PLC project a dump was loaded into, and the one that was active before (Empty: none).</summary>
        static Guid dumpApp, activeBeforeDump;

        /// <summary>plc: name of the PLC project the dump belongs to; codeId, dataId: the compile state in the header of the dump
        /// (empty: unknown, then TwinCAT checks it and shows a dialog when it does not match). Not loaded: "reason" says why.</summary>
        Dictionary<string, object> CoreDumpLoad(string path, string plc, string codeId, string dataId)
        {
            if (string.IsNullOrWhiteSpace(path) || !path.EndsWith(".core", StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) throw new Exception("core dump file not found: " + path);
            var apps = OnlineApplications();
            if (apps.Any(a => HasState(a, "core_dump_loaded"))) throw new Exception("a core dump is already open in the IDE - close it first (action=close)");
            if (apps.Any(a => SafeGet(a, "IsLoggedIn") is bool l && l)) return new Dictionary<string, object> { ["loaded"] = false, ["reason"] = "online" };
            var primary = SafeGet(SafeGet(EnvProp("Engine"), "Projects"), "PrimaryProject") ?? throw new Exception("no PLC project is loaded in the IDE");
            var before = SafeGet(primary, "ActiveApplication") is Guid b ? b : Guid.Empty;
            var app = before;
            if (!string.IsNullOrEmpty(plc))
            {
                var name = Path.GetFileNameWithoutExtension(Convert.ToString(SafeGet(primary, "Path"))) + "." + plc;
                app = SafeCall(EnvProp("LanguageModelMgr"), "GetApplicationGuidByName", name) is Guid g ? g : Guid.Empty;
                if (app == Guid.Empty) throw new Exception($"PLC project '{name}' not found in the IDE - is it loaded?");
            }
            if (Guid.TryParse(codeId, out var code) && Guid.TryParse(dataId, out var data) && DumpMismatch(primary, app, code, data) is string reason)
                return new Dictionary<string, object> { ["loaded"] = false, ["reason"] = reason };
            bool loaded = false;
            try
            {
                ActivatePlc(primary, app);
                RunCoreDumpCommand(LoadCoreDumpCommand, "Load core dump", new[] { path });
                dumpApp = app;
                loaded = OnlineApplications().Any(a => HasState(a, "core_dump_loaded"));
                var r = CallStack();
                r["loaded"] = loaded;
                return r;
            }
            finally
            {
                // the dump view needs its PLC project as the active one; coredump_close switches back
                if (loaded) activeBeforeDump = before;
                else { dumpApp = Guid.Empty; try { ActivatePlc(primary, before); } catch { } }
            }
        }

        /// <summary>The check TwinCAT makes while loading, done before: there a mismatch ends in a dialog. null: the dump fits, or it cannot be
        /// told. "compiled": the PLC project is compiled in another state. "missing": no compile info of that state.</summary>
        string DumpMismatch(object primary, Guid app, Guid code, Guid data)
        {
            var lm = EnvProp("LanguageModelMgr");
            if (SafeGet(primary, "Handle") is int handle) SafeCall(EnvProp("ObjectMgr"), "FinishLoadProject", handle);
            SafeCall(lm, "ProcessQueuedLibraryPreCompileContexts", true);
            if (!CompiledIds(lm, app, out var c, out var d)) return null;
            bool compiled = c != Guid.Empty || d != Guid.Empty;
            if (compiled && (c != code || d != data)) return "compiled";
            // TwinCAT does the same: without a downloaded state in memory it reads the one of the dump from _CompileInfo
            if (SafeCall(lm, "GetReferenceContextIfAvailable", app) == null) SafeCall(lm, "CheckAndLoadBootInfo", app, code, data);
            if (SafeCall(lm, "GetReferenceContextIfAvailable", app) == null) return "missing";
            if (!compiled && CompiledIds(lm, app, out c, out d) && (c != code || d != data)) return "missing";
            return null;
        }

        /// <summary>Compile state of a PLC project in the IDE (both Empty: not compiled). false: not readable in this TwinCAT version.</summary>
        static bool CompiledIds(object lm, Guid app, out Guid code, out Guid data)
        {
            code = data = Guid.Empty;
            var m = AllMethods(lm.GetType()).FirstOrDefault(x => x.Name == "GetCompiledIds" && x.GetParameters().Length == 3);
            if (m == null) return false;
            var a = new object[] { app, Guid.Empty, Guid.Empty };
            try { m.Invoke(lm, a); } catch { return false; }
            if (!(a[1] is Guid c && a[2] is Guid d)) return false;
            code = c; data = d;
            return true;
        }

        /// <summary>Makes a PLC project the active one, like a click on it in the project tree.</summary>
        static void ActivatePlc(object primary, Guid app)
        {
            if (app == Guid.Empty || SafeGet(primary, "ActiveApplication") is Guid now && now == app) return;
            var p = AllProps(primary.GetType()).FirstOrDefault(x => x.Name == "ActiveApplication" && x.CanWrite)
                    ?? primary.GetType().GetInterfaces().Select(i => i.GetProperty("ActiveApplication")).FirstOrDefault(x => x != null && x.CanWrite)
                    ?? throw new Exception("the active PLC project cannot be changed in this TwinCAT version - select the PLC project of the dump in the project tree and load again");
            p.SetValue(primary, app, null);
            if (!(SafeGet(primary, "ActiveApplication") is Guid set && set == app)) throw new Exception("the IDE did not switch to the PLC project of the dump");
        }

        Dictionary<string, object> CoreDumpClose()
        {
            var dump = OnlineApplications().FirstOrDefault(a => HasState(a, "core_dump_loaded"));
            if (dump == null) { dumpApp = activeBeforeDump = Guid.Empty; var idle = ActivePlc(); idle["closed"] = false; return idle; }
            var primary = SafeGet(SafeGet(EnvProp("Engine"), "Projects"), "PrimaryProject");
            var app = (Guid)SafeGet(dump, "ApplicationGuid");
            // back to the project from before the dump, unless the user has selected another one in the meantime
            var now = SafeGet(primary, "ActiveApplication") is Guid g ? g : Guid.Empty;
            var back = now != app ? now : dumpApp == app ? activeBeforeDump : Guid.Empty;
            bool closed;
            try
            {
                ActivatePlc(primary, app);
                RunCoreDumpCommand(CloseCoreDumpCommand, "Close core dump", new string[0]);
                closed = !OnlineApplications().Any(a => HasState(a, "core_dump_loaded"));
                if (closed) dumpApp = activeBeforeDump = Guid.Empty;
            }
            finally { try { ActivatePlc(primary, back); } catch { } }
            var r = ActivePlc();
            r["closed"] = closed;
            return r;
        }

        /// <summary>Name of the active PLC project, bold in the Solution Explorer (internal#694). Without "active": no PLC project loaded.</summary>
        Dictionary<string, object> ActivePlc()
        {
            var r = new Dictionary<string, object>();
            var primary = SafeGet(SafeGet(EnvProp("Engine"), "Projects"), "PrimaryProject");
            if (SafeGet(primary, "ActiveApplication") is Guid g && g != Guid.Empty &&
                SafeCall(EnvProp("LanguageModelMgr"), "GetApplicationNameByGuid", g) is string name && name.Length > 0)
            {
                var device = Path.GetFileNameWithoutExtension(Convert.ToString(SafeGet(primary, "Path"))) + ".";      // TwinCAT project.PLC project
                r["active"] = name.StartsWith(device, StringComparison.OrdinalIgnoreCase) ? name.Substring(device.Length) : name;
            }
            return r;
        }

        /// <summary>Reads a .compileinfo file like TwinCAT does. 4026 has a class for it; in 4024 the language model reads the archive directly.</summary>
        static object ReadCompileInfo(string file)
        {
            var types = AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetName().Name == "LanguageModelManager.plugin").SelectMany(SafeTypes).ToList();
            var reader = types.FirstOrDefault(t => t.Name == "LMCompiledSetPersistence" && t.GetConstructor(Type.EmptyTypes) != null);
            if (reader != null) return Call(Activator.CreateInstance(reader), "LoadFromFile", file);
            var open = types.Where(t => t.Name == "LanguageModelManagerConsolidated")
                            .Select(t => t.GetMethod("CreateArchiveReader", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, new[] { typeof(Stream) }, null))
                            .FirstOrDefault(m => m != null) ?? throw new Exception("this TwinCAT version has no reader for compile infos");
            using (var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                return Call(open.Invoke(null, new object[] { s }), "Load");
        }

        /// <summary>Call stack of a dump that TwinCAT does not open (internal#695): the code positions of its calls, translated with the compile
        /// info of the version that ran. The compile info is only read: it does not become the state of any PLC project.</summary>
        Dictionary<string, object> CoreDumpFrames(Dictionary<string, object> req)
        {
            var file = Str(req, "compileInfo");
            object context;
            string archive = Str(req, "archive"), temp = null;
            try
            {
                if (!string.IsNullOrEmpty(archive))
                    using (var zip = System.IO.Compression.ZipFile.OpenRead(archive))
                    {
                        var entry = zip.Entries.FirstOrDefault(e => string.Equals(e.Name, file, StringComparison.OrdinalIgnoreCase)) ?? throw new Exception(file + " not found in " + archive);
                        temp = Path.Combine(Path.GetTempPath(), "tcagent-dump-" + Guid.NewGuid().ToString("N") + ".compileinfo");
                        System.IO.Compression.ZipFileExtensions.ExtractToFile(entry, temp);
                    }
                context = ReadCompileInfo(temp ?? file) ?? throw new Exception("compile info not readable: " + file);
            }
            finally { if (temp != null) try { File.Delete(temp); } catch { } }
            // the class can be wrapped; both have the nearest position at or before an address, exact hits included
            var find = AllMethods(context.GetType()).FirstOrDefault(m => m.Name == "FindBreakpointByCodePosition" && m.GetParameters().Length == 4)
                       ?? throw new Exception("this TwinCAT version cannot translate code positions");
            var entries = new List<object>();
            foreach (var frame in StrList(req, "frames"))
            {
                var d = new Dictionary<string, object> { ["address"] = frame };
                try
                {
                    var parts = frame.Split(':');
                    var a = new object[] { ushort.Parse(parts[0]), unchecked((uint)int.Parse(parts[1])), true, null };
                    var bp = find.Invoke(context, a);
                    if (a[3] != null) StackPlace(d, a[3], bp == null ? null : SafeCall(a[3], "GetSourcePositionOfBreakpoint", bp) ?? SafeGet(bp, "Position"));
                }
                catch (Exception ex) { d["error"] = Inner(ex); }
                entries.Add(d);
            }
            return new Dictionary<string, object> { ["entries"] = entries };
        }

        void RunCoreDumpCommand(Guid id, string name, string[] args)
        {
            var mgr = SafeGet(EnvProp("Engine"), "CommandManager") ?? throw new Exception("Command manager of the IDE not available");
            if (SafeCall(mgr, "GetCommand", id) == null) throw new Exception($"'{name}' does not exist in this TwinCAT version (needs 3.1.4024 or newer)");
            if (SafeCall(mgr, "GetCommandEnabled", id) is bool on && !on)
                throw new Exception($"'{name}' is not available at the moment - no core dump may be open in this PLC project, and the IDE has to be logged out");
            Call(mgr, "ExecuteCommand", id, args);
        }
    }
}
