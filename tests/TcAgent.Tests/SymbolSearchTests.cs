// SPDX-License-Identifier: MIT
using TcAgent;
using Xunit;

public class SymbolSearchTests
{
    static readonly List<SymbolSearch.Symbol> All = new()
    {
        new("MAIN.Station.Door.Closed", "BOOL", "Safety door is closed"),
        new("GVL.Pressure", "REAL", "Air pressure\r\nin bar"),
        new("GVL.DoorCount", "INT", null),
    };

    [Fact]
    public void Words_are_found_in_the_path_and_in_the_comment_the_short_path_first()
    {
        var r = SymbolSearch.Find(All, "door", 10);
        Assert.Equal(new[] { "GVL.DoorCount", "MAIN.Station.Door.Closed" }, r.Hits.Select(x => x.Path));
        Assert.Equal("MAIN.Station.Door.Closed", Assert.Single(SymbolSearch.Find(All, "SAFETY station", 10).Hits).Path);
    }

    [Fact]
    public void Without_a_full_match_the_ones_with_the_most_words_come_and_the_text_says_so()
    {
        var r = SymbolSearch.Find(All, "safety door open", 10);
        Assert.True(r.Partial);
        Assert.Equal("MAIN.Station.Door.Closed", r.Hits[0].Path);
        Assert.StartsWith("No symbol has all the words", SymbolSearch.Text(r));
    }

    [Fact]
    public void The_answer_is_limited_and_names_the_total()
    {
        var many = Enumerable.Range(0, 200_000).Select(i => new SymbolSearch.Symbol("GVL.Value" + i, "BOOL", null)).ToList();
        var text = SymbolSearch.Text(SymbolSearch.Find(many, "", SymbolSearch.DefaultMax));
        Assert.True(text.Length < 20_000);
        Assert.Contains("(500 of 200000 symbols shown", text);
    }

    [Fact]
    public void A_comment_stays_on_one_line_and_nothing_found_says_what_to_do()
    {
        Assert.Contains("Air pressure in bar", SymbolSearch.Text(SymbolSearch.Find(All, "pressure", 10)));
        Assert.StartsWith("no symbols", SymbolSearch.Text(SymbolSearch.Find(All, "robot", 10)));
    }
}
