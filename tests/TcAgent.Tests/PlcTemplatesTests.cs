// Tests for finding the templates of new PLC projects (PlcTemplates.cs): classic folder and the folders of newer builds.
//
// SPDX-License-Identifier: MIT
using Xunit;

namespace TcAgent.Tests;

public sealed class PlcTemplatesTests : IDisposable
{
    readonly string root = Path.Combine(Path.GetTempPath(), "tcagent-plctemplates-" + Guid.NewGuid().ToString("N"));

    public void Dispose() { try { Directory.Delete(root, true); } catch { } }

    string Template(string relativeFolder, string name)
    {
        var dir = Path.Combine(root, relativeFolder);
        Directory.CreateDirectory(dir);
        var f = Path.Combine(dir, name + ".plcproj");
        File.WriteAllText(f, "<Project />");
        return f;
    }

    [Fact]
    public void TheClassicFolderComesFirst()
    {
        var classic = Template(@"Plc\PlcTemplate\Plc Templates", "Standard PLC Template");
        Template(@"Plc\Build_4026.10\PlcTemplates\1.0.0.0\Plc Templates", "Standard PLC Template");
        Assert.Equal(classic, PlcTemplates.Find("Standard PLC Template", PlcTemplates.Folders(new[] { root })));
    }

    [Fact]
    public void WithoutTheClassicFolderTheNewestBuildIsUsed()
    {
        Template(@"Plc\Build_4024.78\PlcTemplates\1.0.0.0\Plc Templates", "Standard PLC Template");
        var newest = Template(@"Plc\Build_4026.10\PlcTemplates\1.0.0.0\Plc Templates", "Standard PLC Template");
        Template(@"Plc\Build_4026.10\PlcTemplates\0.9.0.0\Plc Templates", "Standard PLC Template");
        var folders = PlcTemplates.Folders(new[] { root });
        Assert.Equal(newest, PlcTemplates.Find("Standard PLC Template", folders));
        Assert.Equal(newest, PlcTemplates.Find("standard plc template.plcproj", folders), ignoreCase: true);
    }

    [Fact]
    public void AMissingTemplateIsNullAndTheAvailableOnesAreListed()
    {
        Template(@"Plc\Build_4024.78\PlcTemplates\1.0.0.0\Plc Templates", "Empty PLC Template");
        Template(@"Plc\PlcTemplate\Plc Templates", "Standard PLC Template");
        var folders = PlcTemplates.Folders(new[] { root });
        Assert.Null(PlcTemplates.Find("Does Not Exist", folders));
        Assert.Equal(new[] { "Empty PLC Template", "Standard PLC Template" }, PlcTemplates.Available(folders));
    }

    [Fact]
    public void NoTemplateFoldersNoFolders() => Assert.Empty(PlcTemplates.Folders(new[] { Path.Combine(root, "missing") }));

    [Theory]   // #418: Beckhoff - pass only the name of a standard template, the whole path copied the raw template
    [InlineData(@"C:\TwinCAT\3.1\Components\Plc\PlcTemplate\Plc Templates\Standard PLC Template.plcproj", false, "Standard PLC Template")]
    [InlineData(@"D:\Templates\Our PLC.plcproj", true, @"D:\Templates\Our PLC.plcproj")]
    public void CreateChildGetsTheNameOfAStandardTemplate(string resolved, bool givenAsPath, string expected) =>
        Assert.Equal(expected, PlcTemplates.CreateChildInfo(resolved, givenAsPath));

    [Theory]
    [InlineData("Source Control Plug-in", "The active solution or project is controlled by a different source control plug-in than the one you have selected. If you change the source control plug-in, the active solution or project will be closed. Do you want to continue?", true)]
    [InlineData("Plug-In für die Quellcodeverwaltung", "Die aktive Projektmappe bzw. das aktive Projekt wird durch ein anderes Plug-In für die Quellcodeverwaltung gesteuert. Wenn Sie das Plug-In ändern, wird die aktive Projektmappe geschlossen.", true)]
    [InlineData("Microsoft Visual Studio", "Cannot insert project.", false)]
    [InlineData("Source Control", "Check out the file?", false)]
    public void TheSourceControlSwitchPromptIsRecognised(string title, string text, bool expected) =>
        Assert.Equal(expected, PlcTemplates.IsSourceControlSwitchPrompt(title, text));
}

