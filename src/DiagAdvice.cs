// Orders for the engineer from the web Advisor chat. The agent describes one as data (fence tcagent-advice) and writes nothing;
// the page shows it, and only when a person presses the button it becomes an advice of the project (Advisor.cs), which the
// tab Advisor of the Knowledge window lists. Pure logic, so the unit tests link this file. SPDX-License-Identifier: MIT
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace TcAgent;

public static class DiagAdvice
{
    public const string Fence = "tcagent-advice", Kind = "operator", Trigger = "web advisor";      // a kind of its own: the list shows it with its own tile
    public const int MaxFinding = 400, MaxText = 6000, MaxEvidence = 20;

    static readonly Regex Fenced = new("```" + Fence + @"[^\S\n]*\r?\n(?<json>.*?)(?:\r?\n[^\S\n]*```|$)", RegexOptions.Singleline | RegexOptions.CultureInvariant);

    /// <summary>Takes the orders out of an answer. One that cannot be read stays in the text, so nothing is lost.</summary>
    public static (string Text, List<JsonObject> Orders) Extract(string answer)
    {
        var orders = new List<JsonObject>();
        var text = Fenced.Replace(answer ?? "", m =>
        {
            try
            {
                orders.Add(ToJson(Read(JsonNode.Parse(m.Groups["json"].Value) as JsonObject)));
                return "";
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException) { return "```\n" + m.Groups["json"].Value.Trim() + "\n```"; }
        });
        return (text.Trim(), orders);
    }

    /// <summary>Checks an order and makes the advice of it; the same for what the agent wrote and for what the page sends back.</summary>
    public static Advisor.Item Read(JsonObject o)
    {
        string S(string k, int max) => o?[k] is JsonValue v && v.TryGetValue<string>(out var s) && !string.IsNullOrWhiteSpace(s) ? s.Trim() is var t && t.Length > max ? t[..max] : t : null;
        var it = new Advisor.Item
        {
            Kind = Kind, Trigger = Trigger, Finding = S("finding", MaxFinding), Proposal = S("proposal", MaxText), Order = S("order", MaxText),
            Confidence = S("confidence", 10)?.ToLowerInvariant() is { } c && Advisor.Confidences.Contains(c) ? c : "medium",
            Evidence = (o?["evidence"] as JsonArray ?? new JsonArray()).Select(e => e is JsonValue v && v.TryGetValue<string>(out var s) ? s.Trim() : null)
                       .Where(s => !string.IsNullOrEmpty(s)).Select(s => s.Length > MaxFinding ? s[..MaxFinding] : s).Take(MaxEvidence).ToList(),
        };
        if (it.Finding == null || it.Order == null) throw new ArgumentException("an order needs a finding and the text of the order");
        if (it.Evidence.Count == 0) it.Evidence.Add("no value named - from the web Advisor chat");
        return it;
    }

    static JsonObject ToJson(Advisor.Item i)
    {
        var o = new JsonObject { ["finding"] = i.Finding, ["evidence"] = new JsonArray(i.Evidence.Select(e => (JsonNode)e).ToArray()), ["order"] = i.Order, ["confidence"] = i.Confidence };
        if (i.Proposal != null) o["proposal"] = i.Proposal;
        return o;
    }
}
