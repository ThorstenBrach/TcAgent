// The confirmation question as an MCP elicitation form, and what the answer of the client means (TcAgent-internal#637).
// The form was a single checkbox, off by default: whoever pressed "Accept" without ticking it sent "accept" with
// confirm=false, and the action was refused as "Rejected by the user" although the user had agreed (FB-904D1B2C). Now the user
// picks Yes or No, and an answer without a choice, or none in time, is not executed but is no "Rejected by the user" either.
// Pure logic (no IDE, no client), so the unit tests link this file.
//
// SPDX-License-Identifier: MIT
using System.Text.Json.Nodes;

namespace TcAgent;

public static class ConfirmForm
{
    /// <summary>Yes = execute. No = the user refused. NotShown = the client could not show the question.
    /// NoAnswer = the question was shown, but nobody chose Yes or No (in time). Only Yes ever executes.</summary>
    public enum Answer { Yes, No, NotShown, NoAnswer }

    /// <summary>A decline/cancel faster than this comes from a client that cannot show the question, not from a person.</summary>
    public const int ShownAfterMs = 1500;

    /// <summary>The question of tc_plc_online: the command first, because the path begins with the PLC and the cards show it
    /// as "PLC > Project" (TcAgent-internal#703). on = " on target system x", or "".</summary>
    public static string PlcOnline(string path, System.Collections.Generic.IReadOnlyCollection<string> commands, string on)
    {
        var todo = commands.Count == 0 ? "PLC command" : string.Join(", ", commands);
        return char.ToUpperInvariant(todo[0]) + todo[1..] + (string.IsNullOrEmpty(path) ? "" : ": " + path) + on + ".";
    }

    public static JsonObject Schema() => new()
    {
        ["type"] = "object",
        ["properties"] = new JsonObject
        {
            ["decision"] = new JsonObject
            {
                ["type"] = "string", ["title"] = "Execute?", ["description"] = "Yes executes the action, No leaves everything unchanged",
                ["enum"] = new JsonArray("yes", "no"), ["enumNames"] = new JsonArray("Yes, execute", "No, do not execute")
            }
        },
        ["required"] = new JsonArray("decision")
    };

    /// <summary>outcome and ms: Mcp.LastElicitOutcome / LastElicitMs; content: the form of an "accept", otherwise null.</summary>
    public static Answer Evaluate(string outcome, long ms, JsonObject content) => outcome switch
    {
        "accept" => ((content?["decision"] as JsonValue)?.ToString() ?? "").Trim().ToLowerInvariant() switch
        {
            "yes" => Answer.Yes,
            "no" => Answer.No,
            _ => Answer.NoAnswer
        },
        "timeout" => Answer.NoAnswer,
        "decline" when ms >= ShownAfterMs => Answer.No,
        // closed without a choice, or cancelled by the client when its tool call timed out: no decision of the user
        "cancel" when ms >= ShownAfterMs => Answer.NoAnswer,
        _ => Answer.NotShown
    };
}
