// SPDX-License-Identifier: MIT
using System.Text.RegularExpressions;
using TcAgent;
using Xunit;

public class DiagStyleTests : IDisposable
{
    readonly string dir = Directory.CreateTempSubdirectory("diagstyle").FullName;
    public void Dispose() => Directory.Delete(dir, true);

    static string BuiltIn()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "src", "diag", "style.css"))) d = d.Parent;
        return File.ReadAllText(Path.Combine(d!.FullName, "src", "diag", "style.css"));
    }

    [Fact]
    public void Without_a_file_it_is_the_built_in_look()
    {
        Assert.Null(DiagStyle.For(""));
        Assert.Null(DiagStyle.For(null));
    }

    [Fact]
    public void A_saved_change_gives_another_stamp()
    {
        var f = Path.Combine(dir, "own.css");
        File.WriteAllText(f, ":root{--bg:red}");
        var s = DiagStyle.For("\"" + f + "\"");
        var before = s.Look();
        Assert.Null(before.Error);
        Assert.Equal(before, s.Look());
        File.WriteAllText(f, ":root{--bg:blue;}");
        Assert.NotEqual(before.Stamp, s.Look().Stamp);
        Assert.Equal(":root{--bg:blue;}", s.Read());
        File.Delete(f);
        Assert.Contains("not found: own.css", s.Look().Error);
        Assert.Null(s.Read());
    }

    [Fact]
    public void Only_a_css_file_of_a_sane_size_is_handed_out()
    {
        var secret = Path.Combine(dir, "settings.json"); File.WriteAllText(secret, "{}");
        Assert.NotNull(DiagStyle.For(secret).Look().Error);
        Assert.Null(DiagStyle.For(secret).Read());
        var big = Path.Combine(dir, "big.css"); File.WriteAllText(big, new string(' ', DiagStyle.MaxBytes + 1));
        Assert.Null(DiagStyle.For(big).Read());
    }

    [Fact]
    public void The_file_to_start_with_has_every_variable_of_the_built_in_style()
    {
        var css = BuiltIn(); var starter = DiagStyle.Starter(css);
        Assert.Contains(":root {", starter); Assert.Contains(":root[data-theme=dark] {", starter);
        static List<string> Names(string text) => Regex.Matches(text, @"(--[A-Za-z0-9]+)\s*:").Select(m => m.Groups[1].Value).ToList();
        var defined = Names(css.Split("*{box-sizing")[0]);
        Assert.Contains("--headink", defined);
        Assert.Equal(defined, Names(starter));
        // every variable the style uses is defined, --w, --x, --y, --h are set by the page for each block
        Assert.Empty(Regex.Matches(css, @"var\((--\w+)").Select(m => m.Groups[1].Value).Distinct().Except(defined).Except(new[] { "--w", "--x", "--y", "--h" }));
    }

    [Fact]
    public void Writing_it_never_replaces_a_file()
    {
        var f = Path.Combine(dir, "sub", "own.css");
        DiagStyle.WriteStarter(f, BuiltIn());
        Assert.StartsWith("/*", File.ReadAllText(f));
        Assert.Throws<IOException>(() => DiagStyle.WriteStarter(f, BuiltIn()));
        Assert.Throws<ArgumentException>(() => DiagStyle.WriteStarter(Path.Combine(dir, "x.txt"), BuiltIn()));
    }
}
