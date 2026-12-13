// Tests for the variable of the Inline-Scope at the cursor (vsbridge/ScopeVariable.cs): a formal parameter of a call is
// the parameter of the called instance - internal ticket #550.
//
// SPDX-License-Identifier: MIT
using TcAgentBridge;
using Xunit;

namespace TcAgent.Tests;

public sealed class ScopeVariableTests
{
    const string Code =
        "Power(\n" +
        "    Axis            := Axis,\n" +
        "    Enable          := Enable, // power on\n" +
        "    Override        := 100.0 );\n" +
        "\n" +
        "Axes[i].Jog(JogForward := Forward AND NOT Run, Done => JogDone);\n" +
        "\n" +
        "IF Run THEN\n" +
        "    Speed := Velocity;\n" +
        "END_IF\n" +
        "Total := Limit(MN := 0, IN := Speed, MX := 10);\n";

    static string At(string marker, int offset = 1) => ScopeVariable.At(Code, Code.IndexOf(marker, StringComparison.Ordinal) + offset);

    [Fact]
    public void FormalInput_IsTheInputOfTheInstance()
    {
        Assert.Equal("Power.Override", At("Override"));
        Assert.Equal("Power.Axis", At("Axis   "));
    }

    [Fact]
    public void FormalInput_AfterALineComment()
        => Assert.Equal("Power.Override", At("Override", 4));

    [Fact]
    public void ActualParameter_StaysItsOwnVariable()
    {
        Assert.Equal("Enable", At(":= Enable", 5));
        Assert.Equal("Forward", At("Forward AND", 2));
    }

    [Fact]
    public void FormalInputAndOutput_OfAnIndexedInstance()
    {
        Assert.Equal("Axes[i].Jog.JogForward", At("JogForward :="));
        Assert.Equal("Axes[i].Jog.Done", At("Done =>"));
        Assert.Equal("JogDone", At("JogDone"));
    }

    [Fact]
    public void PlainAssignment_IsNoFormalParameter()
    {
        Assert.Equal("Speed", At("Speed :="));
        Assert.Equal("Total", At("Total :="));
    }

    [Fact]
    public void ChainsAndKeywords_StayAsBefore()
    {
        Assert.Equal("Axes[i].Jog", At("Jog("));
        Assert.Null(At("THEN"));
    }
}
