// Saved questions of the web Advisor chat: a person keeps a question under a name and gets it back by typing "/". One file per
// project, prompts\prompts.json below the folder of the pages. A saved question is only text: it goes into the input box, and
// the person sends it like any other question. SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TcAgent;

public static class DiagPrompts
{
    public const int MaxPrompts = 100, MaxNameChars = 60;

    static readonly JsonSerializerOptions Out = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, WriteIndented = true };

    static string FileOf(string folder) => Path.Combine(folder, "prompts", "prompts.json");

    /// <summary>The saved questions by name. Entries that are no question (the file may have been edited) are left out.</summary>
    public static List<(string Name, string Text)> List(string folder)
    {
        var f = FileOf(folder);
        if (!File.Exists(f)) return new();
        JsonArray a;
        try { a = JsonNode.Parse(File.ReadAllText(f)) as JsonArray; } catch (JsonException ex) { throw new ArgumentException("invalid JSON in prompts.json: " + ex.Message); }
        return (a ?? new JsonArray()).OfType<JsonObject>().Select(o => (Name: Str(o["name"]), Text: Str(o["text"])))
            .Where(p => Problem(p.Name, p.Text) == null).Take(MaxPrompts).OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Keeps a question; one with the same name is replaced.</summary>
    public static void Save(string folder, string name, string text)
    {
        name = name?.Trim(); text = text?.Trim();
        if (Problem(name, text) is { } p) throw new ArgumentException(p);
        var l = List(folder).Where(x => !Same(x.Name, name)).ToList();
        if (l.Count >= MaxPrompts) throw new ArgumentException($"at most {MaxPrompts} saved questions");
        l.Add((name, text));
        Write(folder, l);
    }

    public static void Delete(string folder, string name)
    {
        var l = List(folder);
        if (l.RemoveAll(x => Same(x.Name, name)) == 0) throw new ArgumentException("no such saved question");
        Write(folder, l);
    }

    static bool Same(string a, string b) => string.Equals(a, b?.Trim(), StringComparison.OrdinalIgnoreCase);

    static string Problem(string name, string text) =>
        string.IsNullOrWhiteSpace(name) || name.Length > MaxNameChars || name.Any(char.IsControl) ? $"a name of 1 to {MaxNameChars} characters is missing" :
        string.IsNullOrWhiteSpace(text) || text.Length > DiagRequests.MaxChatQuestionChars ? $"a question of 1 to {DiagRequests.MaxChatQuestionChars} characters is missing" : null;

    static string Str(JsonNode n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    static void Write(string folder, List<(string Name, string Text)> l)
    {
        var f = FileOf(folder);
        Directory.CreateDirectory(Path.GetDirectoryName(f)!);
        File.WriteAllText(f + ".tmp", new JsonArray(l.Select(p => (JsonNode)new JsonObject { ["name"] = p.Name, ["text"] = p.Text }).ToArray()).ToJsonString(Out));
        File.Move(f + ".tmp", f, true);
    }
}
