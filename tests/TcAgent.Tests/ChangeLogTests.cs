// Tests for the change log of the review window (ChangeLog.cs, TcAgent-internal#434): blocks, revert of one block,
// conflicts when lines were edited after the agent, undo, record/states/storage and the events for the agent.
//
// SPDX-License-Identifier: MIT
using Xunit;

namespace TcAgent.Tests;

public sealed class ChangeLogTests : IDisposable
{
    readonly string sln = Path.Combine(Path.GetTempPath(), "tcagent-changes-" + Guid.NewGuid().ToString("N"));

    public ChangeLogTests() => Directory.CreateDirectory(sln);
    public void Dispose() { try { Directory.Delete(sln, true); } catch { } }

    const string Before = "IF (bStart)\nTHEN\n  nState := 10;\nEND_IF\nCASE nState OF\n  20: nState := 30;\nEND_CASE";
    const string After = "IF (bStart)\nTHEN\n  fbConveyor(bEnable := TRUE);\n  nState := 10;\nEND_IF\nCASE nState OF\n  20:\n    nState := 30;\nEND_CASE";

    [Fact]
    public void Blocks_are_the_runs_of_changed_lines()
    {
        var b = ChangeLog.Blocks("impl", Before, After);
        Assert.Equal(2, b.Count);
        Assert.Empty(b[0].Old);
        Assert.Equal(new[] { "  fbConveyor(bEnable := TRUE);" }, b[0].New);
        Assert.Equal(2, b[0].NewStart);
        Assert.Equal(new[] { "  20: nState := 30;" }, b[1].Old);
        Assert.Equal(new[] { "  20:", "    nState := 30;" }, b[1].New);
        Assert.NotEqual(b[0].Id, b[1].Id);
        // the id depends on the content only: the same block keeps its id when another block changes
        var again = ChangeLog.Blocks("impl", Before, After.Replace("  20:\n    nState := 30;", "  20: nState := 30;"));
        Assert.Single(again);
        Assert.Equal(b[0].Id, again[0].Id);
    }

    [Fact]
    public void Accepting_one_line_leaves_the_rest_of_the_block_open()
    {
        var b = ChangeLog.Blocks("impl", Before, After)[1];          // "  20: nState := 30;" -> "  20:" + "    nState := 30;"
        var before = ChangeLog.AcceptLine(Before, b, "+0");          // "  20:" is fine
        var rest = ChangeLog.Blocks("impl", before, After);
        Assert.Equal(2, rest.Count);
        Assert.Equal(new[] { "  20: nState := 30;" }, rest[1].Old);
        Assert.Equal(new[] { "    nState := 30;" }, rest[1].New);
        // accepting the removal of the old line too leaves only the added line
        var both = ChangeLog.AcceptLine(before, rest[1], "-0");
        var last = ChangeLog.Blocks("impl", both, After);
        Assert.Empty(last[1].Old);
        Assert.Equal(new[] { "    nState := 30;" }, last[1].New);
    }

    [Fact]
    public void Rejecting_one_line_changes_only_that_line_in_the_project()
    {
        var b = ChangeLog.Blocks("impl", Before, After)[1];
        // take the new line "    nState := 30;" out again
        var r = ChangeLog.RejectLine(After, After, b, "+1");
        Assert.Equal("IF (bStart)\nTHEN\n  fbConveyor(bEnable := TRUE);\n  nState := 10;\nEND_IF\nCASE nState OF\n  20:\nEND_CASE", r);
        // put the old line back beside the new ones
        var o = ChangeLog.RejectLine(After, After, b, "-0");
        Assert.Contains("  20: nState := 30;\n  20:\n    nState := 30;", o);
        Assert.Throws<Exception>(() => ChangeLog.RejectLine(After, After, b, "+5"));
        // a line the user edited after the agent: conflict
        Assert.Null(ChangeLog.RejectLine(After.Replace("    nState := 30;", "    nState := 31;"), After, b, "+0"));
    }

    [Fact]
    public void Revert_of_one_block_leaves_the_other()
    {
        var blocks = ChangeLog.Blocks("impl", Before, After);
        var r = ChangeLog.RevertBlock(After, After, blocks[1]);
        Assert.Equal("IF (bStart)\nTHEN\n  fbConveyor(bEnable := TRUE);\n  nState := 10;\nEND_IF\nCASE nState OF\n  20: nState := 30;\nEND_CASE", r);
        var both = ChangeLog.RevertBlock(r, After, blocks[0]);
        Assert.Equal(Before, both);
    }

    [Fact]
    public void Revert_works_when_the_user_changed_other_lines_and_keeps_crlf()
    {
        var blocks = ChangeLog.Blocks("impl", Before, After);
        var current = ("// header added by the user\n" + After + "\n// footer").Replace("\n", "\r\n");
        var r = ChangeLog.RevertBlock(current, After, blocks[0]);
        Assert.NotNull(r);
        Assert.DoesNotContain("fbConveyor", r);
        Assert.StartsWith("// header added by the user\r\nIF (bStart)\r\nTHEN\r\n  nState := 10;", r);
        Assert.EndsWith("// footer", r);
    }

    [Fact]
    public void Lines_edited_after_the_agent_are_a_conflict()
    {
        var blocks = ChangeLog.Blocks("impl", Before, After);
        var edited = After.Replace("fbConveyor(bEnable := TRUE);", "fbConveyor(bEnable := bAuto);");
        Assert.Null(ChangeLog.RevertBlock(edited, After, blocks[0]));
        // a line inserted into the block is a conflict too
        var inserted = After.Replace("  20:\n", "  20:\n    // user note\n");
        Assert.Null(ChangeLog.RevertBlock(inserted, After, blocks[1]));
        // ... but the other block can still be reverted
        Assert.NotNull(ChangeLog.RevertBlock(edited, After, blocks[1]));
    }

    [Fact]
    public void A_pure_removal_is_put_back_at_its_place()
    {
        var before = "a\nb\nc\nd";
        var after = "a\nd";
        var blocks = ChangeLog.Blocks("decl", before, after);
        Assert.Single(blocks);
        Assert.Equal("a\nb\nc\nd", ChangeLog.RevertBlock(after, after, blocks[0]));
        // the anchor line was edited: conflict
        Assert.Null(ChangeLog.RevertBlock("a2\nd", after, blocks[0]));
    }

    [Fact]
    public void Undo_of_a_revert_applies_the_block_again()
    {
        var blocks = ChangeLog.Blocks("impl", Before, After);
        var reverted = ChangeLog.RevertBlock(After, After, blocks[1]);
        // the reference for undo is 'before': the block's old lines must still be there
        var bAfter = ChangeLog.Blocks("impl", Before, After)[1];
        var again = ChangeLog.ReapplyBlock(reverted, Before, bAfter);
        Assert.Equal(After, again);
    }

    [Fact]
    public void An_accept_can_be_taken_back_and_later_actions_on_the_same_object_go_first()
    {
        var g = ChangeLog.EnsureGroup(sln, new ChangeLog.Group { Id = "g1", Client = "test", Started = DateTime.Now });
        var path = "TIPC^Machine^Machine Project^POUs^MAIN";
        var e = ChangeLog.Record(sln, g.Id, path, "st", St("VAR END_VAR", Before), St("VAR END_VAR", After), "tc_plc_write", DateTime.Now);
        var units = ChangeLog.Units(e);

        var s1 = ChangeLog.BeginAction(sln, "keep", "block", path, null, new[] { (g.Id, path, "st") });
        ChangeLog.SetState(sln, g.Id, path, units[0], ChangeLog.Kept);
        ChangeLog.EndAction(sln, s1);
        var s2 = ChangeLog.BeginAction(sln, "keep", "block", path, null, new[] { (g.Id, path, "st") });
        ChangeLog.SetState(sln, g.Id, path, units[1], ChangeLog.Kept);
        ChangeLog.EndAction(sln, s2);
        // a decision that changes nothing is not listed
        var s3 = ChangeLog.BeginAction(sln, "keep", "block", path, null, new[] { (g.Id, path, "st") });
        ChangeLog.EndAction(sln, s3);
        Assert.Equal(2, ChangeLog.Actions(sln).Count);

        // the older one alone is refused: the newer one touched the same object
        Assert.Throws<Exception>(() => ChangeLog.StepsToTakeBack(sln, s1.Id, cascade: false));
        var steps = ChangeLog.StepsToTakeBack(sln, s1.Id, cascade: true);
        Assert.Equal(new[] { s2.Id, s1.Id }, steps.Select(s => s.Id));
        foreach (var s in steps) ChangeLog.TakeBack(sln, s, null, null);
        var now = ChangeLog.Load(sln, g.Id, path)!;
        Assert.All(units, u => Assert.Equal(ChangeLog.Open, ChangeLog.StateOf(now, u)));
        Assert.All(ChangeLog.Actions(sln), s => Assert.True(s.Undone));
        Assert.Throws<Exception>(() => ChangeLog.StepsToTakeBack(sln, null, cascade: false));   // nothing left
    }

    [Fact]
    public void Taking_back_is_refused_when_the_object_changed_since()
    {
        var g = ChangeLog.EnsureGroup(sln, new ChangeLog.Group { Id = "g1", Client = "test", Started = DateTime.Now });
        var path = "TIPC^Machine^Machine Project^POUs^MAIN";
        var e = ChangeLog.Record(sln, g.Id, path, "st", St("VAR END_VAR", Before), St("VAR END_VAR", After), "tc_plc_write", DateTime.Now);
        var s1 = ChangeLog.BeginAction(sln, "keep", "object", path, null, new[] { (g.Id, path, "st") });
        foreach (var u in ChangeLog.Units(e)) ChangeLog.SetState(sln, g.Id, path, u, ChangeLog.Kept);
        ChangeLog.EndAction(sln, s1);
        // the agent writes again: the entry is not as the accept left it
        ChangeLog.Record(sln, g.Id, path, "st", St("VAR END_VAR", After), St("VAR END_VAR", After + "\n// more"), "tc_plc_write", DateTime.Now);
        var step = ChangeLog.StepsToTakeBack(sln, null, cascade: false).Single();
        Assert.Throws<Exception>(() => ChangeLog.TakeBack(sln, step, null, null));
        Assert.False(ChangeLog.Actions(sln).Single().Undone);
        // a reject whose code was edited afterwards is refused too (checkCode says no)
        var r = new ChangeLog.ActionStep { Id = "r", Action = "revert", Items = { new ChangeLog.ActionItem { Group = g.Id, Path = path, Code = true,
                    EntryBefore = ChangeLog.RawEntry(sln, g.Id, path), EntryAfter = ChangeLog.RawEntry(sln, g.Id, path) } } };
        bool wrote = false;
        Assert.Throws<Exception>(() => ChangeLog.TakeBack(sln, r, _ => false, _ => wrote = true));
        Assert.False(wrote);
    }

    [Fact]
    public void Record_keeps_the_first_before_and_the_latest_after()
    {
        var g = ChangeLog.EnsureGroup(sln, new ChangeLog.Group { Id = "g1", Client = "test", Started = DateTime.Now });
        Assert.True(File.Exists(Path.Combine(sln, ".tcagent", ".gitignore")));
        var path = "TIPC^Machine^Machine Project^POUs^MAIN";
        ChangeLog.Record(sln, g.Id, path, "st", St("VAR END_VAR", Before), St("VAR END_VAR", After), "tc_plc_write", DateTime.Now);
        var mid = After + "\n// more";
        var e = ChangeLog.Record(sln, g.Id, path, "st", St("VAR END_VAR", After), St("VAR END_VAR", mid), "tc_plc_write", DateTime.Now);
        Assert.Equal(Before, e.Before!["impl"]);
        Assert.Equal(mid, e.After!["impl"]);
        Assert.Equal(2, e.Calls.Count);
        Assert.Equal(3, ChangeLog.OpenCount(e));

        var unit = ChangeLog.Units(e)[0];
        ChangeLog.SetState(sln, g.Id, path, unit, ChangeLog.Kept);
        var list = ChangeLog.List(sln);
        Assert.Single(list);
        Assert.Equal(2, list[0].Open);
        Assert.Equal(ChangeLog.Kept, ChangeLog.StateOf(list[0].Entries[0], unit));
    }

    [Fact]
    public void A_rejected_block_the_agent_writes_again_is_open_again()
    {
        var g = ChangeLog.EnsureGroup(sln, new ChangeLog.Group { Id = "g9", Started = DateTime.Now });
        var path = "P^FB";
        var e = ChangeLog.Record(sln, g.Id, path, "st", St("d", Before), St("d", After), "tc_plc_write", DateTime.Now);
        var units = ChangeLog.Units(e);
        ChangeLog.SetState(sln, g.Id, path, units[0], ChangeLog.Reverted);
        ChangeLog.SetState(sln, g.Id, path, units[1], ChangeLog.Kept);
        // the agent writes the same text again (the user rejected it, the agent did it anyway or was asked to)
        e = ChangeLog.Record(sln, g.Id, path, "st", St("d", Before), St("d", After), "tc_plc_write", DateTime.Now);
        Assert.Equal(ChangeLog.Open, ChangeLog.StateOf(e, units[0]));
        Assert.Equal(ChangeLog.Kept, ChangeLog.StateOf(e, units[1]));
    }

    [Fact]
    public void An_object_written_back_to_its_start_leaves_the_log()
    {
        ChangeLog.EnsureGroup(sln, new ChangeLog.Group { Id = "g2", Started = DateTime.Now });
        ChangeLog.Record(sln, "g2", "P^X", "st", St("d", "a"), St("d", "b"), "tc_plc_write", DateTime.Now);
        ChangeLog.Record(sln, "g2", "P^X", "st", St("d", "b"), St("d", "a"), "tc_plc_write", DateTime.Now);
        Assert.Empty(ChangeLog.List(sln)[0].Entries);
        // created and deleted again: nothing left either
        ChangeLog.Record(sln, "g2", "P^Y", "st", null, St("d", "a"), "tc_plc_create", DateTime.Now);
        ChangeLog.Record(sln, "g2", "P^Y", "st", St("d", "a"), null, "tc_delete", DateTime.Now);
        Assert.Empty(ChangeLog.List(sln)[0].Entries);
    }

    [Fact]
    public void Added_deleted_and_xml_objects_are_one_unit()
    {
        ChangeLog.EnsureGroup(sln, new ChangeLog.Group { Id = "g3", Started = DateTime.Now });
        var added = ChangeLog.Record(sln, "g3", "P^New", "st", null, St("d", "i"), "tc_plc_create", DateTime.Now);
        var task = ChangeLog.Record(sln, "g3", "TIRT^PlcTask", "xml", new() { ["xml"] = "<a/>" }, new() { ["xml"] = "<b/>" }, "tc_xml_set", DateTime.Now);
        Assert.Equal("added", added.Change);
        Assert.Equal(new[] { "object" }, ChangeLog.Units(added));
        Assert.Equal(new[] { "object" }, ChangeLog.Units(task));
        Assert.Empty(ChangeLog.Blocks(task));
    }

    [Fact]
    public void Events_are_passed_once()
    {
        ChangeLog.EnsureGroup(sln, new ChangeLog.Group { Id = "g4", Started = DateTime.Now });
        ChangeLog.AddEvent(sln, "g4", "The user reverted MAIN block 2.");
        Assert.Equal(new[] { "The user reverted MAIN block 2." }, ChangeLog.TakeEvents(sln, "g4"));
        Assert.Empty(ChangeLog.TakeEvents(sln, "g4"));
        ChangeLog.AddEvent(sln, "g4", "second");
        Assert.Equal(new[] { "second" }, ChangeLog.TakeEvents(sln, "g4"));
    }

    [Fact]
    public void Reviewed_groups_older_than_the_history_are_pruned()
    {
        var g = ChangeLog.EnsureGroup(sln, new ChangeLog.Group { Id = "old", Started = DateTime.Now.AddDays(-30) });
        var e = ChangeLog.Record(sln, g.Id, "P^X", "st", St("d", "a"), St("d", "b"), "tc_plc_write", DateTime.Now.AddDays(-30));
        Assert.Single(ChangeLog.List(sln));                      // still open: stays however old
        ChangeLog.SetState(sln, g.Id, "P^X", ChangeLog.Units(e)[0], ChangeLog.Kept);
        Assert.Empty(ChangeLog.List(sln));
        Assert.False(Directory.Exists(Path.Combine(ChangeLog.Root(sln), "old")));
    }

    [Fact]
    public void The_question_of_the_chat_names_the_changeset()
    {
        var file = Path.Combine(sln, "question.json");
        var old = Environment.GetEnvironmentVariable("TCAGENT_QUESTION_FILE");
        try
        {
            Environment.SetEnvironmentVariable("TCAGENT_QUESTION_FILE", file);
            Assert.Null(ChangeLog.CurrentQuestion());                       // no question yet: one changeset per session
            File.WriteAllText(file, "{\"id\":\"638700000000000000\",\"title\":\"Add the power supply FB\",\"n\":3,\"at\":\"2026-12-20T15:10:00\"}");
            var q = ChangeLog.CurrentQuestion();
            Assert.NotNull(q);
            Assert.Equal("638700000000000000", q!.Value.Id);
            Assert.Equal("Add the power supply FB", q.Value.Title);
            Assert.Equal(new DateTime(2026, 12, 20, 15, 10, 0), q.Value.At);
            Assert.Equal(3, q.Value.N);
            // the group keeps number and title through the storage
            var g = ChangeLog.EnsureGroup(sln, new ChangeLog.Group { Id = "20261220-150000-1-q1", Client = "chat", Started = q.Value.At, Question = 1, Title = q.Value.Title });
            ChangeLog.Record(sln, g.Id, "PLC^P Project^POUs^PowerSupplyFB", "st", null, St("FUNCTION_BLOCK PowerSupplyFB", ""), "tc_plc_create", DateTime.Now);
            var view = Assert.Single(ChangeLog.List(sln));
            Assert.Equal(1, view.Group.Question);
            Assert.Equal("Add the power supply FB", view.Group.Title);
        }
        finally { Environment.SetEnvironmentVariable("TCAGENT_QUESTION_FILE", old); }
    }

    static Dictionary<string, string> St(string decl, string impl) => new() { ["decl"] = decl, ["impl"] = impl };
}
