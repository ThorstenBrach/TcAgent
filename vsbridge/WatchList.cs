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

        /// <summary>The values as the window shows them, one per entry; null where it has none: IDE not logged in, row not visible, a
        /// structure. The only right value of a property, the IDE calls its Get. From the internal nodes of the window, so everything is optional.</summary>
        static List<string> WatchValues(object view)
        {
            var none = new List<string>();
            try
            {
                const BindingFlags any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                var sentinel = Get(view.GetType().GetField("_model", any)?.GetValue(view), "Sentinel");
                if (sentinel == null) return none;
                var values = new List<string>();
                for (int i = 0, n = Convert.ToInt32(Get(sentinel, "ChildCount")); i < n; i++)
                {
                    var node = Call(sentinel, "GetChild", i);
                    if (!(Get(node, "Expression") is string name) || Get(node, "IsEmpty") is true) continue;    // the blank row and hints, as in GetExpressions
                    string text = null;
                    try
                    {
                        var value = Call(node, "GetValueValue", false);
                        if (value?.GetType().Name is "RawValueData" or "VectorValueData") text = Get(value, "Text") as string;
                    }
                    catch { }
                    values.Add(string.IsNullOrEmpty(text) ? null : text);
                }
                return values.Count == WatchEntries(view).Count ? values : none;
            }
            catch { return none; }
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
        Dictionary<string, object> WatchRead(Dictionary<string, object> req)
        {
            var frame = WatchFrame();
            bool open = string.Equals(Str(req, "open"), "true", StringComparison.OrdinalIgnoreCase);
            var lists = new List<object>();
            foreach (var l in Str(req, "lists").Split(',').Select(int.Parse))
            {
                var view = open ? OpenWatchView(frame, l) : WatchView(frame, l);
                lists.Add(new Dictionary<string, object> { ["list"] = l, ["open"] = view != null, ["entries"] = view != null ? WatchEntries(view) : StoredWatch(l), ["values"] = view != null ? WatchValues(view) : new List<string>() });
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
