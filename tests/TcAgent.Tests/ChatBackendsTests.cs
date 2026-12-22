// The arguments for "codex exec" (TcAgent#10)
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
}
