// Call stack of the PLC after an exception or at a breakpoint, and of a loaded core dump - the same data as the window
// PLC > Window > Call Stack, read from the online manager of the IDE (pipe commands callstack, coredump_load, coredump_close;
// tool tc_callstack in the TcAgent server).
//
// Reading never talks to the PLC in a changing way: no login, no reset, no start. Loading a dump only switches the online
// view of the IDE to the dump file; coredump_close switches it back.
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
            d["pou"] = Convert.ToString(SafeGet(pou, "Name"));
            if (!string.IsNullOrEmpty(instance)) d["instance"] = instance;
            var g = SafeGet(pos, "ObjectGuid") is Guid pg && pg != Guid.Empty ? pg : SafeGet(pou, "ObjectGuid") is Guid og ? og : Guid.Empty;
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
        Dictionary<string, object> CoreDumpLoad(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !path.EndsWith(".core", StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) throw new Exception("core dump file not found: " + path);
            var online = OnlineApplications().FirstOrDefault(a => SafeGet(a, "IsLoggedIn") is bool l && l && !HasState(a, "core_dump_loaded"));
            if (online != null) throw new Exception("the IDE is logged in to a PLC - a core dump can only be loaded after a logout");
            RunCoreDumpCommand(LoadCoreDumpCommand, "Load core dump", new[] { path });
            var r = CallStack();
            r["loaded"] = OnlineApplications().Any(a => HasState(a, "core_dump_loaded"));
            return r;
        }

        Dictionary<string, object> CoreDumpClose()
        {
            if (!OnlineApplications().Any(a => HasState(a, "core_dump_loaded"))) return new Dictionary<string, object> { ["closed"] = false };
            RunCoreDumpCommand(CloseCoreDumpCommand, "Close core dump", new string[0]);
            return new Dictionary<string, object> { ["closed"] = !OnlineApplications().Any(a => HasState(a, "core_dump_loaded")) };
        }

        void RunCoreDumpCommand(Guid id, string name, string[] args)
        {
            var mgr = SafeGet(EnvProp("Engine"), "CommandManager") ?? throw new Exception("Command manager of the IDE not available");
            if (SafeCall(mgr, "GetCommand", id) == null) throw new Exception($"'{name}' does not exist in this TwinCAT version (needs 3.1.4024 or newer)");
            if (SafeCall(mgr, "GetCommandEnabled", id) is bool on && !on)
                throw new Exception($"'{name}' is not available at the moment - the right PLC project has to be the active one, and the IDE logged out");
            Call(mgr, "ExecuteCommand", id, args);
        }
    }
}
