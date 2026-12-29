using System.Linq;
using System.Text.RegularExpressions;
using TcAgentBridge;
using Xunit;

namespace TcAgent.Tests;

// one icon per command in all menus of the windows (TcAgent-internal#691)
public class MenuIconTableTests
{
    static string Bridge(string file)
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(d!.FullName, "vsbridge", "TcAgentBridge.csproj"))) d = d.Parent;
        return File.ReadAllText(Path.Combine(d.FullName, "vsbridge", file));
    }

    [Fact]
    public void A_label_is_found_without_its_dots_and_marks()
    {
        Assert.Equal(MenuIconTable.Of("Delete"), MenuIconTable.Of("Delete …"));
        Assert.True(MenuIconTable.Of("Usage and cost …") > 0);
        Assert.Equal("✓", MenuIconTable.Mark("✓ Accept folder"));
        Assert.Equal("Accept folder", MenuIconTable.Words("✓ Accept folder"));
        Assert.Null(MenuIconTable.Mark("Open"));
        Assert.Equal("◐", MenuIconTable.Symbol("Partly"));
        Assert.Equal(0, MenuIconTable.Of("Station2"));
        Assert.Equal(0, MenuIconTable.Of(null));
    }

    [Fact]
    public void The_menu_of_the_chat_uses_the_same_icons()
    {
        var items = Regex.Matches(Bridge("ChatView.cs"), @"Item\(""(?<l>[^""]+)"",[^\n]*?(?:\n[^\n]*?)?icon: (?<i>\d+)\)\);").Cast<Match>().ToList();
        Assert.True(items.Count >= 8, $"only {items.Count} entries read");
        foreach (var m in items)
        {
            var id = MenuIconTable.Of(m.Groups["l"].Value);
            if (id > 0) Assert.True(id == int.Parse(m.Groups["i"].Value), $"{m.Groups["l"].Value}: {m.Groups["i"].Value} in the chat, {id} in the table");
        }
    }

    [Theory]
    [InlineData("KnowledgeWindow.cs"), InlineData("KnowledgeStorage.cs"), InlineData("KnowledgeModules.cs"), InlineData("KnowledgeRatings.cs"), InlineData("KnowledgeAdvisor.cs")]
    public void Every_entry_of_the_knowledge_menus_has_an_icon(string file)
    {
        var none = Regex.Matches(Bridge(file), @"\b(?:A|Main|DropDown)\(""(?<l>[^""]+)"",").Cast<Match>().Select(m => m.Groups["l"].Value)
                        .Where(l => l != "More" && MenuIconTable.Symbol(l) == null && MenuIconTable.Of(l) == 0);
        Assert.Empty(none);
        foreach (Match m in Regex.Matches(Bridge(file), @"\b(?:Src\w+|BackupLabel|RestoreLabel) = ""(?<l>[^""]+)""")) Assert.True(MenuIconTable.Of(m.Groups["l"].Value) > 0, m.Value);
    }
}
