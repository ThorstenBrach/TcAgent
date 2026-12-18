// Ratings of chat answers (TcAgent-internal#579): 👍 / 👎 under an answer of the TcAgent Chat. They go into the feedback store
// (same file or team folder as tc_feedback, Feedback.cs) as records {kind:"rating"} - local only, nothing leaves the PC. A
// 👎 with reasons also creates a normal feedback entry. No prompt text or code is stored, only ids and metadata of the turn.
//
//   rating  {kind:"rating", id, turn, value: up|down|clear, time, machine, serverVersion, conversation, backend, model, effort,
//            workflow, step, skills[], lessons[], tools:{name:count}, seconds, tokensIn, tokensOut, cost, solution; a 👎 also
//            reasons[], comment}   (step, skills and lessons since #603: missing = not known, [] = none used)
//
// The newest record of a turn wins (a second click on 👍 writes "clear"). `TcAgent.exe stats` adds the counts per backend,
// model, workflow and tool and the top 👎 reasons, the Ratings tab of the Knowledge window shows them with every rated answer
// (Json, #597). Pure logic, linked into the unit tests.
//
// SPDX-License-Identifier: MIT
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace TcAgent;

public static class Ratings
{
    /// <summary>The reasons of a 👎, in the order of the picker.</summary>
    public static readonly string[] Reasons =
    {
        "wrong code", "did not build", "wrong / missing tool used", "too slow", "too many tokens", "did not ask first",
        "changed too much", "misunderstood the task", "other"
    };

    static readonly string[] Copied = { "conversation", "backend", "model", "effort", "workflow", "step", "seconds", "tokensIn", "tokensOut", "cost", "solution", "question" };

    /// <summary>The record for the store from the metadata the chat sends (unknown fields are dropped).</summary>
    public static JsonObject Record(JsonObject meta, DateTime now, string machine, string version)
    {
        var value = (meta?["value"] as JsonValue)?.ToString().Trim().ToLowerInvariant();
        if (value is not ("up" or "down" or "clear")) throw new Exception("value must be up, down or clear");
        var turn = (meta?["turn"] as JsonValue)?.ToString().Trim();
        if (string.IsNullOrEmpty(turn)) throw new Exception("turn is required (the id of the rated answer)");
        var r = new JsonObject
        {
            ["kind"] = "rating", ["id"] = "RT-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(4)), ["turn"] = turn, ["value"] = value,
            ["time"] = now.ToString("o"), ["machine"] = machine, ["serverVersion"] = version
        };
        foreach (var k in Copied)
            if (meta[k] is JsonValue v) r[k] = v.DeepClone();
        if (meta["tools"] is JsonObject tools)
        {
            var t = new JsonObject();
            foreach (var kv in tools) if (kv.Value is JsonValue n && int.TryParse(n.ToString(), out var c) && c > 0) t[kv.Key] = c;
            r["tools"] = t;
        }
        if (value == "down" && meta["reasons"] is JsonArray reasons)
            r["reasons"] = new JsonArray(reasons.OfType<JsonValue>().Select(x => x.ToString()).Where(x => Reasons.Contains(x)).Distinct()
                                                .Select(x => (JsonNode)JsonValue.Create(x)!).ToArray());
        foreach (var k in new[] { "skills", "lessons" })           // names and ids only, what the turn used (#603)
            if (meta[k] is JsonArray used)
                r[k] = new JsonArray(used.OfType<JsonValue>().Select(x => x.ToString().Trim()).Where(x => x.Length is > 0 and <= 100).Distinct(StringComparer.OrdinalIgnoreCase)
                                         .Take(50).Select(x => (JsonNode)JsonValue.Create(x)!).ToArray());
        if (value == "down" && S(meta, "comment")?.Trim() is { Length: > 0 } comment) r["comment"] = comment;     // what the user wrote, also in the report
        return r;
    }

    /// <summary>The feedback entry of a 👎 with reasons (tc_feedback fields), or null without reasons and comment.</summary>
    public static Dictionary<string, string> DownReport(JsonObject meta)
    {
        var reasons = meta?["reasons"] is JsonArray a ? a.OfType<JsonValue>().Select(x => x.ToString()).Where(x => Reasons.Contains(x)).Distinct().ToList() : new List<string>();
        var comment = (meta?["comment"] as JsonValue)?.ToString().Trim();
        if (reasons.Count == 0 && string.IsNullOrEmpty(comment)) return null;
        var buildish = reasons.Contains("wrong code") || reasons.Contains("did not build");
        string S(string k) => (meta[k] as JsonValue)?.ToString();
        var main = meta["tools"] is JsonObject t
            ? t.Where(kv => kv.Key.StartsWith("tc_") || kv.Key.StartsWith("ads_")).OrderByDescending(kv => int.TryParse(kv.Value?.ToString(), out var c) ? c : 0).Select(kv => kv.Key).FirstOrDefault()
            : null;
        var details = new StringBuilder();
        details.Append("Chat answer rated 👎 (turn ").Append(S("turn")).Append(").");
        if (!string.IsNullOrEmpty(comment)) details.Append(" Comment: ").Append(comment);
        foreach (var k in new[] { "backend", "model", "effort", "workflow", "seconds", "tokensIn", "tokensOut" })
            if (S(k) is { Length: > 0 } v) details.Append(' ').Append(k).Append('=').Append(v).Append(';');
        if (meta["tools"] is JsonObject tools && tools.Count > 0)
            details.Append(" tools: ").Append(string.Join(", ", tools.Select(kv => kv.Key + "×" + kv.Value)));
        return new Dictionary<string, string>
        {
            ["type"] = buildish ? "bug" : "usability",
            ["severity"] = "minor",
            ["tool"] = main,
            ["summary"] = "Chat answer rated bad: " + (reasons.Count > 0 ? string.Join(", ", reasons) : "see comment"),
            ["details"] = details.ToString()
        };
    }

    public sealed record Row(string Key, int Up, int Down);

    public sealed class Summary
    {
        public int Up, Down;
        public List<Row> Backends = new(), Models = new(), Workflows = new(), Tools = new();
        public List<KeyValuePair<string, int>> Reasons = new();
    }

    /// <summary>The current rating of every turn: the newest record wins, "clear" removes it.</summary>
    static List<JsonObject> Current(IEnumerable<string> lines)
    {
        var last = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        foreach (var l in lines ?? Enumerable.Empty<string>())
        {
            if (string.IsNullOrWhiteSpace(l) || !l.Contains("\"rating\"")) continue;
            JsonObject o;
            try { o = JsonNode.Parse(l) as JsonObject; } catch { continue; }
            if ((o?["kind"] as JsonValue)?.ToString() != "rating" || (o["turn"] as JsonValue)?.ToString() is not { Length: > 0 } turn) continue;
            if (last.TryGetValue(turn, out var before) && string.CompareOrdinal(S(before, "time"), S(o, "time")) > 0) continue;
            last[turn] = o;
        }
        return last.Values.Where(o => S(o, "value") is "up" or "down").ToList();
    }

    /// <summary>With fewer ratings the share of good answers says nothing yet (one 👍 = 100 %): greyed and at the end of the table.</summary>
    public const int MinMeaningful = 5;

    /// <summary>The data of the Ratings tab (TcAgent.exe knowledge json, #597): the totals, the counts per backend and model, the
    /// 👎 reasons and the rated answers, newest first. question(conversation, turn) = its text from the saved chat, null if gone;
    /// lessonTitle(id) = the title of a lesson, null if it is not known here (another project, deleted).</summary>
    public static JsonObject Json(IEnumerable<string> lines, Func<string, string, string> question, int max = 500, Func<string, string> lessonTitle = null)
    {
        var all = lines?.ToList();
        var rated = Current(all);
        var s = Summarise(all);
        return new JsonObject
        {
            ["up"] = s.Up, ["down"] = s.Down,
            ["models"] = new JsonArray(rated.GroupBy(o => (Backend: S(o, "backend"), Model: S(o, "model")))
                .Select(g => (g.Key, Up: g.Count(o => S(o, "value") == "up"), All: g.Count()))
                .OrderByDescending(g => g.All).ThenBy(g => g.Key.Backend, StringComparer.Ordinal).ThenBy(g => g.Key.Model, StringComparer.Ordinal)
                .Select(g => (JsonNode)new JsonObject { ["backend"] = g.Key.Backend, ["model"] = g.Key.Model, ["up"] = g.Up, ["down"] = g.All - g.Up, ["few"] = g.All < MinMeaningful }).ToArray()),
            ["reasons"] = new JsonArray(s.Reasons.Select(kv => (JsonNode)new JsonObject { ["reason"] = kv.Key, ["count"] = kv.Value }).ToArray()),
            ["items"] = new JsonArray(rated.OrderByDescending(o => S(o, "time"), StringComparer.Ordinal).Take(max).Select(o => (JsonNode)new JsonObject
            {
                ["turn"] = S(o, "turn"), ["conversation"] = S(o, "conversation"), ["value"] = S(o, "value"), ["time"] = S(o, "time"),
                ["backend"] = S(o, "backend"), ["model"] = S(o, "model"), ["reasons"] = (o["reasons"] as JsonArray)?.DeepClone(),
                ["workflow"] = S(o, "workflow"), ["step"] = S(o, "step"),
                ["skills"] = (o["skills"] as JsonArray)?.DeepClone(), ["lessons"] = (o["lessons"] as JsonArray)?.DeepClone(),
                ["comment"] = S(o, "comment"), ["question"] = question?.Invoke(S(o, "conversation"), S(o, "turn"))
            }).ToArray()),
            ["lessonTitles"] = new JsonObject(rated.SelectMany(o => (o["lessons"] as JsonArray)?.OfType<JsonValue>().Select(v => v.ToString()) ?? Array.Empty<string>())
                .Distinct(StringComparer.Ordinal).Select(id => (id, title: lessonTitle?.Invoke(id))).Where(x => !string.IsNullOrWhiteSpace(x.title))
                .Select(x => KeyValuePair.Create(x.id, (JsonNode)x.title)))
        };
    }

    /// <summary>The current ratings, counted.</summary>
    public static Summary Summarise(IEnumerable<string> lines)
    {
        var s = new Summary();
        var rated = Current(lines);
        s.Up = rated.Count(o => S(o, "value") == "up");
        s.Down = rated.Count - s.Up;
        List<Row> By(Func<JsonObject, IEnumerable<string>> keys) =>
            rated.SelectMany(o => keys(o).Where(k => !string.IsNullOrEmpty(k)).Distinct().Select(k => (k, up: S(o, "value") == "up")))
                 .GroupBy(x => x.k).Select(g => new Row(g.Key, g.Count(x => x.up), g.Count(x => !x.up)))
                 .OrderByDescending(r => r.Up + r.Down).ThenBy(r => r.Key, StringComparer.Ordinal).ToList();
        s.Backends = By(o => new[] { S(o, "backend") });
        s.Models = By(o => new[] { S(o, "model") });
        s.Workflows = By(o => new[] { S(o, "workflow") });
        s.Tools = By(o => o["tools"] is JsonObject t ? t.Select(kv => kv.Key) : Enumerable.Empty<string>());
        s.Reasons = rated.Where(o => S(o, "value") == "down" && o["reasons"] is JsonArray)
                         .SelectMany(o => ((JsonArray)o["reasons"]).OfType<JsonValue>().Select(x => x.ToString()))
                         .GroupBy(x => x).Select(g => new KeyValuePair<string, int>(g.Key, g.Count()))
                         .OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal).ToList();
        return s;
    }

    /// <summary>The ratings section of `TcAgent.exe stats`.</summary>
    public static string Format(Summary s)
    {
        var o = new StringBuilder();
        o.AppendLine($"Answer ratings (TcAgent Chat): {s.Up} 👍, {s.Down} 👎");
        if (s.Up + s.Down == 0) return o.Append("  none yet - rate answers with 👍 / 👎 under each answer in the chat.").ToString();
        void Rows(string title, List<Row> rows, int max)
        {
            if (rows.Count == 0) return;
            o.AppendLine("  " + title + ":");
            foreach (var r in rows.Take(max)) o.AppendLine($"    {r.Key,-28} {r.Up,4} 👍 {r.Down,4} 👎");
        }
        Rows("by backend", s.Backends, 10);
        Rows("by model", s.Models, 10);
        Rows("by workflow", s.Workflows, 10);
        Rows("by tool", s.Tools, 15);
        if (s.Reasons.Count > 0) o.AppendLine("  top 👎 reasons: " + string.Join(", ", s.Reasons.Take(5).Select(kv => $"{kv.Key} ({kv.Value})")));
        return o.ToString().TrimEnd();
    }

    static string S(JsonObject o, string k) => (o?[k] as JsonValue)?.ToString();
}
