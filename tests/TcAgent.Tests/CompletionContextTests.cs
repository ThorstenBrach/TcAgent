// Tests for the project types given to the inline completion model (internal#612, src/CompletionContext.cs): reading
// object files, picking the types the code uses with their sub-structures, and finding members a suggestion invents.
//
// SPDX-License-Identifier: MIT
using Xunit;

namespace TcAgent.Tests;

public sealed class CompletionContextTests
{
    static string Dut(string name, string decl) =>
        $"<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<TcPlcObject Version=\"1.1.0.1\">\n  <DUT Name=\"{name}\" Id=\"{{0}}\">\n    <Declaration><![CDATA[{decl}]]></Declaration>\n  </DUT>\n</TcPlcObject>";

    const string FbFile = """
        <?xml version="1.0" encoding="utf-8"?>
        <TcPlcObject Version="1.1.0.1">
          <POU Name="MotorFB" Id="{1}" SpecialFunc="None">
            <Declaration><![CDATA[FUNCTION_BLOCK MotorFB EXTENDS BaseFB
        VAR_INPUT
          /// Start the motor
          Start : BOOL;
          Speed : LREAL := 0.0;
        END_VAR
        VAR_OUTPUT
          Running : BOOL;
          Status : MotorStatus;
        END_VAR
        VAR
          internalTimer : TON;
        END_VAR]]></Declaration>
            <Implementation><ST><![CDATA[]]></ST></Implementation>
            <Method Name="Reset" Id="{2}">
              <Declaration><![CDATA[METHOD Reset : BOOL
        VAR_INPUT
          Force : BOOL;
        END_VAR]]></Declaration>
            </Method>
            <Method Name="Secret" Id="{3}">
              <Declaration><![CDATA[METHOD PRIVATE Secret : BOOL]]></Declaration>
            </Method>
            <Property Name="Ready" Id="{4}">
              <Declaration><![CDATA[PROPERTY Ready : BOOL]]></Declaration>
            </Property>
          </POU>
        </TcPlcObject>
        """;

    static PlcTypeIndex Index()
    {
        var idx = new PlcTypeIndex();
        foreach (var t in PlcTypeIndex.ParseFile(Dut("MotorStatus", "TYPE MotorStatus :\nSTRUCT\n  Error : BOOL;\n  Code : UDINT;\n  Detail : ErrorDetail;\nEND_STRUCT\nEND_TYPE"))) idx.Add(t);
        foreach (var t in PlcTypeIndex.ParseFile(Dut("ErrorDetail", "TYPE ErrorDetail :\nSTRUCT\n  Text : STRING(80);\n  Values : ARRAY [0..7] OF INT;\nEND_STRUCT\nEND_TYPE"))) idx.Add(t);
        foreach (var t in PlcTypeIndex.ParseFile(Dut("MachineState", "TYPE MachineState :\n(\n  Idle := 0,\n  Running,\n  Error\n) INT;\nEND_TYPE"))) idx.Add(t);
        foreach (var t in PlcTypeIndex.ParseFile(Dut("Unused", "TYPE Unused :\nSTRUCT\n  X : INT;\nEND_STRUCT\nEND_TYPE"))) idx.Add(t);
        foreach (var t in PlcTypeIndex.ParseFile(FbFile)) idx.Add(t);
        foreach (var t in PlcTypeIndex.ParseFile("<TcPlcObject><GVL Name=\"Plant\" Id=\"{5}\"><Declaration><![CDATA[{attribute 'qualified_only'}\nVAR_GLOBAL\n  Conveyor : MotorFB;\n  Mode : MachineState;\nEND_VAR]]></Declaration></GVL></TcPlcObject>")) idx.Add(t);
        return idx;
    }

    [Fact]
    public void Object_files_give_structures_enums_and_the_interface_of_function_blocks()
    {
        var idx = Index();
        Assert.Equal("STRUCT", idx.Types["MotorStatus"].Kind);
        Assert.Equal("ErrorDetail", idx.Types["MotorStatus"].Members["Detail"]);
        Assert.Equal("ENUM", idx.Types["MachineState"].Kind);
        Assert.Contains("Running", idx.Types["MachineState"].Members.Keys);

        var fb = idx.Types["MotorFB"];
        Assert.Equal("BaseFB", fb.Extends);
        // inputs, outputs, public methods and properties - not the internal variables or private methods
        Assert.Equal(new[] { "Ready", "Reset", "Running", "Speed", "Start", "Status" }, fb.Members.Keys.OrderBy(k => k));
        Assert.Contains("METHOD Reset : BOOL (Force : BOOL)", fb.Text);
        Assert.DoesNotContain("internalTimer", fb.Text);
        Assert.Equal("Plant", idx.Globals["Conveyor"].Gvl);
    }

    [Fact]
    public void Context_holds_the_types_the_code_uses_with_sub_structures_and_globals()
    {
        var idx = Index();
        var decl = "PROGRAM Main\nVAR\n  Pump : MotorFB;\n  Count : INT;\nEND_VAR";
        var code = "Pump(Start := TRUE);\nIF (Pump.Status.Error)\nTHEN\n  Plant.Mode := MachineState.Error;\nEND_IF";
        var text = idx.Context(decl, code, code, 4000, out var names);
        Assert.Contains("MotorFB", names);
        Assert.Contains("MotorStatus", names);
        Assert.Contains("ErrorDetail", names);     // sub-structure of a member
        Assert.Contains("MachineState", names);
        Assert.DoesNotContain("Unused", names);
        Assert.Contains("Mode : MachineState;", text);
        // the parent comes before its sub-structures
        Assert.True(text.IndexOf("TYPE MotorStatus", StringComparison.Ordinal) < text.IndexOf("TYPE ErrorDetail", StringComparison.Ordinal));
        // a small budget keeps what is near the caret
        var small = idx.Context(decl, code, "Pump.Status.", 200, out var few);
        Assert.True(small.Length <= 200);
    }

    [Fact]
    public void A_member_the_type_does_not_have_is_found_only_in_the_suggestion()
    {
        var idx = Index();
        var decl = "PROGRAM Main\nVAR\n  Pump : MotorFB;\n  Axis : AXIS_REF;\n  Motors : ARRAY [1..3] OF MotorFB;\nEND_VAR";
        Assert.Null(idx.UnknownMember(decl, "IF (Pump.Status.Error", 9));
        Assert.Equal("'Pump.Status.Detail.Txt': ErrorDetail has no member Txt", idx.UnknownMember(decl, "x := Pump.Status.Detail.Txt", 5));
        Assert.NotNull(idx.UnknownMember(decl, "Motors[i].Status.Cde := 1;", 0));
        Assert.NotNull(idx.UnknownMember(decl, "Plant.Belt := 1;", 0));
        Assert.NotNull(idx.UnknownMember(decl, "Plant.Mode := MachineState.Stopped;", 0));
        Assert.Null(idx.UnknownMember(decl, "Plant.Mode := MachineState.Running;", 0));
        // library types are unknown: never dropped
        Assert.Null(idx.UnknownMember(decl, "Axis.NcToPlc.ActPos", 0));
        // a base type outside the project (BaseFB): members of MotorFB could come from it, so nothing is dropped
        Assert.Null(idx.UnknownMember(decl, "Pump.Inherited := TRUE;", 0));
        // what was already typed before the caret is not the suggestion's fault
        Assert.Null(idx.UnknownMember(decl, "Pump.Status.Wrong := TRUE;", 20));
    }

    [Fact]
    public void Names_get_their_declared_spelling_and_keywords_the_formatter_case()
    {
        var kw = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "IF", "THEN", "AND" };
        var editor = "IF (Station.Unit.ExecState = ExecState.READY)\nTHEN\n  Station.Unit.ParImm.PreStartCheck := rUnit.ParImm.PreStartCheck;\nEND_IF\nif (station.unit.execstate = 1)";
        var r = PlcTypeIndex.NormalizeCase("station.unit.parimm.prestartcheck := rUnit.parimm.prestartcheck and true; // keep parimm 'parimm'",
                                           new[] { new[] { "rUnit" } }, editor, kw, "upper", out var changed);
        Assert.Equal("Station.Unit.ParImm.PreStartCheck := rUnit.ParImm.PreStartCheck AND TRUE; // keep parimm 'parimm'", r);
        Assert.Contains("parimm->ParImm", changed);
        // declared spelling wins over what is typed most
        Assert.Equal("Speed := 1;", PlcTypeIndex.NormalizeCase("SPEED := 1;", new[] { new[] { "Speed" } }, "SPEED SPEED SPEED", kw, "upper", out _));
        Assert.Equal("if x", PlcTypeIndex.NormalizeCase("IF x", new[] { new string[0] }, "", kw, "lower", out _));
    }
}
