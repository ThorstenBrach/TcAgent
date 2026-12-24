// The boot project autostart that went off with an activation (TcAgent-internal#638).
using Xunit;

namespace TcAgent.Tests;

public class BootAutostartTests
{
    [Fact]
    public void AutostartThatWentOffIsReported()
    {
        var before = new Dictionary<string, bool?> { ["A"] = true, ["B"] = false, ["C"] = null, ["D"] = true };
        var after = new Dictionary<string, bool?> { ["A"] = false, ["B"] = false, ["C"] = false, ["D"] = true };
        var t = ToolReports.AutostartLost("1.2.3.4.1.1", before, after);
        Assert.Contains("autostart of A was on", t);
        Assert.Null(ToolReports.AutostartLost("1.2.3.4.1.1", after, after));
    }
}
