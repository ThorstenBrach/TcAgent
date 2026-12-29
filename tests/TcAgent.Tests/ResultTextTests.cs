using System.Linq;
using TcAgentBridge;
using Xunit;
using Kind = TcAgentBridge.ResultText.Kind;

namespace TcAgent.Tests;

// the result of a tool call taken apart for its details (TcAgent-internal#699)
public class ResultTextTests
{
    static string Show(string tool, string text) => string.Join("|", ResultText.Split(tool, text).Select(p => p.Kind + (p.St ? "*" : "")));

    [Fact]
    public void Editor_context_has_labels_a_path_and_code()
    {
        var p = ResultText.Split("tc_editor_context", "Active window: Conveyor\nActive document: D:\\Work\\Conveyor.TcPOU\nSelected text:\nIF run\nTHEN\n  x := 1;\nEND_IF\nCurrent line: x := 1;\nTree path(s):\n  TIPC^Plant^Plant Project^POUs^Conveyor\n");
        Assert.Equal(new[] { Kind.Fact, Kind.Fact, Kind.Head, Kind.Code, Kind.Fact, Kind.Head, Kind.Path }, p.Select(x => x.Kind));
        Assert.Equal(("Active document", "D:\\Work\\Conveyor.TcPOU"), (p[1].Key, p[1].Text));
        Assert.True(p[3].St);
        Assert.Equal("IF run\nTHEN\n  x := 1;\nEND_IF", p[3].Text);
        Assert.Equal("TIPC^Plant^Plant Project^POUs^Conveyor", p[6].Path);
    }

    [Fact]
    public void Code_of_an_object_stays_code_with_its_blank_lines()
    {
        var p = ResultText.Split("tc_plc_read", "# Conveyor  [sub=604]\n## Declaration\nFUNCTION_BLOCK Conveyor\nVAR\n\n  Error: BOOL;\nEND_VAR\n## Implementation\nRun: ;\n\n### Start  [sub=609]  TIPC^Plant^Plant Project^POUs^Conveyor^Start\nMETHOD Start\n");
        Assert.Equal("Head|Head|Code*|Head|Code*|Head|Code*", string.Join("|", p.Select(x => x.Kind + (x.St ? "*" : ""))));
        Assert.Equal("FUNCTION_BLOCK Conveyor\nVAR\n\n  Error: BOOL;\nEND_VAR", p[2].Text);
        Assert.Equal(("Start", "sub=609", "TIPC^Plant^Plant Project^POUs^Conveyor^Start"), (p[5].Key, p[5].Note, p[5].Path));
    }

    [Fact]
    public void A_tree_has_names_and_depth()
    {
        var p = ResultText.Split("tc_tree", "TIPC  [type=1 sub=0]  TIPC\n  Plant  [type=56 sub=0]  TIPC^Plant\n    POUs  [type=601 sub=0]  TIPC^Plant^POUs");
        Assert.Equal(("Plant", "TIPC^Plant", 1), (p[1].Key, p[1].Path, p[1].Indent));
        Assert.Equal(("POUs", 2), (p[2].Key, p[2].Indent));
    }

    [Fact]
    public void A_hit_has_path_place_and_line()
    {
        var p = Assert.Single(ResultText.Split("tc_plc_search", "  TIPC^Plant^Plant Project^POUs^MAIN  [impl line 3]  conveyor(Enable := TRUE);"));
        Assert.Equal(("TIPC^Plant^Plant Project^POUs^MAIN", "impl line 3", "conveyor(Enable := TRUE);"), (p.Path, p.Note, p.Text));
    }

    [Theory]
    [InlineData("Bash", "Name: x\nState: ok", "Code")]
    [InlineData("tc_errors", "Compiler/project: 2 entries\n  ERROR  Conveyor  C0032\n  WARN   Conveyor  C0373", "Fact|Code")]
    [InlineData("tc_build", "Built without errors.", "Text")]
    [InlineData("tc_plc_write", "Written: Conveyor\nimplementation: 12 lines", "Fact|Text")]
    [InlineData("tc_x", "Written to TIPC^Plant^POUs^A and TIPC^Plant^POUs^B", "Text")]
    [InlineData("tc_x", "count : DINT := 3;\nError: x;\nend : BOOL;", "Code")]
    [InlineData("tc_x", "", "")]
    public void The_kinds_of_the_lines(string tool, string text, string kinds) => Assert.Equal(kinds, Show(tool, text));

    [Fact]
    public void Json_in_one_line_is_indented()
        => Assert.Equal("{\n  \"a\": \"x,{\\\"\",\n  \"b\": [\n    1,\n    2\n  ],\n  \"c\": {}\n}", ResultText.Split("tc_x", "{\"a\":\"x,{\\\"\",\"b\":[1,2],\"c\":{}}")[0].Text);

    [Fact]
    public void Nothing_of_a_result_is_lost()
    {
        const string text = "Mode: write\nfoo bar\n  a  b  c\n\n# Title\nNote: see TIPC^Plant^POUs^A now\n12:30 start\n- TIPC^Plant^POUs^B  [line 3]  x := 1;";
        var all = string.Concat(ResultText.Split("tc_x", text).Select(p => p.Key + p.Text + p.Path + p.Note));
        foreach (var word in text.Split(' ', '\n').Select(w => w.Trim('[', ']', '#', '-', ':')).Where(w => w.Length > 0)) Assert.Contains(word, all);
    }

    [Fact]
    public void A_long_file_path_is_cut_in_the_middle()
    {
        Assert.Equal(@"D:\Work\a.st", ResultText.ShortFile(@"D:\Work\a.st"));
        var s = ResultText.ShortFile(@"D:\Work\Customers\Plant\V2.0\Source\PlantLibrary\Library\POUs\Transport\Conveyor.TcPOU");
        Assert.StartsWith(@"D:\Work\…\", s);
        Assert.EndsWith(@"\Transport\Conveyor.TcPOU", s);
        Assert.True(s.Length <= 60);
    }
}
