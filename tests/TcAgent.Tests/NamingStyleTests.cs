// Tests for the naming style setting (NamingStyle.cs, internal#594): detection, precedence, TcUnit enable bools.
//
// SPDX-License-Identifier: MIT
using TcAgent;
using Xunit;

[Collection("naming-style")]
public sealed class NamingStyleTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "tcagent-naming-" + Guid.NewGuid().ToString("N"));
    readonly string oldEnv = Environment.GetEnvironmentVariable(NamingStyle.EnvKey);

    public NamingStyleTests() { Directory.CreateDirectory(dir); Environment.SetEnvironmentVariable(NamingStyle.EnvKey, null); }
    public void Dispose()
    {
        Environment.SetEnvironmentVariable(NamingStyle.EnvKey, oldEnv);
        try { Directory.Delete(dir, true); } catch { }
    }

    [Theory]
    [InlineData("auto", NamingStyle.Style.Auto)]
    [InlineData("plain", NamingStyle.Style.Plain)]
    [InlineData("without", NamingStyle.Style.Plain)]
    [InlineData("Prefixed", NamingStyle.Style.Prefixed)]
    [InlineData("hungarian", NamingStyle.Style.Prefixed)]
    public void Values_are_parsed(string v, NamingStyle.Style s) => Assert.Equal(s, NamingStyle.Parse(v));

    [Fact]
    public void Empty_is_not_set_and_nonsense_is_refused()
    {
        Assert.Null(NamingStyle.Parse(""));
        Assert.Throws<ArgumentException>(() => NamingStyle.Parse("sometimes"));
    }

    [Theory]
    [InlineData("FB_Motor", true)]
    [InlineData("E_AxisState", true)]
    [InlineData("GVL_IO", true)]
    [InlineData("MotorFB", false)]
    [InlineData("AxisStateEnum", false)]
    public void Object_names(string name, bool prefixed) => Assert.Equal(prefixed, NamingStyle.IsPrefixedObject(name));

    [Fact]
    public void System_names_do_not_count()
    {
        Assert.Null(NamingStyle.IsPrefixedObject("MAIN"));
        Assert.Null(NamingStyle.IsPrefixedObject("FB_init"));
        Assert.Null(NamingStyle.IsPrefixedVariable("bInCopyCode", "BOOL"));
        Assert.Null(NamingStyle.IsPrefixedVariable("i", "INT"));
    }

    [Theory]
    [InlineData("bReady", "BOOL", true)]
    [InlineData("_nState", "INT", true)]
    [InlineData("fSpeed", "LREAL", true)]
    [InlineData("sText", "STRING(80)", true)]
    [InlineData("fbTimer", "TON", true)]
    [InlineData("stData", "ST_Data", true)]
    [InlineData("aValues", "ARRAY[1..10] OF INT", true)]
    [InlineData("Ready", "BOOL", false)]
    [InlineData("Speed", "LREAL", false)]
    [InlineData("isReady", "BOOL", false)]
    [InlineData("speed", "LREAL", false)]
    public void Variable_names(string name, string type, bool prefixed) => Assert.Equal(prefixed, NamingStyle.IsPrefixedVariable(name, type));

    [Fact]
    public void A_prefix_that_does_not_fit_the_type_does_not_count() => Assert.Null(NamingStyle.IsPrefixedVariable("bState", "INT"));

    [Fact]
    public void Declaration_counts_object_variables_and_struct_members()
    {
        var d = new NamingStyle.Detection();
        NamingStyle.Count(d, "FUNCTION_BLOCK FB_Motor\nVAR_INPUT\n  bStart : BOOL;\n  fSpeed : LREAL;\nEND_VAR\nVAR\n  Ready : BOOL;\nEND_VAR\n");
        NamingStyle.Count(d, "TYPE ST_Data :\nSTRUCT\n  nCount : INT;\n  sName : STRING;\nEND_STRUCT\nEND_TYPE\n");
        Assert.Equal(6, d.Prefixed);       // FB_Motor, bStart, fSpeed, ST_Data, nCount, sName
        Assert.Equal(1, d.Plain);          // Ready
    }

    [Fact]
    public void Methods_count_only_by_their_variables()
    {
        var d = new NamingStyle.Detection();
        NamingStyle.Count(d, "METHOD Start : BOOL\nVAR_INPUT\n  Speed : LREAL;\nEND_VAR\n", "Start", isObject: false);
        Assert.Equal(0, d.Prefixed);
        Assert.Equal(1, d.Plain);
    }

    [Fact]
    public void Detection_decides_by_the_majority_and_stays_open_when_mixed_or_empty()
    {
        var d = new NamingStyle.Detection();
        Assert.Null(d.Result);                                     // empty
        for (int i = 0; i < 9; i++) d.Add(false, "Name" + i);
        d.Add(true, "bX");
        Assert.Equal(NamingStyle.Style.Plain, d.Result);           // 1 of 10
        for (int i = 0; i < 9; i++) d.Add(true, "bY" + i);
        Assert.Null(d.Result);                                     // 10 of 19: mixed
    }

    void Project(params (string File, string Declaration)[] pous)
    {
        var plc = Path.Combine(dir, "Plc");
        Directory.CreateDirectory(Path.Combine(plc, "POUs"));
        File.WriteAllText(Path.Combine(plc, "Plc.plcproj"), "<Project><PropertyGroup><Name>Plc</Name></PropertyGroup></Project>");
        foreach (var (f, decl) in pous)
            File.WriteAllText(Path.Combine(plc, "POUs", f),
                $"<?xml version=\"1.0\"?><TcPlcObject><POU Name=\"{Path.GetFileNameWithoutExtension(f)}\"><Declaration><![CDATA[{decl}]]></Declaration></POU></TcPlcObject>");
    }

    const string PlainFb = "FUNCTION_BLOCK MotorFB\nVAR_INPUT\n  Start : BOOL;\n  Speed : LREAL;\n  Stop : BOOL;\nEND_VAR\nVAR_OUTPUT\n  Running : BOOL;\n  Error : BOOL;\n  ErrorId : UDINT;\nEND_VAR\n";
    const string PrefixedFb = "FUNCTION_BLOCK FB_Axis\nVAR_INPUT\n  bStart : BOOL;\n  fSpeed : LREAL;\n  bStop : BOOL;\nEND_VAR\nVAR_OUTPUT\n  bRunning : BOOL;\n  bError : BOOL;\n  nErrorId : UDINT;\nEND_VAR\n";

    [Fact]
    public void Detect_reads_the_plc_sources()
    {
        Project(("MotorFB.TcPOU", PlainFb), ("ConveyorFB.TcPOU", PlainFb.Replace("MotorFB", "ConveyorFB")));
        var r = NamingStyle.Resolve(dir);
        Assert.Equal(NamingStyle.Style.Plain, r.Style);
        Assert.Contains("detected", r.Source);
        Assert.Equal(2, r.Detection!.Files);
    }

    [Fact]
    public void Mixed_project_is_undecided_and_the_text_says_ask()
    {
        Project(("MotorFB.TcPOU", PlainFb), ("FB_Axis.TcPOU", PrefixedFb));
        var r = NamingStyle.Resolve(dir);
        Assert.True(r.Undecided);
        var t = NamingStyle.Text(r);
        Assert.Contains("tc_ask_user", t);
        Assert.Contains("namingStyle=plain|prefixed", t);
    }

    [Fact]
    public void Project_setting_wins_over_the_user_setting_and_detection()
    {
        Project(("FB_Axis.TcPOU", PrefixedFb), ("FB_Axis2.TcPOU", PrefixedFb.Replace("FB_Axis", "FB_Axis2")));
        Assert.Equal(NamingStyle.Style.Prefixed, NamingStyle.Resolve(dir).Style);          // detected
        Environment.SetEnvironmentVariable(NamingStyle.EnvKey, "plain");
        Assert.Equal(NamingStyle.Style.Plain, NamingStyle.Resolve(dir).Style);             // user setting
        NamingStyle.SetProject(dir, NamingStyle.Style.Prefixed);
        var r = NamingStyle.Resolve(dir);
        Assert.Equal(NamingStyle.Style.Prefixed, r.Style);                                 // project setting
        Assert.Contains("config.json", r.Source);
        Assert.Contains("\"namingStyle\": \"prefixed\"", File.ReadAllText(Path.Combine(dir, ".tcagent", "config.json")));
        NamingStyle.SetProject(dir, NamingStyle.Style.Auto);                                // back to detection: the key goes
        Assert.DoesNotContain("namingStyle", File.ReadAllText(Path.Combine(dir, ".tcagent", "config.json")));
    }

    [Fact]
    public void Text_never_asks_to_rename_existing_names()
    {
        foreach (var s in new[] { NamingStyle.Style.Plain, NamingStyle.Style.Prefixed })
        {
            var t = NamingStyle.Text(new NamingStyle.Effective(s, "test", null));
            Assert.Contains("Never rename existing names", t);
        }
        Assert.Contains("RunSuite / Run_<TestMethod>", NamingStyle.Text(new NamingStyle.Effective(NamingStyle.Style.Plain, "test", null)));
        Assert.Contains("bRunSuite / bRun_<TestMethod>", NamingStyle.Text(new NamingStyle.Effective(NamingStyle.Style.Prefixed, "test", null)));
    }

    [Fact]
    public void Skeleton_without_prefixes()
    {
        var s = TestSkeleton.Generate("MotorFB", PlainFb, Array.Empty<(string, string)>(), style: NamingStyle.Style.Plain);
        Assert.Equal("MotorTestFB", s.Fb.Name);
        Assert.Contains("RunSuite : BOOL := TRUE;", s.Fb.Declaration);
        Assert.DoesNotContain("bRun", s.Fb.Declaration);
        Assert.Contains("IF Run_InitialOutputs THEN InitialOutputs(); END_IF", s.Fb.Implementation);
        Assert.Contains("UnderTest : MotorFB;", s.Methods[0].Declaration);
        Assert.Equal("ConveyorTest", TestSkeleton.SuiteName("Conveyor", null, NamingStyle.Style.Plain));
        Assert.Equal("FB_Conveyor_Test", TestSkeleton.SuiteName("FB_Conveyor", null));
    }

    [Fact]
    public void Command_line_prints_the_effective_style_as_json()
    {
        NamingStyle.SetProject(dir, NamingStyle.Style.Plain);
        var o = Console.Out; var w = new StringWriter();
        Console.SetOut(w);
        try { Assert.Equal(0, NamingStyle.RunCli(new[] { "naming", "--solution", dir, "--json" })); }
        finally { Console.SetOut(o); }
        var j = System.Text.Json.Nodes.JsonNode.Parse(w.ToString())!;
        Assert.Equal("plain", j["style"]!.ToString());
        Assert.Equal("plain", j["project"]!.ToString());
        Assert.False((bool)j["undecided"]!);
    }
}
