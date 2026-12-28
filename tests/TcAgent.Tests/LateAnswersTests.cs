// Answers to question cards that nobody collected (TcAgent-internal#680)
using TcAgentBridge;
using Xunit;

namespace TcAgent.Tests;

public class LateAnswersTests
{
    static Dictionary<string, object> A(string q, string a) => new() { [q] = a };

    [Fact]
    public void An_answer_nobody_collected_becomes_one_message()
    {
        var l = new LateAnswers();
        l.Asked("q1");
        Assert.True(l.Knows("q1"));
        Assert.Null(l.TakeMessage());                   // still open
        l.Answered("q1", A("Which axis?", "X"));
        Assert.Equal("My answer to your question:\n- Which axis? → X", l.TakeMessage());
        Assert.Null(l.TakeMessage());                   // only once
    }

    [Fact]
    public void An_answer_the_agent_got_is_not_sent_again()
    {
        var l = new LateAnswers();
        l.Asked("q1"); l.Answered("q1", A("Which axis?", "X")); l.Taken("q1");
        Assert.Null(l.TakeMessage());
        l.Asked("q2"); l.Taken("q2"); l.Answered("q2", A("B?", "Y"));     // the two signals may cross
        Assert.Null(l.TakeMessage());
    }

    [Fact]
    public void Several_answers_go_together_and_open_cards_stay()
    {
        var l = new LateAnswers();
        l.Asked("q1"); l.Asked("q2"); l.Asked("q3");
        l.Answered("q2", A("B?", "2")); l.Answered("q1", A("A?", "1"));
        Assert.Equal("My answers to your questions:\n- A? → 1\n- B? → 2", l.TakeMessage());
        Assert.True(l.Knows("q3"));
    }

    [Fact]
    public void Skip_stop_new_chat_and_other_clients_send_nothing()
    {
        var l = new LateAnswers();
        l.Asked("q1"); l.Answered("q1", null);                            // Skip
        l.Asked(null!); l.Answered(null!, A("A?", "1"));                   // a question of another client has no id
        l.Answered("unknown", A("A?", "1"));
        Assert.Null(l.TakeMessage());
        l.Asked("q2"); l.Asked("q3"); l.Answered("q2", A("B?", "2"));
        Assert.True(l.DropAnswered());                                    // Stop
        Assert.False(l.DropAnswered());
        Assert.Null(l.TakeMessage());
        l.Answered("q3", A("C?", "3"));                                   // answered after Stop: passed on
        Assert.NotNull(l.TakeMessage());
        l.Asked("q4"); l.Clear(); l.Answered("q4", A("D?", "4"));         // New chat
        Assert.Null(l.TakeMessage());
    }
}
