// Saved pages of the web Advisor (src/DiagPages.cs, TcAgent-internal#651): only the known building blocks and properties, no
// way to express a write, a script or an address; names, files, the proposal of the chat.
// SPDX-License-Identifier: MIT
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Xunit;

namespace TcAgent.Tests;

public class DiagPagesTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "tcagent-pages-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { try { Directory.Delete(dir, true); } catch { } }

    static JsonObject Page(string blocks, string extra = "") =>
        (JsonObject)JsonNode.Parse("{\"format\":\"tcagent.page/1\",\"title\":\"Test\"" + extra + ",\"blocks\":[" + blocks + "]}")!;
    static List<string> Errors(string blocks, string extra = "") => DiagPages.Check(Page(blocks, extra)).Errors;
    const string Station = """,  "params":[{"name":"station","label":"Station","options":[{"value":"1","label":"1"},{"value":"2","label":"2"}]}]""";
    const string Good = """{"type":"value","title":"Pressure","w":3,"symbol":"GVL.fPressure","unit":"bar","decimals":2,"limits":{"lo":5.5,"hihi":6.6}}""";

    [Fact]
    public void GoodPage()
    {
        var r = DiagPages.Check(Page(Good + """
            ,{"type":"lamp","items":[{"symbol":"MAIN.bDoor","label":"Door","states":[{"value":true,"text":"closed","state":"ok"},{"value":"Auto","text":"x"},{"value":3,"text":"y"}]}]}
            ,{"type":"condition","condition":"bA AND (nB > 3)","pou":"FB_Station","instance":"MAIN.fbStation","style":"gates","labels":[{"part":"bA","label":"Door closed"}]}
            ,{"type":"tabs","tabs":[{"title":"A","blocks":[{"type":"table","symbol":"MAIN.stAxis"}]}]}
            ,{"type":"insight","questions":["Why?"]},{"type":"advisor"},{"type":"plc"},{"type":"section","title":"More"}
            ,{"type":"link","page":"controller","label":"Controller"}
            """));
        Assert.Empty(r.Errors);
        Assert.Equal(new[] { "GVL.fPressure", "MAIN.bDoor" }, r.Symbols);
        Assert.Equal(new[] { "MAIN.stAxis" }, r.Roots);
    }

    [Theory]
    [InlineData("""{"type":"button","symbol":"MAIN.bStart"}""")]                                      // no such block
    [InlineData("""{"type":"html","text":"<b>x</b>"}""")]
    [InlineData("""{"type":"iframe","url":"http://x"}""")]
    [InlineData("""{"type":"value","symbol":"MAIN.x","write":true}""")]                                // no property that writes
    [InlineData("""{"type":"value","symbol":"MAIN.x","onClick":"alert(1)"}""")]
    [InlineData("""{"type":"value","symbol":"MAIN.x := 5"}""")]
    [InlineData("""{"type":"value","symbol":"MAIN.x;MAIN.y"}""")]
    [InlineData("""{"type":"value"}""")]
    [InlineData("""{"type":"value","symbol":5}""")]
    [InlineData("""{"type":"value","symbol":"MAIN.x","w":13}""")]
    [InlineData("""{"type":"value","symbol":"MAIN.x","w":2.5}""")]
    [InlineData("""{"type":"value","symbol":"MAIN.x","decimals":"2"}""")]
    [InlineData("""{"type":"value","symbol":"MAIN.x","limits":{"max":3}}""")]
    [InlineData("""{"type":"value","symbol":"MAIN.a[{station}].x"}""")]                                // the page has no such parameter
    [InlineData("""{"type":"lamp","items":[]}""")]
    [InlineData("""{"type":"lamp","items":[{"symbol":"MAIN.x","label":"x","states":[{"value":1,"text":"a","state":"red;background:url(x)"}]}]}""")]
    [InlineData("""{"type":"gauge","symbol":"MAIN.x","min":5,"max":5}""")]
    [InlineData("""{"type":"table"}""")]
    [InlineData("""{"type":"table","symbol":"MAIN.st","items":[{"symbol":"MAIN.x","label":"x"}]}""")]
    [InlineData("""{"type":"link","page":"javascript:alert(1)","label":"x"}""")]
    [InlineData("""{"type":"link","page":"../x","label":"x"}""")]
    [InlineData("""{"type":"link","page":"other","label":"x","params":{"station":"1&embed=1"}}""")]
    [InlineData("""{"type":"tabs","tabs":[{"title":"A","blocks":[{"type":"tabs","tabs":[{"title":"B","blocks":[{"type":"plc"}]}]}]}]}""")]
    [InlineData("""{"type":"trace","seconds":9999,"items":[{"symbol":"MAIN.x","label":"x"}]}""")]
    [InlineData("""{"type":"section"}""")]
    [InlineData("\"text\"")]
    public void BadBlock(string block) => Assert.NotEmpty(Errors(block));

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("""{"title":"x","blocks":[{"type":"plc"}]}""")]
    [InlineData("""{"format":"tcagent.page/2","title":"x","blocks":[{"type":"plc"}]}""")]
    [InlineData("""{"format":"tcagent.page/1","title":"","blocks":[{"type":"plc"}]}""")]
    [InlineData("""{"format":"tcagent.page/1","title":"x","blocks":[]}""")]
    [InlineData("""{"format":"tcagent.page/1","title":"x","script":"x","blocks":[{"type":"plc"}]}""")]
    [InlineData("""{"format":"tcagent.page/1","title":"x","params":[{"name":"embed","label":"x","options":[{"value":"1","label":"1"}]}],"blocks":[{"type":"plc"}]}""")]
    [InlineData("""{"format":"tcagent.page/1","title":"x","params":[{"name":"s","label":"x","options":[{"value":"1].x","label":"1"}]}],"blocks":[{"type":"plc"}]}""")]
    [InlineData("""{"format":"tcagent.page/1","title":"x","params":[{"name":"s","label":"x","options":[{"value":"1\n","label":"1"}]}],"blocks":[{"type":"plc"}]}""")]
    public void BadPage(string json) => Assert.False(DiagPages.Check(JsonNode.Parse(json)).Ok);

    [Theory]
    [InlineData("""{"type":"plc","w":4,"x":8,"y":0,"h":5}""", null)]
    [InlineData("""{"type":"plc","x":0,"y":0}""", "belong together")]
    [InlineData("""{"type":"plc","x":12,"y":0,"h":5}""", ".x")]
    [InlineData("""{"type":"plc","x":0,"y":0,"h":41}""", ".h")]
    [InlineData("""{"type":"tabs","tabs":[{"title":"A","blocks":[{"type":"plc","x":0,"y":0,"h":5}]}]}""", "x")]
    public void ThePlaceOfATile(string block, string error)
    {
        var e = Errors(block);
        if (error == null) Assert.Empty(e); else Assert.Contains(e, x => x.Contains(error));
    }

    [Fact]
    public void ParametersGiveEverySymbol()
    {
        var r = DiagPages.Check(Page("""{"type":"value","symbol":"MAIN.aStation[{station}].bRun"}""", Station));
        Assert.Empty(r.Errors);
        Assert.Equal(new[] { "MAIN.aStation[1].bRun", "MAIN.aStation[2].bRun" }, r.Symbols);
    }

    [Fact]
    public void Limits()
    {
        string Values(int n, string idx = "") => string.Join(",", Enumerable.Range(0, n / 10).Select(k => "{\"type\":\"kpi\",\"items\":[" +
            string.Join(",", Enumerable.Range(0, 10).Select(i => $"{{\"symbol\":\"GVL.a{k * 10 + i}{idx}\",\"label\":\"x\"}}")) + "]}"));
        Assert.Empty(Errors(Values(60)));
        Assert.Empty(Errors(Values(60, "[{station}]"), Station));                     // counted for one choice: that is what is read at once
        Assert.Contains(Errors(Values(70)), e => e.Contains("70 symbols"));
        Assert.Contains(Errors(string.Join(",", Enumerable.Repeat("""{"type":"plc"}""", DiagPages.MaxBlocks + 1))), e => e.Contains("blocks"));
        Assert.Contains(Errors(string.Join(",", Enumerable.Repeat("{\"type\":\"text\",\"text\":\"" + new string('a', 3900) + "\"}", 14))), e => e.Contains("KB"));
        Assert.Equal(500, DiagRequests.StreamInterval(100, 60));
        Assert.Equal(100, DiagRequests.StreamInterval(1, 5));
    }

    [Theory]
    [InlineData("Übersicht Station 3", "uebersicht-station-3")]
    [InlineData("Station {station}", "station")]
    [InlineData("  Größe / Maß  ", "groesse-mass")]
    [InlineData("CON", "page-con")]
    [InlineData("!!!", "page")]
    public void NameFromTitle(string title, string name) => Assert.Equal(name, DiagPages.Slug(title));

    [Theory]
    [InlineData("station-3", true)]
    [InlineData("a", true)]
    [InlineData("Station", false)]
    [InlineData("..", false)]
    [InlineData("a/b", false)]
    [InlineData("a\\b", false)]
    [InlineData("nul", false)]
    [InlineData("com1", false)]
    [InlineData("a\n", false)]
    [InlineData("-a", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Names(string s, bool ok) => Assert.Equal(ok, DiagPages.IsName(s));

    [Fact]
    public void SaveLoadReplaceDelete()
    {
        Assert.Empty(DiagPages.List(dir));
        DiagPages.Save(dir, "one", Page(Good));
        Assert.Equal("Test", DiagPages.Load(dir, "one")["title"]!.ToString());
        DiagPages.Save(dir, "one", Page("""{"type":"plc"}"""));
        Assert.Single(Directory.GetFiles(Path.Combine(dir, "history")));              // the version before is kept
        Assert.Single(DiagPages.List(dir));
        DiagPages.Delete(dir, "one");
        Assert.Empty(DiagPages.List(dir));
        Assert.Equal(2, Directory.GetFiles(Path.Combine(dir, "history")).Length);
        Assert.Throws<ArgumentException>(() => DiagPages.Load(dir, "one"));
        Assert.Throws<ArgumentException>(() => DiagPages.Save(dir, "../one", Page(Good)));
        Assert.Throws<ArgumentException>(() => DiagPages.Save(dir, "two", Page("""{"type":"button"}""")));
        Assert.False(DiagPages.Exists(dir, "two"));
    }

    [Fact]
    public void AFileFromElsewhereIsCheckedToo()
    {
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "bad.json"), """{"format":"tcagent.page/1","title":"x","blocks":[{"type":"html"}]}""");
        File.WriteAllText(Path.Combine(dir, "broken.json"), "{");
        Assert.Throws<ArgumentException>(() => DiagPages.Load(dir, "bad"));
        Assert.All(DiagPages.List(dir), p => Assert.NotNull(p.Error));
    }

    [Fact]
    public void ProposalIsTakenOutOfTheAnswer()
    {
        var (text, page, error) = DiagPages.Extract("Here it is.\n\n```tcagent-page\n{\"title\":\"x\"}\n```\nDone.");
        Assert.Equal("x", page!["title"]!.ToString());
        Assert.Null(error);
        Assert.DoesNotContain("```", text);
        Assert.Contains("Done.", text);
        Assert.NotNull(DiagPages.Extract("```tcagent-page\n{\"title\":\n```").error);
        Assert.Null(DiagPages.Extract("```json\n{}\n```").page);
        Assert.Equal((null, null, null), DiagPages.Extract(null));
    }

    [Fact]
    public void GuideNamesEveryBlock()
    {
        var g = DiagPages.AgentGuide("de", Page(Good));
        foreach (var t in DiagPages.BlockTypes) Assert.Contains("\n- " + t + ": ", g);
        Assert.Contains("GVL.fPressure", g);
        Assert.Contains("German", g);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BuiltInPageIsValid(bool german)
    {
        Assert.Empty(DiagPages.Check(DiagPages.Controller(german)).Errors);
        var two = DiagPages.Check(DiagPages.Controller(german, new (int?, string)[] { (null, "LineA"), (852, "CellB") }));
        Assert.Empty(two.Errors);
        Assert.Contains("852:TwinCAT_SystemInfoVarList._AppInfo.ProjectName", two.Symbols);
        Assert.Empty(DiagPages.Check(DiagPages.Controller(german, Enumerable.Range(0, 8).Select(i => ((int?)(851 + i), "P" + i)).ToList())).Errors);
    }

    [Fact]
    public void GuideTellsHowToNameASignalOfAnotherPlc()
    {
        Assert.Contains("852:MAIN.nStep", DiagPages.AgentGuide("en", null, 851, "LineA on ADS port 851, CellB on ADS port 852"));
        Assert.DoesNotContain("852:", DiagPages.AgentGuide("en", null));
    }

    // the page itself (src/diag)
    static string Asset(string f)
    {
        var d = AppContext.BaseDirectory;
        while (d != null && !File.Exists(Path.Combine(d, "src", "diag", f))) d = Path.GetDirectoryName(d);
        return File.ReadAllText(Path.Combine(d!, "src", "diag", f));
    }

    [Fact]
    public void EveryBlockIsDrawn()
    {
        var js = Asset("blocks.js");
        js = js[js.IndexOf("const kinds = {", StringComparison.Ordinal)..js.IndexOf("function build(", StringComparison.Ordinal)];
        var drawn = Regex.Matches(js, @"^    (\w+)\(b, box", RegexOptions.Multiline).Select(m => m.Groups[1].Value).OrderBy(x => x);
        Assert.Equal(DiagPages.BlockTypes.OrderBy(x => x), drawn);
    }

    [Fact]
    public void ThePageLoadsNothingFromOutsideAndRunsNoText()
    {
        foreach (var f in new[] { "index.html", "app.js", "blocks.js", "io.js", "scan.js", "style.css" })
        {
            var s = Asset(f).Replace("<a href=\"https://github.com/ThorstenBrach/TcAgent\" target=\"_blank\" rel=\"noopener noreferrer\">", "");      // the link in About, only followed by a click
            Assert.DoesNotMatch(@"https?://", s.Replace("xmlns=\"http://www.w3.org/2000/svg\"", ""));        // the name of the format in a drawing file, nothing is loaded
            Assert.DoesNotMatch(@"\beval\(|new Function|document\.write|@import", s);
        }
        Assert.DoesNotMatch(@"<script>|\son\w+=", Asset("index.html"));                // the content policy allows no inline script
        Assert.Contains("script-src 'self';", DiagRequests.ContentSecurityPolicy(null));
        // blocks only read: the only addresses they ask
        var asked = Regex.Matches(Asset("blocks.js"), @"/api/[a-z/.]+").Select(m => m.Value).Distinct().OrderBy(x => x, StringComparer.Ordinal);
        Assert.Equal(new[] { "/api/advisor", "/api/condition", "/api/history", "/api/io/at", "/api/members", "/api/sequence", "/api/sequence/live", "/api/sequence/step", "/api/stream", "/api/trace", "/api/trace.csv", "/api/trace/stop" }, asked);
    }

    [Fact]
    public void ANewPageGetsAFreeNameAndTheChatHearsTheNames()
    {
        var dir = Path.Combine(Path.GetTempPath(), "tcagent-pages-" + Guid.NewGuid().ToString("N"));
        try
        {
            Assert.Equal("station", DiagPages.FreeName(dir, "station"));
            Assert.Equal("controller-2", DiagPages.FreeName(dir, "controller"));
            DiagPages.Save(dir, "station", Page(Good));
            Assert.Equal("station-2", DiagPages.FreeName(dir, "station"));
            var longName = new string('a', 40);
            DiagPages.Save(dir, longName, Page(Good));
            Assert.True(DiagPages.IsName(DiagPages.FreeName(dir, longName)));
        }
        finally { Directory.Delete(dir, true); }
        Assert.Equal("", DiagPages.PagesFact(Array.Empty<(string, string)>(), null));
        Assert.Contains("station = Station 3", DiagPages.PagesFact(new[] { ("station", "Station 3") }, "station"));
    }

    const string TwoTexts = """{"format":"tcagent.page/1","title":"Presse","lang":"de","blocks":[{"type":"value","title":"Druck","symbol":"MAIN.fDruck","unit":"bar"}],"texts":{"en":{"Presse":"Press","Druck":"Pressure"}}}""";
    static JsonObject J(string s) => (JsonObject)JsonNode.Parse(s)!;
    static readonly string[] DeEnFr = { "de", "en", "fr" };

    [Fact]
    public void ViewIsShownInTheLanguageOfThePage()
    {
        var p = J(TwoTexts);
        Assert.Empty(DiagPages.Check(p).Errors);
        var en = DiagPages.In(p, "en");
        Assert.Equal("Press", en["title"]!.ToString());
        Assert.Equal("Pressure", en["blocks"]![0]!["title"]!.ToString());
        Assert.Equal("MAIN.fDruck", en["blocks"]![0]!["symbol"]!.ToString());
        Assert.Equal("Presse", p["title"]!.ToString());                                       // the stored one stays as it is
        Assert.Equal("Druck", DiagPages.In(p, "fr")["blocks"]![0]!["title"]!.ToString());     // nobody has translated it yet
        Assert.False(DiagPages.NeedsTranslation(p, new[] { "de", "en" }));
        Assert.True(DiagPages.NeedsTranslation(p, DeEnFr));
    }

    [Theory]
    [InlineData("\"Polski\"", "{}")]
    [InlineData("\"de\"", """{"de":{"Presse":"x"}}""")]
    [InlineData("\"de\"", """{"../x":{"Presse":"x"}}""")]
    [InlineData("\"de\"", """{"en":{"Presse":5}}""")]
    public void OtherTextsAreRefused(string lang, string texts) =>
        Assert.NotEmpty(DiagPages.Check(J("""{"format":"tcagent.page/1","title":"Presse","lang":""" + lang + ""","blocks":[{"type":"plc"}],"texts":""" + texts + "}")).Errors);

    [Fact]
    public void TranslationFillsOnlyWhatIsMissing()
    {
        var p = J(TwoTexts);
        var texts = DiagPages.Untranslated(p, DeEnFr);
        Assert.Equal(new[] { "Presse", "Druck" }, texts);
        Assert.Contains("fr (French)", DiagPages.TranslateRequest(p, texts, DeEnFr));
        static string Answer(string json) => "```tcagent-texts\n" + json + "\n```";
        var t = DiagPages.Translated(p, texts, DeEnFr, Answer("""{"lang":"de","texts":{"en":["Other","Other"],"fr":["Presse F","Pression"]}}"""));
        Assert.Empty(DiagPages.Check(t).Errors);
        Assert.Equal("Pressure", t["texts"]!["en"]!["Druck"]!.ToString());                     // a translation somebody corrected stays
        Assert.Equal("Pression", DiagPages.In(t, "fr")["blocks"]![0]!["title"]!.ToString());
        Assert.False(DiagPages.NeedsTranslation(t, DeEnFr));
        Assert.Throws<ArgumentException>(() => DiagPages.Translated(p, texts, DeEnFr, Answer("""{"lang":"de","texts":{"en":["a","b"],"fr":["one"]}}""")));
        Assert.Throws<ArgumentException>(() => DiagPages.Translated(p, texts, DeEnFr, "no block"));
    }

    [Fact]
    public void ViewWithoutLanguageGetsItWithTheTranslation()
    {
        var p = J("""{"format":"tcagent.page/1","title":"Ventil {n}","params":[{"name":"n","options":["1","2"]}],"blocks":[{"type":"plc"}]}""");
        var texts = DiagPages.Untranslated(p, new[] { "de", "en" });
        Assert.Contains("Ventil {n}", texts);
        var t = DiagPages.Translated(p, texts, new[] { "de", "en" }, "```tcagent-texts\n" + new JsonObject { ["lang"] = "de", ["texts"] = new JsonObject { ["en"] = new JsonArray(texts.Select(x => (JsonNode)x.Replace("Ventil", "Valve")).ToArray()) } }.ToJsonString() + "\n```");
        Assert.Equal("de", t["lang"]!.ToString());
        Assert.Equal("Valve {n}", DiagPages.In(t, "en")["title"]!.ToString());
    }

    [Fact]
    public void GuideAsksForTheLanguagesOfTheSettings()
    {
        Assert.Contains("es (Spanish)", DiagPages.AgentGuide("de", null, langs: new[] { "de", "es" }));
        Assert.DoesNotContain("\"texts\"", DiagPages.AgentGuide("de", null, langs: new[] { "de" }));
    }

    [Fact]
    public void AddedLanguageIsKeptInAFileAPersonCanCorrect()
    {
        var t = new DiagTexts(dir, Asset("texts.js"));
        var source = t.Source();
        Assert.Contains(source, x => x.English == "Ask" && x.German == "Fragen");
        Assert.Contains(source, x => x.English == "Execution time of task 1" && x.German.StartsWith("Rechenzeit"));
        var file = t.Load("pl", out var error);
        Assert.Null(error);
        Assert.Equal(source.Count, t.Missing(file, "pl").Count);
        var english = new List<string> { "Ask", "The chat is not available: ", "Controller", "Small" };
        file = DiagPages.Translated(file, english, new[] { "pl" }, "```tcagent-texts\n{\"lang\":\"en\",\"texts\":{\"pl\":[\"Zapytaj\",\"Czat niedostępny:\",\"Sterownik\",\"Mały\"]}}\n```");
        t.Save("pl", file);
        file = t.Load("pl", out error);
        Assert.Null(error);
        Assert.Equal(source.Count - 4, t.Missing(file, "pl").Count);
        var page = t.ForPage(file, "pl");
        Assert.Equal("Zapytaj", page["send"]!.ToString());
        Assert.Equal("Czat niedostępny: ", page["chatOff"]!.ToString());                       // the blank at the end stays
        Assert.Equal("Mały", page["tileSizes"]![0]!.ToString());
        Assert.Equal("Question", page["question"]!.ToString());                                // English until it is translated
        var c = t.Controller("pl", null);
        Assert.Equal("Sterownik", c["title"]!.ToString());
        Assert.Empty(DiagPages.Check(c).Errors);
        File.WriteAllText(Path.Combine(dir, "pl.json"), "{ broken");
        Assert.Equal(source.Count, t.Missing(t.Load("pl", out error), "pl").Count);
        Assert.NotNull(error);
        Assert.Throws<ArgumentException>(() => t.Load("../x", out _));
    }

    [Fact]
    public void GermanHasEveryTextOfThePage()
    {
        var js = Asset("texts.js");
        var all = JsonNode.Parse(js[js.IndexOf('{')..(js.LastIndexOf('}') + 1)])!;
        static IEnumerable<string> Keys(JsonNode n, string at) => n is JsonObject o ? o.SelectMany(kv => Keys(kv.Value!, at + "/" + kv.Key)) : new[] { at + (n is JsonArray a ? a.Count : "") };
        Assert.Equal(Keys(all["en"]!, ""), Keys(all["de"]!, ""));
    }
}
