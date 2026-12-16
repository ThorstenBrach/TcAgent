// Tests for block comments in the plain text of tc_plaintext / TcAgent.exe st (TcAgent-internal#560): keywords (METHOD,
// END_VAR ...) and empty lines inside (* *) - also nested - and // comments are comment text, so such objects round-trip.
//
// SPDX-License-Identifier: MIT
using System.Text;
using Xunit;

namespace TcAgent.Tests;

public sealed class PlainTextCommentTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "tcagent-tests-" + Guid.NewGuid().ToString("N"));
    string Sln => Path.Combine(dir, "sln");
    string Out => Path.Combine(dir, "out");
    string Pou => Path.Combine(Sln, "MyPlc", "POUs", "FB_Old.TcPOU");
    string St => Path.Combine(Out, "MyPlc", "POUs", "FB_Old.st");

    public PlainTextCommentTests()
    {
        Directory.CreateDirectory(Path.Combine(Sln, "MyPlc", "POUs"));
        File.WriteAllText(Path.Combine(Sln, "MyPlc", "MyPlc.plcproj"), Crlf(PlcProj), new UTF8Encoding(true));
        File.WriteAllText(Pou, Crlf(FbOld), new UTF8Encoding(true));
    }

    public void Dispose()
    {
        try { Directory.Delete(dir, true); } catch { }
    }

    static string Crlf(string s) => s.Replace("\r\n", "\n").Replace("\n", "\r\n");

    const string PlcProj = """
        <?xml version="1.0" encoding="utf-8"?>
        <Project DefaultTargets="Build" xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
          <PropertyGroup>
            <Name>MyPlc</Name>
          </PropertyGroup>
          <ItemGroup>
            <Compile Include="POUs\FB_Old.TcPOU">
              <SubType>Code</SubType>
            </Compile>
          </ItemGroup>
          <ItemGroup>
            <Folder Include="POUs" />
          </ItemGroup>
        </Project>
        """;

    // the original declarations are kept as a comment: METHOD, END_VAR and empty lines inside (* *), a nested comment,
    // a comment opened after code, a string with (* in it
    const string FbOld = """
        <?xml version="1.0" encoding="utf-8"?>
        <TcPlcObject Version="1.1.0.1" ProductVersion="3.1.4026.13">
          <POU Name="FB_Old" Id="{0b1c2d3e-0000-4000-8000-000000000011}" SpecialFunc="None">
            <Declaration><![CDATA[FUNCTION_BLOCK FB_Old
        VAR
          Text : STRING := '(* not a comment';
          Count : INT; (* the old one was
        Count : DINT;
        END_VAR *)
        END_VAR
        (* original declaration:

        VAR
          Old : INT; (* nested *)
        END_VAR

        METHOD M_Old : BOOL
        END_METHOD
        *)
        // END_VAR in a line comment
        ]]></Declaration>
            <Implementation>
              <ST><![CDATA[Count := Count + 1;
        (* old code:

        END_FUNCTION_BLOCK
        *)]]></ST>
            </Implementation>
            <Method Name="M_New" Id="{0b1c2d3e-0000-4000-8000-000000000012}">
              <Declaration><![CDATA[METHOD M_New : BOOL
        VAR_INPUT
          A : INT;
        END_VAR
        (*
        VAR_INPUT
          B : INT;
        END_VAR

        *)
        ]]></Declaration>
              <Implementation>
                <ST><![CDATA[M_New := A > 0;]]></ST>
              </Implementation>
            </Method>
          </POU>
        </TcPlcObject>
        """;

    PlainText.Report Export(bool check = false) => PlainText.Export(Sln, null, Out, check: check, clean: false);

    [Fact]
    public void Export_reproduces_the_object_with_keywords_in_block_comments()
    {
        var rep = Export();
        Assert.Empty(rep.Errors);
        Assert.DoesNotContain(rep.Warnings, w => w.Contains("reproduce"));
        var text = File.ReadAllText(St);
        Assert.Contains("METHOD M_Old : BOOL", text);
        Assert.Contains("METHOD M_New : BOOL", text);
    }

    [Fact]
    public void Import_of_the_unchanged_export_writes_nothing()
    {
        Export();
        var before = File.ReadAllBytes(Pou);
        var imp = PlainText.Import(Sln, null, Out);
        Assert.Empty(imp.Errors);
        Assert.Empty(imp.Files);
        Assert.Equal(before, File.ReadAllBytes(Pou));
        Assert.Empty(Export(check: true).Differences);
    }

    [Fact]
    public void A_change_next_to_the_comments_is_imported()
    {
        Export();
        File.WriteAllText(St, File.ReadAllText(St).Replace("M_New := A > 0;", "M_New := A > 1;"));
        var imp = PlainText.Import(Sln, null, Out);
        Assert.Empty(imp.Errors);
        PlainText.WriteFiles(imp);
        var pou = File.ReadAllText(Pou);
        Assert.Contains("M_New := A > 1;", pou);
        Assert.Contains("METHOD M_Old : BOOL", pou);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(pou, "<Method "));
    }

    [Theory]
    [InlineData(new[] { "a (* x", "METHOD M", "*) b", "c" }, new[] { false, true, true, false })]
    [InlineData(new[] { "(* (* nested *)", "still", "*)", "x" }, new[] { false, true, true, false })]
    [InlineData(new[] { "s := '(*';", "METHOD M" }, new[] { false, false })]
    [InlineData(new[] { "// (* not opened", "METHOD M" }, new[] { false, false })]
    public void The_comment_mask_follows_nesting_strings_and_line_comments(string[] lines, bool[] expected) =>
        Assert.Equal(expected, PlainText.CommentMask(lines.ToList()).Take(lines.Length).ToArray());
}
