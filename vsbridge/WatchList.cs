// The watch lists of the IDE (PLC > Windows > Watch 1 to 4) for the tool tc_watch (pipe commands watch_read, watch_write,
// watch_show; internal#688). Uses the released interface of the windows, IWatchListView2: GetExpressions, InsertExpression,
// RemoveExpressionAt. The window saves its list itself, per user and project. Never writes, prepares or forces a value.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace TcAgentBridge
{
    public sealed partial class BridgePackage
    {
        // the window types Watch 1 to Watch 4; the same ID is the key of the stored list
        static readonly Guid[] WatchWindows =
        {
            new Guid("2EFCE11C-EFB8-4282-B233-0644A415088D"), new Guid("88F734F5-B42A-4082-8FB4-178171CEA8F6"),
            new Guid("E3EFC840-A4EF-4F85-92DF-581AF2875E63"), new Guid("201E620C-9ABC-4CD2-89BE-CD83D992890D")
        };

        object WatchFrame()
        {
            var engine = EnvProp("Engine");
            if (SafeGet(SafeGet(engine, "Projects"), "PrimaryProject") == null) throw new Exception("no PLC project is loaded in the IDE");
            return SafeGet(engine, "Frame") ?? throw new Exception("the window frame of the PLC environment is not available");
        }

        static Guid WatchWindow(int list) => list >= 1 && list <= WatchWindows.Length ? WatchWindows[list - 1] : throw new Exception("list must be 1 to 4");

        static object WatchView(object frame, int list) => (SafeCall(frame, "GetViews", WatchWindow(list)) as IEnumerable)?.Cast<object>().FirstOrDefault();

        /// <summary>The window, opened when needed. It loads its stored list when its window handle is created: before that it looks
        /// empty, and an entry added then would be lost.</summary>
        static object OpenWatchView(object frame, int list)
        {
            var view = WatchView(frame, list) ?? Call(frame, "OpenView", WatchWindow(list), null) ?? WatchView(frame, list) ?? throw new Exception($"Watch {list} could not be opened");
            if ((SafeGet(view, "Control") as System.Windows.Forms.Control ?? view as System.Windows.Forms.Control) is System.Windows.Forms.Control c && !c.IsHandleCreated) _ = c.Handle;
            var stored = StoredWatch(list);
            if (stored != null && stored.Count > 0 && WatchEntries(view).Count == 0) throw new Exception($"Watch {list} did not load its {stored.Count} stored entries - nothing changed");
            return view;
        }

        static List<string> WatchEntries(object view) => ((IEnumerable)Call(view, "GetExpressions") ?? new string[0]).Cast<object>().Select(Convert.ToString).ToList();

        /// <summary>One entry of an open list: its value as the window shows it, or why there is none (the words of the IDE).</summary>
        sealed class WatchCell { public string Name, Value, Note, Trace; public object Node, Watch; }

        /// <summary>The content of the value column of a row; the same members exist in the PLC environments of 4024 and 4026.</summary>
        static object CellValue(object node) => Call(node, "GetValue", Convert.ToInt32(Get(node, "COLUMN_VALUE")));

        static object WatchModel(object view)
        {
            for (var t = view.GetType(); t != null; t = t.BaseType)
                if (t.GetField("_model", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly)?.GetValue(view) is object m) return m;
            return null;
        }

        /// <summary>The entries of the window with the values it shows. A property has its value only here, the IDE calls its Get. It follows
        /// only rows on the screen, so a property without a value gets a monitoring of its own (Watch); the caller waits for it and releases it.
        /// From the internal nodes of the window, so everything is optional.</summary>
        static List<WatchCell> WatchCells(object view)
        {
            var cells = new List<WatchCell>();
            var sentinel = Get(WatchModel(view), "Sentinel") ?? throw new Exception("the rows of the window are not reachable");
            for (int i = 0, n = Convert.ToInt32(Get(sentinel, "ChildCount")); i < n; i++)
            {
                var node = Call(sentinel, "GetChild", i);
                if (!(Get(node, "Expression") is string name) || Get(node, "IsEmpty") is true) continue;    // the blank row and hints, as in GetExpressions
                var c = new WatchCell { Name = name, Node = node };
                cells.Add(c);
                try
                {
                    // without the value of the window the own monitoring below still answers
                    object data = null;
                    try { data = CellValue(node); } catch (Exception ex) { c.Trace = Inner(ex) + " "; }
                    var kind = data?.GetType().Name;
                    var text = Get(data, "Text") as string;
                    if (kind == "ErrorValueData") c.Note = text;
                    else if ((kind == "RawValueData" || kind == "VectorValueData") && !string.IsNullOrEmpty(text)) c.Value = text;
                    c.Trace += $"{kind} '{text}' monitored={SafeGet(node, "MonitoringEnabled")}";
                    // an error of the window itself (not logged in, monitoring disabled) is the answer, waiting (state 1) is not
                    if (c.Value != null || c.Note != null && Get(node, "MonitoringEnabled") is true && !WatchState(SafeGet(node, "OnlineVarRef"), 1)) continue;
                    var varRef = Get(node, "VarRef");
                    var at = SafeGet(varRef, "AddressInfo");
                    c.Trace += " " + at?.GetType().Name;
                    if (at == null || !at.GetType().GetInterfaces().Any(x => x.Name.StartsWith("IPropertyAddressInfo"))) continue;
                    // the check of the window before it monitors a property (flags of VarRefFlag): not allowed without the attribute
                    if (VarRefFlag(varRef, 8) && !VarRefFlag(varRef, 16) && !VarRefFlag(varRef, 32)) { c.Note = "monitoring of this property is disabled ({attribute 'monitoring'} is missing)"; continue; }
                    var mgr = OnlineMgr() ?? throw new Exception("the online manager is not available");
                    c.Watch = Call(mgr, "CreateWatch", varRef);
                    Call(c.Watch, "ResumeMonitoring");
                }
                catch (Exception ex) { c.Note = c.Note ?? InnerMessage(ex); c.Trace += " " + Inner(ex); }
            }
            return cells;
        }

        static bool VarRefFlag(object varRef, int flag)
        {
            var m = AllMethods(varRef.GetType()).FirstOrDefault(x => x.Name == "GetFlag" && x.GetParameters().Length == 1 && x.GetParameters()[0].ParameterType.IsEnum);
            return m != null && m.Invoke(varRef, new[] { Enum.ToObject(m.GetParameters()[0].ParameterType, flag) }) is true;
        }

        static string InnerMessage(Exception ex) { while (ex.InnerException != null) ex = ex.InnerException; return ex.Message; }

        /// <summary>State of a monitoring: 0 = good value, 1 = no value yet, 4 = not logged in.</summary>
        static bool WatchState(object watch, int state)
        {
            try { return Get(watch, "State") is object s && Convert.ToInt32(s) == state; } catch { return false; }
        }

        /// <summary>Takes the value of the own monitoring; false while it has none.</summary>
        static bool WatchTake(WatchCell c)
        {
            if (!WatchState(c.Watch, 0)) return false;
            var v = SafeGet(c.Watch, "Value");
            if (v == null) return false;
            var type = SafeGet(SafeGet(SafeGet(SafeGet(c.Node, "VarRef"), "WatchExpression"), "Type"), "Class");
            var text = type == null ? null : SafeCall(SafeCall(c.Node, "GetConverter"), "GetLiteralText", v, type) as string;
            c.Value = !string.IsNullOrEmpty(text) ? text : v is bool b ? b ? "TRUE" : "FALSE" : Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture);
            c.Note = null;
            return true;
        }

        /// <summary>watch_read with values: the lists on the UI thread, the wait for the PLC not, so that the IDE goes on working.</summary>
        Dictionary<string, object> WatchReadValues(Dictionary<string, object> req)
        {
            var cells = new Dictionary<int, List<WatchCell>>();
            var r = (Dictionary<string, object>)ui.Invoke(new Func<Dictionary<string, object>>(() => WatchRead(req, cells)));
            var open = cells.Values.SelectMany(x => x).Where(c => c.Watch != null).ToList();
            try
            {
                for (int i = 0; i < 20 && open.Any(c => c.Value == null); i++)
                {
                    System.Threading.Thread.Sleep(100);
                    var done = (bool)ui.Invoke(new Func<bool>(() =>
                    {
                        foreach (var c in open.Where(c => c.Value == null)) WatchTake(c);
                        return open.All(c => c.Value != null || WatchState(c.Watch, 4));
                    }));
                    if (done) break;
                }
            }
            finally
            {
                if (open.Count > 0)
                    ui.Invoke(new Action(() =>
                    {
                        foreach (var c in open)
                        {
                            if (c.Value == null)
                            {
                                var message = SafeCall(c.Watch, "GetStateMessage") as string;
                                c.Note = !string.IsNullOrWhiteSpace(message) ? message : c.Note ?? (WatchState(c.Watch, 4) ? "not logged in" : "no value within 2 s");
                            }
                            c.Trace += $" | own: state={SafeGet(c.Watch, "State")} value={SafeGet(c.Watch, "Value")}";
                            SafeCall(c.Watch, "Release");
                        }
                    }));
            }
            foreach (Dictionary<string, object> l in (List<object>)r["lists"])
                if (cells.TryGetValue((int)l["list"], out var row))
                {
                    l["values"] = row.Select(c => c.Value).ToList();
                    l["notes"] = row.Select(c => c.Value == null ? c.Note : null).ToList();
                    foreach (var c in row) Log($"watch {l["list"]}: {c.Name}: {c.Trace}");
                }
            return r;
        }

        /// <summary>The stored list of a closed window, null when it cannot be read.</summary>
        static List<string> StoredWatch(int list)
        {
            try
            {
                var load = AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetName().Name == "WatchList.plugin").SelectMany(SafeTypes)
                    .FirstOrDefault(t => t.Name == "LocalOptionsHelper")?.GetMethod("LoadWatchExpressions", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                if (load == null || load.GetParameters().Length != 3) return null;
                var a = new object[] { WatchWindow(list), null, null };
                load.Invoke(null, a);
                return ((string)a[1] ?? "").Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
            }
            catch { return null; }
        }

        static List<string> StrList(Dictionary<string, object> req, string key) =>
            req.TryGetValue(key, out var v) && v is IEnumerable e && !(v is string) ? e.Cast<object>().Select(Convert.ToString).ToList() : new List<string>();

        /// <summary>The lists, and for each PLC project its name in them: device.PLC project.</summary>
        Dictionary<string, object> WatchRead(Dictionary<string, object> req, Dictionary<int, List<WatchCell>> cells = null)
        {
            var frame = WatchFrame();
            bool open = string.Equals(Str(req, "open"), "true", StringComparison.OrdinalIgnoreCase);
            var lists = new List<object>();
            foreach (var l in Str(req, "lists").Split(',').Select(int.Parse))
            {
                var view = open ? OpenWatchView(frame, l) : WatchView(frame, l);
                lists.Add(new Dictionary<string, object> { ["list"] = l, ["open"] = view != null, ["entries"] = view != null ? WatchEntries(view) : StoredWatch(l) });
                if (cells != null && view != null)
                    try { var row = WatchCells(view); if (row.Count == WatchEntries(view).Count) cells[l] = row; }
                    catch (Exception ex) { Log($"watch {l}: no values from the window - {Inner(ex)}"); }
            }
            var lm = EnvProp("LanguageModelMgr");
            var device = System.IO.Path.GetFileNameWithoutExtension(Convert.ToString(SafeGet(SafeGet(SafeGet(EnvProp("Engine"), "Projects"), "PrimaryProject"), "Path")));
            var apps = new Dictionary<string, object>();
            foreach (var plc in StrList(req, "plcs"))
                if (SafeCall(lm, "GetApplicationGuidByName", device + "." + plc) is Guid g && g != Guid.Empty)
                    apps[plc] = SafeCall(lm, "GetApplicationNameByGuid", g) as string ?? device + "." + plc;
            return new Dictionary<string, object> { ["lists"] = lists, ["applications"] = apps };
        }

        /// <summary>Brings a list from its content "before" to "target". Refused when the user changed the list in between.</summary>
        Dictionary<string, object> WatchWrite(Dictionary<string, object> req)
        {
            var list = int.Parse(Str(req, "list"));
            var view = OpenWatchView(WatchFrame(), list);
            List<string> before = StrList(req, "before"), target = StrList(req, "target");
            bool Same(string x, string y) => string.Equals(x, y, StringComparison.OrdinalIgnoreCase);
            if (!WatchEntries(view).SequenceEqual(before)) throw new Exception($"Watch {list} was changed in the meantime - nothing changed, read it again");
            try
            {
                // entries that stay are not touched: the user sees them expanded as before
                for (int i = before.Count - 1; i >= 0; i--)
                    if (!target.Any(t => Same(t, before[i]))) Call(view, "RemoveExpressionAt", i);
                var now = WatchEntries(view);
                for (int i = 0; i < target.Count; i++)
                    if (i >= now.Count || !Same(now[i], target[i]))
                    {
                        Call(view, "InsertExpression", i, target[i]);
                        now.Insert(i, target[i]);
                    }
                if (!WatchEntries(view).SequenceEqual(target, StringComparer.OrdinalIgnoreCase)) FillWatch(view, target);
                if (!WatchEntries(view).SequenceEqual(target, StringComparer.OrdinalIgnoreCase)) throw new Exception("the window did not take the entries");
            }
            catch (Exception ex)
            {
                try { FillWatch(view, before); } catch (Exception back) { throw new Exception($"{Inner(ex)}; restoring Watch {list} failed too: {Inner(back)}. Its content was: {string.Join(", ", before)}"); }
                throw new Exception($"Watch {list} not changed: {Inner(ex)}");
            }
            return new Dictionary<string, object> { ["entries"] = WatchEntries(view) };
        }

        /// <summary>Builds the list anew. Needed when the row numbers do not match, e.g. with a blank row between the entries.</summary>
        static void FillWatch(object view, List<string> entries)
        {
            for (int guard = 0; WatchEntries(view).Count > 0; guard++)
            {
                if (guard > 2000) throw new Exception("the watch list could not be emptied");
                Call(view, "RemoveExpressionAt", 0);
            }
            for (int i = 0; i < entries.Count; i++) Call(view, "InsertExpression", i, entries[i]);
        }

        Dictionary<string, object> WatchShow(int list)
        {
            var frame = WatchFrame();
            var view = OpenWatchView(frame, list);
            frame.GetType().GetProperty("ActiveView")?.SetValue(frame, view, null);
            return new Dictionary<string, object> { ["shown"] = true };
        }
    }
}
