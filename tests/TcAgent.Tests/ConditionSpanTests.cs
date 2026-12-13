// Tests for the condition at the cursor of the logic diagram (vsbridge/ConditionSpan.cs): an input of a call shows the
// expression after := of the parameter, not the whole call - internal ticket #547.
//
// SPDX-License-Identifier: MIT
using TcAgentBridge;
using Xunit;

namespace TcAgent.Tests;

public sealed class ConditionSpanTests
{
    const string Code =
        "Power(\n" +
        "    Axis            := Axis,\n" +
        "    Enable          := Enable,\n" +
        "    Override        := 100 );\n" +
        "\n" +
        "Halt(\n" +
        "    Axis    := Axis,\n" +
        "    Execute := NOT Run AND NOT JogForward AND NOT JogBackward AND Power.Status );\n" +
        "\n" +
        "Jog(\n" +
        "    Axis        := Axis,\n" +
        "    JogForward  := JogForward AND NOT JogBackward AND NOT Run AND Power.Status, // only in manual mode\n" +
        "    JogBackward := JogBackward AND NOT JogForward AND NOT Run AND Power.Status,\n" +
        "    Done        => JogDone );\n" +
        "\n" +
        "Busy := Halt.Busy OR Jog.Busy;\n";

    static int At(string marker, int offset = 0) => Code.IndexOf(marker, StringComparison.Ordinal) + offset;

    static void Check((string Cond, int Line, int Start, int Length) s, string expected, int line)
    {
        Assert.Equal(expected, s.Cond);
        Assert.Equal(line, s.Line);
        Assert.Equal(expected, Code.Substring(s.Start, s.Length));
    }

    [Fact]
    public void InputLineOfCall_GivesTheExpressionAfterAssign()
        => Check(ConditionSpan.At(Code, At("NOT Run AND NOT JogForward", 5), null), "NOT Run AND NOT JogForward AND NOT JogBackward AND Power.Status", 7);

    [Fact]
    public void CaretOnTheCallName_GivesTheFirstInputWithLogic()
        => Check(ConditionSpan.At(Code, At("Halt(", 2), null), "NOT Run AND NOT JogForward AND NOT JogBackward AND Power.Status", 7);

    [Fact]
    public void CaretOnAnInputWithoutLogic_GivesTheFirstInputWithLogic()
        => Check(ConditionSpan.At(Code, At("Axis    := Axis", 3), null), "NOT Run AND NOT JogForward AND NOT JogBackward AND Power.Status", 7);

    [Fact]
    public void SecondInput_IsChosenByTheCaret_AndItsCommentIsLeftOut()
    {
        Check(ConditionSpan.At(Code, At("JogBackward := JogBackward", 20), null), "JogBackward AND NOT JogForward AND NOT Run AND Power.Status", 12);
        Check(ConditionSpan.At(Code, At("JogForward  := JogForward", 20), null), "JogForward AND NOT JogBackward AND NOT Run AND Power.Status", 11);
    }

    [Fact]
    public void CallWithoutLogic_IsNoCondition()
        => Assert.Null(ConditionSpan.At(Code, At("Enable          :=", 3), null).Cond);

    [Fact]
    public void BooleanAssignment_StaysAsBefore()
        => Check(ConditionSpan.At(Code, At("Busy := ", 2), null), "Busy := Halt.Busy OR Jog.Busy;", 15);

    [Fact]
    public void AssignmentWithACallInIt_IsNoCallStatement()
    {
        const string text = "x := F(a := b AND c) AND d;\n";
        var s = ConditionSpan.At(text, 2, null);
        Assert.Equal("x := F(a := b AND c) AND d;", s.Cond);
    }

    [Fact]
    public void IfCondition_StaysAsBefore()
    {
        const string text = "IF a AND b THEN\n    Halt(Execute := c AND d);\nEND_IF\n";
        Assert.Equal("IF a AND b THEN", ConditionSpan.At(text, 4, null).Cond);
        Assert.Equal("c AND d", ConditionSpan.At(text, text.IndexOf("c AND", StringComparison.Ordinal), null).Cond);
    }
}
