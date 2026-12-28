// Messages into the running answer of Claude Code (TcAgent-internal#681): when is a turn of the chat over?
using System.Text.Json.Nodes;
using TcAgent;
using Xunit;

namespace TcAgent.Tests;

public class InjectedMessagesTests
{
    /// <summary>A turn whose question (id q) Claude Code has started.</summary>
    static InjectedMessages Running()
    {
        var m = new InjectedMessages();
        m.Begin();
        Assert.Equal((false, false), Event(m, "q", "started"));
        return m;
    }

    static (bool Read, bool Over) Event(InjectedMessages m, string id, string state)
    {
        m.Lifecycle(id, state, out var read, out var over);
        return (read, over);
    }

    [Fact]
    public void A_message_read_during_the_answer_ends_with_its_result()
    {
        var m = Running();
        Assert.True(m.Add("a"));
        Assert.Equal((false, false), Event(m, "a", "queued"));
        Assert.Equal((true, false), Event(m, "a", "started"));
        Assert.Empty(m.Unread());
        Assert.True(m.Result());
        Assert.False(m.Add("b"));                       // over: this one is a question of its own
    }

    [Fact]
    public void A_message_that_came_too_late_gets_an_answer_of_its_own_first()
    {
        var m = Running();
        m.Add("a"); m.Add("b");
        Assert.False(m.Result());                       // the first answer; a and b are still to come
        Assert.Equal((true, false), Event(m, "a", "started"));
        Assert.Equal((true, false), Event(m, "b", "started"));
        Assert.True(m.Result());
    }

    [Fact]
    public void Stop_takes_unread_messages_back_and_ends_the_turn()
    {
        var m = Running();
        m.Add("a"); m.Add("b");
        Event(m, "a", "started");
        Assert.Equal(new[] { "b" }, m.Unread());
        Assert.Equal((false, false), Event(m, "b", "cancelled"));
        Assert.True(m.Result());

        // the other order: the result first
        m = Running();
        m.Add("a");
        Assert.False(m.Result());
        Assert.Equal((false, true), Event(m, "a", "cancelled"));
    }

    [Fact]
    public void An_older_Claude_Code_takes_none()
    {
        var m = new InjectedMessages();
        m.Begin();
        Assert.Null(m.Supported);
        Assert.False(m.Add("a"));
        Assert.True(m.Result());
        Assert.False(m.Supported);
        m.Begin();
        Assert.False(m.Add("a"));
    }

    [Fact]
    public void The_lines_for_Claude_Code()
    {
        Assert.Equal("u1", JsonNode.Parse(DiagRequests.ClaudeUserLine("x", "u1"))!["uuid"]!.ToString());
        Assert.Null(JsonNode.Parse(DiagRequests.ClaudeUserLine("x"))!["uuid"]);
        var stop = DiagRequests.ClaudeStopLines(new[] { "a", "b" }).Split('\n').Select(l => JsonNode.Parse(l)!["request"]!).ToList();
        Assert.Equal(new[] { "cancel_async_message", "cancel_async_message", "interrupt" }, stop.Select(r => r["subtype"]!.ToString()));      // in this order
        Assert.Equal("b", stop[1]["message_uuid"]!.ToString());
        Assert.Equal(("a", "started"), DiagRequests.ClaudeLifecycle("{\"type\":\"command_lifecycle\",\"command_uuid\":\"a\",\"state\":\"started\"}"));
        Assert.Null(DiagRequests.ClaudeLifecycle("{\"type\":\"user\",\"message\":{\"content\":\"\\\"command_lifecycle\\\"\"}}"));
        Assert.Null(DiagRequests.ClaudeLifecycle("{\"type\":\"result\"}"));
    }

    [Fact]
    public void The_history_keeps_an_added_message_with_its_question()
    {
        var file = Path.Combine(Path.GetTempPath(), "tcagent-added-" + Guid.NewGuid().ToString("N") + ".jsonl");
        try
        {
            void Put(string type, string text) => ChatHistory.Append(file, type, new Dictionary<string, object> { ["text"] = text });
            Put("question", "Add a timeout"); Put("added", "Use 8 s"); Put("answer", "Done, 8 s"); Put("question", "Next"); Put("answer", "OK");
            var c = ChatHistory.Load(file);
            var pairs = c.Pairs();
            Assert.Equal(2, pairs.Count);
            Assert.Equal("Add a timeout\n\n+ Use 8 s", pairs[0].Key);
            Assert.Equal("Done, 8 s", pairs[0].Value);
            Assert.Contains("User (added while the agent worked): Use 8 s", ChatHistory.Format(c));
        }
        finally { File.Delete(file); }
    }
}
