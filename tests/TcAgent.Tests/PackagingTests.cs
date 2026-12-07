using System.Xml.Linq;
using Xunit;

namespace TcAgent.Tests;

/// <summary>Content that TcAgent reads from AppContext.BaseDirectory must stay a loose file next to TcAgent.exe in the
/// single-file publish of build-vsix.ps1 (internal#534: TcUnit.library was packed into the exe). build-vsix.ps1 checks
/// the finished VSIX and XAE Shell ZIP; this test guards the csproj side without a publish.</summary>
public class PackagingTests
{
    [Theory]
    [InlineData(@"knowledge\**")]
    [InlineData(@"thirdparty\**")]
    [InlineData(@"plc\library\**")]
    public void Runtime_content_is_excluded_from_the_single_file(string include)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "TcAgent.csproj"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var item = XDocument.Load(Path.Combine(dir.FullName, "TcAgent.csproj")).Descendants("None")
            .SingleOrDefault(e => (string)e.Attribute("Include") == include);
        Assert.NotNull(item);
        Assert.Equal("true", (string)item.Attribute("ExcludeFromSingleFile"));
        Assert.Equal("PreserveNewest", (string)item.Attribute("CopyToPublishDirectory"));
    }

    [Fact]
    public void TcUnit_library_is_in_the_source_tree_where_TcUnitInstall_expects_it()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "TcAgent.csproj"))) dir = dir.Parent;
        Assert.NotNull(dir);
        Assert.True(File.Exists(Path.Combine(dir.FullName, "thirdparty", "TcUnit", "1.3.2", "TcUnit.library")));
        Assert.True(File.Exists(Path.Combine(dir.FullName, "thirdparty", "TcUnit", "LICENSE")));
    }

    [Fact]
    public void Build_vsix_checks_both_packages()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "TcAgent.csproj"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var script = File.ReadAllText(Path.Combine(dir.FullName, "build-vsix.ps1"));
        Assert.Contains("Assert-PackageContent $vsix $looseContent", script);
        Assert.Contains("Assert-PackageContent $shellZip $looseContent", script);
    }
}
