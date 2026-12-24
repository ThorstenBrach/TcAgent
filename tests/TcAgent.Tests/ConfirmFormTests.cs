// The confirmation form of clients with their own question dialog (TcAgent-internal#637).
using System.Text.Json.Nodes;
using Xunit;

namespace TcAgent.Tests;

public class ConfirmFormTests
{
    static JsonObject Form(string json) => json == null ? null : (JsonObject)JsonNode.Parse(json);

    [Theory]
    [InlineData("accept", 4000, "{\"decision\":\"yes\"}", ConfirmForm.Answer.Yes)]
    [InlineData("accept", 200, "{\"decision\":\"yes\"}", ConfirmForm.Answer.Yes)]
    [InlineData("accept", 4000, "{\"decision\":\"no\"}", ConfirmForm.Answer.No)]
    [InlineData("accept", 4000, "{}", ConfirmForm.Answer.NoAnswer)]
    [InlineData("accept", 4000, null, ConfirmForm.Answer.NoAnswer)]
    [InlineData("accept", 4000, "{\"confirm\":false}", ConfirmForm.Answer.NoAnswer)]
    [InlineData("decline", 4000, null, ConfirmForm.Answer.No)]
    [InlineData("cancel", 4000, null, ConfirmForm.Answer.NoAnswer)]
    [InlineData("timeout", 900000, null, ConfirmForm.Answer.NoAnswer)]
    [InlineData("decline", 20, null, ConfirmForm.Answer.NotShown)]
    [InlineData("cancel", 20, null, ConfirmForm.Answer.NotShown)]
    [InlineData("error", 4000, null, ConfirmForm.Answer.NotShown)]
    public void OnlyAnExplicitYesExecutes(string outcome, long ms, string content, ConfirmForm.Answer expected) =>
        Assert.Equal(expected, ConfirmForm.Evaluate(outcome, ms, Form(content)));

    [Fact]
    public void TheFormHasAChoiceWithoutADefault()
    {
        var p = (JsonObject)ConfirmForm.Schema()["properties"]!["decision"];
        Assert.Equal("string", p!["type"]!.ToString());
        Assert.False(p.ContainsKey("default"));
        Assert.Equal("decision", ConfirmForm.Schema()["required"]![0]!.ToString());
    }

    [Fact]
    public void NoAnswerIsNotCalledARejection()
    {
        var t = Guards.ConfirmRefusal(false, false, "Delete X", noAnswer: true);
        Assert.StartsWith("NOT executed", t);
        Assert.DoesNotContain("Rejected by the user", t);
    }
}
