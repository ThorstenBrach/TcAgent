// ads_write with several variables: one question with the whole list (TcAgent-internal#679)
using System.Text.Json.Nodes;
using TcAgent;
using Xunit;

namespace TcAgent.Tests;

public class AdsWritesTests
{
    static JsonObject J(string json) => JsonNode.Parse(json)!.AsObject();
    const string Two = "{\"writes\":[{\"symbol\":\"MAIN.bStart\",\"value\":true},{\"symbol\":\" MAIN.nSpeed \",\"value\":100}]}";

    [Fact]
    public void One_variable_as_before()
    {
        var w = AdsWrites.Parse(J("{\"symbol\":\"MAIN.nCounter\",\"value\":\"5\"}"));
        Assert.Equal(new[] { ("MAIN.nCounter", "5") }, w);
        Assert.Equal("Write variable MAIN.nCounter := 5 (local PLC), port 851.", AdsWrites.Describe(w, " (local PLC)", "851"));
    }

    [Fact]
    public void An_empty_text_is_a_value() =>
        Assert.Equal(new[] { ("MAIN.sName", "") }, AdsWrites.Parse(J("{\"symbol\":\"MAIN.sName\",\"value\":\"\"}")));

    [Fact]
    public void Several_variables_in_one_question()
    {
        var w = AdsWrites.Parse(J(Two));
        Assert.Equal(2, w.Count);
        Assert.Equal("Write these 2 variables (local PLC), port 851, in this order:\n- MAIN.bStart := true\n- MAIN.nSpeed := 100",
                     AdsWrites.Describe(w, " (local PLC)", "851"));
    }

    [Fact]
    public void The_list_may_come_as_text() =>
        Assert.Equal(AdsWrites.Parse(J(Two)), AdsWrites.Parse(new JsonObject { ["writes"] = J(Two)["writes"]!.ToJsonString() }));

    [Fact]
    public void A_line_break_in_a_value_does_not_look_like_another_entry()
    {
        var q = AdsWrites.Describe(new[] { ("MAIN.a", "1\n- MAIN.x := 0"), ("MAIN.b", "2") }, "", "851");
        Assert.Equal(3, q.Split('\n').Length);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"symbol\":\"MAIN.a\"}")]
    [InlineData("{\"value\":\"1\"}")]
    [InlineData("{\"writes\":[]}")]
    [InlineData("{\"writes\":\"MAIN.a := 1\"}")]
    [InlineData("{\"writes\":{\"symbol\":\"MAIN.a\",\"value\":\"1\"}}")]
    [InlineData("{\"writes\":[{\"symbol\":\"MAIN.a\"}]}")]
    [InlineData("{\"writes\":[\"MAIN.a\"]}")]
    [InlineData("{\"symbol\":\"MAIN.a\",\"value\":\"1\",\"writes\":[{\"symbol\":\"MAIN.b\",\"value\":\"1\"}]}")]
    public void Missing_or_mixed_arguments_are_refused(string json) => Assert.ThrowsAny<Exception>(() => AdsWrites.Parse(J(json)));

    [Fact]
    public void Too_many_variables_are_refused()
    {
        var list = new JsonArray(Enumerable.Range(0, AdsWrites.Max + 1).Select(i => (JsonNode)new JsonObject { ["symbol"] = "MAIN.a" + i, ["value"] = "1" }).ToArray());
        Assert.Contains("At most", Assert.ThrowsAny<Exception>(() => AdsWrites.Parse(new JsonObject { ["writes"] = list })).Message);
    }

    static readonly (string, string)[] Three = { ("a", "1"), ("b", "2"), ("c", "3") };

    [Fact]
    public void Nothing_is_written_when_one_variable_fails_the_check()
    {
        var written = new List<string>();
        var ex = Assert.ThrowsAny<Exception>(() => AdsWrites.Run(Three, (s, v) => s == "b" ? throw new Exception("Symbol not found: b") : s,
                                                                 s => { written.Add(s); return "ok"; }));
        Assert.Empty(written);
        Assert.Contains("NOTHING was written", ex.Message);
        Assert.Contains("Symbol not found: b", ex.Message);
    }

    [Fact]
    public void An_error_while_writing_stops_and_names_both_parts()
    {
        var written = new List<string>();
        var ex = Assert.ThrowsAny<Exception>(() => AdsWrites.Run(Three, (s, v) => s,
                                                                 s => { if (s == "b") throw new Exception("denied"); written.Add(s); return "0 -> 1"; }));
        Assert.Equal(new[] { "a" }, written);
        Assert.Contains("b: denied", ex.Message);
        Assert.Contains("a: 0 -> 1", ex.Message);
        Assert.Contains("NOT written after it (1): c", ex.Message);
    }

    [Fact]
    public void All_are_written_in_the_given_order()
    {
        var written = new List<string>();
        var text = AdsWrites.Run(Three, (s, v) => s + v, x => { written.Add(x); return "0 -> " + x; });
        Assert.Equal(new[] { "a1", "b2", "c3" }, written);
        Assert.StartsWith("3 variables written:", text);
    }
}
