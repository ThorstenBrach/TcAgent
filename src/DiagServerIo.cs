// The part of the web Advisor server for the I/Os (TcAgent-internal#652): the list of the terminals with their linked signals, the
// IDs of the QR codes, what a scanned ID shows, the state on the EtherCAT bus and the changes before the scan. The rules are in
// DiagIo.cs. Everything about the PLC and the bus is read only. SPDX-License-Identifier: MIT
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using TwinCAT.Ads;
using TwinCAT.Ads.SumCommand;
using TwinCAT.TypeSystem;

namespace TcAgent;

public sealed partial class DiagServer
{
    readonly object ioGate = new();
    DiagIo ioNow; DateTime ioAt;
    readonly DiagHistory history = new();
    /// <summary>signals somebody looks at without a QR code: recorded for half an hour as well</summary>
    readonly Dictionary<string, DateTime> opened = new(StringComparer.OrdinalIgnoreCase);
    static readonly string StickerFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TcAgent", "web-advisor", "sticker-formats.json");

    /// <summary>The I/O configuration as it is saved in the project, read again when one of its files changed.</summary>
    DiagIo Io()
    {
        if (solution == null) throw new ArgumentException("no project: the server was started without --solution");
        lock (ioGate)
        {
            if (ioNow != null && DateTime.UtcNow - ioAt < TimeSpan.FromSeconds(3)) return ioNow;
            if (ioNow == null || ioNow.Files.Count == 0 || ioNow.Stale()) ioNow = DiagIo.Load(solution, plcPort);
            ioAt = DateTime.UtcNow;
            return ioNow;
        }
    }

    string LabelFile => DiagLabels.FileOf(solution);
    DiagLabels Labels() { lock (ioGate) return DiagLabels.Load(LabelFile); }

    static JsonObject LabelJson(DiagLabels.Label l) => new() { ["id"] = l.Id, ["text"] = l.Text ?? "" };

    // ---------------------------------------------------------------- the list on the PC
    JsonObject IoList()
    {
        var io = Io(); var labels = Labels(); var places = labels.Find(io);
        var byChannel = new Dictionary<DiagIo.Channel, DiagLabels.Label>(); var byBox = new Dictionary<DiagIo.Box, DiagLabels.Label>();
        foreach (var l in labels.Labels) if (places[l.Id] is { State: not "lost" } p) if (p.Channel != null) byChannel.TryAdd(p.Channel, l); else byBox.TryAdd(p.Box, l);
        var comments = Comments(io.Channels.Where(c => c.Symbol != null).Select(c => c.Symbol).Distinct(StringComparer.OrdinalIgnoreCase).Take(5000));
        return new JsonObject
        {
            ["edit"] = pageEdit, ["phones"] = set.Phone != "0", ["address"] = StickerAddress(out var why), ["addressWhy"] = why, ["fixed"] = !string.IsNullOrWhiteSpace(set.PhoneAddress), ["file"] = LabelFile,
            ["formats"] = Formats(out var bad), ["formatsWhy"] = bad,
            ["problems"] = new JsonArray(io.Problems.Take(20).Select(p => (JsonNode)p).ToArray()),
            ["devices"] = new JsonArray(io.Devices.Select(d => (JsonNode)new JsonObject
            {
                ["name"] = d.Name, ["off"] = d.Off,
                ["terminals"] = new JsonArray(d.Boxes.Select(b => (JsonNode)new JsonObject
                {
                    ["key"] = b.Key, ["path"] = b.Path, ["name"] = b.Name, ["tag"] = b.Tag, ["product"] = b.Product, ["desc"] = b.Desc, ["level"] = b.Level, ["off"] = b.Off, ["label"] = byBox.TryGetValue(b, out var bl) ? LabelJson(bl) : null,
                    ["channels"] = new JsonArray(b.Channels.Select(c => (JsonNode)new JsonObject
                    {
                        ["key"] = c.Key, ["name"] = c.Name, ["tag"] = c.Tag, ["output"] = c.Output, ["type"] = c.Type, ["symbol"] = c.Symbol, ["comment"] = c.Symbol != null && comments.TryGetValue(c.Symbol, out var t) ? t : null,
                        ["label"] = byChannel.TryGetValue(c, out var cl) ? LabelJson(cl) : null
                    }).ToArray())
                }).ToArray())
            }).ToArray()),
            ["changed"] = new JsonArray(labels.Labels.Where(l => places[l.Id].State != "ok").Select(l => (JsonNode)new JsonObject
            {
                ["id"] = l.Id, ["text"] = l.Text, ["state"] = places[l.Id].State, ["was"] = l.Symbol ?? l.Path, ["wasAt"] = l.Path?.Replace("^", " · "),
                ["now"] = places[l.Id].Channel?.Symbol ?? places[l.Id].Box?.Path, ["nowAt"] = (places[l.Id].Channel is { } c ? c.Box.Path + "^" + c.Sub : places[l.Id].Box?.Path)?.Replace("^", " · ")
            }).ToArray())
        };
    }

    static JsonArray Formats(out string why)
    {
        why = null;
        try { return new JsonArray(DiagStickers.List(StickerFile).Select(f => (JsonNode)f).ToArray()); } catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException) { why = ex.Message; return new(); }
    }

    /// <summary>{format} keeps a sticker format, {delete} removes the one with this name. The answer has all of them.</summary>
    JsonObject StickerFormat(JsonObject body)
    {
        MayEdit();
        lock (ioGate) if (body?["delete"] is { } name) DiagStickers.Delete(StickerFile, name.ToString()); else DiagStickers.Save(StickerFile, body?["format"]);
        Audit("sticker format", ok: true, (body["delete"] ?? body["format"]?["name"])?.ToString());
        return new JsonObject { ["formats"] = Formats(out _) };
    }

    /// <summary>The comments of the declarations, from the symbols of the PLC. Without the PLC there are none.</summary>
    Dictionary<string, string> Comments(IEnumerable<string> symbols)
    {
        var r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var g in symbols.Select(s => (Name: s, At: DiagRequests.SplitPlc(s))).GroupBy(x => x.At.Port ?? plcPort))
            Try(() => Ads(g.Key, (_, syms) => { foreach (var x in g) if (syms.TryGetInstance(x.At.Path, out var s) && !string.IsNullOrWhiteSpace(s.Comment)) r[x.Name] = s.Comment.Trim(); return 0; }));
        return r;
    }

    /// <summary>What stands in front of /s/ID in the code: the address phones use.</summary>
    string StickerAddress(out string why)
    {
        why = null;
        try { return DiagPhone.SiteOf(set.PhoneAddress, set.PhonePort); } catch (ArgumentException ex) { why = ex.Message; return null; }
    }

    JsonObject ChangeLabels(string what, Func<DiagIo, DiagLabels, JsonObject> f)
    {
        MayEdit();
        lock (ioGate)
        {
            var io = Io(); var labels = Labels(); labels.Follow(io); var r = f(io, labels);
            labels.Save(LabelFile);
            Audit(what, ok: true, r["ids"]?.ToJsonString());
            return r;
        }
    }

    /// <summary>{items:[{key, text}]}: the IDs for these signals and terminals, new ones where there is none yet.
    /// Without items only what was found again in the project is kept.</summary>
    JsonObject IoGive(JsonObject body)
    {
        var items = (body?["items"] as JsonArray ?? new()).OfType<JsonObject>().ToList();
        if (items.Count > 1000) throw new ArgumentException("items: at most 1000 signals or terminals");
        return ChangeLabels("sticker ids", (io, labels) => new JsonObject { ["ids"] = new JsonArray(labels.Give(io, items.Select(i => (i["key"]?.ToString(), i["text"]?.ToString()))).Select(l => (JsonNode)l.Id).ToArray()) });
    }

    JsonObject IoAssign(JsonObject body) => ChangeLabels("sticker id assigned", (io, labels) => { var id = body?["id"]?.ToString(); labels.Assign(io, id, body?["key"]?.ToString()); return new JsonObject { ["ids"] = new JsonArray(id) }; });
    JsonObject IoForget(string id) => ChangeLabels("sticker id deleted", (_, labels) => { labels.Forget(id); return new JsonObject { ["ids"] = new JsonArray(id) }; });

    /// <summary>The stickers as a PDF: our own page /print/stickers, printed by the browser of this PC.</summary>
    void StickersPdf(HttpListenerResponse res, string query)
    {
        var pdf = DiagPdf.Print($"http://localhost:{port}/print/stickers{query}");
        res.Headers["Content-Security-Policy"] = DiagRequests.FrameAncestors(frameAncestors);
        res.Headers["Content-Disposition"] = DiagDocs.Disposition("qr-codes.pdf", false);
        res.StatusCode = 200; res.ContentType = "application/pdf"; res.ContentLength64 = pdf.Length;
        try { res.OutputStream.Write(pdf); } catch (HttpListenerException) { }
    }

    /// <summary>The same as a table, for the software of a label printer: it makes the code from the last column.</summary>
    void StickersTable(HttpListenerResponse res, string ids)
    {
        var s = Signals(ids, null); var site = s["address"]?.ToString() ?? throw new ArgumentException("no address for the codes");
        var rows = new List<string[]> { new[] { "Text", "Designation", "Comment", "Variable", "Terminal", "Channel", "ID", "QR code" } };
        foreach (var i in ((JsonArray)s["items"])!.OfType<JsonObject>().Where(i => i["state"]?.ToString() is not ("unknown" or "lost")))
            rows.Add(new[] { "text", "tag", "comment", "symbol", "terminalName", "channel", "id" }.Select(k => i[k]?.ToString() ?? "").Append(site + "/s/" + i["id"]).ToArray());
        var file = DiagStickers.Table(rows);
        res.Headers["Content-Disposition"] = DiagDocs.Disposition("qr-codes.xlsx", true);
        res.StatusCode = 200; res.ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"; res.ContentLength64 = file.Length;
        try { res.OutputStream.Write(file); } catch (HttpListenerException) { }
    }

    // ---------------------------------------------------------------- what a scanned ID shows
    /// <summary>ids: of scanned codes. keys: signals and terminals opened from the list, which need no code.</summary>
    JsonObject Signals(string ids, string[] keys)
    {
        var wanted = (ids ?? "").Split(',').Where(DiagLabels.IsId).Distinct().Take(1000).ToList(); var direct = (keys ?? Array.Empty<string>()).Distinct().Take(8).ToList();
        if (wanted.Count + direct.Count == 0) throw new ArgumentException("ids: S1,K2,..");
        var io = Io(); var labels = Labels(); var places = labels.Find(io);
        var textOf = new Dictionary<object, DiagLabels.Label>(); foreach (var l in labels.Labels) if (places[l.Id] is { State: not "lost" } p) textOf.TryAdd((object)p.Channel ?? p.Box, l);
        return new JsonObject
        {
            ["address"] = StickerAddress(out _),
            ["items"] = new JsonArray(wanted.Select(id =>
            {
                var l = labels.Labels.FirstOrDefault(x => x.Id == id);
                if (l == null) return (JsonNode)new JsonObject { ["id"] = id, ["state"] = "unknown" };
                var (state, c, b) = places[id];
                var o = new JsonObject { ["id"] = id, ["text"] = l.Text ?? "", ["state"] = state, ["was"] = l.Symbol ?? l.Path };
                Fill(o, c, b);
                return o;
            }).Concat(direct.Select(key =>
            {
                var c = io.Channels.FirstOrDefault(x => x.Key == key); var b = c == null ? io.Boxes.FirstOrDefault(x => x.Key == key) : null;
                var o = new JsonObject { ["id"] = "@" + key, ["state"] = c == null && b == null ? "unknown" : "ok", ["text"] = ((object)c ?? b) is { } at && textOf.TryGetValue(at, out var l) ? l.Text : "" };
                Fill(o, c, b);
                lock (opened) foreach (var s in (c != null ? new[] { c } : b?.Channels.ToArray() ?? Array.Empty<DiagIo.Channel>()).Where(x => x.Symbol != null).Take(40)) opened[s.Symbol] = DateTime.UtcNow;
                return (JsonNode)o;
            })).ToArray())
        };
        void Fill(JsonObject o, DiagIo.Channel c, DiagIo.Box b)
        {
            if (c != null) { Add(o, c); o["terminalName"] = c.Box.Name; return; }
            if (b == null) return;
            o["terminal"] = b.Key; o["name"] = b.Name; o["tag"] = b.Tag; o["product"] = b.Product; o["terminalName"] = b.Name;
            o["signals"] = new JsonArray(b.Channels.Where(x => x.Symbol != null).Take(40).Select(x => { var j = new JsonObject { ["text"] = textOf.GetValueOrDefault(x)?.Text }; Add(j, x); return (JsonNode)j; }).ToArray());
        }
        void Add(JsonObject o, DiagIo.Channel c)
        {
            o["channel"] = c.Name; o["tag"] = c.Tag;
            o["symbol"] = c.Symbol; o["output"] = c.Output; o["bool"] = c.Type is "BIT" or "BOOL";
            // what the PLC says counts: a BIT may be linked to more than a BOOL
            if (c.Symbol != null) Try(() => { var at = DiagRequests.SplitPlc(c.Symbol); Ads(at.Port ?? plcPort, (_, syms) => { if (syms.TryGetInstance(at.Path, out var s)) { o["bool"] = s.TypeName is "BOOL" or "BIT"; if (!string.IsNullOrWhiteSpace(s.Comment)) o["comment"] = s.Comment.Trim(); } return 0; }); });
        }
    }

    /// <summary>The way from a signal to the master - terminal, couplers, device - with the state on the bus.</summary>
    JsonObject IoAt(string symbol, string terminal)
    {
        var io = Io();
        var c = symbol == null ? null : io.Channels.FirstOrDefault(x => x.Symbol != null && x.Symbol.Equals(symbol.Trim(), StringComparison.OrdinalIgnoreCase));
        // a page of the chat names the terminal as a person does
        var b = c?.Box ?? (terminal == null ? null : io.Boxes.FirstOrDefault(x => x.Key == terminal) ?? io.Boxes.FirstOrDefault(x => x.Name.Equals(terminal.Trim(), StringComparison.OrdinalIgnoreCase)));
        if (b == null) return new JsonObject { ["found"] = false };
        var bus = b.Device.EtherCat ? Bus(b.Device) : null;
        var way = new List<DiagIo.Box>(); for (var x = b; x != null; x = x.Parent) way.Add(x);
        return new JsonObject
        {
            ["found"] = true, ["channel"] = c?.Name, ["output"] = c?.Output, ["off"] = b.Off,
            ["master"] = new JsonObject { ["name"] = b.Device.Name, ["state"] = bus?.Master, ["ok"] = bus?.Master == null ? null : bus.Master == "OP", ["why"] = bus?.Problem },
            ["way"] = new JsonArray(way.AsEnumerable().Reverse().Select(x =>
            {
                var j = new JsonObject { ["name"] = x.Name, ["product"] = x.Product, ["desc"] = x.Desc, ["here"] = x == b };
                if (bus?.States != null && bus.States.TryGetValue(x.Key, out var s)) { var (state, ok, link) = DiagIo.SlaveState(s.Device, s.Link); j["state"] = state; j["ok"] = ok; j["link"] = link; }
                return (JsonNode)j;
            }).ToArray()),
            ["others"] = bus?.States == null ? null : new JsonArray(b.Device.Boxes.Where(x => !way.Contains(x) && bus.States.TryGetValue(x.Key, out var s) && !DiagIo.SlaveState(s.Device, s.Link).Ok).Take(10).Select(x => (JsonNode)x.Name).ToArray())
        };
    }

    // ---------------------------------------------------------------- the EtherCAT master (ADS, index groups of the EtherCAT master)
    sealed class BusState { public string Master, Problem; public Dictionary<string, (byte Device, byte Link)> States; public DateTime At; }
    readonly Dictionary<string, BusState> buses = new();
    readonly object busGate = new();

    /// <summary>Read at most every two seconds, however many phones look at it.</summary>
    BusState Bus(DiagIo.Device d)
    {
        lock (busGate)
        {
            var key = d.Project + "|" + d.Id;
            if (buses.TryGetValue(key, out var known) && DateTime.UtcNow - known.At < TimeSpan.FromSeconds(known.Problem == null ? 2 : 10)) return known;
            var now = new BusState();
            try { AskBus(d, now); }
            catch (Exception ex) when (ex is AdsErrorException or ArgumentException or InvalidOperationException or IOException or System.Net.Sockets.SocketException) { now.Problem = ex.Message; }
            now.At = DateTime.UtcNow;
            return buses[key] = now;
        }
    }

    void AskBus(DiagIo.Device d, BusState b)
    {
        var pc = target.Equals("local", StringComparison.OrdinalIgnoreCase) ? AmsNetId.Local : AmsNetId.Parse(target);
        AmsNetId master = null;
        // the target knows the address of the running master; the one in the project may be from another PC
        if (uint.TryParse(d.Id, out var id))
            try
            {
                using var io = new AdsClient { Timeout = 1000 }; io.Connect(pc, 300);
                var n = new byte[6]; if (io.Read(0x5000 + id, 0x5, n.AsMemory()) == 6 && n.Any(x => x != 0)) master = new AmsNetId(n);
            }
            catch (AdsErrorException) { }
        master ??= AmsNetId.TryParse(d.NetId ?? "", out var given) ? given : throw new ArgumentException("the address of the EtherCAT master is not known");
        using var c = new AdsClient { Timeout = 1000 }; c.Connect(master, 0xFFFF);
        b.Master = DiagIo.SlaveState((byte)c.ReadAny<ushort>(0x3, 0x100), 0).State;
        var count = c.ReadAny<ushort>(0x6, 0); if (count is 0 or > 4096) return;
        var addresses = new byte[count * 2]; var states = new byte[count * 2];
        if (c.Read(0x7, 0, addresses.AsMemory()) != addresses.Length || c.Read(0x9, 0, states.AsMemory()) != states.Length) return;
        var products = new List<(uint, uint)>();
        for (int i = 0; i < count; i++)
        {
            var who = new byte[16];
            try { c.Read(0x11, BitConverter.ToUInt16(addresses, i * 2), who.AsMemory()); } catch (AdsErrorException) { }        // a terminal that is gone has none
            products.Add((BitConverter.ToUInt32(who, 0), BitConverter.ToUInt32(who, 4)));
        }
        if (DiagIo.Match(d, products) is not { } match) { b.Problem = "the terminals on the bus are not the ones of the project"; return; }
        b.States = match.ToDictionary(m => m.Key, m => (states[m.Value * 2], states[m.Value * 2 + 1]));
    }

    // ---------------------------------------------------------------- before the scan
    /// <summary>The values of a whole bus with a few requests instead of one for each signal.</summary>
    JsonNode[] AtOnce(List<string> names)
    {
        var values = new JsonNode[names.Count];
        foreach (var g in names.Select((n, i) => (Index: i, At: DiagRequests.SplitPlc(n))).GroupBy(x => x.At.Port ?? plcPort))
            Try(() => Ads(g.Key, (p, syms) =>
            {
                foreach (var part in g.Select(x => (x.Index, Symbol: syms.TryGetInstance(x.At.Path, out var s) && s is IValueSymbol ? s : null)).Where(x => x.Symbol != null).Chunk(200))
                {
                    object[] read = null; AdsErrorCode[] errors = null;
                    Try(() => new SumSymbolRead(p.Client, part.Select(x => x.Symbol).ToList()).TryRead(out read, out errors));
                    if (read?.Length == part.Length) { for (int i = 0; i < part.Length; i++) if (errors == null || errors[i] == AdsErrorCode.NoError) values[part[i].Index] = DiagRequests.Value(read[i]); }
                    else foreach (var x in part) Try(() => values[x.Index] = DiagRequests.Value(((IValueSymbol)x.Symbol).ReadValue()));       // a PLC without sum requests
                }
                return 0;
            }));
        return values;
    }

    /// <summary>Reads the signals that have an ID all the time, so a person who scans one sees what it did before.</summary>
    void KeepHistory()
    {
        while (!stopping)
        {
            int pause = 5000;
            Try(() =>
            {
                List<string> looked;
                lock (opened) { foreach (var o in opened.Where(o => DateTime.UtcNow - o.Value > DiagHistory.Keep).ToList()) opened.Remove(o.Key); looked = opened.Keys.ToList(); }
                if (looked.Count == 0 && !File.Exists(LabelFile)) return;
                var io = Io(); var symbols = looked.Concat(Labels().Find(io).Values.Select(p => p.Channel?.Symbol)).Where(s => s != null).Distinct(StringComparer.OrdinalIgnoreCase).Take(DiagHistory.MaxSignals).ToList();
                history.Only(symbols); if (symbols.Count == 0) return;
                for (int i = 0; i < 10 && !stopping; i++)       // then look whether the IDs changed
                {
                    var values = AtOnce(symbols); var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    for (int k = 0; k < symbols.Count; k++) history.Add(symbols[k], now, values[k]?.ToJsonString() is { Length: <= 100 } v ? v : null);
                    Thread.Sleep(symbols.Count > 40 ? 1000 : 500);
                }
                pause = 0;
            });
            if (pause > 0) Thread.Sleep(pause);
        }
    }
}
