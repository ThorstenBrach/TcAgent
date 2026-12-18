// The action bar under a chat answer: what counts as a change, the reasons, the lesson prompt (TcAgent-internal#579)
using TcAgentBridge;
using Xunit;

namespace TcAgent.Tests;

public class ChatTurnActionsTests
{
    [Theory]
    [InlineData("tc_plc_write", null, true)]
    [InlineData("tc_plc_create", null, true)]
    [InlineData("tc_delete", null, true)]
    [InlineData("ads_write", null, true)]
    [InlineData("tc_activate", null, true)]
    [InlineData("tc_plc_read", null, false)]
    [InlineData("tc_check", null, false)]
    [InlineData("tc_build", null, false)]
    [InlineData("tc_status", null, false)]
    [InlineData("tc_sfc", "write", true)]
    [InlineData("tc_sfc", "read", false)]
    [InlineData("tc_task", "assign", true)]
    [InlineData("tc_workflow", "start", true)]
    [InlineData("Edit", null, true)]
    [InlineData("Bash", null, true)]
    [InlineData("Read", null, false)]
    [InlineData("Grep", null, false)]
    [InlineData("", null, false)]
    public void Changing_calls_are_recognised(string tool, string? action, bool writing) =>
        Assert.Equal(writing, ChatTurnActions.IsWriting(tool, action));

    [Fact]
    public void The_regenerate_question_lists_the_changing_calls()
    {
        var calls = new[]
        {
            new KeyValuePair<string, string>("tc_plc_read", "path=POUs^FB_A"),
            new KeyValuePair<string, string>("tc_plc_write", "path=POUs^FB_A"),
            new KeyValuePair<string, string>("tc_plc_write", "path=POUs^FB_B"),
            new KeyValuePair<string, string>("tc_sfc", "action=write, path=X"),
            new KeyValuePair<string, string>("tc_sfc", "action=read, path=X"),
        };
        Assert.Equal(new[] { "tc_plc_write ×2", "tc_sfc action=write" }, ChatTurnActions.WritingLines(calls));
        Assert.Empty(ChatTurnActions.WritingLines(calls.Take(1)));
    }

    [Fact]
    public void The_reasons_are_the_same_as_on_the_server() => Assert.Equal(TcAgent.Ratings.Reasons, ChatTurnActions.Reasons);

    [Fact]
    public void The_lesson_prompt_asks_before_saving()
    {
        var p = ChatTurnActions.LessonPrompt(new[] { "did not build" }, "FB_A missing");
        Assert.Contains("(did not build): FB_A missing", p);
        Assert.Contains("tc_ask_user before you save it with tc_lessons", p);
        Assert.Contains("English", p);
    }

    [Theory]
    [InlineData(0, "0:00")]
    [InlineData(7, "0:07")]
    [InlineData(83, "1:23")]
    [InlineData(754, "12:34")]
    [InlineData(3723, "1:02:03")]
    [InlineData(-5, "0:00")]
    public void The_elapsed_time_is_minutes_and_seconds(int seconds, string text) =>
        Assert.Equal(text, ChatTurnActions.Elapsed(TimeSpan.FromSeconds(seconds)));

    // ------------------------------------------------------------------ what a turn used (#603)
    static Dictionary<string, object> In(params string[] kv) => Enumerable.Range(0, kv.Length / 2).ToDictionary(i => kv[2 * i], i => (object)kv[2 * i + 1]);

    [Fact]
    public void Skills_and_lessons_the_turn_used()
    {
        var k = new ChatTurnActions.Knowledge();
        k.Note("tc_skills", In("action", "show", "name", "plc-debugging"), "text", true);
        k.Note("tc_skills", In("action", "show", "name", "PLC-debugging"), "text", true);          // once
        k.Note("tc_skills", In("action", "show", "name", "missing"), "Skill not found", false);
        k.Note("tc_skills", In("action", "list"), "plc-code-review", true);
        k.Note("Skill", In("skill", "plc-fix-compile"), "", true);
        k.Note("Read", In("file_path", @"C:\Users\me\.claude\skills\twincat-tcagent\SKILL.md"), "", true);
        Assert.Equal(new[] { "plc-debugging", "plc-fix-compile", "twincat-tcagent" }, k.Skills);

        k.Note("tc_lessons", In("action", "search", "query", "x"), "[L20261101-155706] Names clash  (personal)\n  Symptom: [81] errors\n[L-ab12] Other  (team)", true);
        k.Note("tc_lessons", In("action", "list"), "2 lessons:\n  [L20260101-000000] Title", true);
        k.Note("tc_lessons", In("action", "add"), "Lesson saved: [L20261218-100000] New\nSimilar lessons exist:\n  [L20260202-000000] Old", true);
        k.Note("tc_check", null, "ERROR C0032\n\nKnown solutions from earlier sessions (tc_lessons) - check whether they apply:\n[L20261123-190830] ADS 1810  (personal)", false);
        Assert.Equal(new[] { "L20261101-155706", "L-ab12", "L20261123-190830" }, k.Lessons);
        k.NewTurn();
        Assert.Empty(k.Skills); Assert.Empty(k.Lessons);
    }

    [Fact]
    public void The_workflow_step_goes_on_over_turns_until_the_workflow_ends()
    {
        var k = new ChatTurnActions.Knowledge();
        k.Note("tc_workflow", In("action", "start", "name", "new-feature"), "Workflow new-feature\n[>] requirements (requires spec-ok)\r\n[ ] code", true);
        Assert.Equal("requirements", k.Step);
        k.Note("tc_workflow", In("action", "step"), "Workflow new-feature\n[x] requirements\r\n[>] change-plan\r\n[ ] code", true);
        k.NewTurn();
        Assert.Equal("change-plan", k.Step);                       // no call in this turn
        k.Note("tc_workflow", In("action", "finish"), "Workflow new-feature finished", true);
        Assert.Equal("change-plan", k.Step);
        k.NewTurn();
        Assert.Null(k.Step);
    }
}
