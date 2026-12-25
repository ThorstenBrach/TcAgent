// Tests for the icon catalog of the Knowledge window (KnowledgeIconCatalog.cs, internal#496): every category a tab shows has
// a tile, the colours differ within a tab and keep a white glyph readable, the same category is the same tile everywhere,
// and the icon of a platform (platform.md icon / iconDark / iconBackground) is checked like the icon of a plugin.
//
// SPDX-License-Identifier: MIT
using Xunit;

namespace TcAgent.Tests;

// shares the global user root / TCAGENT_COMPANY with the other knowledge tests: not in parallel
[Collection("knowledge-layers")]
public sealed class KnowledgeIconCatalogTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "tcagent-icons-" + Guid.NewGuid().ToString("N"));
    readonly string oldCompany = Environment.GetEnvironmentVariable("TCAGENT_COMPANY");
    readonly string oldPlatforms = Environment.GetEnvironmentVariable("TCAGENT_PLATFORMS");

    public KnowledgeIconCatalogTests()
    {
        Directory.CreateDirectory(dir);
        Environment.SetEnvironmentVariable("TCAGENT_COMPANY", Path.Combine(dir, "company"));
        Environment.SetEnvironmentVariable("TCAGENT_PLATFORMS", null);
        KnowledgeLayers.UserRootOverride = Path.Combine(dir, "user");
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("TCAGENT_COMPANY", oldCompany);
        Environment.SetEnvironmentVariable("TCAGENT_PLATFORMS", oldPlatforms);
        KnowledgeLayers.UserRootOverride = null;
        try { Directory.Delete(dir, true); } catch { }
    }

    void Write(string rel, string text)
    {
        var f = Path.Combine(dir, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(f));
        File.WriteAllText(f, text);
    }

    // ------------------------------------------------------------------ the catalog
    [Fact]
    public void EveryCategoryOfTheWindowHasATile()
    {
        // the knowledge kinds of the Files tab and of the sources (Sources.cs)
        var kinds = new[] { "coding-rules", "risk-rules", "skills", "workflows", "lessons", "doc-templates", "prompts" }
            .Concat(Sources.FileKinds).Concat(Sources.FolderKinds.Keys).Distinct();
        foreach (var k in kinds) Assert.NotNull(KnowledgeIconCatalog.Find("kind:" + k));
        // the types of tc_docs, tc_feedback, the Advisor and the Storage areas
        foreach (var t in new[] { "web", "link", "folder", "share", "documents" }) Assert.NotNull(KnowledgeIconCatalog.Reference(t));
        Assert.Equal("place:folder", KnowledgeIconCatalog.Reference("folder").Key);
        Assert.Equal("place:share", KnowledgeIconCatalog.Reference("share").Key);
        foreach (var t in new[] { "bug", "missing_feature", "usability", "docs" }) Assert.Equal("feedback:" + t, KnowledgeIconCatalog.Feedback(t).Key);
        foreach (var k in new[] { "review", "diagnose", "cause", "code", "operator" }) Assert.Equal("advice:" + k, KnowledgeIconCatalog.Advice(k).Key);
        foreach (var (a, _) in Storage.Rules()) Assert.Equal("storage:" + a.Key, KnowledgeIconCatalog.Storage(a.Key).Key);
        foreach (var l in new[] { "built-in", "company", "team", "user", "platform", "project" }) Assert.NotNull(KnowledgeIconCatalog.Find("level:" + l));
        Assert.NotNull(KnowledgeIconCatalog.Find("platform:default"));
        // unknown values get a fallback, never null
        Assert.Equal("feedback:other", KnowledgeIconCatalog.Feedback("something-new").Key);
        Assert.Equal("storage:other", KnowledgeIconCatalog.Storage("something-new").Key);
        Assert.Equal("advice:review", KnowledgeIconCatalog.Advice(null).Key);
        Assert.Equal("ref:link", KnowledgeIconCatalog.Reference("other").Key);
    }

    [Fact]
    public void EveryTileHasOneGlyphAColourAndAUniqueKey()
    {
        Assert.Equal(KnowledgeIconCatalog.All.Count, KnowledgeIconCatalog.All.Select(c => c.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(KnowledgeIconCatalog.All, c =>
        {
            Assert.Matches("^#[0-9A-F]{6}$", c.Color);
            Assert.Single(c.Glyph);
            Assert.InRange(c.Glyph[0], '\uE700', '\uEDFF');             // Segoe Fluent Icons / Segoe MDL2 Assets
            Assert.False(string.IsNullOrWhiteSpace(c.Name), c.Key);
            Assert.False(string.IsNullOrWhiteSpace(c.Description), c.Key);
        });
    }

    [Fact]
    public void WhiteGlyphsAreReadableOnEveryColour()
    {
        foreach (var c in KnowledgeIconCatalog.All)
        {
            var r = KnowledgeIconCatalog.Contrast("#FFFFFF", c.Color);
            Assert.True(r >= 4.5, $"{c.Key} {c.Color}: white glyph contrast {r:0.00} < 4.5");
        }
        Assert.Equal(21, KnowledgeIconCatalog.Contrast("#FFFFFF", "#000000"), 1);
    }

    [Fact]
    public void ColoursDifferWithinEveryTab()
    {
        foreach (var tab in KnowledgeIconCatalog.Tabs.Keys)
        {
            var cats = KnowledgeIconCatalog.OfTab(tab).ToList();
            Assert.NotEmpty(cats);
            var twice = cats.GroupBy(c => c.Color).Where(g => g.Count() > 1).Select(g => string.Join(" = ", g.Select(c => c.Key))).ToList();
            Assert.True(twice.Count == 0, $"{tab}: the same colour for {string.Join("; ", twice)}");
            var sameTile = cats.GroupBy(c => c.Glyph + c.Color).Where(g => g.Count() > 1).ToList();
            Assert.Empty(sameTile);
        }
    }

    [Fact]
    public void TheSameCategoryIsTheSameTileEverywhere()
    {
        // a skill in Files, on the Overview and installed from a source; a folder in Sources and Reference
        Assert.Same(KnowledgeIconCatalog.Kind("skills"), KnowledgeIconCatalog.Kind("skills/plc-debugging"));
        Assert.Same(KnowledgeIconCatalog.Reference("folder"), KnowledgeIconCatalog.Source(@"C:\repos\knowledge"));
        Assert.Same(KnowledgeIconCatalog.Reference("share"), KnowledgeIconCatalog.Source(@"\\server\knowledge"));
        Assert.Same(KnowledgeIconCatalog.Kind("workflows"), KnowledgeIconCatalog.Change("step-hint"));
        Assert.Same(KnowledgeIconCatalog.Kind("lessons"), KnowledgeIconCatalog.Change("promote-lesson"));
        Assert.Contains(KnowledgeIconCatalog.Kind("skills"), KnowledgeIconCatalog.OfTab("Files"));
        Assert.Contains(KnowledgeIconCatalog.Kind("skills"), KnowledgeIconCatalog.OfTab("Overview"));
        Assert.Contains(KnowledgeIconCatalog.Kind("skills"), KnowledgeIconCatalog.OfTab("Sources"));
    }

    [Theory]
    [InlineData("https://git.example.com/team/knowledge.git", "source:git")]
    [InlineData("git@git.example.com:team/knowledge.git", "source:git")]
    [InlineData(@"\\server\share\knowledge", "place:share")]
    [InlineData(@"D:\repos\knowledge", "place:folder")]
    [InlineData("file:///D:/repos/knowledge", "place:folder")]
    public void SourcesGetTheTileOfTheirAddress(string url, string key) => Assert.Equal(key, KnowledgeIconCatalog.Source(url).Key);

    [Theory]
    [InlineData("company", "level:company")]
    [InlineData("team · team-a", "level:team")]
    [InlineData("user", "level:user")]
    [InlineData("project", "level:project")]
    [InlineData("built-in", "level:built-in")]
    [InlineData("platform:framework-a", "level:platform")]
    [InlineData("company-platform:framework-a", "level:platform")]
    [InlineData("user · framework-a", "level:platform")]
    public void LevelsGetTheTileOfTheirLevel(string label, string key) => Assert.Equal(key, KnowledgeIconCatalog.Level(label).Key);

    // ------------------------------------------------------------------ the icon of a platform (platform.md)
    const string Svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 16 16\"><path d=\"M2 2h12v12H2z\" fill=\"currentColor\"/></svg>";

    KnowledgeLayers.PlatformDef Platform(string frontMatter)
    {
        Write(@"company\platforms\platform-a\platform.md", "---\nname: platform-a\ndescription: Platform A\n" + frontMatter + "---\nOverview\n");
        return KnowledgeLayers.KnownPlatforms().Single(p => p.Name == "platform-a");
    }

    [Fact]
    public void PlatformIconOfPlatformMdIsResolvedToItsFile()
    {
        Write(@"company\platforms\platform-a\icons\icon.svg", Svg);
        Write(@"company\platforms\platform-a\icon-dark.svg", Svg);
        var p = Platform("icon: icons/icon.svg\niconDark: \"icon-dark.svg\"\niconBackground: \"#0b5cad\"\n");
        Assert.Null(p.IconWarning);
        Assert.Equal(Path.Combine(dir, @"company\platforms\platform-a\icons\icon.svg"), p.Icon);
        Assert.Equal(Path.Combine(dir, @"company\platforms\platform-a\icon-dark.svg"), p.IconDark);
        Assert.Equal("#0B5CAD", p.IconBackground);
    }

    [Fact]
    public void PlatformWithoutIconGetsTheDefaultTileWithoutWarning()
    {
        var p = Platform("");
        Assert.Null(p.Icon);
        Assert.Null(p.IconDark);
        Assert.Null(p.IconBackground);
        Assert.Null(p.IconWarning);
    }

    [Theory]
    [InlineData("icon: ../outside.svg\n", "inside the platform folder")]
    [InlineData("icon: C:\\icons\\icon.svg\n", "absolute path")]
    [InlineData("icon: https://example.com/icon.svg\n", "a URL is not allowed")]
    [InlineData("icon: missing.svg\n", "not found")]
    [InlineData("icon: icon.gif\n", "SVG or PNG only")]
    [InlineData("icon: small.png\n", "64")]
    [InlineData("icon: big.svg\n", "64 KB")]
    [InlineData("iconBackground: blue\n", "#RRGGBB")]
    public void BadPlatformIconIsOnlyAWarningAndTheDefaultTile(string frontMatter, string why)
    {
        Write(@"company\platforms\outside.svg", Svg);
        Write(@"company\platforms\platform-a\icon.gif", "GIF89a");
        Write(@"company\platforms\platform-a\big.svg", "<svg xmlns=\"http://www.w3.org/2000/svg\">" + new string(' ', 70 * 1024) + "</svg>");
        var small = Path.Combine(dir, @"company\platforms\platform-a\small.png");
        Directory.CreateDirectory(Path.GetDirectoryName(small));
        File.WriteAllBytes(small, Png(32, 32));
        var p = Platform(frontMatter);
        Assert.Null(p.Icon);
        Assert.Null(p.IconBackground);
        Assert.NotNull(p.IconWarning);
        Assert.Contains(why, p.IconWarning);
        // the platform itself is still there with its detection
        Assert.Equal("Platform A", p.Description);
    }

    // ------------------------------------------------------------------ the detail heads stay visible
    // A GridSplitter next to an Auto row sets that row to a fixed height when it is dragged - for a detail head that was
    // collapsed (nothing selected) 0, so its tile never showed again (Feedback, Advisor, Backups). The row after a splitter
    // must be a star row; the head goes inside it.
    [Fact]
    public void TheRowAfterASplitterIsNeverAnAutoRow()
    {
        var repo = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Here())!, "..", ".."));
        var files = Directory.GetFiles(Path.Combine(repo, "vsbridge"), "*.cs");
        Assert.NotEmpty(files);
        var bad = files.SelectMany(f => System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(f), @"\(Splitter\(\),\s*AutoH,\s*0\),\s*\((?:[^()]|\([^()]*\))*?,\s*AutoH\b")
                                        .Select(m => Path.GetFileName(f) + ": " + m.Value)).ToList();
        Assert.True(bad.Count == 0, "Auto row after a splitter: " + string.Join(" | ", bad));
        // the three pages that had it
        var window = File.ReadAllText(Path.Combine(repo, "vsbridge", "KnowledgeWindow.cs"));
        Assert.Contains("(Splitter(), AutoH, 0), (detail, Star(3), 120)", window);
    }

    // ------------------------------------------------------------------ splitters between the two lists (internal#499)
    // Every splitter of the Knowledge window sits between two star rows with a minimum height, so a drag can never shrink an
    // area to 0 - and every page with a splitter keeps its split per tab (Remember). The five tabs with two lists have one.
    [Fact]
    public void EverySplitterSitsBetweenTwoStarRowsWithAMinimum()
    {
        var repo = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Here())!, "..", ".."));
        var files = Directory.GetFiles(Path.Combine(repo, "vsbridge"), "Knowledge*.cs");
        Assert.NotEmpty(files);
        var between = new System.Text.RegularExpressions.Regex(@"\(\s*\w+,\s*Star\([\d.]+\),\s*(?<min1>\d+)\s*\),\s*\(Splitter\(\),\s*AutoH,\s*0\),\s*" +
                                                               @"(?<next>\(\s*\w+,\s*Star\([\d.]+\),\s*(?<min2>\d+)\s*\))");
        int splitters = 0, checkedOnes = 0;
        var bad = new List<string>();
        foreach (var f in files)
        {
            var text = File.ReadAllText(f);
            splitters += System.Text.RegularExpressions.Regex.Matches(text, @"\(Splitter\(\),\s*AutoH,\s*0\)").Count;
            // overlapping: the row after one splitter can be the row before the next one
            for (var m = between.Match(text); m.Success; m = between.Match(text, m.Groups["next"].Index))
            {
                checkedOnes++;
                if (int.Parse(m.Groups["min1"].Value) < 50 || int.Parse(m.Groups["min2"].Value) < 50) bad.Add(Path.GetFileName(f) + ": " + m.Value);
            }
        }
        Assert.True(splitters > 0);
        Assert.True(splitters == checkedOnes, $"{splitters - checkedOnes} splitter(s) not between two star rows (element, Star(n), minimum)");
        Assert.True(bad.Count == 0, "a row next to a splitter with a minimum below 50: " + string.Join(" | ", bad));

        // the tabs with two lists, and every page with a splitter keeps its split
        var all = string.Concat(files.Select(File.ReadAllText));
        foreach (var tab in new[] { "sources", "platforms", "modules", "reference", "storage", "files", "feedback", "ratings", "advisor", "backups" })
            Assert.Matches(@"Remember\(Rows\([^;]*\(Splitter\(\), AutoH, 0\)[^;]*\), """ + tab + @"""\)[;,]", all);      // "," = inside FoldDetail (internal#508)
        // Platforms, Modules and Sources (list | installed | detail, internal#567) have two splitters each
        Assert.Equal(splitters, System.Text.RegularExpressions.Regex.Matches(all, @"Remember\(Rows\(").Count + 3);
        Assert.Contains("(installedArea, Star(2), 125), (Splitter(), AutoH, 0), (itemArea, Star(1), 80)", WindowSource(repo));
    }

    static string WindowSource(string repo) => File.ReadAllText(Path.Combine(repo, "vsbridge", "KnowledgeWindow.cs"));

    static string Here([System.Runtime.CompilerServices.CallerFilePath] string f = "") => f;

    static byte[] Png(int w, int h)
    {
        var b = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R', 0, 0, 0, 0, 0, 0, 0, 0, 8, 6, 0, 0, 0 };
        b[18] = (byte)(w >> 8); b[19] = (byte)w; b[22] = (byte)(h >> 8); b[23] = (byte)h;
        return b;
    }
}
