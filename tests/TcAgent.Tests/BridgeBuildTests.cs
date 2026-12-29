// The extension is compiled in three ways: with the project (Visual Studio) and with csc in install-xaeshell.ps1 (XAE Shell)
// and build.ps1 (developer build). A shared source file that is missing in one of the lists breaks only that build.
// SPDX-License-Identifier: MIT
using System.Text.RegularExpressions;
using Xunit;

namespace TcAgent.Tests;

public class BridgeBuildTests
{
    static string Bridge(string file)
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(d!.FullName, "vsbridge", "TcAgentBridge.csproj"))) d = d.Parent;
        return File.ReadAllText(Path.Combine(d.FullName, "vsbridge", file));
    }

    static IEnumerable<string> Shared(string text) =>
        Regex.Matches(text, @"\.\.\\src\\(\w+\.cs)""").Select(m => m.Groups[1].Value).Distinct().OrderBy(x => x, StringComparer.Ordinal);

    [Theory]
    [InlineData("install-xaeshell.ps1")]
    [InlineData("build.ps1")]
    public void ScriptsCompileTheSameSharedFilesAsTheProject(string script)
    {
        var project = Shared(Bridge("TcAgentBridge.csproj")).ToList();
        Assert.Contains("ChatHistory.cs", project);
        Assert.Equal(project, Shared(Bridge(script)));
    }

    // the look of the windows is read at run time (TaStyle.cs): a build without the file, or a color that TaStyle.cs does not
    // set, would show only in the IDE
    [Theory]
    [InlineData("TcAgentBridge.csproj")]
    [InlineData("install-xaeshell.ps1")]
    [InlineData("build.ps1")]
    public void EveryBuildEmbedsTheLookOfTheWindows(string build)
    {
        Assert.Contains("TcAgent.style.xaml", Bridge(build));
        Assert.Contains("TcAgentStyle.xaml", Bridge(build));
        Assert.Contains("GetManifestResourceStream(\"TcAgent.style.xaml\")", Bridge("TaStyle.cs"));
    }

    // the IDE keeps its merged menus until the number of the menu table changes: an entry added without a new number can stay
    // invisible after an update (TcAgent-internal#706)
    [Fact]
    public void AChangedMenuTableGetsANewNumber()
    {
        const int number = 2; const string table = "85b70402250c11ab";
        var vsct = Regex.Replace(Regex.Replace(Bridge("TcAgentBridge.vsct"), "<!--.*?-->", "", RegexOptions.Singleline), @"\s+", " ").Trim();
        var now = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(vsct)))[..16].ToLowerInvariant();
        Assert.True(now == table, $"TcAgentBridge.vsct has changed: count up the number behind Menus.ctmenu in TcAgentBridge.pkgdef, then set number and table = \"{now}\" here.");
        Assert.Contains($", Menus.ctmenu, {number}\"", Bridge("TcAgentBridge.pkgdef"));
    }

    [Fact]
    public void TheLookUsesOnlyKnownColorsAndSizes()
    {
        var text = Bridge("TcAgentStyle.xaml");
        var keys = System.Xml.Linq.XDocument.Parse(text).Root!.Elements()
            .Select(e => e.Attributes().FirstOrDefault(a => a.Name.LocalName == "Key")?.Value).Where(k => k != null).ToHashSet();
        var colors = Regex.Matches(Bridge("TaStyle.cs"), @"\[""(\w+)""\] = ").Select(m => "Ta." + m.Groups[1].Value).ToHashSet();
        Assert.Contains("Ta.Accent", colors);
        Assert.All(Regex.Matches(text, @"\{DynamicResource (Ta\.\w+)\}").Select(m => m.Groups[1].Value), k => Assert.Contains(k, colors));
        Assert.All(Regex.Matches(text, @"\{StaticResource (Ta\.\w+)\}").Select(m => m.Groups[1].Value), k => Assert.Contains(k, keys));
    }
}
