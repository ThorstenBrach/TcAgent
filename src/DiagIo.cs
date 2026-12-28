// The I/O configuration of the project for the web Advisor (TcAgent-internal#652): devices, terminals, channels and the PLC
// variables linked to them, read from the project files (.tsproj and .xti), and the fixed IDs behind the QR codes.
//
// A sticker holds an ID and nothing else. The ID says "this signal"; where it is wired and how its variable is called is kept
// beside the project (labels.json) and may change: DiagLabels.Find looks for the variable first, then for the channel, where the
// Id TwinCAT gives a terminal in the XML survives a new name. When neither is left a person chooses the new signal and the
// sticker stays. Pure rules and files, no PLC. SPDX-License-Identifier: MIT
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace TcAgent;

public sealed class DiagIo
{
    /// <summary>Sub = the way inside the terminal as TwinCAT names it in a link: Channel 1^Input.</summary>
    public sealed class Channel { public Box Box; public string Key, Sub, Type; public bool Output; public string Symbol; public string Name => Sub.Replace("^", " · "); public string Tag => Sub.Split('^').Reverse().Select(TagOf).FirstOrDefault(t => t != null); }

    public sealed class Box
    {
        public Device Device; public Box Parent;
        public string Key, Id, Name, Product, Desc; public uint Vendor, Code; public bool Off; public int Level;
        public readonly List<Channel> Channels = new();
        public string Path => (Parent?.Path ?? Device.Path) + "^" + Name; public string Tag => TagOf(Name);
    }

    public sealed class Device { public string Id, Name, NetId, Project; public bool EtherCat, Off; public readonly List<Box> Boxes = new(); public string Path => Name; }

    public readonly List<Device> Devices = new();
    public readonly List<string> Problems = new();
    /// <summary>All files this was read from: when one of them changes it is read again.</summary>
    public readonly Dictionary<string, DateTime> Files = new(StringComparer.OrdinalIgnoreCase);

    public IEnumerable<Box> Boxes => Devices.SelectMany(d => d.Boxes);
    public IEnumerable<Channel> Channels => Boxes.SelectMany(b => b.Channels);

    public bool Stale() => Files.Any(f => { try { return File.GetLastWriteTimeUtc(f.Key) != f.Value; } catch (IOException) { return true; } });

    /// <summary>The reference designation of the electrical drawing (IEC 81346), when the name in the I/O tree is one:
    /// "+S1-611K4 (EL1018)" -> "+S1-611K4", "+BP1-110S2:4" stays. Else null.</summary>
    public static string TagOf(string name) => Regex.Match(name ?? "", @"\A\s*([=+-][A-Za-z][^\s()]*)(?:\s*\([^()]*\))?\s*\z") is { Success: true } m && m.Groups[1].Value.Any(char.IsDigit) ? m.Groups[1].Value : null;

    /// <summary>All TwinCAT projects below the folder. plcPort: a variable of this PLC is written without its port.</summary>
    public static DiagIo Load(string folder, int plcPort)
    {
        var io = new DiagIo();
        var projects = Directory.GetFiles(folder, "*.tsproj", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 4, IgnoreInaccessible = true }).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var f in projects)
            try { io.Project(f, plcPort); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or XmlException) { io.Problems.Add(System.IO.Path.GetFileName(f) + ": " + ex.Message); }
        return io;
    }

    XElement Read(string file)
    {
        Files[file] = File.GetLastWriteTimeUtc(file);
        using var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var r = XmlReader.Create(s, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        return XDocument.Load(r).Root;
    }

    /// <summary>The element itself, or the one in the file it points to ("independent project files"). The children of a file are in
    /// the folder with its name.</summary>
    (XElement Element, string Name, string Folder, XElement Root) Open(XElement e, string folder)
    {
        if (e.Attribute("File")?.Value is not { Length: > 0 } file) return (e, NameOf(e, null), folder, null);
        // a name from the project file, never a way out of the folder
        var full = System.IO.Path.GetFullPath(System.IO.Path.Combine(folder, file.Replace('\\', System.IO.Path.DirectorySeparatorChar)));
        if (!full.StartsWith(System.IO.Path.GetFullPath(folder) + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new IOException("unexpected path: " + file);
        var root = Read(full); var own = root.Element(e.Name.LocalName) ?? throw new XmlException("no " + e.Name.LocalName + " in " + file);
        var plain = System.IO.Path.GetFileNameWithoutExtension(full);
        return (own, NameOf(own, plain), System.IO.Path.Combine(System.IO.Path.GetDirectoryName(full)!, plain), root);
    }

    static string NameOf(XElement e, string file) => e.Element("Name")?.Value.Trim() is { Length: > 0 } n && n != "__FILENAME__" ? n : file ?? e.Element("Name")?.Value.Trim() ?? "";
    static uint Hex(string s) => s != null && (s.StartsWith("#x", StringComparison.OrdinalIgnoreCase) ? uint.TryParse(s[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v) : uint.TryParse(s, out v)) ? v : 0;
    static bool IsOff(XElement e, XElement at) => new[] { e, at }.Any(x => x.Attribute("Disabled")?.Value is "true" or "1");

    void Project(string file, int plcPort)
    {
        var root = Read(file); var dir = System.IO.Path.GetDirectoryName(file)!; var config = System.IO.Path.Combine(dir, "_Config");
        var project = System.IO.Path.GetFileNameWithoutExtension(file); var first = Devices.Count;
        foreach (var at in root.Descendants("Io").Elements("Device"))
            Part(at, () =>
            {
                var (e, name, folder, _) = Open(at, System.IO.Path.Combine(config, "IO"));
                var d = new Device { Id = (e.Attribute("Id") ?? at.Attribute("Id"))?.Value ?? "", Name = name, NetId = e.Attribute("AmsNetId")?.Value, EtherCat = e.Attribute("DevType")?.Value == "111", Off = IsOff(e, at), Project = project };
                Devices.Add(d);
                Children(e, folder, d, null, 0);
            });
        var mine = Devices.Skip(first).ToList();
        var links = new List<(string A, string B, int Port)>();
        // links are in the project file, or in the files of the PLC instances, terminals and devices
        Links(root.Elements("Mappings").Concat(root.Elements("Project").Elements("Mappings")), null, links, 0);
        foreach (var at in root.Descendants("Plc").Elements("Project"))
            Part(at, () =>
            {
                var (e, name, _, _) = Open(at, System.IO.Path.Combine(config, "PLC"));
                var port = int.TryParse((e.Attribute("AmsPort") ?? at.Attribute("AmsPort"))?.Value, out var n) ? n : 0;
                ports[name] = port;
                foreach (var i in e.Elements("Instance"))
                    Part(i, () => { var (_, instance, _, file) = Open(i, System.IO.Path.Combine(config, name)); if (file != null) Links(file.Elements("Mappings"), $"TIPC^{name}^{instance}", links, port); });
            });
        links.AddRange(later); later.Clear();
        var boxes = mine.SelectMany(d => d.Boxes).OrderByDescending(b => b.Path.Length).ToList();
        foreach (var (a, b, port) in links) Connect(a, b, port, boxes, plcPort);
    }

    readonly Dictionary<string, int> ports = new(StringComparer.OrdinalIgnoreCase);
    readonly List<(string A, string B, int Port)> later = new();        // links from the files of the terminals

    void Part(XElement at, Action a)
    {
        try { a(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or XmlException) { Problems.Add((at.Attribute("File")?.Value ?? at.Name.LocalName) + ": " + ex.Message); }
    }

    void Children(XElement parent, string folder, Device d, Box above, int level)
    {
        if (level > 40) return;
        foreach (var at in parent.Elements("Box"))
            Part(at, () =>
            {
                var (e, name, inner, file) = Open(at, folder); var ec = e.Element("EtherCAT");
                var id = (e.Attribute("Id") ?? at.Attribute("Id"))?.Value ?? "";
                var type = ec?.Attribute("Type")?.Value ?? "";
                var b = new Box
                {
                    Device = d, Parent = above, Id = id, Name = name, Level = level, Key = $"{d.Project}|{d.Id}|{id}", Off = d.Off || above?.Off == true || IsOff(e, at),
                    Product = ec?.Attribute("Desc")?.Value is { Length: > 0 } p ? p : type.Split(' ')[0], Desc = type, Vendor = Hex(ec?.Attribute("VendorId")?.Value), Code = Hex(ec?.Attribute("ProductCode")?.Value)
                };
                d.Boxes.Add(b);
                foreach (var pdo in (ec ?? e).Elements("Pdo"))
                    foreach (var en in pdo.Elements("Entry"))
                    {
                        if (en.Attribute("Name")?.Value is not { Length: > 0 } entry) continue;      // a gap
                        var sub = pdo.Attribute("Name")?.Value + "^" + entry.Replace("__", "^");
                        if (b.Channels.Any(c => c.Sub == sub)) continue;
                        // the place in the object directory does not change with the language or a new name
                        var key = en.Attribute("Index")?.Value is { } ix ? $"{ix.Replace("#x", "")}:{(en.Attribute("Sub")?.Value ?? "0").Replace("#x", "")}" : sub;
                        if (b.Channels.Any(c => c.Key == b.Key + "|" + key)) key = sub;
                        b.Channels.Add(new Channel { Box = b, Key = b.Key + "|" + key, Sub = sub, Type = en.Element("Type")?.Value ?? "", Output = pdo.Attribute("InOut")?.Value == "1" });
                    }
                if (file != null) Links(file.Elements("Mappings"), "TIID^" + b.Path, later, 0);
                Children(e, inner, d, b, level + 1);
            });
    }

    static void Links(IEnumerable<XElement> mappings, string self, List<(string, string, int)> to, int port)
    {
        foreach (var a in mappings.Elements("OwnerA"))
            foreach (var b in a.Elements("OwnerB"))
            {
                // without a name, or with one that stands for the owner itself (Prefix), it is the item of the file
                string Owner(XElement o) => o.Attribute("Prefix")?.Value ?? (o.Attribute("Name")?.Value is { Length: > 0 } n ? n : self) ?? "";
                foreach (var l in b.Elements("Link"))
                    if (l.Attribute("VarA")?.Value is { } va && l.Attribute("VarB")?.Value is { } vb) to.Add((Owner(a) + "\n" + va, Owner(b) + "\n" + vb, port));
            }
    }

    void Connect(string a, string b, int port, List<Box> boxes, int plcPort)
    {
        if (b.StartsWith("TIPC^", StringComparison.Ordinal)) (a, b) = (b, a);
        if (!a.StartsWith("TIPC^", StringComparison.Ordinal) || !b.StartsWith("TIID^", StringComparison.Ordinal)) return;
        var io = b[5..].Replace('\n', '^');
        var box = boxes.FirstOrDefault(x => io.StartsWith(x.Path + "^", StringComparison.Ordinal)); if (box == null) return;
        var sub = io[(box.Path.Length + 1)..];
        if (Regex.IsMatch(sub, @"\A(InfoData|WcState|DevState|InputToggle)\b")) return;            // the state of the terminal, no signal
        var owner = a[..a.IndexOf('\n')]; if (port == 0 && !ports.TryGetValue(owner.Split('^') is { Length: > 1 } o ? o[1] : "", out port)) port = plcPort;
        var symbol = SymbolOf(a[(a.IndexOf('\n') + 1)..]); if (symbol == null || !DiagRequests.IsSymbolPath(symbol)) return;
        var c = box.Channels.FirstOrDefault(x => x.Sub == sub);
        if (c == null) box.Channels.Add(c = new Channel { Box = box, Key = box.Key + "|" + sub, Sub = sub, Type = "", Output = Regex.IsMatch(a[(a.IndexOf('\n') + 1)..], @"\A[^^]*Outputs\^") });
        c.Symbol ??= (port == plcPort || port == 0 ? "" : port + ":") + symbol;
    }

    /// <summary>PlcTask Inputs^MAIN.fbStation^bSensor -> MAIN.fbStation.bSensor. The first part is the process image.</summary>
    public static string SymbolOf(string variable)
    {
        var parts = variable.Split('^'); if (parts.Length < 2) return null;
        var s = parts[1];
        foreach (var p in parts.Skip(2)) s = p.StartsWith('[') ? s + p : p.StartsWith(s + ".", StringComparison.OrdinalIgnoreCase) || p.StartsWith(s + "[", StringComparison.OrdinalIgnoreCase) ? p : s + "." + p;
        return s;
    }

    // ---------------------------------------------------------------- the state on the bus
    /// <summary>State of an EtherCAT slave as the master gives it: byte 0 the state (with the error bit 0x10), byte 1 the link.</summary>
    public static (string State, bool Ok, string Link) SlaveState(byte device, byte link)
    {
        var name = (device & 0x0f) switch { 1 => "INIT", 2 => "PREOP", 3 => "BOOT", 4 => "SAFEOP", 8 => "OP", _ => "?" };
        var bad = (link & 0x01) != 0 ? "notPresent" : (link & 0x02) != 0 ? "noCommunication" : (link & 0x04) != 0 ? "missingLink" : (link & 0x08) != 0 ? "additionalLink" : null;
        return (name + ((device & 0x10) != 0 ? " ERR" : ""), (device & 0x1f) == 8 && bad == null, bad);
    }

    /// <summary>Which slave of the master is which terminal: the slaves come in the order of the tree. Only when the number and
    /// every product fit, else null: a wrong terminal is worse than none.</summary>
    public static Dictionary<string, int> Match(Device d, IReadOnlyList<(uint Vendor, uint Code)> slaves)
    {
        var boxes = d.Boxes.Where(b => !b.Off && b.Code != 0).ToList();
        if (boxes.Count > slaves.Count && boxes.Count - slaves.Count == boxes.Count(IsEnd)) boxes.RemoveAll(IsEnd);
        if (boxes.Count != slaves.Count) return null;
        for (int i = 0; i < boxes.Count; i++) if (slaves[i].Code != 0 && (slaves[i].Code != boxes[i].Code || slaves[i].Vendor != boxes[i].Vendor)) return null;
        return boxes.Select((b, i) => (b.Key, i)).GroupBy(x => x.Key).ToDictionary(g => g.Key, g => g.First().i);
    }

    static bool IsEnd(Box b) => Regex.IsMatch(b.Product ?? "", @"\AEL(9010|9011)\b");        // the end cap has no electronics
}

/// <summary>The IDs on the stickers: labels.json beside the project, so it goes along with it (version control, another PC).</summary>
public sealed class DiagLabels
{
    public const string Format = "tcagent.labels/1";
    public const int MaxLabels = 5000, MaxText = 60;

    /// <summary>S = a signal, K = a terminal ("Klemme"). Channel is the Key of DiagIo.Channel, Box the one of its terminal.</summary>
    public sealed class Label { public string Id, Text, Symbol, Channel, Box, Product, Path; }

    public readonly List<Label> Labels = new();
    int next = 1;
    /// <summary>The mark of the plant in every code, so that a phone does not take the sticker of another machine for one of this.</summary>
    public string Plant { get; private set; } = NewPlant();
    static string NewPlant() => new(Enumerable.Range(0, 5).Select(_ => "23456789ABCDEFGHJKLMNPQRSTUVWXYZ"[System.Security.Cryptography.RandomNumberGenerator.GetInt32(32)]).ToArray());

    /// <summary>What the QR code of an ID holds: no address, the page on the phone reads it (scan.js).</summary>
    public string CodeOf(string id) => $"TCA:{Plant}:{id}";

    public static bool IsId(string s) => s != null && Regex.IsMatch(s, @"\A[SK][1-9][0-9]{0,5}\z");
    public static string FileOf(string solution) => Path.Combine(solution, ".tcagent", "web-advisor", "labels.json");

    public static DiagLabels Load(string file)
    {
        var l = new DiagLabels(); if (!File.Exists(file)) return l;
        var o = JsonNode.Parse(File.ReadAllText(file)) as JsonObject; if (o?["format"]?.ToString() != Format) throw new ArgumentException(file + ": not the format " + Format);
        if (o["plant"]?.ToString() is { } plant && Regex.IsMatch(plant, @"\A[A-Z0-9]{4,8}\z")) l.Plant = plant;       // a file from before has none: it gets one with the next save
        foreach (var x in (o["labels"] as JsonArray ?? new()).OfType<JsonObject>())
        {
            string S(string k) => x[k] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
            if (IsId(S("id")) && l.Labels.All(y => y.Id != S("id"))) l.Labels.Add(new Label { Id = S("id"), Text = Cut(S("text")), Symbol = S("symbol"), Channel = S("channel"), Box = S("terminal"), Product = S("product"), Path = S("path") });
        }
        // an ID that was given once is never given again, even when somebody deleted its entry: the sticker may still be there
        l.next = Math.Max(o["next"] is JsonValue n && n.TryGetValue<int>(out var i) ? i : 1, l.Labels.Select(x => int.Parse(x.Id[1..]) + 1).DefaultIfEmpty(1).Max());
        return l;
    }

    public void Save(string file)
    {
        var o = new JsonObject
        {
            ["format"] = Format, ["about"] = "IDs of the QR codes of the TcAgent Web Advisor. Keep this file with the project: without it the printed codes lead nowhere.", ["plant"] = Plant, ["next"] = next,
            ["labels"] = new JsonArray(Labels.OrderBy(l => int.Parse(l.Id[1..])).Select(l => { var j = new JsonObject { ["id"] = l.Id }; foreach (var (k, v) in new[] { ("text", l.Text), ("symbol", l.Symbol), ("channel", l.Channel), ("terminal", l.Box), ("product", l.Product), ("path", l.Path) }) if (!string.IsNullOrEmpty(v)) j[k] = v; return (JsonNode)j; }).ToArray())
        };
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var temp = file + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        File.WriteAllText(temp, o.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + "\n");
        File.Move(temp, file, true);
    }

    public static string Cut(string s) => Regex.Replace(s ?? "", @"[\x00-\x1f\x7f]+", " ").Trim() is var t && t.Length > MaxText ? t[..MaxText].TrimEnd() : t;

    // ---------------------------------------------------------------- where an ID is today
    /// <summary>State: ok, renamed (same channel, another variable), moved (same variable, another channel), lost.</summary>
    public sealed record Place(string State, DiagIo.Channel Channel, DiagIo.Box Box);

    /// <summary>All labels at once: a channel whose variable belongs to another ID is not taken for a new name of this one.</summary>
    public Dictionary<string, Place> Find(DiagIo io)
    {
        var found = new Dictionary<string, Place>(); var channels = io.Channels.ToList(); var taken = new HashSet<DiagIo.Channel>();
        var bySymbol = channels.Where(c => c.Symbol != null).GroupBy(c => c.Symbol, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);
        var byKey = channels.GroupBy(c => c.Key).ToDictionary(g => g.Key, g => g.First()); var boxes = io.Boxes.GroupBy(b => b.Key).ToDictionary(g => g.Key, g => g.First());
        foreach (var l in Labels.Where(l => l.Symbol != null && l.Id[0] == 'S'))
            if (bySymbol.TryGetValue(l.Symbol, out var same))
            {
                var c = same.FirstOrDefault(x => x.Key == l.Channel) ?? same[0];
                found[l.Id] = new(c.Key == l.Channel ? "ok" : "moved", c, c.Box); taken.Add(c);
            }
        foreach (var l in Labels.Where(l => !found.ContainsKey(l.Id)))
            if (l.Id[0] == 'K')
                // the same Id, or its place in the tree when somebody deleted and added it again; another product is another terminal
                found[l.Id] = l.Box != null && boxes.TryGetValue(l.Box, out var b) && b.Product == l.Product ? new("ok", null, b)
                    : io.Boxes.FirstOrDefault(x => x.Path == l.Path && x.Product == l.Product) is { } at ? new("moved", null, at) : new("lost", null, null);
            else
                found[l.Id] = l.Channel != null && byKey.TryGetValue(l.Channel, out var c) && c.Box.Product == l.Product && !taken.Contains(c) && (l.Symbol == null || c.Symbol != null)
                    ? new(l.Symbol == null || c.Symbol == null ? "ok" : "renamed", c, c.Box) : new("lost", null, null);
        return found;
    }

    void Set(Label l, DiagIo.Channel c, DiagIo.Box b) { l.Symbol = c?.Symbol; l.Channel = c?.Key; l.Box = b.Key; l.Product = b.Product; l.Path = c == null ? b.Path : c.Box.Path + "^" + c.Sub; }

    /// <summary>What changed in the project and is certain goes into the file, so that the next change is found as well.</summary>
    public void Follow(DiagIo io) { foreach (var (id, p) in Find(io)) if (p.State is "renamed" or "moved") Set(Labels.First(l => l.Id == id), p.Channel, p.Box); }

    public Label Give(DiagIo io, string key, string text) => Give(io, new[] { (key, text) })[0];

    /// <summary>The IDs of signals and terminals, a whole bus at once: the one each has, else a new one.</summary>
    public List<Label> Give(DiagIo io, IEnumerable<(string Key, string Text)> items)
    {
        var channels = io.Channels.GroupBy(c => c.Key).ToDictionary(g => g.Key, g => g.First()); var boxes = io.Boxes.GroupBy(b => b.Key).ToDictionary(g => g.Key, g => g.First());
        var byId = Labels.ToDictionary(l => l.Id); var has = new Dictionary<object, Label>();
        foreach (var (id, p) in Find(io)) if (p.State != "lost") has.TryAdd((object)p.Channel ?? p.Box, byId[id]);
        var given = new List<Label>();
        foreach (var (key, text) in items)
        {
            var c = channels.GetValueOrDefault(key ?? ""); var b = c?.Box ?? boxes.GetValueOrDefault(key ?? "") ?? throw new ArgumentException("not in the I/O configuration any more: " + key);
            if (!has.TryGetValue((object)c ?? b, out var l))
            {
                if (Labels.Count >= MaxLabels) throw new ArgumentException($"at most {MaxLabels} IDs");
                Labels.Add(l = has[(object)c ?? b] = new Label { Id = (c != null ? "S" : "K") + next++ });
            }
            Set(l, c, b); if (text != null) l.Text = Cut(text);
            given.Add(l);
        }
        return given;
    }

    /// <summary>The sticker stays, the signal behind it is another one: a person says which.</summary>
    public void Assign(DiagIo io, string id, string key)
    {
        var l = Labels.FirstOrDefault(x => x.Id == id) ?? throw new ArgumentException("no such ID: " + id);
        var c = io.Channels.FirstOrDefault(x => x.Key == key); var b = c?.Box ?? io.Boxes.FirstOrDefault(x => x.Key == key);
        if (b == null || c != null != (id[0] == 'S')) throw new ArgumentException("not in the I/O configuration: " + key);
        if (Find(io).FirstOrDefault(f => f.Key != id && f.Value.State != "lost" && (c != null ? f.Value.Channel == c : f.Value.Channel == null && f.Value.Box == b)).Key is { } other) throw new ArgumentException("this one has the ID " + other + " already");
        Set(l, c, b);
    }

    public void Forget(string id) { if (Labels.RemoveAll(l => l.Id == id) == 0) throw new ArgumentException("no such ID: " + id); }
}

/// <summary>What the labelled signals did before somebody scanned one: the changes of the last half hour, in memory only.</summary>
public sealed class DiagHistory
{
    public const int MaxSignals = 1000, MaxPoints = 1200;
    public static readonly TimeSpan Keep = TimeSpan.FromMinutes(30);
    readonly Dictionary<string, List<(long T, string V)>> rows = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>value: as JSON - true, 12.5, null when it was not readable.</summary>
    public void Add(string symbol, long time, string value)
    {
        lock (rows)
        {
            if (!rows.TryGetValue(symbol, out var l)) { if (rows.Count >= MaxSignals) return; rows[symbol] = l = new(); }
            // equal readings: only the first and the last of them, so the line stays right
            if (l.Count > 1 && l[^1].V == value && l[^2].V == value) l[^1] = (time, value); else l.Add((time, value));
            var from = time - (long)Keep.TotalMilliseconds; int drop = 0;
            while (drop < l.Count - 2 && (l[drop + 1].T < from || l.Count - drop > MaxPoints)) drop++;
            if (drop > 0) l.RemoveRange(0, drop);
        }
    }

    public void Only(ICollection<string> symbols) { lock (rows) foreach (var k in rows.Keys.Where(k => !symbols.Contains(k, StringComparer.OrdinalIgnoreCase)).ToList()) rows.Remove(k); }

    public JsonObject Of(IEnumerable<string> symbols, long now)
    {
        var o = new JsonObject(); lock (rows) foreach (var s in symbols) if (rows.TryGetValue(s, out var l)) o[s] = new JsonArray(l.Select(p => (JsonNode)new JsonArray(p.T - now, JsonNode.Parse(p.V ?? "null"))).ToArray());
        return o;
    }
}
