// Tests for the prompt library as MCP prompts (Prompts.cs, #44): prompts/list from the same store, the values of the chat
// card as arguments, prompts/get fills them in.
//
// SPDX-License-Identifier: MIT
using System.Text.Json.Nodes;
using Xunit;

namespace TcAgent.Tests;

[Collection("knowledge-layers")]
public sealed class McpPromptsTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "tcagent-mcpp-" + Guid.NewGuid().ToString("N"));
    string Sln => Path.Combine(dir, "MachineX");
    readonly string oldCompany = Environment.GetEnvironmentVariable("TCAGENT_COMPANY");
    readonly string oldTeam = Environment.GetEnvironmentVariable("TCAGENT_TEAM");

    public McpPromptsTests()
    {
        Directory.CreateDirectory(Sln);
        Environment.SetEnvironmentVariable("TCAGENT_COMPANY", Path.Combine(dir, "company"));
        Environment.SetEnvironmentVariable("TCAGENT_TEAM", null);
        KnowledgeLayers.UserRootOverride = Path.Combine(dir, "user");
        KnowledgeLayers.BuiltInRootOverride = Path.Combine(dir, "builtin");
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("TCAGENT_COMPANY", oldCompany);
        Environment.SetEnvironmentVariable("TCAGENT_TEAM", oldTeam);
        KnowledgeLayers.UserRootOverride = null;
        KnowledgeLayers.BuiltInRootOverride = null;
        try { Directory.Delete(dir, true); } catch { }
    }

    void Write(string rel, string text)
    {
        var f = Path.Combine(dir, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(f)!);
        File.WriteAllText(f, text);
    }

    Prompts.Item Item(string name) => Prompts.Active(Sln, Array.Empty<string>()).Single(p => p.Name == name);

    static string Text(JsonObject get) => get["messages"]![0]!["content"]!["text"]!.ToString();

    [Fact]
    public void ListComesFromTheLibraryWithArguments()
    {
        Write(@"builtin\prompts\activate-safely.md", "---\ndescription: Bring a change onto a target\n---\nTarget: {input:What should go onto which target?}. Mode {input:Mode|local|test PLC}.\n");
        Write(@"user\prompts\test-fb.md", "---\ndescription: Tests for this block\n---\nWrite tests for {object}.\n");
        var list = Prompts.McpList(Prompts.Active(Sln, Array.Empty<string>()));
        Assert.Equal(2, list.Count);
        var a = list.Single(x => x!["name"]!.ToString() == "activate-safely")!;
        Assert.Equal("Bring a change onto a target", a["description"]!.ToString());
        var args = a["arguments"]!.AsArray();
        Assert.Equal(new[] { "what_should_go_onto_which_target", "mode" }, args.Select(x => x!["name"]!.ToString()));
        Assert.True(args[0]!["required"]!.GetValue<bool>() == false);
        Assert.Contains("one of: local, test PLC", args[1]!["description"]!.ToString());
        Assert.Contains("default: local", args[1]!["description"]!.ToString());
        var t = list.Single(x => x!["name"]!.ToString() == "test-fb")!["arguments"]!.AsArray();
        Assert.Equal("object", Assert.Single(t)!["name"]!.ToString());
    }

    [Fact]
    public void GetFillsInValuesDefaultsAndEditorHints()
    {
        Write(@"user\prompts\p.md", "---\ndescription: d\n---\nTarget {input:Target|local|test PLC}, cases {input:Which cases?}, for {object} in {solution}.\n");
        var item = Item("p");
        var get = Prompts.McpGet(item, new JsonObject { ["which_cases"] = "error path", ["object"] = "MAIN" });
        Assert.Equal("Target local, cases error path, for MAIN in the connected solution.", Text(get));
        Assert.Equal("user", get["messages"]![0]!["role"]!.ToString());
        // nothing given: the default, a hint to ask, the editor fallback
        Assert.Equal("Target local, cases (Which cases? - ask the user), for the object open in the editor (tc_editor_context) in the connected solution.",
                     Text(Prompts.McpGet(item, null)));
    }

    [Fact]
    public void RequiredArgumentWithoutDefaultIsAnError()
    {
        Write(@"user\prompts\r.md", "---\ndescription: d\nparams:\n  - name: target\n    ask: Which object?\n    required: true\n  - name: depth\n    default: 2\n---\nLook at {target} with depth {depth}.\n");
        var item = Item("r");
        var args = Prompts.Arguments(item);
        Assert.Equal(new[] { ("target", true), ("depth", false) }, args.Select(a => (a.Arg, a.Required)));
        var ex = Assert.Throws<ArgumentException>(() => Prompts.McpGet(item, new JsonObject()));
        Assert.Contains("target", ex.Message);
        Assert.Equal("Look at FB_Axis with depth 2.", Text(Prompts.McpGet(item, new JsonObject { ["target"] = "FB_Axis" })));
    }

    [Fact]
    public void DefaultCanBeAnEditorValue()
    {
        Write(@"user\prompts\o.md", "---\ndescription: d\nparams:\n  - name: target\n    default: {object}\n---\nExplain {target}.\n");
        var item = Item("o");
        Assert.Contains(Prompts.Arguments(item), a => a.Editor == "object");
        Assert.Equal("Explain the object open in the editor (tc_editor_context).", Text(Prompts.McpGet(item, null)));
        Assert.Equal("Explain MAIN.", Text(Prompts.McpGet(item, new JsonObject { ["object"] = "MAIN" })));
        Assert.Equal("Explain FB_X.", Text(Prompts.McpGet(item, new JsonObject { ["target"] = "FB_X" })));
    }

    [Theory]
    [InlineData("What should go onto which target?", "what_should_go_onto_which_target")]
    [InlineData("Timeout", "timeout")]
    [InlineData("???", "value")]
    public void ArgumentNames(string name, string arg) => Assert.Equal(arg, Prompts.ArgName(name));
}
