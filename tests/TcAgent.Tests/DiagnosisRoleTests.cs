// Tests for the diagnosis role of the web Advisor (DiagnosisRole.cs, ADR 0024, TcAgent-internal#647): only an allow list of
// reading tools is listed and runs, everything else is refused - also a tool of class Read that changes the IDE or writes
// files, a plugin tool, and a changing action of an allowed tool. The hooks in the server are checked in the source.
//
// SPDX-License-Identifier: MIT
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Xunit;

namespace TcAgent.Tests;

[Collection("diagnosis role")]      // one variable of the process
public sealed class DiagnosisRoleTests
{
    static string SrcDir()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "src", "ToolRegistry.cs"))) return Path.Combine(d.FullName, "src");
        throw new Exception("src folder not found");
    }

    static JsonObject A(string json) => JsonNode.Parse(json)!.AsObject();

    [Fact]
    public void EveryAllowedToolIsRegisteredAndReads()
    {
        var registered = Directory.GetFiles(SrcDir(), "*.cs")
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), @"^\s*Add\(""((?:tc|ads)_\w+)""", RegexOptions.Multiline).Select(m => m.Groups[1].Value))
            .ToHashSet();
        foreach (var t in DiagnosisRole.Tools)
        {
            Assert.True(registered.Contains(t), t + " is not a registered tool");
            Assert.True(Policy.HasExplicitClass(t), t + " has no explicit class");
            foreach (var action in DiagnosisRole.ActionsOf(t) ?? new string[] { null })
                Assert.Equal(ToolClass.Read, Policy.ClassOf(t, action == null ? null : new JsonObject { ["action"] = action }));
        }
    }

    [Theory]
    [InlineData("ads_write")]
    [InlineData("tc_activate")]
    [InlineData("tc_plc_online")]
    [InlineData("tc_plc_write")]
    [InlineData("tc_runtime_mode")]
    [InlineData("tc_test_run")]
    [InlineData("tc_backup")]
    [InlineData("tc_delete")]
    // class Read, but they change the IDE, compile or write files
    [InlineData("tc_build")]
    [InlineData("tc_check")]
    [InlineData("tc_open")]
    [InlineData("tc_attach")]
    [InlineData("tc_editor_open")]
    [InlineData("tc_export")]
    [InlineData("tc_archive")]
    [InlineData("tc_feedback")]
    [InlineData("tc_ask_user")]
    [InlineData("tc_docs")]
    [InlineData("tc_workflow")]
    // a plugin tool and an unknown name
    [InlineData("x_someplugin_write")]
    [InlineData("unknown_tool")]
    public void RefusesEveryToolOutsideTheList(string tool)
    {
        Assert.False(DiagnosisRole.Lists(tool));
        Assert.NotNull(DiagnosisRole.Refusal(tool, new JsonObject(), ToolClass.Read));
    }

    [Theory]
    [InlineData("""{"action":"record","finding":"x","evidence":"y","order":"z"}""")]
    [InlineData("""{"action":"start"}""")]
    [InlineData("""{"action":"rate","id":"AD-1","rating":"right"}""")]
    [InlineData("""{"action":"watch_add","symbol":"MAIN.x"}""")]
    [InlineData("""{"action":"watch_remove","symbol":"MAIN.x"}""")]
    [InlineData("""{"action":"done","id":"AD-1"}""")]
    [InlineData("""{}""")]
    public void AdvisorOnlyReadingActions(string args) =>
        Assert.NotNull(DiagnosisRole.Refusal("tc_advisor", A(args), ToolClass.Read));

    [Theory]
    [InlineData("list")]
    [InlineData("watch_check")]
    [InlineData("WATCH_LIST")]
    [InlineData("stats")]
    public void AdvisorReadingActionsRun(string action) =>
        Assert.Null(DiagnosisRole.Refusal("tc_advisor", new JsonObject { ["action"] = action }, ToolClass.Read));

    [Theory]
    [InlineData("search", true)]
    [InlineData("add", false)]
    [InlineData("remove", false)]
    public void LessonsAreOnlySearched(string action, bool runs)
    {
        var args = new JsonObject { ["action"] = action };
        Assert.Equal(runs, DiagnosisRole.Refusal("tc_lessons", args, Policy.ClassOf("tc_lessons", args)) == null);
    }

    [Fact]
    public void AllowedToolRunsOnlyAsRead()
    {
        Assert.Null(DiagnosisRole.Refusal("ads_read", A("""{"symbol":"MAIN.nCount"}"""), ToolClass.Read));
        Assert.NotNull(DiagnosisRole.Refusal("ads_read", A("""{"symbol":"MAIN.nCount"}"""), ToolClass.RuntimeWrite));
    }

    [Theory]
    [InlineData("diagnosis", true)]
    [InlineData(" Diagnosis ", true)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("engineer", false)]
    public void RoleName(string value, bool active) => Assert.Equal(active, DiagnosisRole.Is(value));

    [Fact]
    public void ServerListsAndCallsThroughTheRole()
    {
        var reg = File.ReadAllText(Path.Combine(SrcDir(), "ToolRegistry.cs"));
        // tools/list: the allow list only (no plugins)
        Assert.Matches(@"if \(DiagnosisRole\.Active\) shown = shown\.Where\(t => DiagnosisRole\.Lists\(t\.Name\)\);", reg);
        // tools/call: the refusal is the first thing Call does
        var call = reg[reg.IndexOf("public JsonObject Call(string name, JsonObject args)", StringComparison.Ordinal)..];
        call = call[..call.IndexOf("Modules.Refusal", StringComparison.Ordinal)];
        Assert.Contains("DiagnosisRole.Refusal(name, args, Policy.ClassOf(name, args), DiagnosisRole.Target)", call);
        var program = File.ReadAllText(Path.Combine(SrcDir(), "Program.cs"));
        Assert.Contains("DiagnosisRole.Active ? new JsonObject { [\"prompts\"] = new JsonArray() }", program);
    }

    [Theory]
    [InlineData("{}", "local", true)]
    [InlineData("""{"netId":"127.0.0.1.1.1"}""", "local", true)]
    [InlineData("""{"netId":"5.1.2.3.1.1"}""", "local", false)]
    [InlineData("""{"netId":"5.1.2.3.1.1"}""", "5.1.2.3.1.1", true)]
    [InlineData("""{"netId":"local"}""", "5.1.2.3.1.1", false)]
    [InlineData("""{"netId":"5.1.2.3.1.1"}""", null, true)]
    public void OnlyTheTargetOfTheMachine(string args, string target, bool ok) =>
        Assert.Equal(ok, DiagnosisRole.Refusal("ads_read", A(args), ToolClass.Read, target) == null);

    [Theory]
    [InlineData("Tc2_Standard", false)]
    [InlineData("3.4.5.0", false)]
    [InlineData(@"\\host\share\x", true)]
    [InlineData("../x", true)]
    [InlineData("C:x", true)]
    public void ALibraryIsNoPath(string name, bool bad) => Assert.Equal(bad, LibApi.BadName(name));

    [Fact]
    public void WebAdvisorNeverWritesOverAds()
    {
        // the server's own endpoints only read: no write call of the ADS client anywhere in its files
        foreach (var f in new[] { "DiagServer.cs", "DiagRequests.cs", "DiagPages.cs", "DiagnosisRole.cs" })
        {
            var code = File.ReadAllText(Path.Combine(SrcDir(), f));
            foreach (var bad in new[] { "WriteValue", "WriteControl", "ReadWrite", "WriteAny", "WriteSymbol", "TryWrite", "InvokeRpcMethod", "ToolRegistry(" })
                Assert.False(code.Contains(bad, StringComparison.Ordinal), $"{f} contains {bad}");
            // a write of an ADS client (ads.Write..., c.Write...); the HTTP response stream writes are not ADS
            Assert.DoesNotMatch(@"\b(ads|c|client)\.Write\w*\(", code);
        }
    }

    [Fact]
    public void ChatServerStartsInTheRoleAndReadOnly()
    {
        var code = File.ReadAllText(Path.Combine(SrcDir(), "DiagServer.cs"));
        Assert.Contains("[\"TCAGENT_ROLE\"] = DiagnosisRole.Name", code);
        Assert.Contains("[DiagnosisRole.TargetEnvName] = target", code);
        Assert.Contains("[\"TCAGENT_MODE\"] = \"ask\"", code);
        Assert.Contains("[\"TCAGENT_ADVISOR\"] = \"web\"", code);
        // localhost only: no other prefix
        Assert.Single(Regex.Matches(code, @"Prefixes\.Add\("));
        Assert.Contains("listener.Prefixes.Add($\"http://localhost:{port}/\");", code);
    }
}
