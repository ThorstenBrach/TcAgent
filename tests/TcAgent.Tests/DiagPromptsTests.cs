using System;
using System.IO;
using System.Linq;
using Xunit;

namespace TcAgent.Tests;

public class DiagPromptsTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "tcagent-prompts-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { try { Directory.Delete(dir, true); } catch { } }

    [Fact]
    public void AQuestionIsKeptReplacedAndDeletedByItsName()
    {
        Assert.Empty(DiagPrompts.List(dir));
        DiagPrompts.Save(dir, " Start ", "Why does the station not start?");
        DiagPrompts.Save(dir, "Air", "Is the air pressure ok?");
        DiagPrompts.Save(dir, "start", "Why does station {station} not start?");
        Assert.Equal(new[] { "Air", "start" }, DiagPrompts.List(dir).Select(p => p.Name));
        Assert.Contains("{station}", DiagPrompts.List(dir)[1].Text);
        DiagPrompts.Delete(dir, "START");
        Assert.Single(DiagPrompts.List(dir));
        Assert.Throws<ArgumentException>(() => DiagPrompts.Delete(dir, "start"));
    }

    [Fact]
    public void ANameAndAQuestionOfALimitedLengthAreNeeded()
    {
        Assert.Throws<ArgumentException>(() => DiagPrompts.Save(dir, " ", "x"));
        Assert.Throws<ArgumentException>(() => DiagPrompts.Save(dir, "x", ""));
        Assert.Throws<ArgumentException>(() => DiagPrompts.Save(dir, new string('x', DiagPrompts.MaxNameChars + 1), "x"));
        Assert.Throws<ArgumentException>(() => DiagPrompts.Save(dir, "x", new string('x', DiagRequests.MaxChatQuestionChars + 1)));
    }

    [Fact]
    public void TheyAreNotListedAsPages()
    {
        DiagPrompts.Save(dir, "Air", "Is the air pressure ok?");
        Assert.Empty(DiagPages.List(dir));
    }

    [Fact]
    public void EntriesThatAreNoQuestionAreLeftOut()
    {
        DiagPrompts.Save(dir, "Air", "ok?");
        File.WriteAllText(Path.Combine(dir, "prompts", "prompts.json"), "[{\"name\":\"a\",\"text\":\"b\"},{\"name\":1},\"x\"]");
        Assert.Equal("a", Assert.Single(DiagPrompts.List(dir)).Name);
    }
}
