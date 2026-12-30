// Values from sources.json and skills.lock.json are checked before they reach git or become a path (TcAgent-internal#709).
//
// SPDX-License-Identifier: MIT
using Xunit;

namespace TcAgent.Tests;

[Collection("knowledge-layers")]
public sealed class SourceRulesTests : IDisposable
{
    readonly string dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "tcagent-sr-" + Guid.NewGuid().ToString("N"))).FullName;
    public SourceRulesTests() => KnowledgeLayers.UserRootOverride = Path.Combine(dir, "user");
    public void Dispose()
    {
        KnowledgeLayers.UserRootOverride = null;
        try { foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal); Directory.Delete(dir, true); } catch { }
    }

    [Theory]
    [InlineData("team-skills", "https://example.com/a/b.git", "HEAD")]
    [InlineData("Team Skills", @"C:\repos\my skills", "main")]
    [InlineData("a.b_c", @"\\server\share\repo.git", "feature/x-1")]
    [InlineData("x", "git@example.com:a/b.git", "v1.2.0")]
    [InlineData("x", "file:///C:/repos/x", "refs/heads/main")]
    public void Normal_sources_are_fine(string name, string url, string gitRef) => Assert.Null(SourceRules.SourceError(name, url, gitRef));

    [Theory]
    [InlineData("..", "https://example.com/a", "HEAD")]
    [InlineData("a/../../b", "https://example.com/a", "HEAD")]
    [InlineData(@"a\b", "https://example.com/a", "HEAD")]
    [InlineData("a.", "https://example.com/a", "HEAD")]
    [InlineData("x", "--option=value", "HEAD")]
    [InlineData("x", "a\" --option=value \"b", "HEAD")]
    [InlineData("x", "ext::something", "HEAD")]
    [InlineData("x", "", "HEAD")]
    [InlineData("x", "https://example.com/a\n", "HEAD")]
    [InlineData("x", "https://example.com/a", "--option=value")]
    [InlineData("x", "https://example.com/a", "main --option=value")]
    [InlineData("x", "https://example.com/a", "+main:main")]
    [InlineData(null, null, null)]
    public void Anything_else_is_not(string name, string url, string gitRef) => Assert.NotNull(SourceRules.SourceError(name, url, gitRef));

    [Theory]
    [InlineData("skills/review", "skills/review", "0123456789abcdef", true)]
    [InlineData("lessons/My lesson", "a/lessons/My lesson.md", "0123456789abcdef", true)]
    [InlineData("skills/..", "skills/review", "0123456789abcdef", false)]
    [InlineData("skills/../../x", "skills/review", "0123456789abcdef", false)]
    [InlineData("skills", "skills/review", "0123456789abcdef", false)]
    [InlineData(@"skills/a\b", "skills/review", "0123456789abcdef", false)]
    [InlineData("skills/review", "../review", "0123456789abcdef", false)]
    [InlineData("skills/review", "a\" --option \"b", "0123456789abcdef", false)]
    [InlineData("skills/review", "skills/review", "--option=value", false)]
    [InlineData("skills/review", "skills/review", "HEAD", false)]
    public void Lock_entries(string key, string path, string commit, bool ok) =>
        Assert.Equal(ok, SourceRules.LockError(key, "x", "https://example.com/a", path, commit) == null);

    [Theory]
    [InlineData(@"\\server\share", true)]
    [InlineData("//server/share", true)]
    [InlineData("file://server/share/x.git", true)]
    [InlineData("file:////server/share/x.git", true)]
    [InlineData("FILE:\\\\server\\share", true)]
    [InlineData("file:///C:/repos/x", false)]
    [InlineData("file://localhost/C:/repos/x", false)]
    [InlineData(@"C:\repos\x", false)]
    [InlineData("https://example.com/a", false)]
    public void Shares(string url, bool share)
    {
        Assert.Equal(share, SourceRules.IsShare(url));
        if (share) Assert.False(Sources.IsLocal(url));
    }

    [Fact]
    public void Below_stays_below()
    {
        Assert.Equal(Path.Combine(dir, "a", "b.md"), SourceRules.Below(dir, "a/b.md"));
        foreach (var bad in new[] { "../x", "a/../../x", "", null, ".", @"..\x" }) Assert.Null(SourceRules.Below(dir, bad));
        Assert.Null(SourceRules.Below(dir, "../" + Path.GetFileName(dir) + "x/y"));
    }

    [Fact]
    public void Files_of_a_foreign_project_do_not_get_through()
    {
        var mark = Path.Combine(dir, "mark");
        var bad = $"--upload-pack=touch {mark}";
        File.WriteAllText(Path.Combine(dir, Sources.ConfigName), System.Text.Json.JsonSerializer.Serialize(new object[]
        {
            new { name = "a", url = dir, @ref = bad }, new { name = "b", url = bad, @ref = "HEAD" }, new { name = "../c", url = dir, @ref = "HEAD" }, null, new { name = "good", url = dir, @ref = "" }
        }));
        var s = Assert.Single(Sources.Load(dir));
        Assert.Equal(("good", "HEAD"), (s.Name, s.Ref));

        File.WriteAllText(Path.Combine(dir, Sources.LockFile), "{\"skills/a\":{\"source\":\"x\",\"url\":\"y\",\"path\":\"p\",\"commit\":\"--output=z\"},\"skills/b\":null," +
                                                              "\"skills/good\":{\"source\":\"x\",\"url\":\"\",\"path\":\"p\",\"commit\":\"0123456789abcdef\"}}");
        Assert.Equal("skills/good", Assert.Single(Sources.LoadLock(dir)).Key);

        // and the functions themselves refuse as well
        foreach (var x in new[] { new Sources.Source { Name = "a", Url = dir, Ref = bad }, new Sources.Source { Name = "a", Url = bad }, new Sources.Source { Name = "..", Url = dir } })
            Assert.Throws<InvalidOperationException>(() => Sources.Fetch(x));
        Assert.Throws<InvalidOperationException>(() => Sources.Checkout("a", dir, bad));
        Assert.Throws<InvalidOperationException>(() => Sources.Diff("a", new Sources.LockEntry { Commit = bad, Path = "p" }, "0123456789abcdef"));
        Assert.Throws<ArgumentException>(() => Sources.AddSource(dir, "a", dir, bad));
        Assert.False(File.Exists(mark));
    }

    [Fact]
    public void Programs_come_from_absolute_folders_only()
    {
        var file = "tool.exe";
        File.WriteAllText(Path.Combine(dir, file), "");
        var sep = Path.PathSeparator;
        Assert.Equal(Path.Combine(dir, file), Programs.FindOnPath($".{sep}relative{sep}{sep}{dir}", file, sep));
        Assert.Null(Programs.FindOnPath($".{sep}relative", file, sep));
        Assert.Null(Programs.FindOnPath(null, file, sep));
    }
}
