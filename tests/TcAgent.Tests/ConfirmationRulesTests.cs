// What decides about a confirmation cannot be changed by the arguments of a call (TcAgent-internal#708).
//
// SPDX-License-Identifier: MIT
using System.Text.Json.Nodes;
using Xunit;

namespace TcAgent.Tests;

public class ConfirmationRulesTests
{
    static JsonObject Schema(params string[] names)
    {
        var p = new JsonObject();
        foreach (var n in names) p[n] = new JsonObject { ["type"] = "string" };
        return new JsonObject { ["type"] = "object", ["properties"] = p };
    }

    [Theory]
    [InlineData("dryRun")]
    [InlineData("dryrun")]
    [InlineData("DryRun")]
    [InlineData("action")]
    [InlineData("Action")]
    public void A_changing_tool_does_not_take_a_deciding_parameter_it_does_not_have(string name)
    {
        var args = new JsonObject { ["netId"] = "local", [name] = "true" };
        foreach (var cls in new[] { ToolClass.RuntimeWrite, ToolClass.ProjectWrite })
            Assert.StartsWith("NOT executed", ToolArgs.DecidingRefusal("tc_activate", Schema("netId", "restart"), args, cls));
        Assert.Null(ToolArgs.DecidingRefusal("tc_tree", Schema("path"), args, ToolClass.Read));
    }

    [Fact]
    public void Its_own_parameters_are_fine()
    {
        Assert.Null(ToolArgs.DecidingRefusal("tc_backup", Schema("action", "dryRun"), new JsonObject { ["action"] = "restore", ["dryRun"] = true }, ToolClass.RuntimeWrite));
        Assert.Null(ToolArgs.DecidingRefusal("tc_activate", Schema("netId"), new JsonObject { ["note"] = "x" }, ToolClass.RuntimeWrite));
        Assert.NotNull(ToolArgs.DecidingRefusal("tc_backup", Schema("action", "dryRun"), new JsonObject { ["action"] = "restore", ["DryRun"] = true }, ToolClass.RuntimeWrite));
    }

    [Fact]
    public void The_action_is_compared_the_same_way_everywhere()
    {
        var a = new JsonObject { ["action"] = " List " };
        ToolArgs.NormalizeAction("tc_test_run", a);
        Assert.Equal("list", (string)a["action"]);
        var plugin = new JsonObject { ["action"] = " List " };
        ToolArgs.NormalizeAction("x_demo", plugin);
        Assert.Equal(" List ", (string)plugin["action"]);
        ToolArgs.NormalizeAction("tc_task", new JsonObject());
        ToolArgs.NormalizeAction("tc_task", null);
    }

    [Theory]
    [InlineData("{}", ToolClass.Read)]
    [InlineData("{\"generate\":false}", ToolClass.Read)]
    [InlineData("{\"autostart\":true,\"dryRun\":true}", ToolClass.Read)]
    [InlineData("{\"autostart\":true}", ToolClass.RuntimeWrite)]
    [InlineData("{\"autostart\":false}", ToolClass.RuntimeWrite)]
    [InlineData("{\"generate\":\" True \"}", ToolClass.RuntimeWrite)]
    public void The_boot_project_is_a_runtime_action(string args, ToolClass expected) =>
        Assert.Equal(expected, Policy.ClassOf("tc_boot_project", JsonNode.Parse(args)!.AsObject()));

    [Theory]
    [InlineData("<TreeItem><IECProjectDef><OnlineSettings><Commands><LoginCmd>true</LoginCmd></Commands></OnlineSettings></IECProjectDef></TreeItem>", false)]
    [InlineData("<TreeItem><IECProjectDef><onlinesettings><commands><StartCmd> 1 </StartCmd></commands></onlinesettings></IECProjectDef></TreeItem>", false)]
    [InlineData("<TreeItem><IECProjectDef><OnlineSettings><Commands><StopCmd><![CDATA[true]]></StopCmd></Commands></OnlineSettings></IECProjectDef></TreeItem>", false)]
    [InlineData("<TreeItem xmlns:a='x'><a:RoutePrj><a:AddRoute><RemoteName>x</RemoteName></a:AddRoute></a:RoutePrj></TreeItem>", false)]
    [InlineData("<TreeItem><RoutePrj><AddProjectRoute/></RoutePrj></TreeItem>", false)]
    [InlineData("<!DOCTYPE a [<!ENTITY b 'true'>]><TreeItem/>", false)]
    [InlineData("<TreeItem>", false)]
    [InlineData("<TreeItem><IECProjectDef><OnlineSettings><Commands><LoginCmd>false</LoginCmd><StopCmd/></Commands></OnlineSettings></IECProjectDef></TreeItem>", true)]
    [InlineData("<TreeItem><ItemName>AddRoute true</ItemName><Commands><X>true</X></Commands></TreeItem>", true)]
    [InlineData("\uFEFF<?xml version=\"1.0\" encoding=\"utf-16\"?><TreeItem><TaskDef><CycleTime>100000</CycleTime></TaskDef></TreeItem>", true)]
    public void Xml_for_the_project_only(string xml, bool ok) => Assert.Equal(ok, Guards.XmlRefusal(xml) == null);

    [Fact]
    public void The_question_shows_everything_that_decides()
    {
        var a = new Dictionary<string, string> { ["action"] = "feed_edit", ["name"] = "Main", ["source"] = "https://example.com/feed", ["newName"] = "Other" };
        Assert.Equal("feed_edit Main, from https://example.com/feed, new name Other", ConfirmForm.Packages(k => a.GetValueOrDefault(k)));
        Assert.Equal("a[U+202E]b\n\nc ... d", ConfirmForm.Visible("a\u202Eb\r\n\r\n \r\n\r\nc" + new string(' ', 200) + "d"));
        Assert.Equal("Login: TIPC^Größe\nYes?", ConfirmForm.Visible("Login: TIPC^Größe\nYes?"));
    }

    [Fact]
    public void Deep_nesting_is_an_error_not_a_crash()
    {
        foreach (var text in new[] { new string('(', 5000) + "a" + new string(')', 5000), string.Concat(Enumerable.Repeat("NOT ", 5000)) + "a", string.Concat(Enumerable.Repeat("NOT (", 3000)) + "a" + new string(')', 3000) })
            Assert.Throws<ArgumentException>(() => StLogic.Parse(text));
        Assert.NotNull(StLogic.Parse(new string('(', 50) + "a AND b" + new string(')', 50)));
    }

    [Fact]
    public void Content_from_outside_has_an_upper_limit()
    {
        using var ms = new MemoryStream();
        var s = new LimitedWriteStream(ms, 10, "x");
        s.Write(new byte[10], 0, 10);
        Assert.Throws<IOException>(() => s.Write(new byte[1], 0, 1));
        Assert.Equal(10, ms.Length);
    }

    [Theory]
    [InlineData("/stickers.pdf")]
    [InlineData("/stickers.xlsx")]
    [InlineData("/api/state")]
    public void Another_page_gets_nothing(string path)
    {
        Assert.NotNull(DiagRequests.ForeignPageRefusal(path, "cross-site"));
        Assert.Null(DiagRequests.ForeignPageRefusal(path, "same-origin"));
    }
}
