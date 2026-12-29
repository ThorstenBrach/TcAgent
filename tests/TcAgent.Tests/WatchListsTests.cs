// tc_watch: names, new content and text of a watch list, and the check of a variable in the declarations (TcAgent-internal#688)
using System.Text.Json.Nodes;
using TcAgent;
using Xunit;

namespace TcAgent.Tests;

public sealed class WatchListsTests
{
    static readonly WatchLists.Plc[] Plcs = { new("Plc", "Machine.Plc", 851), new("Plc2", "Machine.Plc2", 852), new("New", null, 853) };

    [Fact]
    public void Names_from_a_list_its_text_or_one_name()
    {
        Assert.Equal(new[] { "MAIN.a", "GVL.b" }, WatchLists.Names(new JsonArray("MAIN.a", " GVL.b ")));
        Assert.Equal(new[] { "MAIN.a", "GVL.b" }, WatchLists.Names(JsonValue.Create("[\"MAIN.a\",\"GVL.b\"]")));
        Assert.Equal(new[] { "MAIN.a[1,2]" }, WatchLists.Names(JsonValue.Create("MAIN.a[1,2]")));
        Assert.Empty(WatchLists.Names(null));
    }

    [Fact]
    public void Changes_go_to_watch_4_unless_a_list_is_named()
    {
        Assert.Equal(4, WatchLists.One(null));
        Assert.Equal(2, WatchLists.One("2"));
        Assert.Equal(new[] { 1, 2, 3, 4 }, WatchLists.Lists(null));
        Assert.Throws<Exception>(() => WatchLists.One("5"));
    }

    [Fact]
    public void An_entry_is_split_at_its_own_plc_project()
    {
        Assert.Equal((Plcs[1], "MAIN.a.b"), WatchLists.Split("machine.plc2.MAIN.a.b", Plcs));
        Assert.Equal((null, "Other.Plc.MAIN.a"), WatchLists.Split("Other.Plc.MAIN.a", Plcs));
    }

    [Fact]
    public void Add_keeps_the_order_and_no_entry_comes_twice() =>
        Assert.Equal(new[] { "P.b", "P.a", "P.c" }, WatchLists.Target(new[] { "P.b", "P.a" }, "add", new[] { "p.A", "P.c", "P.c" }));

    [Fact]
    public void Set_replaces_and_too_many_entries_are_refused()
    {
        Assert.Equal(new[] { "P.c" }, WatchLists.Target(new[] { "P.b" }, "set", new[] { "P.c" }));
        Assert.Throws<Exception>(() => WatchLists.Target(Array.Empty<string>(), "add", Enumerable.Range(0, 101).Select(i => "P.v" + i).ToList()));
    }

    [Fact]
    public void Remove_by_path_or_whole_entry_and_names_what_is_missing()
    {
        var left = WatchLists.Without(new[] { "Machine.Plc.MAIN.a", "Machine.Plc.MAIN.b", "Old.Plc.MAIN.c" }, new[] { "MAIN.a", "Old.Plc.MAIN.c", "MAIN.x" }, Plcs, out var missing);
        Assert.Equal(new[] { "Machine.Plc.MAIN.b" }, left);
        Assert.Equal(new[] { "MAIN.x" }, missing);
    }

    [Fact]
    public void Text_tells_closed_empty_and_unreadable_apart()
    {
        Assert.Contains("(window closed): empty", WatchLists.Text(2, false, Array.Empty<string>(), null));
        Assert.Contains("not readable while the window is closed", WatchLists.Text(2, false, null, null));
        Assert.Equal("Watch 1: 1 entry\n  P.a = 5\n", WatchLists.Text(1, true, new[] { "P.a" }, (_, i) => i == 0 ? "5" : null));
        Assert.Equal("  - P.a\n  + P.b\n", WatchLists.Changes(new[] { "P.a" }, new[] { "P.b" }));
    }

    static ProjectIndex Project()
    {
        var idx = new ProjectIndex();
        void Pou(string decl) => SymbolResolve.AddFile(idx, $"<TcPlcObject><POU><Declaration><![CDATA[{decl}]]></Declaration></POU></TcPlcObject>");
        Pou("PROGRAM MAIN\nVAR\n nStatus : WORD;\n aMotor : ARRAY[1..3] OF Motor;\n pMotor : POINTER TO Motor;\n tDelay : TON;\n fbLib : LibChild;\nEND_VAR");
        Pou("FUNCTION_BLOCK MotorBase\nVAR\n bRun : BOOL;\nEND_VAR");
        Pou("FUNCTION_BLOCK Motor EXTENDS MotorBase\nVAR\n nSpeed : INT;\nEND_VAR");
        Pou("FUNCTION_BLOCK LibChild EXTENDS LibBase\nVAR\n nOwn : INT;\nEND_VAR");
        SymbolResolve.AddFile(idx, "<TcPlcObject><GVL Name=\"Globals\"><Declaration><![CDATA[VAR_GLOBAL\n bStart : BOOL;\nEND_VAR]]></Declaration></GVL></TcPlcObject>");
        return idx;
    }

    [Theory]
    [InlineData("MAIN.nStatus", true)]
    [InlineData("MAIN.nStatus.3", true)]
    [InlineData("main.aMotor[2].nSpeed", true)]
    [InlineData("MAIN.aMotor[2].bRun", true)]
    [InlineData("MAIN.pMotor^.nSpeed", true)]
    [InlineData("Globals.bStart", true)]
    [InlineData("MAIN.nTypo", false)]
    [InlineData("MAIN.aMotor[2].nTypo", false)]
    [InlineData("Motor.nSpeed", false)]
    [InlineData("bStart", false)]
    [InlineData("MAIN..nStatus", false)]
    [InlineData("MAIN.tDelay.ET", null)]
    [InlineData("MAIN.fbLib.nBase", null)]
    public void A_variable_is_checked_in_the_declarations(string path, bool? expected) => Assert.Equal(expected, SymbolResolve.Declared(Project(), path));

    [Theory]
    [InlineData("MAIN.fb.First", null)]
    [InlineData("MAIN.fb.Frist", "MAIN.fb.Frist")]
    [InlineData("MAIN.fb.Frist.x", "MAIN.fb.Frist")]
    [InlineData("Other.fb.First", null)]
    public void The_running_PLC_finds_a_typo_below_a_library_type(string path, string missing) =>
        Assert.Equal(missing, WatchLists.Missing(path, new[] { "MAIN", "MAIN.fb", "MAIN.fb.First" }.Contains));
}
