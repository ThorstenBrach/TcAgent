// The saved conversations of the web Advisor chat (TcAgent-internal#697).
// SPDX-License-Identifier: MIT
using System.Text.Json.Nodes;
using TcAgent;
using Xunit;

public sealed class DiagConversationsTests : IDisposable
{
    readonly string root = Path.Combine(Path.GetTempPath(), "conv-" + Guid.NewGuid().ToString("N"));
    readonly DiagConversations store;
    static readonly DateTime T = DateTime.Now;
    const string A1 = "11111111-1111-1111-1111-111111111111", A2 = "22222222-2222-2222-2222-222222222222";

    public DiagConversationsTests() => store = new DiagConversations(root);
    public void Dispose() { if (Directory.Exists(root)) Directory.Delete(root, true); }

    void Talk(string owner, string id, string q, string a, string agent = A1, DateTime? at = null)
    {
        var n = store.Asked(owner, id, q, at ?? T);
        store.Answered(owner, id, n, new[] { new JsonObject { ["q"] = q, ["a"] = a, ["look"] = 3, ["seconds"] = 1.5, ["turn"] = "t-" + q.Length } }, agent, at ?? T);
    }

    [Fact]
    public void A_conversation_is_named_after_its_first_question_and_keeps_its_answers()
    {
        Talk("pc", "session-1", "Why does\n the clamp wait?", "No pressure.");
        Talk("pc", "session-1", "And now?", "Still none.", A2);
        var c = store.Get("pc", "session-1");
        Assert.Equal("Why does the clamp wait?", c["title"]!.ToString());
        Assert.Equal(2, ((JsonArray)c["items"]).Count);
        Assert.Equal("Still none.", c["items"]![1]!["a"]!.ToString());
        Assert.Equal(new[] { A1, A2 }, DiagConversations.Agents(c));
        Assert.True(store.Rated("pc", "session-1", "t-8", "up"));
        Assert.Equal("up", DiagConversations.ItemOf(store.Get("pc", "session-1"), "t-8")["rating"]!.ToString());
    }

    [Fact]
    public void Nobody_reaches_the_conversations_of_another_owner()
    {
        string a = DiagConversations.OwnerOf(true, new string('a', 32)), b = DiagConversations.OwnerOf(true, new string('b', 32));
        Assert.NotEqual(a, b);
        Assert.Equal("pc", DiagConversations.OwnerOf(false, new string('a', 32)));
        Assert.Null(DiagConversations.OwnerOf(true, null));
        Assert.Null(DiagConversations.OwnerOf(true, "../pc"));
        Talk(a, "session-1", "Question", "Answer");
        foreach (var other in new[] { b, "pc", null })
        {
            Assert.Empty(store.List(other)); Assert.Null(store.Get(other, "session-1")); Assert.Null(store.Delete(other, "session-1"));
            Assert.False(store.Rename(other, "session-1", "x"));
        }
        Assert.Single(store.List(a));
        Assert.Equal(-1, store.Asked(null, "session-1", "Question", T));
    }

    [Theory]
    [InlineData("../pc/session-1")]
    [InlineData("short")]
    [InlineData("session-1\n")]
    [InlineData(null)]
    public void Only_an_id_is_an_id(string id) { Assert.False(DiagConversations.IsId(id)); Assert.Null(store.Delete("pc", id)); }

    [Fact]
    public void The_list_is_sorted_and_searched_in_the_texts()
    {
        Talk("pc", "session-1", "Clamp waits", "The pressure switch reports 3 bar", at: T.AddHours(-2));
        Talk("pc", "session-2", "Door open", "Close it", at: T.AddHours(-1));
        Assert.Equal(new[] { "session-2", "session-1" }, store.List("pc").Select(c => c["id"]!.ToString()));
        Assert.Equal("session-1", Assert.Single(store.List("pc", "PRESSURE clamp"))["id"]!.ToString());
        Assert.Empty(store.List("pc", "pressure door"));
        store.Rename("pc", "session-1", "  Station 3  ");
        Assert.Equal("Station 3", store.List("pc").Single(c => c["id"]!.ToString() == "session-1")["title"]!.ToString());
        Assert.Throws<ArgumentException>(() => store.Rename("pc", "session-1", " "));
        Assert.NotNull(store.Delete("pc", "session-1"));
        Assert.Single(store.List("pc"));
    }

    [Fact]
    public void Old_ones_go_with_the_next_new_one()
    {
        Talk("pc", "session-1", "Old", "Answer");
        File.SetLastWriteTime(Path.Combine(root, "pc", "session-1.json"), T.AddDays(-DiagConversations.KeepDays - 1));
        Talk("pc", "session-2", "New", "Answer");
        Assert.Equal("session-2", Assert.Single(store.List("pc"))["id"]!.ToString());
    }

    [Fact]
    public void Without_its_session_the_last_answers_go_in_front()
    {
        for (int i = 0; i < 30; i++) Talk("pc", "session-1", "Question " + i, new string('x', 2000));
        var t = DiagConversations.Recall(store.Get("pc", "session-1"));
        Assert.Contains("Question 29", t); Assert.DoesNotContain("Question 2\n", t);
        Assert.True(t.Length < DiagConversations.MaxRecall + 500);
        Assert.Equal("", DiagConversations.Recall(null));
        Assert.True(store.ForgetAgents("pc", "session-1")); Assert.Empty(DiagConversations.Agents(store.Get("pc", "session-1")));
    }

    [Fact]
    public void A_session_is_resumed_and_compacted_by_its_id_only()
    {
        Assert.Contains("--resume " + A1 + " ", DiagRequests.ClaudeArgs("m.json", "p", A1));
        Assert.DoesNotContain("--resume", DiagRequests.ClaudeArgs("m.json", "p", "x & del"));
        Assert.DoesNotContain("--disable-slash-commands", DiagRequests.ClaudeCompactArgs(A1));
        Assert.Throws<ArgumentException>(() => DiagRequests.ClaudeCompactArgs("x"));
        Assert.True(DiagRequests.CompactLine("{\"type\":\"system\",\"subtype\":\"compact_boundary\",\"session_id\":\"" + A2 + "\"}").Done);
        Assert.Equal((null, false, true, "Not enough messages"), DiagRequests.CompactLine("{\"type\":\"result\",\"is_error\":true,\"result\":\"Not enough messages\"}"));
        Assert.Equal(default, DiagRequests.CompactLine("no json"));
    }
}
