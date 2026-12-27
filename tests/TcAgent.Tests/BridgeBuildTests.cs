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
}
