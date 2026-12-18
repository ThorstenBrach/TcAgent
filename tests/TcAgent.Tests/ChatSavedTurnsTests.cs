// The action bar under the answers of a saved conversation (TcAgent-internal#579)
using TcAgentBridge;
using Xunit;

namespace TcAgent.Tests;

public class ChatSavedTurnsTests
{
    static ChatHistory.Entry E(string type, params (string, object)[] data) => new() { Type = type, Data = data.ToDictionary(d => d.Item1, d => d.Item2) };
    static List<SavedTurn> From(params ChatHistory.Entry[] e) => SavedTurn.From(new ChatHistory.Conversation { Entries = e.ToList() });

    [Fact]
    public void Each_question_has_its_calls_workflow_and_knowledge()
    {
        var t = From(E("start"),
            E("question", ("text", "Find the fault"), ("turn", "t1"), ("where", "MAIN")), E("session", ("id", "s1")),
            E("tool", ("name", "tc_plc_write"), ("action", "")), E("answer", ("text", "Done"), ("workflow", "bug-fix"), ("step", "check")),
            E("knowledge", ("loaded", "skills/plc-debugging=abc;lessons/L20260101-1=")),
            E("question", ("text", "And with plc-debugging?"), ("turn", "t2")), E("tool", ("name", "tc_sfc"), ("action", "read")), E("answer", ("text", "Yes")),
            E("question", ("text", "Thanks"), ("turn", "t3")), E("stopped"));
        Assert.Equal(new[] { "t1", "t2", "t3" }, t.Select(x => x.Id));
        Assert.Equal(new[] { "plc-debugging" }, t[0].Skills);
        Assert.Equal(new[] { "L20260101-1" }, t[0].Lessons);
        Assert.Equal("abc", t[0].Hashes["skills/plc-debugging"]);
        Assert.Empty(t[0].Earlier);
        Assert.Equal(("bug-fix", "check", true), (t[0].Workflow, t[0].Step, t[0].HadContext));
        Assert.Equal(new[] { "skills/plc-debugging" }, t[1].Earlier);          // named, loaded by the question before
        Assert.Equal("abc", t[1].Hashes["skills/plc-debugging"]);
        Assert.False(t[1].HadContext);
        Assert.Empty(t[2].Skills);
        Assert.True(t[2].Stopped);
    }

    [Fact]
    public void Another_session_does_not_know_what_the_one_before_loaded()
    {
        var t = From(E("question", ("text", "a"), ("turn", "t1")), E("session", ("id", "s1")), E("knowledge", ("loaded", "skills/plc-debugging=abc")),
                     E("question", ("text", "plc-debugging"), ("turn", "t2")), E("session", ("id", "s2")));
        Assert.Empty(t[1].Skills);
    }

    [Fact]
    public void Regenerate_asks_when_something_changed_or_may_have()
    {
        KeyValuePair<string, string>[] C(string tool, string args) => new[] { new KeyValuePair<string, string>(tool, args) };
        Assert.Null(SavedTurn.RegenerateQuestion(C("tc_sfc", "action=read"), true, false));
        Assert.Null(SavedTurn.RegenerateQuestion(C("Read", ""), false, false));
        Assert.Contains("changed things: tc_sfc action=write.", SavedTurn.RegenerateQuestion(C("tc_sfc", "action=write"), true, false));
        Assert.Contains("may have changed things (tc_sfc)", SavedTurn.RegenerateQuestion(C("tc_sfc", ""), false, false));
        Assert.Contains("not sent again", SavedTurn.RegenerateQuestion(C("Read", ""), true, true));
    }

    [Fact]
    public void A_question_of_an_old_file_has_no_id_and_unknown_actions()
    {
        var t = Assert.Single(From(E("question", ("text", "a")), E("tool", ("name", "tc_sfc"), ("ok", true)), E("answer", ("text", "b"))));
        Assert.Null(t.Id);
        Assert.False(t.ActionsKnown);
    }

    [Fact]
    public void The_current_ratings_of_one_conversation_come_back()
    {
        var lines = new[]
        {
            "{\"kind\":\"rating\",\"turn\":\"t1\",\"value\":\"up\",\"time\":\"2026-01-01T10:00:00\",\"conversation\":\"c1\",\"skills\":[\"a\"]}",
            "{\"kind\":\"rating\",\"turn\":\"t2\",\"value\":\"up\",\"time\":\"2026-01-01T10:00:00\",\"conversation\":\"c1\"}",
            "{\"kind\":\"rating\",\"turn\":\"t2\",\"value\":\"clear\",\"time\":\"2026-01-01T11:00:00\",\"conversation\":\"c1\"}",
            "{\"kind\":\"rating\",\"turn\":\"t3\",\"value\":\"down\",\"time\":\"2026-01-01T10:00:00\",\"conversation\":\"c2\"}"
        };
        var r = Assert.Single(Ratings.OfConversation(lines, "c1"));
        Assert.Equal("t1", r.Key);
        Assert.Equal("a", (string?)r.Value!["skills"]![0]);
    }
}
