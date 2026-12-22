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
        Assert.Equal($"exec {Approve} {Env} --skip-git-repo-check -", CodexArgs.ForChat("exec --skip-git-repo-check -", Config));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("# [mcp_servers.tcagent]\n[mcp_servers.other]\ncommand = 'x'\n")]
    [InlineData("[mcp_servers.tcagent.env]\nA = 'b'\n")]
    public void Without_TcAgent_in_the_Codex_configuration_nothing_is_added(string? config) =>
        Assert.Equal("exec -", CodexArgs.ForChat("exec -", config));

    [Fact]
    public void Settings_of_the_user_win()
    {
        var own = "exec -c mcp_servers.tcagent.default_tools_approval_mode=prompt -";
        Assert.Equal($"exec {Env} -c mcp_servers.tcagent.default_tools_approval_mode=prompt -", CodexArgs.ForChat(own, Config));
    }

    [Theory]
    [InlineData("acp")]
    [InlineData("--exec")]
    [InlineData("")]
    public void Other_commands_stay(string args) => Assert.Equal(args, CodexArgs.ForChat(args, Config));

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
