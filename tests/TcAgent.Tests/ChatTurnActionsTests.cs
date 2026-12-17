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
}
