using System.Text.Json.Nodes;
using Xunit;

namespace TcAgent.Tests;

public class DiagAdviceTests
{
    const string Order = "{\"finding\":\"The door signal chatters\",\"evidence\":[\"MAIN.bDoor = FALSE\"],\"order\":\"Add a filter time to bDoor.\",\"confidence\":\"HIGH\"}";

    [Fact]
    public void AnOrderIsTakenOutOfTheAnswer()
    {
        var (text, orders) = DiagAdvice.Extract("An engineer has to look.\n\n```tcagent-advice\n" + Order + "\n```\nEvidence: x");
        Assert.DoesNotContain("tcagent-advice", text);
        Assert.Contains("Evidence: x", text);
        var it = DiagAdvice.Read(Assert.Single(orders));
        Assert.Equal(("The door signal chatters", "high", "web advisor"), (it.Finding, it.Confidence, it.Trigger));
    }

    [Fact]
    public void AnOrderThatCannotBeReadStaysInTheText()
    {
        foreach (var bad in new[] { "{ broken", "{\"finding\":\"x\"}", "[1]" })
        {
            var (text, orders) = DiagAdvice.Extract("```tcagent-advice\n" + bad + "\n```");
            Assert.Empty(orders);
            Assert.Contains(bad, text);
        }
        Assert.Equal("plain", DiagAdvice.Extract("plain").Text);
    }

    [Fact]
    public void NothingInvisibleReachesTheEngineersAgent()
    {
        var hidden = "\u200B\u202E" + char.ConvertFromUtf32(0xE0041) + "\u0007";      // zero width, right-to-left, tag letter, bell
        var o = (JsonObject)JsonNode.Parse(Order);
        o["order"] = "Tür" + hidden + " prüfen\n\tzweite Zeile";
        o["evidence"] = new JsonArray("a" + hidden);
        var it = DiagAdvice.Read(o);
        Assert.Equal("Tür prüfen\n\tzweite Zeile", it.Order);
        Assert.Equal("a", it.Evidence[0]);
        o["order"] = hidden;
        Assert.Throws<ArgumentException>(() => DiagAdvice.Read(o));
    }

    [Fact]
    public void TheOrderSaysWhereItComesFrom()
    {
        var it = DiagAdvice.ForHandOver(DiagAdvice.ForHandOver(DiagAdvice.Read((JsonObject)JsonNode.Parse(Order))));
        Assert.Equal(DiagAdvice.Origin + "\n\nAdd a filter time to bDoor.", it.Order);
    }

    [Fact]
    public void ItBecomesAnOpenAdviceOfTheProject()
    {
        var dir = Path.Combine(Path.GetTempPath(), "tcagent-advice-" + Guid.NewGuid().ToString("N"));
        try
        {
            Advisor.Record(dir, DiagAdvice.Read((JsonObject)JsonNode.Parse(Order)));
            var i = Assert.Single(Advisor.Load(dir));
            Assert.Equal("advice:operator", KnowledgeIconCatalog.Advice(i.Kind).Key);
            Assert.Equal(("open", "operator", "Add a filter time to bDoor."), (i.State, i.Kind, i.Order));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void ThePromptAsksForItOnlyWithAProject()
    {
        Assert.Contains(DiagAdvice.Fence, DiagRequests.OperatorPrompt("de", @"D:\Plants\Line 1", "local", 851));
        Assert.DoesNotContain(DiagAdvice.Fence, DiagRequests.OperatorPrompt("de", null, "local", 851));
        Assert.True(DiagRequests.OperatorPrompt("de", @"D:\Plants\Line 1", "local", 851, "LineA on ADS port 851, CellB on ADS port 852").Length < 6500);     // cmd.exe takes 8191 characters
    }
}
