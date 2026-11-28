// Tests for the write classes of the tools (PolicyClasses.cs): every built-in tool has an explicit class, and the class of a
// concrete call (read-only actions, dryRun, default actions) - ADR 0023, GAP-001/GAP-002.
//
// SPDX-License-Identifier: MIT
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Xunit;

namespace TcAgent.Tests;

public sealed class PolicyClassesTests
{
    static string SrcDir()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "src", "ToolRegistry.cs"))) return Path.Combine(d.FullName, "src");
        throw new Exception("src folder not found");
    }

    [Fact]
    public void EveryToolOfAModuleHasAnExplicitClass()
    {
        var missing = Modules.KnownTools.Where(t => !Policy.HasExplicitClass(t)).OrderBy(t => t).ToList();
        Assert.True(missing.Count == 0, "no write class in Policy.Classes (src/PolicyClasses.cs): " + string.Join(", ", missing));
    }

    [Fact]
    public void EveryRegisteredToolHasAnExplicitClass()
    {
        var registered = Directory.GetFiles(SrcDir(), "*.cs")
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), @"^\s*Add\(""((?:tc|ads)_\w+)""", RegexOptions.Multiline).Select(m => m.Groups[1].Value))
            .ToHashSet();
        Assert.True(registered.Count > 90, "tools found: " + registered.Count);
        var missing = registered.Where(t => !Policy.HasExplicitClass(t)).OrderBy(t => t).ToList();
        Assert.True(missing.Count == 0, "no write class in Policy.Classes (src/PolicyClasses.cs): " + string.Join(", ", missing));
    }

    [Theory]
    // tc_skills: add and mirror write files, list/show read, a dry run only shows
    [InlineData("tc_skills", """{"action":"add","name":"x"}""", ToolClass.ProjectWrite)]
    [InlineData("tc_skills", """{"action":"mirror"}""", ToolClass.ProjectWrite)]
    [InlineData("tc_skills", """{"action":"list"}""", ToolClass.Read)]
    [InlineData("tc_skills", """{"action":"show","name":"plc-debugging"}""", ToolClass.Read)]
    [InlineData("tc_skills", """{"action":"add","dryRun":true}""", ToolClass.Read)]
    // read-only tools
    [InlineData("tc_plc_read", "{}", ToolClass.Read)]
    [InlineData("ads_read", """{"symbol":"MAIN.x"}""", ToolClass.Read)]
    [InlineData("tc_docs", """{"action":"read"}""", ToolClass.Read)]
    [InlineData("tc_status", "{}", ToolClass.Read)]
    [InlineData("tc_dialogs", """{"action":"close"}""", ToolClass.Read)]
    // project writes and their read actions
    [InlineData("tc_plc_write", """{"path":"a"}""", ToolClass.ProjectWrite)]
    [InlineData("tc_save", "{}", ToolClass.ProjectWrite)]
    [InlineData("tc_task", """{"action":"list"}""", ToolClass.Read)]
    [InlineData("tc_task", """{"action":"add"}""", ToolClass.ProjectWrite)]
    [InlineData("tc_scope", """{"action":"list"}""", ToolClass.Read)]
    [InlineData("tc_scope", """{"action":"add_chart"}""", ToolClass.ProjectWrite)]
    [InlineData("tc_scope", """{"action":"remove_config"}""", ToolClass.ProjectWrite)]
    [InlineData("tc_scope", """{"action":"remove_project","deleteFiles":true}""", ToolClass.ProjectWrite)]
    [InlineData("tc_scope", """{"action":"remove_project","dryRun":true}""", ToolClass.Read)]
    [InlineData("tc_scope", """{"action":"remove_config","dryRun":true}""", ToolClass.Read)]
    [InlineData("tc_hmi", """{"action":"info"}""", ToolClass.Read)]
    [InlineData("tc_hmi", """{"action":"new","name":"Hmi","dryRun":true}""", ToolClass.Read)]
    [InlineData("tc_hmi", """{"action":"new","name":"Hmi"}""", ToolClass.ProjectWrite)]
    [InlineData("tc_lessons", "{}", ToolClass.Read)]
    [InlineData("tc_lessons", """{"action":"add"}""", ToolClass.ProjectWrite)]
    [InlineData("tc_refactor", "{}", ToolClass.Read)]
    [InlineData("tc_risk_rules", """{"action":"show"}""", ToolClass.Read)]
    [InlineData("tc_risk_rules", """{"action":"add"}""", ToolClass.ProjectWrite)]
    [InlineData("tc_library_lock", "{}", ToolClass.Read)]
    [InlineData("tc_library_lock", """{"action":"write"}""", ToolClass.ProjectWrite)]
    [InlineData("tc_sfc", """{"action":"comments"}""", ToolClass.Read)]
    [InlineData("tc_sfc", """{"action":"comments","comments":"x"}""", ToolClass.ProjectWrite)]
    [InlineData("tc_plaintext", """{"action":"export"}""", ToolClass.Read)]
    [InlineData("tc_plaintext", """{"action":"import","dryRun":true}""", ToolClass.Read)]
    [InlineData("tc_plaintext", """{"action":"import"}""", ToolClass.ProjectWrite)]
    [InlineData("tc_static_analysis", "{}", ToolClass.Read)]
    [InlineData("tc_static_analysis", """{"settingsFile":"a.csa"}""", ToolClass.ProjectWrite)]
    // runtime writes
    [InlineData("tc_activate", "{}", ToolClass.RuntimeWrite)]
    [InlineData("ads_write", """{"symbol":"MAIN.x","value":"1"}""", ToolClass.RuntimeWrite)]
    [InlineData("tc_backup", """{"action":"backup"}""", ToolClass.Read)]
    [InlineData("tc_backup", """{"action":"restore","dryRun":true}""", ToolClass.Read)]
    [InlineData("tc_backup", """{"action":"restore"}""", ToolClass.RuntimeWrite)]
    [InlineData("tc_test_run", """{"action":"list"}""", ToolClass.Read)]
    [InlineData("tc_test_run", "{}", ToolClass.RuntimeWrite)]
    public void ClassOfACall(string tool, string args, ToolClass expected) =>
        Assert.Equal(expected, Policy.ClassOf(tool, JsonNode.Parse(args)!.AsObject()));

    [Fact]
    public void UnknownToolIsReadButHasNoExplicitClass()
    {
        Assert.False(Policy.HasExplicitClass("tc_not_a_tool"));
        Assert.Equal(ToolClass.Read, Policy.ClassOf("tc_not_a_tool"));
    }
}
