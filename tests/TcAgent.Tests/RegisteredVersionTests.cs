using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace TcAgent.Tests;

public class RegisteredVersionTests
{
    const string Commit = "455229850fbc9d291799948e598933f0cea1ff50";

    [Theory]
    [InlineData("0.57.0", "0.57.0")]
    [InlineData("0.57.0+" + Commit, "0.57.0")]
    [InlineData("0.58.0-dev", "0.58.0")]
    [InlineData("1.2.3.4", "1.2.3.4")]
    public void Parse_ignores_the_suffix(string text, string expected) =>
        Assert.Equal(expected, RegisteredVersion.Parse(text)?.ToString());

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("dev")]
    public void Parse_returns_null_for_no_version(string text) => Assert.Null(RegisteredVersion.Parse(text));

    [Theory]
    [InlineData("1.0.0+" + Commit, true)]
    [InlineData("1.0.0.0+4552298", true)]
    [InlineData("1.0.0", false)]                 // a real release 1.0.0 is not a legacy source build
    [InlineData("0.57.0+" + Commit, false)]
    [InlineData("1.0.0+notahash", false)]
    public void Legacy_source_build_is_the_SDK_default_with_a_commit(string text, bool expected) =>
        Assert.Equal(expected, RegisteredVersion.IsLegacySourceBuild(text));

    [Theory]
    [InlineData("1.0.0+" + Commit, "0.57.0", false)]   // the false "newer than this extension" warning
    [InlineData("0.58.0", "0.57.0", true)]
    [InlineData("0.58.0+" + Commit, "0.57.0", true)]
    [InlineData("0.57.0+" + Commit, "0.57.0", false)]
    [InlineData("0.57.0", "0.57.0", false)]
    [InlineData("0.56.0", "0.57.0", false)]
    [InlineData("1.0.0", "0.57.0", true)]
    [InlineData(null, "0.57.0", false)]
    [InlineData("0.58.0", "dev", false)]
    public void IsNewer(string registered, string own, bool expected) =>
        Assert.Equal(expected, RegisteredVersion.IsNewer(registered, own));

    [Theory]
    [InlineData("0.57.0+" + Commit, "0.57.0", true)]
    [InlineData("1.0.0+" + Commit, "0.57.0", true)]
    [InlineData("0.57.0", "0.57.0", false)]           // the same release, nothing to note
    [InlineData("0.56.0+" + Commit, "0.57.0", false)] // an older source build is a real mismatch
    [InlineData("0.58.0+" + Commit, "0.57.0", false)]
    [InlineData(null, "0.57.0", false)]
    public void IsSourceBuildOf(string registered, string own, bool expected) =>
        Assert.Equal(expected, RegisteredVersion.IsSourceBuildOf(registered, own));

    /// <summary>TcAgent.csproj takes its file version from ServerVersion in src\Program.cs with this pattern.</summary>
    [Fact]
    public void Csproj_reads_the_version_from_Program_cs()
    {
        var dir = new DirectoryInfo(System.AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "TcAgent.csproj"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var csproj = File.ReadAllText(Path.Combine(dir.FullName, "TcAgent.csproj"));
        var program = File.ReadAllText(Path.Combine(dir.FullName, "src", "Program.cs"));
        var pattern = Regex.Match(csproj, @"<Version>.*'(\(\?&lt;=ServerVersion = ""\)[^']*)'\)\.Value\)</Version>").Groups[1].Value.Replace("&lt;", "<");
        Assert.NotEqual("", pattern);
        var fromCsproj = Regex.Match(program, pattern).Value;
        var declared = Regex.Match(program, @"ServerVersion = ""([^""]+)""").Groups[1].Value;
        Assert.Equal(declared, fromCsproj);
    }
}
