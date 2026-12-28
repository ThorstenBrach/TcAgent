// The variables of one ads_write call (TcAgent-internal#679): one variable (symbol + value, as before) or several (writes: a list
// of symbol and value). Several variables are confirmed with ONE question that lists all of them. Pure logic (no ADS, no IDE),
// so the unit tests link this file.
//
// SPDX-License-Identifier: MIT
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace TcAgent;

public static class AdsWrites
{
    /// <summary>The most variables of one call: the user has to be able to read the whole list.</summary>
    public const int Max = 50;

    /// <summary>The variables to write in the given order (the same symbol may come more than once). Throws with a hint for the
    /// agent when the arguments are missing, mixed or incomplete.</summary>
    public static List<(string Symbol, string Value)> Parse(JsonObject a)
    {
        var symbol = Text(a?["symbol"])?.Trim();
        var value = Text(a?["value"]);
        var writes = a?["writes"];
        // some clients send a list as its JSON text
        if (writes is JsonValue jv && jv.TryGetValue<string>(out var json))
        {
            if (string.IsNullOrWhiteSpace(json)) writes = null;
            else
                try { writes = JsonNode.Parse(json); }
                catch (System.Text.Json.JsonException) { throw new Exception("writes is not a list: " + Example); }
        }
        if (writes is JsonArray { Count: 0 }) writes = null;
        if (writes == null)
            return new List<(string, string)>
            {
                (string.IsNullOrEmpty(symbol) ? throw new Exception("symbol is required: the symbol path (or writes for several variables)") : symbol,
                 value ?? throw new Exception("value is required: the new value"))
            };
        if (!string.IsNullOrEmpty(symbol) || value != null)
            throw new Exception("Give either writes (several variables) or symbol + value (one variable), not both.");
        if (writes is not JsonArray list) throw new Exception("writes is not a list: " + Example);
        if (list.Count > Max) throw new Exception($"At most {Max} variables per call - split the list.");
        var result = new List<(string, string)>();
        for (var i = 0; i < list.Count; i++)
        {
            var o = list[i] as JsonObject;
            var s = Text(o?["symbol"])?.Trim();
            var v = Text(o?["value"]);
            if (string.IsNullOrEmpty(s) || v == null) throw new Exception($"writes, entry {i + 1}: symbol and value are required, {Example}");
            result.Add((s, v));
        }
        return result;
    }

    /// <summary>The question to the user: every variable with its full value, one line each.</summary>
    public static string Describe(IReadOnlyList<(string Symbol, string Value)> writes, string on, string port)
    {
        if (writes.Count == 1) return $"Write variable {Line(writes[0])}{on}, port {port}.";
        return $"Write these {writes.Count} variables{on}, port {port}, in this order:\n" + string.Join("\n", writes.Select(w => "- " + Line(w)));
    }

    /// <summary>Checks every variable first and writes only when all are fine; then in the given order, up to the first error.
    /// The error names what was written and what was not.</summary>
    public static string Run<T>(IReadOnlyList<(string Symbol, string Value)> writes, Func<string, string, T> prepare, Func<T, string> write)
    {
        var ready = new List<T>();
        var errors = new List<string>();
        foreach (var (s, v) in writes)
            try { ready.Add(prepare(s, v)); }
            catch (Exception ex) when (writes.Count > 1) { errors.Add($"- {s}: {(ex.InnerException ?? ex).Message}"); }
        if (errors.Count > 0)
            throw new Exception($"NOTHING was written, {errors.Count} of {writes.Count} variables cannot be written:\n" + string.Join("\n", errors));
        if (writes.Count == 1) return write(ready[0]);
        var done = new List<string>();
        for (var i = 0; i < ready.Count; i++)
            try { done.Add($"{writes[i].Symbol}: {write(ready[i])}"); }
            catch (Exception ex)
            {
                throw new Exception($"{writes[i].Symbol}: {(ex.InnerException ?? ex).Message}\n" +
                                    $"Written before ({done.Count}): {(done.Count == 0 ? "none" : "\n" + string.Join("\n", done))}\n" +
                                    $"NOT written after it ({writes.Count - i - 1}): {(i == writes.Count - 1 ? "none" : string.Join(", ", writes.Skip(i + 1).Select(w => w.Symbol)))}", ex);
            }
        return $"{done.Count} variables written:\n" + string.Join("\n", done);
    }

    const string Example = "e.g. [{\"symbol\":\"MAIN.bStart\",\"value\":\"TRUE\"},{\"symbol\":\"MAIN.nSpeed\",\"value\":\"100\"}]";

    // one line per variable: a line break inside a value must not look like another entry of the list
    static string Line((string Symbol, string Value) w) => $"{OneLine(w.Symbol)} := {OneLine(w.Value)}";
    static string OneLine(string s) => Regex.Replace(s, @"[\r\n\u0085\u2028\u2029]+", " ");

    static string Text(JsonNode n) => n is JsonValue v ? v.ToString() : null;
}
