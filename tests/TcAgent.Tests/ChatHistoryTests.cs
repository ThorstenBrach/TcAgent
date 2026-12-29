// Tests for the saved chat conversations (ChatHistory.cs): a folder per solution, events, the handover for the next
// session, the open tasks of the plan, list / read / search for tc_chat_history and the retention.
//
// SPDX-License-Identifier: MIT
using Xunit;

namespace TcAgent.Tests;

[Collection("chat-history")]
public sealed class ChatHistoryTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "tcagent-chat-" + Guid.NewGuid().ToString("N"));
    string Sln => Path.Combine(dir, "work", "MachineX");
    static readonly DateTime T0 = new(2026, 11, 11, 17, 42, 0);

    public ChatHistoryTests()
    {
        ChatHistory.RootOverride = Path.Combine(dir, "chats");
        Directory.CreateDirectory(Sln);
        File.WriteAllText(Path.Combine(Sln, "Machine.sln"), "");
    }

    public void Dispose()
    {
        ChatHistory.RootOverride = null;
        try { Directory.Delete(dir, true); } catch { }
    }

    [Fact]
    public void A_rated_answer_is_found_by_conversation_and_turn()
    {
        var f = ChatHistory.NewFile(Sln, T0);
        ChatHistory.Append(f, "question", new() { ["text"] = "First?", ["turn"] = "t1" }, T0);
        ChatHistory.Append(f, "answer", new() { ["text"] = "One" }, T0);
        ChatHistory.Append(f, "question", new() { ["text"] = "Second?", ["turn"] = "t2" }, T0);
        var id = Path.GetFileNameWithoutExtension(f);
        Assert.Equal(f, ChatHistory.FileOf(id));
        Assert.Equal("Question\nFirst?\n\nAnswer\nOne", ChatHistory.TurnText(id, "t1"));
        Assert.Contains("(no answer saved)", ChatHistory.TurnText(id, "t2"));
        Assert.Null(ChatHistory.TurnText(id, "t3"));
        ChatHistory.Append(f, "deleted", new() { ["turn"] = "t1" }, T0);
        Assert.Null(ChatHistory.TurnText(id, "t1"));
        Assert.Null(ChatHistory.FileOf("missing"));
        Assert.Null(ChatHistory.FileOf(@"..\" + id));
        Assert.Null(ChatHistory.FileOf(null));
    }

    [Fact]
    public void A_conversation_can_be_renamed_and_keeps_its_end()
    {
        var f = ChatHistory.NewFile(Sln, T0);
        ChatHistory.Append(f, "question", new() { ["text"] = "tc_version", ["turn"] = "t1" }, T0);
        ChatHistory.Append(f, "answer", new() { ["text"] = "0.65" }, T0);
        Assert.Equal("tc_version", ChatHistory.Load(f).Title);

        Assert.True(ChatHistory.Rename(f, "  Axis \r\n homing   bug "));
        var c = ChatHistory.Load(f);
        Assert.Equal("Axis homing bug", c.Name);
        Assert.Equal("Axis homing bug", c.Title);
        Assert.Equal("tc_version", c.FirstQuestion);
        Assert.Equal(T0, c.Last);                    // renaming does not make an old conversation a current one
        Assert.False(c.Unfinished);
        Assert.Contains("Axis homing bug", ChatHistory.ListText(Sln));
        Assert.Contains("Axis homing bug", ChatHistory.Format(c));
        Assert.Contains("Name: Axis homing bug", ChatHistory.Search(Sln, "homing"));

        Assert.True(ChatHistory.Rename(f, "Second"));
        ChatHistory.Append(f, "question", new() { ["text"] = "More?", ["turn"] = "t2" }, T0);
        ChatHistory.Append(f, "deleted", new() { ["turn"] = "t1" }, T0);
        Assert.Equal("Second", ChatHistory.Load(f).Name);       // not lost with a deleted question

        Assert.True(ChatHistory.Rename(f, " "));
        Assert.Null(ChatHistory.Load(f).Name);
        Assert.Equal("More?", ChatHistory.Load(f).Title);
        Assert.False(ChatHistory.Rename(f + "x", "Gone"));
        Assert.False(File.Exists(f + "x"));
        Assert.Equal(ChatHistory.NameLength, ChatHistory.CleanName(new string('a', 200)).Length);
    }

    [Fact]
    public void The_sum_of_a_conversation_has_all_tokens_and_the_cost()
    {
        var f = ChatHistory.NewFile(Sln, T0);
        ChatHistory.Append(f, "question", new() { ["text"] = "?" }, T0);
        Assert.Equal("", UsageStats.Summary(UsageStats.OfConversation(ChatHistory.Load(f))));
        ChatHistory.Append(f, "tokens", new() { ["in"] = 1000, ["out"] = 2000, ["cacheRead"] = 1200000, ["cacheWrite"] = 50000, ["cost"] = 1.25 }, T0);
        ChatHistory.Append(f, "tokens", new() { ["out"] = 500, ["cost"] = 0.5 }, T0);       // a /compact has no question
        Assert.Equal("1.3M tokens · $1.75", UsageStats.Summary(UsageStats.OfConversation(ChatHistory.Load(f))));
    }

    [Fact]
    public void Costs_are_corrected_only_once()
    {
        var f = ChatHistory.NewFile(Sln, T0);
        ChatHistory.Append(f, "session", new() { ["id"] = "s1" }, T0);
        ChatHistory.Append(f, "question", new() { ["text"] = "?" }, T0);
        ChatHistory.Append(f, "tokens", new() { ["cost"] = 1.0 }, T0);
        ChatHistory.Append(f, "tokens", new() { ["cost"] = 3.0 }, T0.AddHours(1));
        var c = ChatHistory.Load(f);
        Assert.Equal(1, ChatHistory.RepairCosts(c, null));
        Assert.Equal(0, ChatHistory.RepairCosts(c, null));      // Earlier conversations > Continue corrects the same one again
        Assert.Equal(3.0, UsageStats.OfConversation(c).Cost, 6);
    }

    [Fact]
    public void The_list_reads_only_changed_files_and_has_the_last_used_first()
    {
        string Conv(DateTime t, string text, double total)
        {
            var f = ChatHistory.NewFile(Sln, t);
            ChatHistory.Append(f, "session", new() { ["id"] = "same" }, t);
            ChatHistory.Append(f, "question", new() { ["text"] = text }, t);
            ChatHistory.Append(f, "tokens", new() { ["in"] = 1000, ["cost"] = total, ["costTotal"] = total }, t);
            return f;
        }
        var first = Conv(T0, "Homing", 1.0);
        var second = Conv(T0.AddHours(1), "Conveyor", 3.0);         // the same agent session: 2.0 of its own
        ChatHistory.Append(ChatHistory.NewFile(Sln, T0.AddHours(2)), "start", null, T0);     // without a question
        var cache = new ChatHistory.OverviewCache();
        var list = cache.Read(Sln);
        Assert.Equal(new[] { second, first }, list.Select(o => o.File));
        Assert.Equal(3, cache.Loaded);
        Assert.Equal(2.0, list[0].Sum.Cost, 6);
        cache.Read(Sln);
        Assert.Equal(0, cache.Loaded);

        ChatHistory.Rename(first, "Axis Bug");
        list = cache.Read(Sln);
        Assert.Equal(1, cache.Loaded);
        Assert.Equal(new[] { "Conveyor", "Axis Bug" }, list.Select(o => o.Title));       // a new name is no use
        Assert.Contains("axis bug", list[1].Text);
        Assert.Contains("homing", list[1].Text);
        ChatHistory.Append(first, "question", new() { ["text"] = "Again" }, T0.AddHours(3));
        list = cache.Read(Sln);
        Assert.Equal(first, list[0].File);
        Assert.Equal(2.0, list[1].Sum.Cost, 6);         // corrected once, not again
        File.Delete(second);
        Assert.Null(list[0].Fill);                      // nothing reported: no guess
        ChatHistory.Append(first, "tokens", new() { ["context"] = 180000, ["window"] = 200000 }, T0.AddHours(3));
        ChatHistory.Append(first, "tokens", new() { ["context"] = 50000 }, T0.AddHours(4));      // after compacting, without the size
        Assert.Equal(0.25, Assert.Single(cache.Read(Sln)).Fill!.Value, 6);
    }

    [Theory]
    [InlineData("2026-12-29T00:01", "Today")]
    [InlineData("2026-12-28T23:59", "Yesterday")]
    [InlineData("2026-12-23T12:00", "Last 7 days")]
    [InlineData("2026-12-22T12:00", "Older")]
    public void Conversations_are_grouped_by_their_last_use(string last, string group) =>
        Assert.Equal(group, ChatHistory.LastUse(DateTime.Parse(last, System.Globalization.CultureInfo.InvariantCulture), new DateTime(2026, 12, 29, 10, 0, 0)));

    [Fact]
    public void A_conversation_knows_the_skills_the_agent_loaded()
    {
        var f = ChatHistory.NewFile(Sln, T0);
        ChatHistory.Append(f, "question", new() { ["text"] = "?", ["turn"] = "t1" }, T0);
        ChatHistory.Append(f, "knowledge", new() { ["loaded"] = "skills/plc-debugging=aaa;lessons/L1=" }, T0);
        ChatHistory.Append(f, "knowledge", new() { ["loaded"] = "skills/plc-debugging=bbb" }, T0);
        var l = ChatHistory.Load(f).Loaded();
        Assert.Equal("bbb", l["skills/plc-debugging"]);
        Assert.Null(l["lessons/L1"]);
        Assert.Equal(2, l.Count);
    }

    ChatHistory.SessionCost Restored(params (string Type, string Key, object Value)[] lines)
    {
        var f = ChatHistory.NewFile(Sln, T0);
        foreach (var (type, key, value) in lines) ChatHistory.Append(f, type, new() { [key] = value }, T0);
        var c = new ChatHistory.SessionCost();
        c.Restore(ChatHistory.Load(f));
        return c;
    }

    [Fact]
    public void Cost_per_question_is_the_difference_of_the_session_totals()
    {
        var c = new ChatHistory.SessionCost();
        Assert.Equal(0.8, c.Next(0.8)!.Value, 6);
        Assert.Equal(0.1, c.Next(0.9)!.Value, 6);
        c.Started(resumed: true);                                  // another model: the same session in a new process
        Assert.Equal(0.1, c.Next(1.0)!.Value, 6);
        c.Started(resumed: false);
        Assert.Equal(1.5, c.Next(1.5)!.Value, 6);
        Assert.Equal(0.2, c.Next(0.2)!.Value, 6);                  // counts from 0 again
    }

    [Fact]
    public void Cost_goes_on_from_the_saved_total_when_a_saved_chat_continues()
    {
        var c = Restored(("session", "id", "a"), ("tokens", "costTotal", 1.25), ("tokens", "costTotal", 2.355));
        c.Started(resumed: true);
        Assert.Equal(0.079, c.Next(2.434)!.Value, 6);
        c = Restored(("session", "id", "a"), ("tokens", "costTotal", 2.355), ("session", "id", "b"));
        Assert.Equal(0.3, c.Next(0.3)!.Value, 6);                  // another session of the agent
    }

    [Fact]
    public void A_chat_saved_without_the_total_takes_the_first_result_as_the_baseline()
    {
        var c = Restored(("session", "id", "a"), ("tokens", "cost", 0.8), ("tokens", "cost", 0.1));
        c.Started(resumed: true);
        Assert.Null(c.Next(2.4));                                  // not the cost of the whole session
        Assert.Equal(0.1, c.Next(2.5)!.Value, 6);
        c = Restored(("tokens", "cost", 0.8));
        c.Started(resumed: false);
        Assert.Equal(0.3, c.Next(0.3)!.Value, 6);
    }

    string Conversation(DateTime start, bool withPlan = true, bool stopped = false)
    {
        var f = ChatHistory.NewFile(Sln, start);
        ChatHistory.Append(f, "start", new() { ["backend"] = "Claude Code" }, start);
        ChatHistory.Append(f, "question", new() { ["text"] = "Rework the homing of axis 2", ["where"] = "FB_Homing · line 12" }, start.AddMinutes(1));
        ChatHistory.Append(f, "tool", new() { ["name"] = "tc_plc_write", ["ok"] = true, ["result"] = "Saved" }, start.AddMinutes(2));
        ChatHistory.Append(f, "tool", new() { ["name"] = "tc_check", ["ok"] = false, ["result"] = "2 errors" }, start.AddMinutes(3));
        if (withPlan)
            ChatHistory.Append(f, "plan", new()
            {
                ["items"] = new List<object>
                {
                    new Dictionary<string, object> { ["text"] = "Change the homing sequence", ["status"] = "completed" },
                    new Dictionary<string, object> { ["text"] = "Fix the compile errors", ["status"] = "in_progress" },
                    new Dictionary<string, object> { ["text"] = "TcUnit test for FB_Homing", ["status"] = "pending" }
                }
            }, start.AddMinutes(3));
        ChatHistory.Append(f, "answer", new() { ["text"] = "The homing now uses the\nreference cam.", ["seconds"] = 42, ["tools"] = 2 }, start.AddMinutes(4));
        if (stopped)
        {
            ChatHistory.Append(f, "question", new() { ["text"] = "Now write the test" }, start.AddMinutes(5));
            ChatHistory.Append(f, "stopped", null, start.AddMinutes(6));
        }
        return f;
    }

    [Fact]
    public void Folder_is_per_solution_folder_and_named_after_the_solution_file()
    {
        var a = ChatHistory.FolderFor(Sln);
        Assert.StartsWith("Machine-", Path.GetFileName(a));
        Assert.Equal(a, ChatHistory.FolderFor(Sln + "\\"));                       // same folder, other spelling
        Assert.Equal(a, ChatHistory.FolderFor(Sln.ToUpperInvariant()));
        var other = Path.Combine(dir, "copy", "MachineX");
        Directory.CreateDirectory(other); File.WriteAllText(Path.Combine(other, "Machine.sln"), "");
        Assert.NotEqual(a, ChatHistory.FolderFor(other));                         // a second checkout keeps its own conversations
        Assert.EndsWith(ChatHistory.NoSolution, ChatHistory.FolderFor(null));
    }

    [Fact]
    public void Events_are_read_back_with_pairs_plan_and_backend()
    {
        var c = ChatHistory.Load(Conversation(T0));
        Assert.Equal("Claude Code", c.Backend);
        Assert.Equal(T0, c.Started);
        var pairs = c.Pairs();
        Assert.Single(pairs);
        Assert.Equal("Rework the homing of axis 2", pairs[0].Key);
        Assert.Equal("The homing now uses the\nreference cam.", pairs[0].Value);   // line breaks survive the one-line format
        Assert.Equal(2, c.Plan().Count(i => i.Open));
        Assert.False(c.Unfinished);
        Assert.Single(File.ReadAllLines(c.File), l => l.Contains("\"answer\""));
    }

    [Fact]
    public void A_broken_line_is_skipped()
    {
        var f = Conversation(T0);
        File.AppendAllText(f, "{\"t\":\"2026-11-11T18:00:00\",\"type\":\"quest");     // cut off by a crash
        Assert.Single(ChatHistory.Load(f).Questions);
    }

    [Fact]
    public void Handover_names_the_questions_the_open_tasks_and_a_stop()
    {
        var h = ChatHistory.Handover(ChatHistory.Load(Conversation(T0, stopped: true)));
        Assert.Contains("2026-11-11 17:42", h);
        Assert.Contains("Rework the homing of axis 2", h);
        Assert.Contains("[in_progress] Fix the compile errors", h);
        Assert.Contains("[pending] TcUnit test for FB_Homing", h);
        Assert.DoesNotContain("Change the homing sequence", h);                    // done tasks are not repeated
        Assert.Contains("stopped", h);
        Assert.Contains("tc_chat_history", h);
        Assert.True(h.Length < 2600);
        Assert.Null(ChatHistory.Handover(null));
    }

    [Fact]
    public void Latest_skips_conversations_without_a_question()
    {
        Conversation(T0);
        var empty = ChatHistory.NewFile(Sln, T0.AddDays(1));
        ChatHistory.Append(empty, "start", new() { ["backend"] = "Copilot" }, T0.AddDays(1));
        Assert.Equal("Claude Code", ChatHistory.Latest(Sln).Backend);
        Assert.Equal(2, ChatHistory.Files(Sln).Count);
    }

    [Fact]
    public void List_read_and_search_for_the_tool()
    {
        var f = Conversation(T0, stopped: true);
        var id = Path.GetFileNameWithoutExtension(f);
        var list = ChatHistory.ListText(Sln);
        Assert.Contains(id, list);
        Assert.Contains("2 open task(s)", list);
        Assert.Contains("stopped", list);
        var read = ChatHistory.Format(ChatHistory.Load(ChatHistory.Find(Sln, "latest")));
        Assert.Contains("User: Rework the homing of axis 2  (FB_Homing · line 12)", read);
        Assert.Contains("(tools: tc_plc_write, ✗ tc_check)", read);
        Assert.Contains("(stopped by the user)", read);
        Assert.Contains("[pending] TcUnit test for FB_Homing", read);
        Assert.Equal(f, ChatHistory.Find(Sln, id.Substring(0, 15)));
        Assert.Contains("reference cam", ChatHistory.Search(Sln, "reference CAM"));
        Assert.StartsWith("No match", ChatHistory.Search(Sln, "conveyor"));
        Assert.StartsWith("No saved chat", ChatHistory.ListText(Path.Combine(dir, "other")));
    }

    [Fact]
    public void Prune_keeps_the_newest_and_the_one_in_use()
    {
        var files = Enumerable.Range(0, 5).Select(i => Conversation(T0.AddMinutes(i * 10), withPlan: false)).ToList();
        File.SetLastWriteTime(files[0], DateTime.Now.AddDays(-200));
        Assert.Equal(1, ChatHistory.Prune(Sln, days: 90, max: 3, keep: files[0]));   // the oldest is in use, the 4th newest goes
        Assert.True(File.Exists(files[0]));
        Assert.False(File.Exists(files[1]));
        Assert.Equal(1, ChatHistory.Prune(Sln, days: 90, max: 3));                  // now the old one goes
        Assert.False(File.Exists(files[0]));
        Assert.Equal(3, ChatHistory.DeleteProject(Sln));
        Assert.Empty(ChatHistory.Files(Sln));
    }

    [Fact]
    public void Card_answers_and_the_agent_session_are_kept()
    {
        var f = ChatHistory.NewFile(Sln, T0);
        ChatHistory.Append(f, "start", new() { ["backend"] = "Claude Code" }, T0);
        ChatHistory.Append(f, "question", new() { ["text"] = "Fix the homing" }, T0.AddMinutes(1));
        ChatHistory.Append(f, "session", new() { ["id"] = "4f1c2b9e-0000-1111-2222-333344445555", ["backend"] = "claude" }, T0.AddMinutes(1));
        ChatHistory.Append(f, "card", new() { ["question"] = "Fix the 2 compiler errors as well?", ["answer"] = "Yes" }, T0.AddMinutes(2));
        ChatHistory.Append(f, "answer", new() { ["text"] = "Done." }, T0.AddMinutes(3));
        var c = ChatHistory.Load(f);
        Assert.Equal("4f1c2b9e-0000-1111-2222-333344445555", c.SessionId);
        Assert.Contains("Asked: Fix the 2 compiler errors as well? -> Yes", ChatHistory.Format(c));
    }

    [Fact]
    public void Open_folder_marks_the_selected_file_or_shows_the_folder()
    {
        var folder = ChatHistory.FolderFor(Sln);
        Assert.Null(ChatHistory.ExplorerArgs(folder, null));                       // no folder yet: nothing (and nothing created)
        Assert.False(Directory.Exists(folder));
        var f = Conversation(T0);
        Assert.Equal("/select,\"" + f + "\"", ChatHistory.ExplorerArgs(folder, f));
        Assert.Equal("\"" + folder + "\"", ChatHistory.ExplorerArgs(folder, null)); // no selection: the folder
        Assert.Equal("\"" + folder + "\"", ChatHistory.ExplorerArgs(folder, Path.Combine(folder, "gone.jsonl")));
    }

    [Fact]
    public void A_deleted_question_and_its_answer_are_left_out()
    {
        var f = ChatHistory.NewFile(Sln, T0);
        ChatHistory.Append(f, "start", new() { ["backend"] = "Claude Code" }, T0);
        ChatHistory.Append(f, "question", new() { ["text"] = "first", ["turn"] = "t1" }, T0.AddMinutes(1));
        ChatHistory.Append(f, "tool", new() { ["name"] = "tc_check", ["ok"] = true }, T0.AddMinutes(2));
        ChatHistory.Append(f, "answer", new() { ["text"] = "one" }, T0.AddMinutes(3));
        ChatHistory.Append(f, "question", new() { ["text"] = "second", ["turn"] = "t2" }, T0.AddMinutes(4));
        ChatHistory.Append(f, "answer", new() { ["text"] = "two" }, T0.AddMinutes(5));
        ChatHistory.Append(f, "question", new() { ["text"] = "old file without turn" }, T0.AddMinutes(6));
        ChatHistory.Append(f, "deleted", new() { ["turn"] = "t1" }, T0.AddMinutes(7));
        var c = ChatHistory.Load(f);
        Assert.Equal(new[] { "start", "question", "answer", "question" }, c.Entries.Select(e => e.Type));
        Assert.Equal("second", c.Entries[1].S("text"));
    }
}
