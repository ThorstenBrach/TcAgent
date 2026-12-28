using System.Text.Json.Nodes;
using Xunit;

namespace TcAgent.Tests;

/// <summary>The I/O configuration from the project files and the IDs of the QR codes (TcAgent-internal#652).</summary>
public class DiagIoTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "tcagent-io-" + Guid.NewGuid().ToString("N"));
    public DiagIoTests() => Directory.CreateDirectory(dir);
    public void Dispose() => Directory.Delete(dir, true);

    void Put(string file, string text) { var f = Path.Combine(dir, file.Replace('/', Path.DirectorySeparatorChar)); Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllText(f, text); }

    static string Di(int id, string name, string product = "EL1008") =>
        $"""<Box Id="{id}"><Name>{name}</Name><EtherCAT VendorId="#x00000002" ProductCode="#x03f03052" Type="{product} 8Ch. Dig. Input" Desc="{product}">""" +
        string.Concat(Enumerable.Range(1, 4).Select(c => $"""<Pdo Name="Channel {c}" Index="#x1a0{c - 1}"><Entry Name="Input" Index="#x60{c - 1}0" Sub="#x01"><Type>BIT</Type></Entry></Pdo>""")) + "</EtherCAT></Box>";

    static string Coupler(string inside) => $"""<Box Id="1"><Name>Term 1 (EK1100)</Name><EtherCAT VendorId="#x00000002" ProductCode="#x044c2c52" Type="EK1100 EtherCAT Coupler" Desc="EK1100"/>{inside}</Box>""";

    /// <summary>links: variable -> terminal ^ channel.</summary>
    DiagIo One(string boxes, params (string Var, string To)[] links)
    {
        Put("Machine.tsproj", $"""
            <TcSmProject><Project><Plc><Project Name="Cell" AmsPort="851"/><Project Name="Other" AmsPort="852"/></Plc>
            <Io><Device Id="1" DevType="111" AmsNetId="5.1.2.3.2.1"><Name>Device 1</Name>{Coupler(boxes)}</Device></Io></Project>
            <Mappings><OwnerA Name="TIPC^Cell^Cell Instance"><OwnerB Name="TIID^Device 1">
            {string.Concat(links.Select(l => $"<Link VarA=\"PlcTask Inputs^{l.Var}\" VarB=\"Term 1 (EK1100)^{l.To}\"/>"))}</OwnerB></OwnerA></Mappings></TcSmProject>
            """);
        var io = DiagIo.Load(dir, 851); Assert.Empty(io.Problems); return io;
    }

    static string At(DiagLabels l, DiagIo io, string id) { var p = l.Find(io)[id]; return p.State + " " + (p.Channel == null ? p.Box?.Name : p.Channel.Box.Name + "/" + p.Channel.Sub); }

    [Theory]
    [InlineData("PlcTask Inputs^MAIN.fbStation.bSensor", "MAIN.fbStation.bSensor")]
    [InlineData("PlcTask Inputs^MAIN.aSensor^MAIN.aSensor[2]", "MAIN.aSensor[2]")]
    [InlineData("PlcTask Inputs^MAIN.aSensor^[2]^bOn", "MAIN.aSensor[2].bOn")]
    [InlineData("PlcTask Outputs^GVL.stOut^bValve", "GVL.stOut.bValve")]
    [InlineData("Enabled", null)]
    public void TheVariableOfALink(string link, string symbol) => Assert.Equal(symbol, DiagIo.SymbolOf(link));

    [Fact]
    public void ReadsTheProjectFile()
    {
        var io = One(Di(2, "Term 2 (EL1008)"), ("MAIN.bFront", "Term 2 (EL1008)^Channel 1^Input"), ("MAIN.nState", "InfoData^State"));
        Assert.Equal(new[] { "Term 1 (EK1100)", "Term 2 (EL1008)" }, io.Boxes.Select(b => b.Name));
        var c = Assert.Single(io.Channels, c => c.Symbol != null);
        Assert.Equal(("MAIN.bFront", "Machine|1|2|6000:01", "Channel 1 · Input", false), (c.Symbol, c.Key, c.Name, c.Output));
        Assert.Equal(1, io.Boxes.Last().Level);
    }

    [Fact]
    public void ReadsIndependentProjectFiles()
    {
        Put("Sub/Machine.tsproj", """<TcSmProject><Project><Plc><Project File="Cell.xti"/><Project File="Other.xti"/></Plc><Io><Device File="Device 1.xti" Id="1"/></Io></Project></TcSmProject>""");
        Put("Sub/_Config/PLC/Cell.xti", """<TcSmItem><Project AmsPort="851"><Name>__FILENAME__</Name><Instance File="Cell Instance.xti"/></Project></TcSmItem>""");
        Put("Sub/_Config/PLC/Other.xti", """<TcSmItem><Project AmsPort="852"><Name>__FILENAME__</Name><Instance File="Other Instance.xti"/></Project></TcSmItem>""");
        string Links(string v, string ch) => $"""<TcSmItem><Instance/><Mappings><OwnerA><OwnerB Name="TIID^Device 1^Term 1 (EK1100)^Term 2"><Link VarA="PlcTask Inputs^{v}" VarB="{ch}^Input"/></OwnerB></OwnerA></Mappings></TcSmItem>""";
        Put("Sub/_Config/Cell/Cell Instance.xti", Links("MAIN.bA", "Channel 1")); Put("Sub/_Config/Other/Other Instance.xti", Links("MAIN.bB", "Channel 2"));
        Put("Sub/_Config/IO/Device 1.xti", """<TcSmItem><Device Id="1" DevType="111"><Name>__FILENAME__</Name><Box File="Term 1 (EK1100).xti" Id="1"/><Box File="..\..\..\secret.xti" Id="9"/></Device></TcSmItem>""");
        Put("Sub/_Config/IO/Device 1/Term 1 (EK1100).xti", "<TcSmItem>" + Coupler("""<Box File="Term 2.xti" Id="2"/><Box File="missing.xti" Id="3"/>""").Replace("Term 1 (EK1100)", "__FILENAME__") + "</TcSmItem>");
        Put("Sub/_Config/IO/Device 1/Term 1 (EK1100)/Term 2.xti", "<TcSmItem>" + Di(2, "__FILENAME__") + "</TcSmItem>");
        var io = DiagIo.Load(dir, 851);
        Assert.Equal(new[] { "MAIN.bA", "852:MAIN.bB" }, io.Channels.Where(c => c.Symbol != null).Select(c => c.Symbol));
        Assert.Equal(2, io.Problems.Count);          // the missing file and the one outside; the rest is there
        Assert.False(io.Stale());
        File.SetLastWriteTimeUtc(Path.Combine(dir, "Sub", "_Config", "Cell", "Cell Instance.xti"), DateTime.UtcNow.AddMinutes(1));
        Assert.True(io.Stale());
    }

    [Fact]
    public void AnIdStaysWhenTheIoChanges()
    {
        const string T2 = "Term 2 (EL1008)", T3 = "Term 3 (EL1008)";
        var io = One(Di(2, T2) + Di(3, T3), ("MAIN.bA", T2 + "^Channel 1^Input"), ("MAIN.bB", T2 + "^Channel 2^Input"));
        var l = new DiagLabels();
        Assert.Equal(new[] { "S1", "S2", "K3" }, new[] { io.Channels.First(c => c.Symbol == "MAIN.bA").Key, io.Channels.First(c => c.Symbol == "MAIN.bB").Key, io.Boxes.First(b => b.Name == T3).Key }.Select(k => l.Give(io, k, "x").Id));
        Assert.Equal("S1", l.Give(io, io.Channels.First(c => c.Symbol == "MAIN.bA").Key, "front").Id);       // the same signal keeps its ID

        // wired to another terminal; variable renamed; terminal renamed
        Assert.Equal($"moved {T3}/Channel 4^Input", At(l, One(Di(2, T2) + Di(3, T3), ("MAIN.bA", T3 + "^Channel 4^Input")), "S1"));
        Assert.Equal($"renamed {T2}/Channel 1^Input", At(l, One(Di(2, T2) + Di(3, T3), ("MAIN.bNew", T2 + "^Channel 1^Input"), ("MAIN.bB", T2 + "^Channel 2^Input")), "S1"));
        io = One(Di(2, "Front") + Di(3, "Rear"), ("MAIN.bA", "Front^Channel 1^Input"), ("MAIN.bNew", "Front^Channel 2^Input"));
        Assert.Equal(("ok Front/Channel 1^Input", "renamed Front/Channel 2^Input", "ok Rear"), (At(l, io, "S1"), At(l, io, "S2"), At(l, io, "K3")));

        // swapped: the variable counts, not the place
        io = One(Di(2, T2) + Di(3, T3), ("MAIN.bB", T2 + "^Channel 1^Input"), ("MAIN.bA", T2 + "^Channel 2^Input"));
        Assert.Equal(($"moved {T2}/Channel 2^Input", $"moved {T2}/Channel 1^Input"), (At(l, io, "S1"), At(l, io, "S2")));

        // both changed: nobody guesses, also not when another ID has taken the old channel
        io = One(Di(2, T2) + Di(3, T3), ("MAIN.bB", T2 + "^Channel 1^Input"), ("MAIN.bNew", T3 + "^Channel 1^Input"));
        Assert.Equal("lost ", At(l, io, "S1"));
        Assert.Throws<ArgumentException>(() => l.Assign(io, "S1", io.Channels.First(c => c.Symbol == "MAIN.bB").Key));      // has S2
        l.Assign(io, "S1", io.Channels.First(c => c.Symbol == "MAIN.bNew").Key);
        Assert.Equal($"ok {T3}/Channel 1^Input", At(l, io, "S1"));
        Assert.Equal("lost ", At(l, One(Di(2, T2) + Di(3, T3, "EL2008"), ("MAIN.bX", T3 + "^Channel 1^Input")), "S1"));      // another product in the same place
    }

    [Fact]
    public void WhatWasFoundAgainIsKeptForTheNextChange()
    {
        const string T = "Term 2 (EL1008)"; var l = new DiagLabels();
        var io = One(Di(2, T), ("MAIN.bA", T + "^Channel 1^Input")); l.Give(io, io.Channels.First(c => c.Symbol != null).Key, "x");
        l.Follow(One(Di(2, T), ("MAIN.bNew", T + "^Channel 1^Input")));
        Assert.Equal($"moved {T}/Channel 3^Input", At(l, One(Di(2, T), ("MAIN.bNew", T + "^Channel 3^Input")), "S1"));
    }

    [Fact]
    public void AnIdIsNeverGivenTwice()
    {
        const string T = "Term 2 (EL1008)"; var file = DiagLabels.FileOf(dir); var l = new DiagLabels();
        var io = One(Di(2, T), ("MAIN.bA", T + "^Channel 1^Input"), ("MAIN.bB", T + "^Channel 2^Input")); var keys = io.Channels.Where(c => c.Symbol != null).Select(c => c.Key).ToList();
        l.Give(io, keys[0], "Taster \"vorne\"\n" + new string('x', 90)); l.Save(file);
        l = DiagLabels.Load(file); Assert.Equal(DiagLabels.MaxText, l.Labels[0].Text.Length); Assert.StartsWith("Taster \"vorne\" x", l.Labels[0].Text);
        l.Forget("S1"); l.Save(file);
        Assert.Equal("S2", DiagLabels.Load(file).Give(io, keys[1], null).Id);
        Assert.Throws<ArgumentException>(() => l.Give(io, "Machine|1|2|nothing", null));
        foreach (var bad in new[] { "S0", "s1", "S", "X1", "S1/..", "S1234567", null }) Assert.False(DiagLabels.IsId(bad));
    }

    [Fact]
    public void TheStateOfASlave()
    {
        Assert.Equal(("OP", true, null), DiagIo.SlaveState(8, 0)); Assert.Equal(("PREOP ERR", false, null), DiagIo.SlaveState(0x12, 0)); Assert.Equal(("INIT", false, "notPresent"), DiagIo.SlaveState(1, 1));
        var io = One(Di(2, "A") + Di(3, "End", "EL9011")); var d = io.Devices[0]; var ek = (2u, 0x044c2c52u); var el = (2u, 0x03f03052u);
        Assert.Equal(1, DiagIo.Match(d, new[] { ek, el })["Machine|1|2"]);       // the end cap is not on the bus
        Assert.Null(DiagIo.Match(d, new[] { el, ek })); Assert.Null(DiagIo.Match(d, new[] { ek }));
        Assert.Equal(1, DiagIo.Match(d, new[] { ek, (0u, 0u) })["Machine|1|2"]);    // it does not answer
    }

    [Fact]
    public void TheHistoryKeepsTheChanges()
    {
        var h = new DiagHistory(); for (int i = 0; i < 100; i++) h.Add("MAIN.bA", i * 500, i < 40 ? "false" : "true");
        Assert.Equal("""[[-50000,false],[-30500,false],[-30000,true],[-500,true]]""", h.Of(new[] { "main.ba", "MAIN.x" }, 50000)["main.ba"]!.ToJsonString());
        h.Add("MAIN.bA", 4_000_000, null); Assert.Equal(2, h.Of(new[] { "MAIN.bA" }, 0)["MAIN.bA"]!.AsArray().Count);
        h.Only(new[] { "MAIN.other" }); Assert.Empty(h.Of(new[] { "MAIN.bA" }, 0));
    }

    [Fact]
    public void ThePlantInTheCodesStays()
    {
        var file = DiagLabels.FileOf(dir); var l = new DiagLabels(); Assert.Matches(@"\ATCA:[2-9A-Z]{5}:S12\z", l.CodeOf("S12")); Assert.NotEqual(l.Plant, new DiagLabels().Plant);
        l.Save(file); Assert.Equal(l.Plant, DiagLabels.Load(file).Plant); var o = JsonNode.Parse(File.ReadAllText(file))!; o["plant"] = "x:/"; File.WriteAllText(file, o.ToJsonString());
        Assert.Matches(@"\A[2-9A-Z]{5}\z", DiagLabels.Load(file).Plant);
    }

    [Fact]
    public void TheDesignationOfTheDrawingIsFound()
    {
        Assert.Equal("+S1_1-611K4", DiagIo.TagOf("+S1_1-611K4 (EL1018)")); Assert.Equal("+BP1_1-110P1-110S2:4", DiagIo.TagOf("+BP1_1-110P1-110S2:4")); Assert.Equal("=A1+S2-K3", DiagIo.TagOf(" =A1+S2-K3 "));
        foreach (var no in new[] { "Term 2 (EL1008)", "Input", "+24V", "-", "+Reserve", "-K3 spare", "", null }) Assert.Null(DiagIo.TagOf(no));
        Assert.Equal("-S2:4", new DiagIo.Channel { Sub = "Channel 1^-S2:4" }.Tag); Assert.Null(new DiagIo.Channel { Sub = "Channel 1^Input" }.Tag);
    }

    static JsonObject Paper(string name) => JsonNode.Parse("""{"pageWidth":57,"pageHeight":32,"columns":1,"rows":1,"width":57,"height":32,"left":0,"top":0,"gapX":0,"gapY":0,"qrSize":0,"copies":1,"qr":"left","script":"x","lines":[{"text":"{name}","size":9.5,"bold":true},{"text":" ","size":0}]}""")!.AsObject() is var o && (o["name"] = name) != null ? o : null;

    [Fact]
    public void AStickerFormatIsCheckedAndKept()
    {
        var file = Path.Combine(dir, "a", "sticker-formats.json"); Assert.Empty(DiagStickers.List(file));
        DiagStickers.Save(file, Paper("Roll")); DiagStickers.Save(file, Paper("Cable")); var wide = Paper("roll"); wide["copies"] = 2.0; DiagStickers.Save(file, wide);
        var all = DiagStickers.List(file); Assert.Equal(new[] { "Cable", "roll" }, all.Select(f => f["name"]!.ToString())); Assert.Equal(2, all[1]["copies"]!.GetValue<double>());
        Assert.Null(all[0]["script"]); Assert.Single(all[0]["lines"]!.AsArray());
        foreach (var (key, bad) in new (string, JsonNode)[] { ("columns", 2.0), ("rows", 1.5), ("width", "57"), ("qr", "middle"), ("name", " "), ("height", 40.0), ("copies", 0.0), ("lines", new JsonArray(new JsonObject { ["text"] = "x", ["size"] = 900 })) })
        { var f = Paper("x"); f[key] = bad; Assert.Throws<ArgumentException>(() => DiagStickers.Check(f)); }
        DiagStickers.Delete(file, "Cable"); Assert.Single(DiagStickers.List(file)); Assert.Throws<ArgumentException>(() => DiagStickers.Delete(file, "Cable"));
    }

    [Fact]
    public void TheTableHoldsTextAndNoFormulas()
    {
        using var z = new System.IO.Compression.ZipArchive(new MemoryStream(DiagStickers.Table(new[] { new[] { "+S1-611K4", "a<b>&\u0001" } })));
        using var r = new StreamReader(z.GetEntry("xl/worksheets/sheet1.xml")!.Open()); var x = System.Xml.Linq.XDocument.Parse(r.ReadToEnd());
        Assert.Equal(new[] { "+S1-611K4", "a<b>&" }, x.Descendants().Where(e => e.Name.LocalName == "t").Select(e => e.Value)); Assert.DoesNotContain(x.Descendants(), e => e.Name.LocalName == "f");
    }

    [Fact]
    public void APhoneSeesASignalButChangesNoId()
    {
        foreach (var ok in new[] { "/s/S12", "/s/K3", "/io.js", "/scan.js", "/jsqr.js", "/api/signals", "/api/io/at", "/api/history" }) Assert.True(DiagPhoneRules.Allowed("GET", ok, false), ok);
        foreach (var no in new[] { "/io", "/api/io", "/stickers.pdf", "/s/x", "/s/S1/..", "/print/stickers", "/signal", "/api/io/formats", "/stickers.xlsx" }) Assert.False(DiagPhoneRules.Allowed("GET", no, true), no);
        foreach (var no in new[] { "/api/io/give", "/api/io/assign", "/api/io/forget", "/api/io/format" }) Assert.False(DiagPhoneRules.Allowed("POST", no, true), no);
    }
}
