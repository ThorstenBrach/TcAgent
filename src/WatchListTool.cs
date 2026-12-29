// tc_watch: the watch lists of the IDE (PLC > Windows > Watch 1 to 4) - read them with their values, change one, show it
// (internal#688). Changes only the view of the user, never the PLC or the project; writing values stays with ads_write.
// The IDE part is vsbridge/WatchList.cs; the values are the ones the IDE shows, otherwise they come
// over ADS from the target system of the solution. Only the IDE has the value of a property (AdsProperty.cs).
//
// SPDX-License-Identifier: MIT
using System.Text;
using System.Text.Json.Nodes;
using TwinCAT.Ads;
using TwinCAT;
using TwinCAT.Ads.TypeSystem;
using TwinCAT.TypeSystem;

namespace TcAgent;

public sealed partial class ToolRegistry
{
    void RegisterWatchLists()
    {
        var symbols = P("symbols", "array", "add, remove, set: the variables, e.g. [\"MAIN.nCounter\",\"GVL.bStart\"]; a structure or function block is one entry the user can expand");
        symbols.def["items"] = new JsonObject { ["type"] = "string" };
        Add("tc_watch", "The watch lists of the IDE (PLC > Windows > Watch 1 to 4): show the user variables to follow online, or see what they watch. " +
                        "action=list reads the entries with their current values, add and remove change one list, set replaces its whole content, show brings the window to the front. " +
                        "Without list, changes go to Watch 4 - change Watch 1 to 3 only when the user asks for it, they may hold the user's own entries. " +
                        "Changes only the view, not the PLC. To write a value use ads_write.",
            Schema(P("action", "string", "list (default), add, remove, set or show"),
                   P("list", "integer", "1 to 4 (list: default all; otherwise default 4)"),
                   symbols,
                   P("plc", "string", "add, set: name of the PLC project, only needed when several contain the variable"),
                   P("values", "boolean", "list: with the current values (default true)"),
                   P("check", "boolean", "add, set: refuse variables that do not exist (default true); false only to restore the old content of a list or for an expression that cannot be checked")),
            a => (Str(a, "action") ?? "list").Trim().ToLowerInvariant() switch
            {
                "list" => WatchList(a),
                "show" => WatchShow(WatchLists.One(Str(a, "list"))),
                "add" or "remove" or "set" => WatchChange(a),
                _ => throw new Exception("action must be list, add, remove, set or show")
            });
    }

    /// <summary>The PLC projects of the solution, their folders and the ADS address of the target.</summary>
    (List<(WatchLists.Plc Plc, string Dir)> Plcs, string Net) WatchPlcs(out JsonObject read, string lists, bool open, bool values = false)
    {
        var (sln, net) = tc.Sta.Run(() =>
        {
            var file = (string)tc.RequireDte().Solution.FullName;
            string id = null;
            try { id = (string)((dynamic)tc.RequireSysMan()).GetTargetNetId(); } catch { }
            return (file, id);
        });
        if (string.IsNullOrEmpty(sln)) throw new Exception("No solution is open in the IDE.");
        var projects = TcUnitDiscovery.Discover(sln).Projects;
        read = CallStackBridge("watch_read", new JsonObject
        {
            ["lists"] = lists, ["open"] = open, ["values"] = values ? "true" : "false", ["plcs"] = new JsonArray(projects.Select(p => (JsonNode)p.Name).ToArray())
        }, tool: "tc_watch");
        var names = read["applications"] as JsonObject;
        return (projects.Select(p => (new WatchLists.Plc(p.Name, names?[p.Name]?.ToString(), p.AmsPort), Path.GetDirectoryName(p.PlcProj))).ToList(), net);
    }

    string WatchList(JsonObject a)
    {
        var lists = WatchLists.Lists(Str(a, "list"));
        bool values = Bool(a, "values", true);
        var (plcs, net) = WatchPlcs(out var read, string.Join(",", lists), false, values);
        using var ads = new WatchValues(net);
        var o = new StringBuilder();
        foreach (var l in (read["lists"] as JsonArray)!.OfType<JsonObject>())
            o.Append(WatchLists.Text(int.Parse(l["list"]!.ToString()), IsTrue(l["open"]), WatchLists.Strings(l["entries"]), !values ? null : (e, i) => WatchLists.Shown(WatchLists.Strings(l["values"]), i, () =>
            {
                var (plc, path) = WatchLists.Split(e, plcs.Select(p => p.Plc));
                return plc == null ? "(not in a PLC project of this solution)" : ads.Value(plc.Port, path, WatchLists.At(WatchLists.Strings(l["notes"]), i));
            })));
        foreach (var n in ads.Notes) o.Append(n).Append('\n');
        // while a dialog is open the IDE may not hand out its windows, so "closed" would mislead
        if ((read["lists"] as JsonArray)!.OfType<JsonObject>().Any(l => !IsTrue(l["open"])))
        {
            List<IdeDialogs.Dialog> dialogs = new();
            try { dialogs = IdeDialogs.Find(tc.AttachedPid); } catch { }
            if (dialogs.Count > 0)
                return "The IDE shows a dialog: " + string.Join(", ", dialogs.Select(d => $"'{d.Title}'")) +
                       ". While it is open, a watch window can look closed here although it is open. Ask the user to close the dialog, then read again.\n" + o;
        }
        return o.ToString();
    }

    string WatchShow(int list)
    {
        CallStackBridge("watch_show", new JsonObject { ["list"] = list }, tool: "tc_watch");
        return $"Watch {list} is open.";
    }

    string WatchChange(JsonObject a)
    {
        var action = Str(a, "action")!.Trim().ToLowerInvariant();
        var list = WatchLists.One(Str(a, "list"));
        var names = WatchLists.Names(a["symbols"]);
        if (names.Count == 0 && (action != "set" || a["symbols"] is not JsonArray)) throw new Exception("symbols is required: the variables, e.g. [\"MAIN.nCounter\"] (set with an empty list clears the watch list)");
        var (plcs, net) = WatchPlcs(out var read, list.ToString(), true);
        var before = WatchLists.Strings((read["lists"] as JsonArray)?.OfType<JsonObject>().FirstOrDefault()?["entries"])
                     ?? throw new Exception($"The content of Watch {list} could not be read - nothing changed.");
        List<string> target, notes = new();
        if (action == "remove")
        {
            target = WatchLists.Without(before, names, plcs.Select(p => p.Plc).ToList(), out var missing);
            if (missing.Count > 0) notes.Add($"Not in Watch {list}: {string.Join(", ", missing)}");
        }
        else target = WatchLists.Target(before, action, WatchEntries(names, plcs, net, Str(a, "plc"), Bool(a, "check", true), notes));
        var answer = CallStackBridge("watch_write", new JsonObject
        {
            ["list"] = list,
            ["before"] = new JsonArray(before.Select(x => (JsonNode)x).ToArray()),
            ["target"] = new JsonArray(target.Select(x => (JsonNode)x).ToArray())
        }, tool: "tc_watch");
        var after = WatchLists.Strings(answer["entries"]) ?? target;
        var o = new StringBuilder($"Watch {list}, {after.Count} {(after.Count == 1 ? "entry" : "entries")} now:\n").Append(WatchLists.Changes(before, after));
        foreach (var n in notes) o.Append(n).Append('\n');
        if (action == "set" && before.Count > 0)
            o.Append($"Old content (to restore: action=set, list={list}, check=false, symbols=): {new JsonArray(before.Select(x => (JsonNode)x).ToArray()).ToJsonString(PlainJson)}\n");
        return o.ToString();
    }

    static readonly System.Text.Json.JsonSerializerOptions PlainJson = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The entries for the given variables. All are checked first; one that does not exist refuses the whole call.</summary>
    List<string> WatchEntries(List<string> names, List<(WatchLists.Plc Plc, string Dir)> plcs, string net, string wanted, bool check, List<string> notes)
    {
        var use = plcs.Where(p => p.Plc.Prefix != null).ToList();
        if (!string.IsNullOrWhiteSpace(wanted))
        {
            use = use.Where(p => p.Plc.Name.Equals(wanted.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
            if (use.Count == 0) throw new Exception($"PLC project {wanted} not found. In this solution: {string.Join(", ", plcs.Select(p => p.Plc.Name))}");
        }
        if (use.Count == 0) throw new Exception("The IDE does not know a PLC project of this solution yet - open the PLC project or build it once, then try again.");
        var index = new Dictionary<string, ProjectIndex>();
        ProjectIndex Index(string dir) => index.TryGetValue(dir, out var i) ? i : index[dir] = SymbolResolve.Index(dir);
        using var ads = new WatchValues(net);
        List<string> entries = new(), wrong = new();
        foreach (var name in names)
        {
            var (own, path) = WatchLists.Split(name, use.Select(p => p.Plc));
            var where = own == null ? use : use.Where(p => p.Plc == own).ToList();
            if (!check)
            {
                // as given when it is a whole entry, an address or a cast; otherwise in the PLC project named or the only one
                if (own != null || name.StartsWith('%') || name.StartsWith('(')) entries.Add(name);
                else if (where.Count == 1) entries.Add(name.Count(c => c == '.') >= 2 && SymbolResolve.Declared(Index(where[0].Dir), path) == false ? name : where[0].Plc.Prefix + "." + path);
                else throw new Exception($"{name}: which PLC project? Give plc: {string.Join(", ", where.Select(p => p.Plc.Name))}");
                continue;
            }
            var state = where.Select(p => (p.Plc, Found: SymbolResolve.Declared(Index(p.Dir), path))).ToList();
            state = state.Select(s => s.Found == true ? s : (s.Plc, ads.Exists(s.Plc.Port, path) ? true : s.Found == null && ads.NoMember(s.Plc.Port, path, p => SymbolResolve.Declared(Index(where.First(w => w.Plc == s.Plc).Dir), p) == true) ? false : s.Found)).ToList();
            var hits = state.Where(s => s.Found == true).ToList();
            if (hits.Count == 0) hits = state.Where(s => s.Found == null).ToList();
            if (hits.Count == 0) { wrong.Add(name); continue; }
            if (hits.Count > 1) throw new Exception($"{name} exists in several PLC projects - give plc: {string.Join(", ", hits.Select(h => h.Plc.Name))}. Nothing changed.");
            if (hits[0].Found == null) notes.Add($"Not checked (a type from a library): {path}");
            entries.Add(hits[0].Plc.Prefix + "." + path);
        }
        if (wrong.Count > 0)
            throw new Exception($"Not found: {string.Join(", ", wrong)}. Nothing changed. Use the path from the program or the GVL (MAIN.fbMotor.bRun, GVL.bStart); " +
                                "a variable of a function block needs its instance, not the type name. " + WatchLists.Checked(net));
        return entries;
    }

    /// <summary>Reads the variables of watch lists from the PLCs of one target; a PLC that does not answer is asked once.</summary>
    sealed class WatchValues : IDisposable
    {
        readonly string net;
        readonly Dictionary<int, (AdsClient Client, ISymbolLoader Loader)> ports = new();
        public readonly List<string> Notes = new();
        public WatchValues(string net) => this.net = net;

        ISymbol Symbol(int port, string path)
        {
            if (!ports.TryGetValue(port, out var p))
            {
                var c = new AdsClient { Timeout = 2000 };
                try
                {
                    c.Connect(string.IsNullOrEmpty(net) ? AmsNetId.Local : AmsNetId.Parse(net), port);
                    var state = c.ReadState().AdsState;
                    p = (c, SymbolLoaderFactory.Create(c, new SymbolLoaderSettings(SymbolsLoadMode.VirtualTree)));
                    if (state != AdsState.Run) Notes.Add($"The PLC on port {port} is in {state}, not in Run.");
                }
                catch (Exception e)
                {
                    c.Dispose();
                    p = (null, null);
                    Notes.Add($"No values: the PLC on port {port} of {(string.IsNullOrEmpty(net) ? "the local system" : net)} does not answer ({e.Message}).");
                }
                ports[port] = p;
            }
            if (p.Loader == null) return null;
            try { return p.Loader.Symbols.TryGetInstance(path, out var s) ? s : null; } catch { return null; }
        }

        public bool Exists(int port, string path) => Symbol(port, path) != null;

        /// <summary>The PLC says that a member does not exist: the symbol above it is there and has no such name. False when the running
        /// program cannot tell, e.g. it is not reachable or older than the declaration.</summary>
        public bool NoMember(int port, string path, Func<string, bool> declared) =>
            WatchLists.Missing(path, p => Exists(port, p)) is { } missing && !declared(missing);

        /// <summary>The value as text, the type of a structure or function block, null when the PLC does not answer.</summary>
        public string Value(int port, string path, string note)
        {
            var s = Symbol(port, path);
            if (ports[port].Loader == null) return null;
            if (s == null) return "(not found over ADS)";
            if (s.Property() != null) return WatchLists.PropertyValue(note);
            if (s.Category is DataTypeCategory.Struct or DataTypeCategory.FunctionBlock or DataTypeCategory.Program or DataTypeCategory.Union || s is not IValueSymbol v) return $"({s.TypeName})";
            try { return WatchLists.Cut(Format(v.ReadValue())); }
            catch (Exception e) { return $"(not readable: {e.Message})"; }
        }

        public void Dispose() { foreach (var p in ports.Values) p.Client?.Dispose(); }
    }
}
