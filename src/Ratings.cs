// Ratings of chat answers (TcAgent-internal#579): 👍 / 👎 under an answer of the TcAgent Chat. They go into the feedback store
// (same file or team folder as tc_feedback, Feedback.cs) as records {kind:"rating"} - local only, nothing leaves the PC. A
// 👎 with reasons also creates a normal feedback entry. No prompt text or code is stored, only ids and metadata of the turn.
//
//   rating  {kind:"rating", id, turn, value: up|down|clear, time, machine, serverVersion, conversation, backend, model, effort,
//            workflow, step, skills[], lessons[], tools:{name:count}, seconds, tokensIn, tokensOut, cost, solution; a 👎 also
//            reasons[], comment}   (step, skills and lessons since #603: missing = not known, [] = none used)
//            earlier[] = the keys of those an earlier question of the chat loaded (the agent still knows them, this answer names them)
//            hashes:{"skills/<name>" | "lessons/<id>" | "workflows/<name>": fingerprint of its text when it was used} - a file
//            changed later starts again at 0, its former ratings count as older. The tcagent-version of a skill is no help here:
//            only the built-in skills have it, and it was not raised with every change.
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

    /// <summary>The reasons of an operator in the web Advisor (#677): people ask there for all kinds of things, not only for a fault.</summary>
    public static readonly string[] OperatorReasons = { "not correct", "incomplete", "question misunderstood", "hard to understand", "too long", "too slow", "other" };

    static bool FromOperator(JsonObject o) => S(o, "source") == DiagRatings.Source;

    static readonly string[] Copied = { "conversation", "backend", "model", "effort", "workflow", "step", "seconds", "tokensIn", "tokensOut", "cost", "solution", "question", "source" };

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
            r["reasons"] = new JsonArray(reasons.OfType<JsonValue>().Select(x => x.ToString()).Where(x => (FromOperator(meta) ? OperatorReasons : Reasons).Contains(x)).Distinct()
                                                .Select(x => (JsonNode)JsonValue.Create(x)!).ToArray());
        foreach (var k in new[] { "skills", "lessons" })           // names and ids only, what the turn used (#603)
            if (meta[k] is JsonArray used)
                r[k] = new JsonArray(used.OfType<JsonValue>().Select(x => x.ToString().Trim()).Where(x => x.Length is > 0 and <= 100).Distinct(StringComparer.OrdinalIgnoreCase)
                                         .Take(50).Select(x => (JsonNode)JsonValue.Create(x)!).ToArray());
        if (meta["earlier"] is JsonArray earlier && earlier.Count > 0) r["earlier"] = earlier.DeepClone();
        if (meta["hashes"] is JsonObject known)                     // the chat knows them from the moment the text was loaded
        {
            var h = new JsonObject();
            foreach (var key in UsedKeys(r)) if (known.FirstOrDefault(kv => kv.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Value is JsonValue v) h[key] = v.ToString();
            if (h.Count > 0) r["hashes"] = h;
        }
        if (value == "down" && S(meta, "comment")?.Trim() is { Length: > 0 } comment) r["comment"] = comment;     // what the user wrote, also in the report
        return r;
    }

    /// <summary>The feedback entry of a 👎 with reasons (tc_feedback fields), or null without reasons and comment.</summary>
    public static Dictionary<string, string> DownReport(JsonObject meta)
    {
        if (FromOperator(meta)) return null;       // about the machine, not about TcAgent: the engineer reads it in the Ratings tab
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
    public static List<JsonObject> Current(IEnumerable<string> lines)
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

    /// <summary>The current ratings of one conversation by turn id, as saved: the chat shows them again after a restart (#579).</summary>
    public static JsonObject OfConversation(IEnumerable<string> lines, string conversation) =>
        new(Current(lines).Where(o => S(o, "conversation") == conversation).Select(o => KeyValuePair.Create(S(o, "turn"), (JsonNode)o.DeepClone())));

    /// <summary>With fewer ratings the share of good answers says nothing yet (one 👍 = 100 %): greyed and at the end of the table.</summary>
    public const int MinMeaningful = 5;

    /// <summary>The records that delete ratings (Ratings tab): {"turns":[ids]} or {"backend":…, "model":…} for all of one model (missing =
    /// the ratings without one). The store is only appended to, other people may write to it at the same time: a "clear" like a rating taken
    /// back in the chat, marked as deleted. Only turns with a rating now; nothing else of the store changes.</summary>
    public static List<JsonObject> Delete(IEnumerable<string> lines, JsonObject what, DateTime now, string machine, string version)
    {
        var turns = (what?["turns"] as JsonArray)?.OfType<JsonValue>().Select(x => x.ToString()).ToHashSet(StringComparer.Ordinal);
        if (turns == null && (what == null || !what.ContainsKey("backend"))) throw new Exception("turns or backend and model are required");
        return Current(lines).Where(o => turns != null ? turns.Contains(S(o, "turn")) : S(o, "backend") == S(what, "backend") && S(o, "model") == S(what, "model"))
            .Select(o =>
            {
                var r = Record(new JsonObject { ["turn"] = S(o, "turn"), ["value"] = "clear" }, now, machine, version);
                r["deleted"] = true;
                // rated on a computer whose clock is ahead: the same time, the later line wins
                if (string.CompareOrdinal(S(o, "time"), S(r, "time")) > 0) r["time"] = S(o, "time");
                return r;
            }).ToList();
    }

    /// <summary>A short fingerprint of a knowledge text. Line ends, a BOM and spaces at the end of a line do not count (Git, editors).</summary>
    public static string Fingerprint(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", (text ?? "").TrimStart('\uFEFF').Replace("\r\n", "\n").Split('\n').Select(l => l.TrimEnd())).Trim())))[..12].ToLowerInvariant();

    /// <summary>The knowledge a rated answer used: "skills/plc-debugging", "lessons/L2026…", "workflows/bug-fix".</summary>
    public static IEnumerable<string> UsedKeys(JsonObject rating)
    {
        foreach (var kind in new[] { "skills", "lessons" })
            foreach (var x in (rating[kind] as JsonArray)?.OfType<JsonValue>() ?? Enumerable.Empty<JsonValue>()) yield return kind + "/" + x;
        if (S(rating, "workflow") is { } w) yield return "workflows/" + w;
    }

    /// <summary>Adds the fingerprints of the used files to a new rating. A file changed after the question was sent gets none: which
    /// text the agent had is not known then (the rating counts as older). The same for one loaded by an earlier question: only the
    /// fingerprint the chat kept counts. file(key) = its fingerprint now and when it was changed.</summary>
    public static void AddHashes(JsonObject rating, Func<string, (string Hash, DateTime Changed)?> file)
    {
        if (!DateTime.TryParseExact((S(rating, "turn") ?? "").Split('-')[0], "yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var asked)) return;
        var h = rating["hashes"] as JsonObject ?? new JsonObject();
        rating.Remove("hashes");
        var earlier = (rating["earlier"] as JsonArray)?.Select(x => x?.ToString()).ToHashSet(StringComparer.OrdinalIgnoreCase) ?? new HashSet<string>();
        foreach (var key in UsedKeys(rating))
            if (!h.ContainsKey(key) && !earlier.Contains(key) && file(key) is { } f && f.Changed <= asked) h[key] = f.Hash;
        if (h.Count > 0) rating["hashes"] = h;
    }

    static string HashOf(JsonObject rating, string key) =>
        (rating["hashes"] as JsonObject)?.FirstOrDefault(kv => kv.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Value?.ToString();

    /// <summary>The ratings of one knowledge file for the Files tab, null without any: {up, down, older, few, models[], reasons[]}. Only answers
    /// that used its text as it is now count as up / down; older = another text, or rated before 0.62.33. keys = key and fingerprint
    /// (a lessons file can have several lessons; an answer counts once).</summary>
    public static JsonObject ForFile(IReadOnlyCollection<JsonObject> rated, IReadOnlyDictionary<string, string> keys)
    {
        int up = 0, down = 0, older = 0;
        var why = new List<string>();
        var counted = new List<JsonObject>();
        foreach (var o in rated.OrderByDescending(o => S(o, "time"), StringComparer.Ordinal))
        {
            var used = UsedKeys(o).Where(k => keys.Keys.Contains(k, StringComparer.OrdinalIgnoreCase)).ToList();
            if (used.Count == 0) continue;
            if (!used.Any(k => HashOf(o, k) is { } h && keys.First(x => x.Key.Equals(k, StringComparison.OrdinalIgnoreCase)).Value == h)) { older++; continue; }
            counted.Add(o);
            if (S(o, "value") == "up") { up++; continue; }
            down++;
            var reason = string.Join(", ", (o["reasons"] as JsonArray)?.OfType<JsonValue>().Select(x => x.ToString()) ?? Array.Empty<string>());
            if (S(o, "comment") is { Length: > 0 } c) reason += (reason.Length > 0 ? ": " : "") + (c.Length > 120 ? c[..120] + " …" : c);
            if (why.Count < 3 && reason.Length > 0) why.Add(reason);
        }
        return up + down + older == 0 ? null : new JsonObject
        {
            ["up"] = up, ["down"] = down, ["older"] = older, ["few"] = up + down < MinMeaningful, ["models"] = ByModel(counted),
            ["reasons"] = new JsonArray(why.Select(x => (JsonNode)JsonValue.Create(x)!).ToArray())
        };
    }

    /// <summary>The counts per backend and model, the most rated first.</summary>
    static JsonArray ByModel(IEnumerable<JsonObject> rated) => new(rated.GroupBy(o => (Backend: S(o, "backend"), Model: S(o, "model")))
        .Select(g => (g.Key, Up: g.Count(o => S(o, "value") == "up"), All: g.Count()))
        .OrderByDescending(g => g.All).ThenBy(g => g.Key.Backend, StringComparer.Ordinal).ThenBy(g => g.Key.Model, StringComparer.Ordinal)
        .Select(g => (JsonNode)new JsonObject { ["backend"] = g.Key.Backend, ["model"] = g.Key.Model, ["up"] = g.Up, ["down"] = g.All - g.Up, ["few"] = g.All < MinMeaningful }).ToArray());

    /// <summary>The data of the Ratings tab (TcAgent.exe knowledge json, #597): the totals, the counts per backend and model, the
    /// 👎 reasons and the rated answers, newest first. question(conversation, turn) = its text from the saved chat, null if gone;
    /// lessonTitle(id) = the title of a lesson, null if it is not known here (another project, deleted);
    /// hashNow(key) = the fingerprint of a used file now; textOf(turn) = the file with the texts of an answer an operator rated; fileOf(id) = the feedback file with the record; pathOf(key) = a used file here.</summary>
    public static JsonObject Json(IEnumerable<string> lines, Func<string, string, string> question, int max = 500, Func<string, string> lessonTitle = null,
                                  Func<string, string> hashNow = null, Func<string, string> fileOf = null, Func<string, string> pathOf = null,
                                  Func<string, string> textOf = null)
    {
        var all = lines?.ToList();
        var rated = Current(all);
        var s = Summarise(all);
        return new JsonObject
        {
            ["up"] = s.Up, ["down"] = s.Down,
            ["models"] = ByModel(rated),
            ["reasons"] = new JsonArray(s.Reasons.Select(kv => (JsonNode)new JsonObject { ["reason"] = kv.Key, ["count"] = kv.Value }).ToArray()),
            ["items"] = new JsonArray(rated.OrderByDescending(o => S(o, "time"), StringComparer.Ordinal).Take(max).Select(o => (JsonNode)new JsonObject
            {
                ["id"] = S(o, "id"), ["file"] = S(o, "id") is { } id ? fileOf?.Invoke(id) : null,
                ["source"] = S(o, "source"), ["text"] = FromOperator(o) ? textOf?.Invoke(S(o, "turn")) : null,
                ["turn"] = S(o, "turn"), ["conversation"] = S(o, "conversation"), ["value"] = S(o, "value"), ["time"] = S(o, "time"), ["machine"] = S(o, "machine"),
                ["backend"] = S(o, "backend"), ["model"] = S(o, "model"), ["reasons"] = (o["reasons"] as JsonArray)?.DeepClone(),
                ["workflow"] = S(o, "workflow"), ["step"] = S(o, "step"),
                ["skills"] = (o["skills"] as JsonArray)?.DeepClone(), ["lessons"] = (o["lessons"] as JsonArray)?.DeepClone(), ["earlier"] = (o["earlier"] as JsonArray)?.DeepClone(),
                // used files with another text now than in the rated answer
                ["changed"] = new JsonArray(UsedKeys(o).Where(k => HashOf(o, k) is { } h && hashNow?.Invoke(k) is { } now && now != h).Select(k => (JsonNode)JsonValue.Create(k)!).ToArray()),
                ["comment"] = S(o, "comment"), ["question"] = question?.Invoke(S(o, "conversation"), S(o, "turn"))
            }).ToArray()),
            ["paths"] = new JsonObject(rated.SelectMany(UsedKeys).Distinct(StringComparer.OrdinalIgnoreCase).Select(k => (k, path: pathOf?.Invoke(k))).Where(x => x.path != null)
                .Select(x => KeyValuePair.Create(x.k, (JsonNode)x.path))),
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
        o.AppendLine($"Answer ratings (TcAgent Chat and web Advisor): {s.Up} 👍, {s.Down} 👎");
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
