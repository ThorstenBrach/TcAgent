// tc_delete with several objects: one question with the whole list (TcAgent-internal#586)
using System.Text.Json.Nodes;
using TcAgent;
using Xunit;

namespace TcAgent.Tests;

public class DeleteTargetsTests
{
    static JsonObject J(string json) => JsonNode.Parse(json)!.AsObject();

    [Fact]
    public void One_object_with_parent_and_name_as_before()
    {
        var t = DeleteTargets.Parse(J("{\"parentPath\":\"TIPC^Plc^Plc Project^POUs\",\"name\":\"FB_Old\"}"));
        Assert.Equal(new[] { ("TIPC^Plc^Plc Project^POUs", "FB_Old") }, t);
    }

    [Fact]
    public void Several_objects_as_full_paths_without_duplicates()
    {
        var t = DeleteTargets.Parse(J("{\"paths\":[\"TIPC^Plc^Plc Project^POUs^F_A\",\" TIPC^Plc^Plc Project^POUs^Legacy^FB_B \",\"tipc^plc^plc project^pous^f_a\",\"\"]}"));
        Assert.Equal(new[] { ("TIPC^Plc^Plc Project^POUs", "F_A"), ("TIPC^Plc^Plc Project^POUs^Legacy", "FB_B") }, t);
    }

    [Fact]
    public void Paths_may_come_as_one_text_with_new_lines_or_semicolons()
    {
        var t = DeleteTargets.Parse(J("{\"paths\":\"TIPC^P^POUs^A;TIPC^P^POUs^B\\nTIPC^P^POUs^C\"}"));
        Assert.Equal(new[] { "A", "B", "C" }, t.Select(x => x.Child));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"name\":\"FB_Old\"}")]
    [InlineData("{\"parentPath\":\"TIPC\"}")]
    [InlineData("{\"paths\":[\"FB_Old\"]}")]                                   // no parent
    [InlineData("{\"paths\":[\"TIPC^\"]}")]
    [InlineData("{\"paths\":[\"TIPC^A^B\"],\"name\":\"FB_Old\"}")]             // mixed
    public void Missing_or_mixed_arguments_are_refused(string json) =>
        Assert.ThrowsAny<Exception>(() => DeleteTargets.Parse(J(json)));

    [Fact]
    public void At_most_fifty_objects_per_call()
    {
        var arr = new JsonArray(Enumerable.Range(0, DeleteTargets.Max + 1).Select(i => (JsonNode)JsonValue.Create("TIPC^P^POUs^F" + i)!).ToArray());
        Assert.ThrowsAny<Exception>(() => DeleteTargets.Parse(new JsonObject { ["paths"] = arr }));
    }

    [Fact]
    public void The_question_lists_every_object_once()
    {
        var t = new List<(string, string)> { ("TIPC^P^POUs", "F_A"), ("TIPC^P^POUs", "FB_B"), ("TIRT", "Task 2") };
        var q = DeleteTargets.Describe(t, new[] { @"C:\s\.tcagent\backup\delete\a.xml", @"C:\s\.tcagent\backup\delete\b.xml", @"C:\s\.tcagent\backup\delete\c.xml" },
                                       new[] { null, null, "used by the PLC" });
        Assert.StartsWith("Delete these 3 objects", q);
        foreach (var p in new[] { "- TIPC^P^POUs^F_A", "- TIPC^P^POUs^FB_B", "- TIRT^Task 2", "  WARNING: used by the PLC" }) Assert.Contains(p, q);
        Assert.Contains("Backups in:", q);
    }

    [Fact]
    public void The_question_for_one_object_names_its_full_path()
    {
        // the full path: the chat shows it as one breadcrumb PLC › P › POUs › F_A (#575)
        var q = DeleteTargets.Describe(new List<(string, string)> { ("TIPC^P^POUs", "F_A") }, new[] { "x.xml" }, new string[] { null });
        Assert.Equal("Delete TIPC^P^POUs^F_A from the project. Backup: x.xml", q);
    }
}
