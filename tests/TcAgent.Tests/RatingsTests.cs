// 👍/👎 of chat answers in the feedback store and in `TcAgent.exe stats` (TcAgent-internal#579)
using System.Text.Json.Nodes;
using TcAgent;
using Xunit;

namespace TcAgent.Tests;

public class RatingsTests
{
    static readonly DateTime T = new DateTime(2026, 12, 17, 22, 0, 0);
    static JsonObject J(string json) => JsonNode.Parse(json)!.AsObject();

    static string Line(string turn, string value, int minute, string backend = "Claude Code", string? reasons = null, string tools = "{\"tc_build\":2,\"tc_plc_write\":1}") =>
        Ratings.Record(J($"{{\"turn\":\"{turn}\",\"value\":\"{value}\",\"backend\":\"{backend}\",\"model\":\"m1\",\"workflow\":\"new-feature\",\"tools\":{tools}" +
                         (reasons != null ? $",\"reasons\":{reasons}" : "") + "}"), T.AddMinutes(minute), "PC1", "0.63.0").ToJsonString();

    [Fact]
    public void A_record_keeps_only_metadata()
    {
        var r = Ratings.Record(J("{\"turn\":\"t1\",\"value\":\"UP\",\"backend\":\"Codex\",\"tools\":{\"tc_check\":3,\"bad\":\"x\"},\"secret\":\"code\",\"seconds\":12}"), T, "PC1", "0.63.0");
        Assert.Equal("rating", r["kind"]!.ToString());
        Assert.Equal("up", r["value"]!.ToString());
        Assert.Equal("Codex", r["backend"]!.ToString());
        Assert.Equal(3, (int)r["tools"]!["tc_check"]!);
        Assert.Null(r["tools"]!["bad"]);
        Assert.Null(r["secret"]);
        Assert.StartsWith("RT-", r["id"]!.ToString());
    }

    [Theory]
    [InlineData("{\"turn\":\"t1\",\"value\":\"maybe\"}")]
    [InlineData("{\"value\":\"up\"}")]
    public void A_bad_record_is_refused(string json) => Assert.ThrowsAny<Exception>(() => Ratings.Record(J(json), T, "PC", "1"));

    [Fact]
    public void Only_known_reasons_are_kept_on_a_down()
    {
        var r = Ratings.Record(J("{\"turn\":\"t1\",\"value\":\"down\",\"reasons\":[\"too slow\",\"nonsense\",\"too slow\"]}"), T, "PC", "1");
        Assert.Equal(new[] { "too slow" }, r["reasons"]!.AsArray().Select(x => x!.ToString()));
        var up = Ratings.Record(J("{\"turn\":\"t1\",\"value\":\"up\",\"reasons\":[\"too slow\"]}"), T, "PC", "1");
        Assert.Null(up["reasons"]);
    }

    [Fact]
    public void The_newest_rating_of_a_turn_wins_and_clear_removes_it()
    {
        var s = Ratings.Summarise(new[]
        {
            Line("a", "up", 1), Line("a", "down", 2, reasons: "[\"did not build\"]"),       // changed to down
            Line("b", "up", 1), Line("b", "clear", 3),                                      // taken back
            Line("c", "up", 4, backend: "Codex", tools: "{}"),
            "{\"id\":\"FB-1\",\"type\":\"bug\",\"summary\":\"rating\"}", "not json", ""
        });
        Assert.Equal(1, s.Up);
        Assert.Equal(1, s.Down);
        Assert.Contains(new Ratings.Row("Claude Code", 0, 1), s.Backends);
        Assert.Contains(new Ratings.Row("Codex", 1, 0), s.Backends);
        Assert.Contains(new Ratings.Row("tc_build", 0, 1), s.Tools);
        Assert.Equal("did not build", s.Reasons.Single().Key);
        var text = Ratings.Format(s);
        Assert.Contains("1 👍, 1 👎", text);
        Assert.Contains("top 👎 reasons: did not build (1)", text);
    }

    [Fact]
    public void Without_ratings_stats_says_so() => Assert.Contains("none yet", Ratings.Format(Ratings.Summarise(Array.Empty<string>())));

    [Fact]
    public void A_down_with_reasons_becomes_a_feedback_entry()
    {
        var r = Ratings.DownReport(J("{\"turn\":\"t9\",\"value\":\"down\",\"reasons\":[\"did not build\",\"too slow\"],\"comment\":\"FB_A missing\",\"backend\":\"Gemini\",\"tools\":{\"tc_check\":1,\"tc_build\":4,\"Read\":9}}"))!;
        Assert.Equal("bug", r["type"]);
        Assert.Equal("tc_build", r["tool"]);
        Assert.Equal("Chat answer rated bad: did not build, too slow", r["summary"]);
        Assert.Contains("FB_A missing", r["details"]);
        Assert.Contains("backend=Gemini", r["details"]);
        Assert.Null(Ratings.DownReport(J("{\"turn\":\"t9\",\"value\":\"down\"}")));
        Assert.Equal("usability", Ratings.DownReport(J("{\"turn\":\"t9\",\"reasons\":[\"too slow\"]}"))!["type"]);
    }
}
