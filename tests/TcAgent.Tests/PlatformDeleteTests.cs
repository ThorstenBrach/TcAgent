// Delete of several platforms at once in the Knowledge window (TcAgent-internal#59)
using TcAgentBridge;
using Xunit;

namespace TcAgent.Tests;

public class PlatformDeleteTests
{
    static KeyValuePair<string, string> P(string name, string file) => new(name, file);

    [Fact]
    public void Own_platforms_are_deleted_connected_ones_detached_with_one_question()
    {
        var p = PlatformDelete.Plan(new[] { P("fw-a", @"C:\know\platforms\fw-a\platform.md"), P("fw-b", @"C:\know\platforms\fw-b\platform.md"),
                                            P("fw-c", @"D:\repo\FWC\platform.md"), P("built-in", null!) }, new[] { @"D:\Repo\fwc\", @"D:\other" });
        Assert.Equal(new[] { P("fw-a", @"C:\know\platforms\fw-a"), P("fw-b", @"C:\know\platforms\fw-b") }, p.Delete);
        Assert.Equal("fw-c", Assert.Single(p.Detach).Key);
        Assert.Equal(new[] { @"D:\other" }, p.Rest);
        var q = p.Question();
        Assert.Contains("Delete these 2 platforms", q);
        Assert.Contains("Detach the platform too?", q);
        Assert.Contains("Not changed, no folder of their own: built-in", q);
    }

    [Fact]
    public void A_folder_with_a_similar_name_is_not_connected()
    {
        var p = PlatformDelete.Plan(new[] { P("x", @"D:\repo-two\platform.md") }, new[] { @"D:\repo" });
        Assert.Single(p.Delete);
        Assert.Equal(new[] { @"D:\repo" }, p.Rest);
        Assert.StartsWith("Delete the platform with everything in its folder?", p.Question());
    }

    [Fact]
    public void Without_a_folder_there_is_nothing_to_do() =>
        Assert.False(PlatformDelete.Plan(new[] { P("x", null!) }, new string[0]).Any);
}
