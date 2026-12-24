// The arguments for "codex exec" (TcAgent#10) and the errors of Claude Code in the chat (TcAgent#12)
using System.Collections;
using System.Text.Json;
using TcAgentBridge;
using Xunit;

namespace TcAgent.Tests;

public class ChatBackendsTests
{
    const string Config = "model = \"x\"\n\n[mcp_servers.tcagent]\ncommand = 'C:\\TcAgent.exe'\nargs = []\n";
    const string Approve = "-c mcp_servers.tcagent.default_tools_approval_mode=approve";
    const string Env = "-c mcp_servers.tcagent.env_vars=['TCAGENT_CLIENT','TCAGENT_VS_PID','TCAGENT_QUESTION_FILE']";

    [Fact]
    public void Codex_exec_gets_the_approval_and_the_environment() =>
        Assert.Equal($"exec --json {Approve} {Env} --skip-git-repo-check -", CodexArgs.ForChat("exec --skip-git-repo-check -", Config));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("# [mcp_servers.tcagent]\n[mcp_servers.other]\ncommand = 'x'\n")]
    [InlineData("[mcp_servers.tcagent.env]\nA = 'b'\n")]
    public void Without_TcAgent_in_the_Codex_configuration_only_the_events_are_asked_for(string? config) =>
        Assert.Equal("exec --json -", CodexArgs.ForChat("exec -", config));

    [Fact]
    public void Settings_of_the_user_win()
    {
        var own = "exec -c mcp_servers.tcagent.default_tools_approval_mode=prompt -";
        Assert.Equal($"exec --json {Env} -c mcp_servers.tcagent.default_tools_approval_mode=prompt -", CodexArgs.ForChat(own, Config));
    }

    [Theory]
    [InlineData("acp")]
    [InlineData("--exec")]
    [InlineData("")]
    public void Other_commands_stay(string args) => Assert.Equal(args, CodexArgs.ForChat(args, Config));

    [Fact]
    public void The_events_are_asked_for_once() => Assert.Equal("exec --json -", CodexArgs.ForChat("exec --json -", null));

    static CodexEvent? Codex(string line) => CodexEvent.Of((Dictionary<string, object>)Plain(JsonDocument.Parse(line).RootElement)!);

    [Fact]
    public void Codex_events_give_texts_and_tool_calls()       // the lines of codex-cli 0.180.0
    {
        Assert.Null(Codex("""{"type":"turn.started"}"""));
        var start = Codex("""{"type":"item.started","item":{"id":"item_0","type":"mcp_tool_call","server":"tcagent","tool":"tc_status","arguments":{"a":"x"},"result":null,"error":null,"status":"in_progress"}}""")!;
        Assert.Equal(("item_0", "tc_status", false, "x"), (start.Id, start.Tool, start.Ended, (string)start.Input["a"]));
        var end = Codex("""{"type":"item.completed","item":{"id":"item_0","type":"mcp_tool_call","server":"tcagent","tool":"tc_status","arguments":{"a":"x"},"result":{"content":[{"type":"text","text":"Run"}],"structured_content":null},"error":null,"status":"completed"}}""")!;
        Assert.Equal((true, true, "Run"), (end.Ended, end.Ok, end.Result));
        var bad = Codex("""{"type":"item.completed","item":{"id":"item_1","type":"mcp_tool_call","server":"tcagent","tool":"tc_build","arguments":{},"result":null,"error":{"message":"no IDE"},"status":"failed"}}""")!;
        Assert.Equal((false, "no IDE"), (bad.Ok, bad.Result));
        Assert.Equal("All good.", Codex("""{"type":"item.completed","item":{"id":"item_2","type":"agent_message","text":"All good."}}""")!.Text);
    }

    [Fact]
    public void The_turn_of_Codex_ends_with_its_event()
    {
        var ok = Codex("""{"type":"turn.completed","usage":{"input_tokens":20,"cached_input_tokens":8,"output_tokens":10}}""")!;
        Assert.True(ok.Done); Assert.Null(ok.Error);
        var failed = Codex("""{"type":"turn.failed","error":{"message":"usage limit"}}""")!;
        Assert.True(failed.Done); Assert.Equal("usage limit", failed.Error);
        var notice = Codex("""{"type":"error","message":"Reconnecting... 1/5"}""")!;
        Assert.False(notice.Done); Assert.Equal("Reconnecting... 1/5", notice.Error);
    }

    // what JavaScriptSerializer gives the chat: dictionaries, ArrayList, int, bool, string
    static object? Plain(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Object => e.EnumerateObject().ToDictionary(p => p.Name, p => Plain(p.Value)!),
        JsonValueKind.Array => new ArrayList(e.EnumerateArray().Select(Plain).ToArray()),
        JsonValueKind.String => e.GetString(),
        JsonValueKind.Number => e.GetInt32(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => null
    };
    static Dictionary<string, object> Event(string json) => (Dictionary<string, object>)Plain(JsonDocument.Parse(json).RootElement)!;

    [Fact]
    public void An_expired_login_is_an_error_with_sign_in()
    {
        var note = ClaudeError.OfAssistant(Event("""{"type":"assistant","error":"authentication_failed","message":{"model":"<synthetic>","content":[{"type":"text","text":"Failed to authenticate. API Error: 401"}]}}"""));
        Assert.True(note.SignIn);
        var err = ClaudeError.OfResult(Event("""{"type":"result","subtype":"success","is_error":true,"result":"Failed to authenticate. API Error: 401","api_error_status":401}"""), note);
        Assert.Equal("Failed to authenticate. API Error: 401", err.Text);
        Assert.True(err.SignIn);
    }

    [Fact]
    public void Other_errors_have_no_sign_in()
    {
        var note = ClaudeError.OfAssistant(Event("""{"type":"assistant","error":"rate_limit","message":{"model":"<synthetic>","content":[{"type":"text","text":"Limit reached"}]}}"""));
        Assert.False(note.SignIn);
        var max = ClaudeError.OfResult(Event("""{"type":"result","subtype":"error_max_turns","is_error":true}"""), null);
        Assert.Equal("error_max_turns", max.Text);
        Assert.False(max.SignIn);
    }

    [Fact]
    public void Answers_are_no_errors()
    {
        Assert.Null(ClaudeError.OfAssistant(Event("""{"type":"assistant","message":{"model":"claude","content":[{"type":"text","text":"Please run /login"}]}}""")));
        Assert.Null(ClaudeError.OfAssistant(Event("""{"type":"assistant","error":"max_output_tokens","message":{"model":"claude","content":[{"type":"text","text":"half an answer"}]}}""")));
        Assert.Null(ClaudeError.OfResult(Event("""{"type":"result","is_error":false,"result":"done"}"""), null));
    }
}
