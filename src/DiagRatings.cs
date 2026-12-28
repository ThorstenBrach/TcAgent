// Ratings of the answers of the web Advisor chat (TcAgent-internal#677). The rating itself goes into the feedback store with the
// ones of the TcAgent Chat (Ratings.cs), with source "web-advisor". The engineer was not there when an operator found an answer
// bad, so the question and the answer of a 👎 are kept as well - in a folder of this PC, never in the feedback store, which can be
// shared by a team. Pure file logic, so the unit tests link this file. SPDX-License-Identifier: MIT
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace TcAgent;

public static class DiagRatings
{
    public const string Source = "web-advisor", Backend = "Web Advisor";
    public const int MaxText = 60000, MaxComment = 2000, KeepDays = 90;

    /// <summary>An answer that was given and can be rated.</summary>
    public sealed record Answer(string Turn, string Question, string Text, double Seconds, Dictionary<string, int> Tools);

    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TcAgent", "web-advisor", "rated");

    /// <summary>The same form as in the TcAgent Chat (ChatTurnActions.NewTurnId).</summary>
    public static string NewTurn(DateTime now) => now.ToString("yyyyMMddHHmmss") + "-" + Guid.NewGuid().ToString("N")[..6];

    /// <summary>The file with the texts of a rated answer; null for an id that is none (it can come from a shared store).</summary>
    public static string FileOf(string folder, string turn) =>
        turn != null && Regex.IsMatch(turn, @"^[A-Za-z0-9-]{1,64}\z") ? Path.Combine(folder, turn + ".json") : null;

    /// <summary>What the page sends, with what the server knows about the answer, for Ratings.Record.</summary>
    public static JsonObject Meta(JsonObject b, Answer a, string solution)
    {
        var comment = (b?["comment"] as JsonValue)?.ToString().Trim();
        return new JsonObject
        {
            ["turn"] = a.Turn, ["value"] = (b?["value"] as JsonValue)?.ToString(), ["source"] = Source, ["backend"] = Backend, ["seconds"] = a.Seconds, ["solution"] = solution,
            ["tools"] = new JsonObject(a.Tools.Select(t => KeyValuePair.Create(t.Key, (JsonNode)t.Value))),
            ["reasons"] = (b?["reasons"] as JsonArray)?.DeepClone(), ["comment"] = comment?.Length > MaxComment ? comment[..MaxComment] : comment
        };
    }

    /// <summary>Keeps the texts of a 👎; those older than the saved conversations of the chat go.</summary>
    public static void Keep(string folder, Answer a, DateTime now)
    {
        Directory.CreateDirectory(folder);
        foreach (var f in Directory.EnumerateFiles(folder, "*.json"))
            try { if (File.GetLastWriteTime(f) < now.AddDays(-KeepDays)) File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        string Cut(string s) => s.Length > MaxText ? s[..MaxText] + " …" : s;
        File.WriteAllText(FileOf(folder, a.Turn), new JsonObject { ["question"] = Cut(a.Question), ["answer"] = Cut(a.Text) }
            .ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    }

    /// <summary>The rating was taken back or deleted: its texts go, too.</summary>
    public static void Forget(string folder, string turn) { if (FileOf(folder, turn) is { } f && File.Exists(f)) File.Delete(f); }

    /// <summary>The kept question, null without one.</summary>
    public static string Question(string folder, string turn)
    {
        try { return FileOf(folder, turn) is { } f && File.Exists(f) ? (JsonNode.Parse(File.ReadAllText(f))?["question"] as JsonValue)?.ToString() : null; }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }
}
