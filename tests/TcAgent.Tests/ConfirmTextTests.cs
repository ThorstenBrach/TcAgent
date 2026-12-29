using Xunit;

namespace TcAgent.Tests;

// the first line of a confirmation (TcAgent-internal#703): the path is shown as "PLC > Project", so no "PLC" in front of it
public class ConfirmTextTests
{
    [Fact]
    public void The_command_stands_before_the_path()
    {
        var text = ConfirmForm.PlcOnline("TIPC^Plant", new[] { "login", "start" }, " on target system 192.0.2.10.1.1");
        Assert.Equal("Login, start: TIPC^Plant on target system 192.0.2.10.1.1.", text);
        var (at, length) = Assert.Single(TreePaths.Find(text));
        Assert.Equal("TIPC^Plant", text.Substring(at, length));
    }

    [Fact]
    public void Without_a_path_or_a_target() => Assert.Equal("Logout.", ConfirmForm.PlcOnline(null, new[] { "logout" }, ""));
}
