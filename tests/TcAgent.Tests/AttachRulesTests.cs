// Tests for the binding of a session to its IDE (AttachRules.cs, #421): the bound target is found again only as the same
// process or the same solution, never as "the other open IDE"; expectSolution matching.
//
// SPDX-License-Identifier: MIT
using Xunit;

namespace TcAgent.Tests;

public sealed class AttachRulesTests
{
    const string A = @"D:\Work\MachineA\MachineA.sln", B = @"D:\Work\MachineB\MachineB.sln";

    static List<(int Pid, string Solution)> Running(params (int, string)[] i) => i.ToList();

    [Fact]
    public void ClosedIdeIsGoneEvenIfAnotherIsOpen()
    {
        // tc_attach pid=100 (MachineA) - that IDE was closed, only MachineB (pid 200) runs
        Assert.Equal(-1, AttachRules.FindBound(Running((200, B)), 100, A));
        // explicit attach by pid that failed: nothing but the pid is known
        Assert.Equal(-1, AttachRules.FindBound(Running((200, B)), 100, null));
        // explicit attach by a part of the path that matches nothing
        Assert.Equal(-1, AttachRules.FindBound(Running((200, B)), 0, "MachineA"));
    }

    [Fact]
    public void SameProcessOrSameSolutionIsFoundAgain()
    {
        Assert.Equal(1, AttachRules.FindBound(Running((200, B), (100, A)), 100, A));
        // the user restarted the IDE: new pid, same solution
        Assert.Equal(0, AttachRules.FindBound(Running((300, A), (200, B)), 100, A));
        // the chat's own IDE (TCAGENT_VS_PID) without a known solution
        Assert.Equal(0, AttachRules.FindBound(Running((100, ""), (200, B)), 100, null));
        // a part of the path, unique
        Assert.Equal(1, AttachRules.FindBound(Running((200, B), (300, A)), 0, "MachineA"));
    }

    [Fact]
    public void SameProcessWithAnotherSolutionIsNotTheTarget()
    {
        // pid 100 now shows MachineB: not the bound solution - and MachineA is open nowhere
        Assert.Equal(-1, AttachRules.FindBound(Running((100, B)), 100, A));
        // ... but it is open in another (restarted) IDE
        Assert.Equal(1, AttachRules.FindBound(Running((100, B), (300, A)), 100, A));
    }

    [Fact]
    public void AmbiguousPartIsNotGuessed()
    {
        Assert.Equal(-1, AttachRules.FindBound(Running((100, A), (200, B)), 0, "Machine"));
    }

    [Theory]
    [InlineData(A, A, true)]
    [InlineData(A, @"d:\work\machinea\MACHINEA.SLN", true)]
    [InlineData(A, "MachineA", true)]
    [InlineData(A, "MachineA.sln", true)]
    [InlineData(A, @"D:\Work\MachineA", true)]
    [InlineData(A, @"D:\Work\MachineA\", true)]
    [InlineData(A, "MachineB", false)]
    [InlineData(A, B, false)]
    [InlineData(A, @"D:\Work", false)]
    [InlineData("", "MachineA", false)]
    [InlineData(A, "", true)]
    public void ExpectSolution(string current, string expected, bool ok) =>
        Assert.Equal(ok, AttachRules.SolutionMatches(current, expected));

    // TcAgent#10: Codex starts TcAgent anew per question; "switch to Config mode" with a target named attaches to no IDE before
    // it asks, and with two IDEs open nobody could be asked
    [Theory]
    [InlineData(100, "200", 100)]   // attached: that IDE
    [InlineData(0, "200", 200)]     // the IDE of the chat
    [InlineData(0, null, 300)]      // variable not handed on: the parent process with a bridge
    [InlineData(0, "", 300)]
    public void QuestionGoesToTheIdeOfTheChat(int attached, string chatIde, int expected) =>
        Assert.Equal(expected, AttachRules.QuestionIde(attached, chatIde, new[] { 11, 12, 300, 13 }, new[] { 200, 300 }));

    [Fact]
    public void QuestionHasNoIdeOutsideTheChat() =>
        Assert.Equal(0, AttachRules.QuestionIde(0, null, new[] { 11, 12 }, new[] { 200, 300 }));

    [Fact]
    public void MessagesNameTheTargetAndTheOpenIdes()
    {
        var m = AttachRules.GoneMessage(100, A, Running((200, B)));
        Assert.Contains("no longer running", m);
        Assert.Contains(A + ", pid 100", m);
        Assert.Contains("pid=200  " + B, m);
        Assert.Contains("(no IDE is running now)", AttachRules.GoneMessage(100, null, Running()));
        Assert.Contains("connected automatically to " + A + " (pid 100)", AttachRules.AutoNote(100, A));
    }
}
