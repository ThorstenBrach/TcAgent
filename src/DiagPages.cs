// Saved pages of the web Advisor (ADR 0024, TcAgent-internal#651): a page is a JSON description made of a fixed kit of
// building blocks that our own page renders (src/diag/blocks.js). An agent may propose a page and a person may edit it, but
// neither can bring HTML, a script, an address or a write into it: every block, every property and every value is checked
// against the table below, and the table has no property that writes. Anything it does not know is an error.
//
// Here: the kit, the check, the text that teaches an agent the format, the files. Pure logic (files in a given folder only),
// linked into the unit tests.
//
// SPDX-License-Identifier: MIT
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace TcAgent;

public static class DiagPages
{
    public const string Format = "tcagent.page/1";
    public const string Fence = "tcagent-page";
    public const int MaxPageBytes = 48 * 1024;
    public const int MaxBlocks = 40;
    public const int MaxPages = 100;
    /// <summary>What one page reads at a time (for the chosen parameters).</summary>
    public const int MaxPageSymbols = DiagRequests.MaxStreamSymbols;

    // ---------------------------------------------------------------- the kit
    enum Kind { Text, Symbol, Condition, Int, Number, Bool, Choice, List, Object, Questions, Scalar, PageName, ParamValues, Blocks }

    sealed record Prop(string Name, Kind Kind, bool Required = false, double Min = 0, double Max = 0, string[] Choices = null, Prop[] Fields = null, string Group = null);

    static readonly string[] StateNames = { "ok", "warn", "alarm", "off", "info" };

    static Prop Text(string n, int max, bool req = false) => new(n, Kind.Text, req, 0, max);
    static Prop Sym(string n = "symbol", bool req = true) => new(n, Kind.Symbol, req);
    static Prop Num(string n, bool req = false) => new(n, Kind.Number, req);
    static Prop Int(string n, int min, int max, bool req = false) => new(n, Kind.Int, req, min, max);
    static Prop Choice(string n, params string[] c) => new(n, Kind.Choice, Choices: c);
    static Prop List(string n, int max, bool req, params Prop[] fields) => new(n, Kind.List, req, 1, max, Fields: fields);

    static readonly Prop Limits = new("limits", Kind.Object, Fields: new[] { Num("lolo"), Num("lo"), Num("hi"), Num("hihi") });
    static Prop States(bool req = false) => List("states", 40, req, new Prop("value", Kind.Scalar, true), Text("text", 80, true), Choice("state", StateNames));
    static readonly Prop[] Shown = { Text("unit", 16), Int("decimals", 0, 6), Num("factor") };
    static Prop Items(int max, params Prop[] more) => List("items", max, true, new[] { Sym(), Text("label", 80, true) }.Concat(more).ToArray());

    static readonly Dictionary<string, Prop[]> Kit = new(StringComparer.Ordinal)
    {
        ["value"] = new[] { Sym(), Limits, new Prop("spark", Kind.Bool), Text("note", 120) }.Concat(Shown).ToArray(),
        ["kpi"] = new[] { Items(12, Shown.Append(Limits).Append(Text("note", 80)).ToArray()) },
        ["lamp"] = new[] { Items(24, States()) },
        ["bits"] = new[] { Sym(), Int("count", 1, 32), List("bits", 32, false, Int("bit", 0, 31, true), Text("text", 120, true), Choice("state", StateNames)) },
        ["gauge"] = new[] { Sym(), Num("min", true), Num("max", true), Limits, Choice("style", "radial", "linear") }.Concat(Shown).ToArray(),
        ["progress"] = new[] { Sym(), Num("min"), Num("max"), Text("note", 120) }.Concat(Shown).ToArray(),
        ["trend"] = new[] { Items(8, Shown), Int("seconds", 10, 600), Num("min"), Num("max") },
        ["timeline"] = new[] { Sym(), Int("seconds", 10, 600), States(true) },
        ["chart"] = new[] { Items(16), Choice("style", "bar", "pie") }.Concat(Shown).ToArray(),
        ["table"] = new[] { Sym(req: false), List("items", 40, false, new[] { Sym(), Text("label", 80, true) }.Concat(Shown).ToArray()) },
        ["events"] = new[] { List("items", 40, true, Sym(), Text("text", 160, true), Choice("class", "error", "warning", "info")) },
        ["log"] = new[] { Items(16, Shown.Append(States()).ToArray()) },
        ["device"] = new[] { Text("sub", 80), Sym("state", false), States(), List("items", 8, false, new[] { Sym(), Text("label", 80, true) }.Concat(Shown).ToArray()) },
        ["condition"] = new[] { new Prop("condition", Kind.Condition, true, 0, 2000), Text("pou", 120), Text("method", 120), Sym("instance", false), Int("port", 1, 65535),
                                Choice("style", "gates", "list"), List("labels", 32, false, Text("part", 200, true), Text("label", 80, true)) },
        ["sequence"] = new[] { Sym("instance"), Text("pou", 120), Int("port", 1, 65535), Choice("style", "chart", "compact") },
        ["trace"] = new[] { Items(DiagRequests.MaxTraceChannels), Int("seconds", 1, DiagRequests.MaxTraceSeconds), Int("intervalMs", DiagRequests.MinTraceIntervalMs, 1000) },
        ["plc"] = new[] { Int("task", 1, 8), Int("port", 1, 65535) },
        ["advisor"] = Array.Empty<Prop>(),
        ["insight"] = new[] { new Prop("questions", Kind.Questions, true, 1, 6) },
        ["text"] = new[] { Text("text", 4000, true) },
        ["section"] = Array.Empty<Prop>(),
        ["link"] = new[] { new Prop("page", Kind.PageName, true), Text("label", 80, true), new Prop("params", Kind.ParamValues) },
        ["tabs"] = new[] { List("tabs", 8, true, Text("title", 80, true), new Prop("blocks", Kind.Blocks, true)) },
    };

    /// <summary>The names of the building blocks.</summary>
    public static IReadOnlyCollection<string> BlockTypes => Kit.Keys;

    // ---------------------------------------------------------------- the check
    public sealed class Result
    {
        public readonly List<string> Errors = new();
        /// <summary>The symbols the page reads, for every option of its parameters.</summary>
        public readonly List<string> Symbols = new();
        /// <summary>Structures and arrays of table blocks: their members are read, not they themselves.</summary>
        public readonly List<string> Roots = new();
        /// <summary>The step chains of the page: instance, POU and port as they are written.</summary>
        public readonly List<(string Instance, string Pou, int? Port)> Chains = new();
        public bool Ok => Errors.Count == 0;
    }

    static readonly Regex Placeholder = new(@"\{([a-z][a-z0-9]{0,19})\}", RegexOptions.CultureInvariant);
    static readonly Regex ParamName = new(@"^[a-z][a-z0-9]{0,19}\z", RegexOptions.CultureInvariant);
    static readonly Regex ParamValue = new(@"^[A-Za-z0-9_]{1,40}\z", RegexOptions.CultureInvariant);

    sealed class Walk
    {
        public Result R;
        public Dictionary<string, List<string>> Params = new(StringComparer.Ordinal);
        public int Blocks;
        /// <summary>symbols for the first option of each parameter: what the page reads at once.</summary>
        public readonly HashSet<string> AtOnce = new(StringComparer.OrdinalIgnoreCase);
    }

    public static Result Check(JsonNode page)
    {
        var r = new Result();
        if (page is not JsonObject p) { r.Errors.Add("the page is not a JSON object"); return r; }
        if (Encoding.UTF8.GetByteCount(p.ToJsonString(Out)) > MaxPageBytes) { r.Errors.Add($"the page is larger than {MaxPageBytes / 1024} KB"); return r; }
        foreach (var k in p.Select(x => x.Key).Where(k => k is not ("format" or "title" or "params" or "blocks"))) r.Errors.Add($"unknown property \"{Cut(k)}\"");
        if (Str(p["format"]) != Format) r.Errors.Add($"format must be \"{Format}\"");
        var w = new Walk { R = r };
        CheckParams(p["params"], w);
        CheckText(p["title"], "title", 1, 80, w);
        CheckBlocks(p["blocks"], "blocks", w, nested: false);
        if (w.AtOnce.Count > MaxPageSymbols) r.Errors.Add($"the page reads {w.AtOnce.Count} symbols at once, at most {MaxPageSymbols}");
        return r;
    }

    static void CheckParams(JsonNode n, Walk w)
    {
        if (n == null) return;
        if (n is not JsonArray a || a.Count is 0 or > 3) { w.R.Errors.Add("params: a list of 1 to 3 parameters"); return; }
        for (int i = 0; i < a.Count; i++)
        {
            var at = $"params[{i}]";
            if (a[i] is not JsonObject o) { w.R.Errors.Add(at + ": an object"); continue; }
            Unknown(o, at, w, "name", "label", "options");
            var name = Str(o["name"]);
            if (name == null || !ParamName.IsMatch(name)) { w.R.Errors.Add($"{at}.name: lower case letters and digits"); continue; }
            if (name is "embed" or "look" or "lang") w.R.Errors.Add($"{at}.name: \"{name}\" is taken by the address of the page");
            if (w.Params.ContainsKey(name)) w.R.Errors.Add($"{at}.name: \"{name}\" is there twice");
            CheckText(o["label"], at + ".label", 1, 40, null, w.R);
            var values = new List<string>();
            if (o["options"] is not JsonArray opts || opts.Count is 0 or > 40) w.R.Errors.Add($"{at}.options: 1 to 40 options");
            else
                for (int k = 0; k < opts.Count; k++)
                {
                    if (opts[k] is not JsonObject oo) { w.R.Errors.Add($"{at}.options[{k}]: an object with value and label"); continue; }
                    Unknown(oo, $"{at}.options[{k}]", w, "value", "label");
                    var v = Str(oo["value"]);
                    if (v == null || !ParamValue.IsMatch(v)) w.R.Errors.Add($"{at}.options[{k}].value: a text of letters, digits and _");
                    else values.Add(v);
                    CheckText(oo["label"], $"{at}.options[{k}].label", 1, 40, null, w.R);
                }
            if (values.Count > 0) w.Params[name] = values;
        }
    }

    static void CheckBlocks(JsonNode n, string at, Walk w, bool nested)
    {
        if (n is not JsonArray a || a.Count == 0) { w.R.Errors.Add(at + ": at least one block"); return; }
        for (int i = 0; i < a.Count; i++)
        {
            if (++w.Blocks == MaxBlocks + 1) w.R.Errors.Add($"at most {MaxBlocks} blocks");
            if (w.Blocks > MaxBlocks) return;
            var here = $"{at}[{i}]";
            if (a[i] is not JsonObject b) { w.R.Errors.Add(here + ": an object"); continue; }
            var type = Str(b["type"]);
            if (type == null || !Kit.TryGetValue(type, out var props)) { w.R.Errors.Add($"{here}.type: unknown block \"{Cut(type)}\" (known: {string.Join(", ", Kit.Keys)})"); continue; }
            here += $" ({type})";
            if (nested && type == "tabs") { w.R.Errors.Add(here + ": no tabs inside tabs"); continue; }
            CheckObject(b, here, w, props, nested ? new[] { "type", "title", "w" } : new[] { "type", "title", "w", "x", "y", "h" });
            if (b["title"] != null || type is "section") CheckText(b["title"], here + ".title", 1, 80, w);
            if (b["w"] != null) CheckInt(b["w"], here + ".w", 1, 12, w);
            // its place as a tile, set by the person on the page: all three or none
            if (!nested && (b["x"] ?? b["y"] ?? b["h"]) != null)
            {
                if (b["x"] == null || b["y"] == null || b["h"] == null) w.R.Errors.Add(here + ": x, y and h belong together");
                if (b["x"] != null) CheckInt(b["x"], here + ".x", 0, 11, w);
                if (b["y"] != null) CheckInt(b["y"], here + ".y", 0, 500, w);
                if (b["h"] != null) CheckInt(b["h"], here + ".h", 1, 40, w);
            }
            if (type == "table" && (b["symbol"] == null) == (b["items"] == null)) w.R.Errors.Add(here + ": either symbol (a structure or an array) or items");
            if (type is "gauge" or "progress" or "trend" && Dbl(b["min"]) is { } lo && Dbl(b["max"]) is { } hi && lo >= hi) w.R.Errors.Add(here + ": min must be less than max");
            if (type == "sequence" && Str(b["instance"]) is { } chain) foreach (var s in Expand(chain, w)) w.R.Chains.Add((s, Str(b["pou"]), (int?)Dbl(b["port"])));
            if (type == "table" && Str(b["symbol"]) is { } root)
                foreach (var s in Expand(root, w)) { w.R.Symbols.Remove(s); if (!w.R.Roots.Contains(s)) w.R.Roots.Add(s); w.AtOnce.Remove(s); }
        }
    }

    static void CheckObject(JsonObject o, string at, Walk w, Prop[] props, params string[] common)
    {
        Unknown(o, at, w, props.Select(p => p.Name).Concat(common).ToArray());
        foreach (var p in props)
        {
            var v = o[p.Name]; var here = at + "." + p.Name;
            if (v == null) { if (p.Required) w.R.Errors.Add(here + " is missing"); continue; }
            switch (p.Kind)
            {
                case Kind.Text: case Kind.Condition: CheckText(v, here, p.Required ? 1 : 0, (int)p.Max, w); break;
                case Kind.Symbol: CheckSymbol(v, here, w, reads: p.Name != "instance"); break;
                case Kind.Int: CheckInt(v, here, (int)p.Min, (int)p.Max, w); break;
                case Kind.Number: if (Dbl(v) is not { } d || !double.IsFinite(d)) w.R.Errors.Add(here + ": a number"); break;
                case Kind.Bool: if (v is not JsonValue bv || !bv.TryGetValue<bool>(out _)) w.R.Errors.Add(here + ": true or false"); break;
                case Kind.Choice: if (Str(v) is not { } c || !p.Choices.Contains(c)) w.R.Errors.Add($"{here}: one of {string.Join(", ", p.Choices)}"); break;
                case Kind.Scalar:
                    if (Str(v) is { } sv ? sv.Length > 80 : v is not JsonValue) w.R.Errors.Add(here + ": true, false, a number or a short text");
                    break;
                case Kind.Object:
                    if (v is JsonObject ob) CheckObject(ob, here, w, p.Fields); else w.R.Errors.Add(here + ": an object");
                    break;
                case Kind.List:
                    if (v is not JsonArray l || l.Count < p.Min || l.Count > p.Max) { w.R.Errors.Add($"{here}: a list of 1 to {p.Max} entries"); break; }
                    for (int i = 0; i < l.Count; i++)
                        if (l[i] is JsonObject lo) CheckObject(lo, $"{here}[{i}]", w, p.Fields); else w.R.Errors.Add($"{here}[{i}]: an object");
                    break;
                case Kind.Questions:
                    if (v is not JsonArray qs || qs.Count is 0 || qs.Count > p.Max) { w.R.Errors.Add($"{here}: a list of 1 to {p.Max} questions"); break; }
                    for (int i = 0; i < qs.Count; i++) CheckText(qs[i], $"{here}[{i}]", 1, 300, w);
                    break;
                case Kind.PageName: if (Str(v) is not { } pn || !IsName(pn)) w.R.Errors.Add(here + ": the name of a saved page"); break;
                case Kind.ParamValues:
                    if (v is not JsonObject pv || pv.Count > 3) { w.R.Errors.Add(here + ": an object with the parameters of the other page"); break; }
                    foreach (var (k, x) in pv)
                        if (!ParamName.IsMatch(k) || Str(x) is not { } xs || !ParamValue.IsMatch(Fill(xs, w))) w.R.Errors.Add($"{here}.{Cut(k)}: a text of letters, digits and _");
                    break;
                case Kind.Blocks: CheckBlocks(v, here, w, nested: true); break;
            }
        }
    }

    static void Unknown(JsonObject o, string at, Walk w, params string[] known)
    {
        foreach (var k in o.Select(x => x.Key).Where(k => !known.Contains(k))) w.R.Errors.Add($"{at}: unknown property \"{Cut(k)}\"");
    }

    static void CheckText(JsonNode n, string at, int min, int max, Walk w, Result r = null)
    {
        r ??= w.R;
        if (Str(n) is not { } s) { r.Errors.Add(at + (n == null ? " is missing" : ": a text")); return; }
        if (s.Trim().Length < min) r.Errors.Add(at + " is empty");
        if (s.Length > max) r.Errors.Add($"{at}: at most {max} characters");
    }

    static void CheckInt(JsonNode n, string at, int min, int max, Walk w)
    {
        if (Dbl(n) is not { } d || d != Math.Floor(d) || d < min || d > max) w.R.Errors.Add($"{at}: a whole number from {min} to {max}");
    }

    static void CheckSymbol(JsonNode n, string at, Walk w, bool reads)
    {
        if (Str(n) is not { } s || s.Length > 512) { w.R.Errors.Add(at + ": a symbol path"); return; }
        foreach (Match m in Placeholder.Matches(s))
            if (!w.Params.ContainsKey(m.Groups[1].Value)) { w.R.Errors.Add($"{at}: the page has no parameter \"{m.Groups[1].Value}\""); return; }
        var all = Expand(s, w);
        if (all.FirstOrDefault(x => !DiagRequests.IsSymbolPath(x)) is { } bad) { w.R.Errors.Add($"{at}: not a symbol path: {Cut(bad)}"); return; }
        if (!reads) return;
        foreach (var x in all) if (!w.R.Symbols.Contains(x, StringComparer.OrdinalIgnoreCase)) w.R.Symbols.Add(x);
        w.AtOnce.Add(all[0]);
    }

    /// <summary>The text for every option of the parameters it uses.</summary>
    static List<string> Expand(string s, Walk w)
    {
        var list = new List<string> { s };
        foreach (var name in Placeholder.Matches(s).Select(m => m.Groups[1].Value).Distinct())
            if (w.Params.TryGetValue(name, out var values))
                list = list.SelectMany(x => values.Select(v => x.Replace("{" + name + "}", v))).Take(2000).ToList();
        return list;
    }

    static string Fill(string s, Walk w) => Expand(s, w)[0];

    static string Str(JsonNode n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
    static double? Dbl(JsonNode n) => n is JsonValue v ? v.TryGetValue<double>(out var d) ? d : v.TryGetValue<int>(out var i) ? i : null : null;
    static string Cut(string s) => s == null ? "" : s.Length > 60 ? s[..60] + "..." : s;

    // ---------------------------------------------------------------- names and files
    static readonly Regex Name = new(@"^[a-z0-9](?:[a-z0-9\-]{0,38}[a-z0-9])?\z", RegexOptions.CultureInvariant);
    static readonly Regex Device = new(@"^(con|prn|aux|nul|com\d|lpt\d)$", RegexOptions.CultureInvariant);

    /// <summary>A page name is its address (/p/name) and its file name: lower case letters, digits, hyphens; no Windows device name.</summary>
    public static bool IsName(string s) => s != null && Name.IsMatch(s) && !Device.IsMatch(s);

    /// <summary>A page name from a title: Übersicht Station 3 -> uebersicht-station-3.</summary>
    public static string Slug(string title)
    {
        var s = PlainTitle(title).ToLowerInvariant().Replace("ä", "ae").Replace("ö", "oe").Replace("ü", "ue").Replace("ß", "ss");
        s = new string(s.Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
        s = Regex.Replace(s, "[^a-z0-9]+", "-").Trim('-');
        if (s.Length > 40) s = s[..40].Trim('-');
        return IsName(s) ? s : IsName("page-" + s) ? "page-" + s : "page";
    }

    /// <summary>The title without the places of its parameters, for the list of pages: Station {station} -> Station.</summary>
    public static string PlainTitle(string title)
    {
        var s = Regex.Replace(Placeholder.Replace(title ?? "", ""), @"\s+", " ").Trim(' ', '-', ':', ',');
        return s.Length > 0 ? s : title ?? "";
    }

    static readonly JsonSerializerOptions Out = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    static readonly JsonSerializerOptions OutFile = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, WriteIndented = true };

    static string FileOf(string folder, string name) => IsName(name) ? Path.Combine(folder, name + ".json") : throw new ArgumentException("not a page name: " + Cut(name));

    public static bool Exists(string folder, string name) => File.Exists(FileOf(folder, name));

    /// <summary>Name and title of the saved pages, by title. A file that is no valid page is listed with its error.</summary>
    public static List<(string Name, string Title, string Error)> List(string folder)
    {
        var l = new List<(string, string, string)>();
        if (!Directory.Exists(folder)) return l;
        foreach (var f in Directory.GetFiles(folder, "*.json").OrderBy(f => f, StringComparer.Ordinal).Take(MaxPages))
        {
            var n = Path.GetFileNameWithoutExtension(f);
            if (!IsName(n)) continue;
            try { l.Add((n, PlainTitle(Load(folder, n)["title"]!.ToString()), null)); } catch (Exception ex) { l.Add((n, n, ex.Message)); }
        }
        return l.OrderBy(x => x.Item2, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>A saved page. It is checked again: the file may have been edited or copied from elsewhere.</summary>
    public static JsonObject Load(string folder, string name)
    {
        var f = FileOf(folder, name);
        if (!File.Exists(f)) throw new ArgumentException("no such page: " + name);
        if (new FileInfo(f).Length > 4 * MaxPageBytes) throw new ArgumentException("the file is too large for a page");
        JsonNode n;
        try { n = JsonNode.Parse(File.ReadAllText(f)); } catch (JsonException ex) { throw new ArgumentException("invalid JSON in " + name + ".json: " + ex.Message); }
        ThrowIfBad(Check(n));
        return (JsonObject)n;
    }

    static void ThrowIfBad(Result r) { if (!r.Ok) throw new ArgumentException("the page is not valid: " + string.Join("; ", r.Errors.Take(5))); }

    /// <summary>Saves a page a person has confirmed; the version before is kept in the folder history.</summary>
    public static void Save(string folder, string name, JsonObject page)
    {
        var f = FileOf(folder, name);
        ThrowIfBad(Check(page));
        if (!File.Exists(f) && Directory.Exists(folder) && Directory.GetFiles(folder, "*.json").Length >= MaxPages) throw new ArgumentException($"at most {MaxPages} pages");
        Directory.CreateDirectory(folder);
        var tmp = f + ".tmp";
        File.WriteAllText(tmp, page.ToJsonString(OutFile));
        Keep(folder, name);
        File.Move(tmp, f, true);
    }

    /// <summary>Takes a page away; its last version stays in the folder history.</summary>
    public static void Delete(string folder, string name)
    {
        if (!File.Exists(FileOf(folder, name))) throw new ArgumentException("no such page: " + name);
        Keep(folder, name);
    }

    static void Keep(string folder, string name)
    {
        var f = FileOf(folder, name);
        if (!File.Exists(f)) return;
        var h = Path.Combine(folder, "history");
        Directory.CreateDirectory(h);
        File.Move(f, Path.Combine(h, $"{name}.{DateTime.Now:yyyyMMdd-HHmmss-fff}.json"), true);
        foreach (var old in Directory.GetFiles(h, name + ".*.json").OrderByDescending(x => x, StringComparer.Ordinal).Skip(20)) File.Delete(old);
    }

    // ---------------------------------------------------------------- the built-in page
    public const string ControllerPage = "controller";

    /// <summary>The page every PLC can show without any setup: state, task times, last build (system variables of TwinCAT). With
    /// several PLCs a part for each, headed by its name; Port null = the PLC of the settings.</summary>
    public static JsonObject Controller(bool german, IReadOnlyList<(int? Port, string Name)> plcs = null)
    {
        var blocks = new JsonArray();
        if (plcs is not { Count: > 1 }) plcs = new (int?, string)[] { (null, null) };
        foreach (var (port, name) in plcs.Take(6))
        {
            if (name != null) blocks.Add(new JsonObject { ["type"] = "section", ["title"] = name.Length > 80 ? name[..80] : name });
            foreach (var b in ControllerBlocks(german, port)) blocks.Add(b);
        }
        blocks.Add(new JsonObject { ["type"] = "advisor", ["title"] = "Advisor", ["w"] = 4 });
        return new JsonObject { ["format"] = Format, ["title"] = german ? "Steuerung" : "Controller", ["blocks"] = blocks };
    }

    static JsonObject[] ControllerBlocks(bool german, int? port)
    {
        string T(string de, string en) => german ? de : en;
        var plc = port == null ? "" : port + ":";
        var task = plc + "TwinCAT_SystemInfoVarList._TaskInfo[1].";
        var app = plc + "TwinCAT_SystemInfoVarList._AppInfo.";
        var state = new JsonObject { ["type"] = "plc", ["title"] = T("Zustand", "State"), ["w"] = 4, ["task"] = 1 };
        if (port != null) state["port"] = port;
        JsonObject Ms(string s, string label) => new() { ["symbol"] = task + s, ["label"] = label, ["unit"] = "ms", ["decimals"] = 3, ["factor"] = 0.0001 };
        return new[]
        {
                state,
                new JsonObject
                {
                    ["type"] = "lamp", ["title"] = T("Task 1", "Task 1"), ["w"] = 4,
                    ["items"] = new JsonArray(
                        new JsonObject
                        {
                            ["symbol"] = task + "CycleTimeExceeded", ["label"] = T("Zykluszeit", "Cycle time"),
                            ["states"] = new JsonArray(new JsonObject { ["value"] = false, ["text"] = T("eingehalten", "kept"), ["state"] = "ok" }, new JsonObject { ["value"] = true, ["text"] = T("überschritten", "exceeded"), ["state"] = "alarm" })
                        },
                        new JsonObject
                        {
                            ["symbol"] = task + "RTViolation", ["label"] = T("Echtzeit", "Real time"),
                            ["states"] = new JsonArray(new JsonObject { ["value"] = false, ["text"] = "ok", ["state"] = "ok" }, new JsonObject { ["value"] = true, ["text"] = T("verletzt", "violated"), ["state"] = "alarm" })
                        })
                },
                new JsonObject
                {
                    ["type"] = "kpi", ["title"] = T("Programm", "Program"), ["w"] = 4,
                    ["items"] = new JsonArray(
                        new JsonObject { ["symbol"] = app + "ProjectName", ["label"] = T("Projekt", "Project") },
                        new JsonObject { ["symbol"] = app + "OnlineChangeCnt", ["label"] = T("Online-Änderungen", "Online changes"), ["decimals"] = 0 })
                },
                new JsonObject { ["type"] = "trend", ["title"] = T("Rechenzeit der Task 1", "Execution time of task 1"), ["w"] = 8, ["seconds"] = 60, ["min"] = 0, ["items"] = new JsonArray(Ms("LastExecTime", T("Rechenzeit", "Execution time"))) }
        };
    }

    // ---------------------------------------------------------------- the chat proposes a page
    /// <summary>What the chat's agent gets in front of the wish when a person asks for a page (as a message, not on the command
    /// line, so quotes are fine).</summary>
    public static string AgentGuide(bool german, JsonObject current, int plcPort = 851, string plcs = null)
    {
        var sb = new StringBuilder();
        if (plcs != null)
            sb.Append("The machine has several PLC projects: ").Append(plcs).Append($". A symbol of port {plcPort} is written as it is (MAIN.nStep); a symbol of another PLC needs its port in front in the page, e.g. 852:MAIN.nStep (")
              .Append("only in the page: the tools take the port as a parameter and the path without it). The blocks plc, condition and sequence have a property port for it. One page can mix PLCs.\n");
        sb.Append("The person wants a page for the web Advisor (a dashboard for this machine). You only describe it; the page of the web Advisor checks it, keeps it in the tab Views and puts a link to it below your answer, and the person can rename, change or delete it there. If it is only a question, answer it without a page. ")
          .Append("First find the real signals: search the code and its comments (tc_plc_search, tc_plc_read) and check each path with ads_symbols. Never invent a path. ")
          .Append("Then answer with one or two plain sentences and exactly one fenced block that starts with ```").Append(Fence).Append(" and holds the complete page as JSON.\n\n")
          .Append("The page: {\"format\":\"").Append(Format).Append("\",\"title\":..,\"params\":[..optional..],\"blocks\":[..]}. A grid of 12 columns; every block has type, title and w (1-12, its width).\n")
          .Append("x, y and h are the place and height of a tile the person arranged: when you change such a page, keep them as they are and leave them out for a new block.\n")
          .Append("Blocks (* = required):\n");
        foreach (var (type, props) in Kit) sb.Append("- ").Append(type).Append(": ").Append(props.Length == 0 ? "(no further properties)" : string.Join(", ", props.Select(Describe))).Append('\n');
        sb.Append("Meaning: value = one large number or text; kpi = several small ones; lamp = states of BOOLs or enums; bits = an error or status word; trend, timeline, log and events collect while the page is open ")
          .Append("(two readings a second); events = BOOL fault signals that are TRUE when active; table with symbol = all members of a structure or array; device = card of an axis, cylinder or drive; ")
          .Append("condition = a condition as in the code, drawn as logic gates (AND, OR, NOT) with the live values and the part that keeps it FALSE marked - the block for why something does not start; labels names its parts in plain words (part = the text of the part exactly as in the condition, without a NOT in front), without them the comment of the declaration is shown; give it w 8 to 12; style list = the same as text; trace = a short recording on demand; insight = questions the person can put to you with one click; text = markdown, no HTML.\n")
          .Append("sequence = a step chain written in SFC, drawn like the chart, with the active step, the way it took, what each step waits for and its code: instance is the path of the function block instance whose body is the chain (MAIN.fbStation1.fbAutomatic, or the name of a PROGRAM), not a symbol in it; give it w 12 and use it whenever the person asks for a step chain, a sequence or its steps; style compact = only the step before, now and next, for a small place. A chain written with CASE is no SFC: show its step variable with timeline or value instead. ")
          .Append("unit, decimals and factor shape a number (shown = value * factor); limits are in the shown unit. states maps a value (true, false, a number, or the NAME of an enum member) to a text and one of ok, warn, alarm, off, info. ")
          .Append("Use alarm only for faults and dangerous limits, not for a normal FALSE.\n")
          .Append("params: [{\"name\":\"station\",\"label\":\"Station\",\"options\":[{\"value\":\"1\",\"label\":\"Station 1\"}]}] gives the page a selector; {station} in a symbol, a title or a question is replaced by the chosen value.\n")
          .Append($"Limits: {MaxBlocks} blocks, {MaxPageSymbols} symbols at once. There is no block that writes a value, starts something in the PLC or loads an address; if asked for that, say that it is not possible here.\n")
          .Append("Labels and titles in ").Append(german ? "German unless the person writes in another language" : "the language of the person").Append(", in plain words, not variable names.\n");
        if (current != null) sb.Append("\nThis is the page now. Change only what the person asks for and return the complete page:\n").Append(current.ToJsonString(Out)).Append('\n');
        return sb.Append("\nThe person's wish: ").ToString();
    }

    /// <summary>What the agent answers in the normal chat when the person wants a new page; to change a saved one it adds its
    /// name: [PAGE station-3]. The server then sends the guide.</summary>
    public const string PageWish = "[PAGE]";
    static readonly Regex Wish = new(@"^[`*\s]*\[PAGE(?:[ \t]+(?<name>[a-z0-9\-]+))?\][`*\s]*$", RegexOptions.Multiline | RegexOptions.CultureInvariant);

    public static bool IsPageWish(string text) => IsPageWish(text, out _);
    public static bool IsPageWish(string text, out string name)
    {
        var m = Wish.Match(text ?? "");
        name = m.Groups["name"].Success && IsName(m.Groups["name"].Value) ? m.Groups["name"].Value : null;
        return m.Success;
    }

    /// <summary>What the agent hears in front of a question when the saved pages are others than it knows, so that "make the
    /// pressure larger" finds its page.</summary>
    public static string PagesFact(IEnumerable<(string Name, string Title)> pages, string open)
    {
        var l = pages.Take(60).Select(p => $"{p.Name} = {Cut(p.Title)}").ToList();
        return l.Count == 0 ? "" : "[The saved views (name = title): " + string.Join("; ", l) + (open != null ? ". Last built or opened: " + open : "") + "]\n";
    }

    /// <summary>The name, or with -2, -3 ... behind it when a page has it already.</summary>
    public static string FreeName(string folder, string name)
    {
        if (name != ControllerPage && !Exists(folder, name)) return name;
        for (int i = 2; ; i++)
        {
            var end = "-" + i;
            var n = name[..Math.Min(name.Length, 40 - end.Length)].TrimEnd('-') + end;
            if (!Exists(folder, n)) return n;
        }
    }

    static string Describe(Prop p)
    {
        string kind = p.Kind switch
        {
            Kind.Symbol => "symbol path",
            Kind.Int => $"{p.Min:0}-{p.Max:0}",
            Kind.Number => "number",
            Kind.Bool => "true/false",
            Kind.Choice => string.Join("/", p.Choices),
            Kind.Object => "{" + string.Join(", ", p.Fields.Select(Describe)) + "}",
            Kind.List => "[{" + string.Join(", ", p.Fields.Select(Describe)) + "}]",
            Kind.Questions => "[text]",
            Kind.Scalar => "value",
            Kind.PageName => "name of a saved page",
            Kind.ParamValues => "{parameter: value}",
            Kind.Blocks => "[blocks, no tabs]",
            _ => "text"
        };
        return p.Name + (p.Required ? "*" : "") + " " + kind;
    }

    static readonly Regex Fenced = new("```" + Fence + @"[^\S\n]*\r?\n(?<json>.*?)(?:\r?\n[^\S\n]*```|$)", RegexOptions.Singleline | RegexOptions.CultureInvariant);

    /// <summary>The proposed page in an answer, taken out of its text. page = null and error set when the JSON cannot be read;
    /// both null when the answer has no proposal.</summary>
    public static (string text, JsonNode page, string error) Extract(string answer)
    {
        var ms = Fenced.Matches(answer ?? "");
        if (ms.Count == 0) return (answer, null, null);
        var text = Fenced.Replace(answer!, "").Trim();
        try { return (text, JsonNode.Parse(ms[^1].Groups["json"].Value) ?? throw new JsonException("empty"), null); }
        catch (JsonException ex) { return (text, null, "invalid JSON: " + ex.Message); }
    }

    /// <summary>What the agent gets back when its proposal has errors (once).</summary>
    public static string RepairRequest(IEnumerable<string> problems) =>
        "The page cannot be used yet:\n- " + string.Join("\n- ", problems.Take(20)) + $"\nCorrect it and answer with the complete page again in one ```{Fence} block. Look a missing symbol up with ads_symbols; leave a block out when its signal does not exist.";
}
