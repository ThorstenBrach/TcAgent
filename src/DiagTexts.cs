// The texts of the page of the web Advisor in the languages a person added (TcAgent-internal#666): translated once by the agent,
// then kept in one file per language that a person can correct. The file has the same form as the texts of a view
// ({"lang":"en","texts":{"pl":{English text: translation}}}), so a text that is new or changed in a later version is simply missing.
// SPDX-License-Identifier: MIT
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TcAgent;

public sealed class DiagTexts
{
    readonly string folder;
    readonly JsonObject english, german;
    public DiagTexts(string folder, string textsJs)
    {
        this.folder = folder;
        // "const T = {...};": pure JSON between the braces
        var all = (JsonObject)JsonNode.Parse(textsJs[textsJs.IndexOf('{')..(textsJs.LastIndexOf('}') + 1)])!;
        english = (JsonObject)all["en"]!; german = (JsonObject)all["de"]!;
    }

    public static bool BuiltIn(string lang) => lang is "de" or "en";
    string FileOf(string lang) => DiagLang.IsCode(lang) ? Path.Combine(folder, lang + ".json") : throw new ArgumentException("no language: " + lang);

    static IEnumerable<string> Leaves(JsonNode n) => n switch
    {
        JsonObject o => o.SelectMany(kv => Leaves(kv.Value)),
        JsonArray a => a.SelectMany(Leaves),
        _ => new[] { n!.ToString() }
    };

    /// <summary>Every English text with its German one, which tells the translator what a short word means.</summary>
    public List<(string English, string German)> Source()
    {
        var page = DiagPages.Texts(DiagPages.Controller(false)).Zip(DiagPages.Texts(DiagPages.Controller(true)));
        return Leaves(english).Zip(Leaves(german)).Concat(page).GroupBy(x => x.First).Select(g => g.First()).ToList();
    }

    /// <summary>What the file of the language has; an unreadable one counts as empty and is not overwritten (see Save).</summary>
    public JsonObject Load(string lang, out string error)
    {
        error = null;
        var f = FileOf(lang);
        try
        {
            if (File.Exists(f)) return JsonNode.Parse(File.ReadAllText(f, Encoding.UTF8)) is JsonObject o && o["texts"]?[lang] is JsonObject ? o : throw new JsonException("no texts." + lang);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException) { error = Path.GetFileName(f) + ": " + ex.Message; }
        return new JsonObject { ["lang"] = "en", ["texts"] = new JsonObject { [lang] = new JsonObject() } };
    }

    static string Str(JsonNode n) => n is JsonValue v && v.TryGetValue<string>(out var s) && s.Trim().Length > 0 ? s : null;

    public List<(string English, string German)> Missing(JsonObject file, string lang) => Source().Where(s => Str(file["texts"]![lang]![s.English]) == null).ToList();

    public void Save(string lang, JsonObject file)
    {
        Directory.CreateDirectory(folder);
        var f = FileOf(lang); var tmp = f + ".tmp";
        File.WriteAllText(tmp, file.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }), new UTF8Encoding(false));
        File.Move(tmp, f, true);
    }

    /// <summary>The texts as the page wants them; English where a translation is missing.</summary>
    public JsonObject ForPage(JsonObject file, string lang)
    {
        var t = file["texts"]![lang]!;
        JsonNode Of(JsonNode n) => n switch
        {
            JsonObject o => new JsonObject(o.Select(kv => KeyValuePair.Create(kv.Key, Of(kv.Value)))),
            JsonArray a => new JsonArray(a.Select(Of).ToArray()),
            _ => JsonValue.Create(Fit(n!.ToString(), Str(t[n.ToString()])))
        };
        return (JsonObject)Of(english);
    }

    /// <summary>A blank at the start or end belongs to the text ("The chat is not available: "), a translator tends to drop it.</summary>
    static string Fit(string english, string s) => s == null ? english : (english[0] == ' ' ? " " : "") + s.Trim() + (english[^1] == ' ' ? " " : "");

    /// <summary>The built-in page Controller in the language.</summary>
    public JsonObject Controller(string lang, IReadOnlyList<(int? Port, string Name)> plcs)
    {
        var p = DiagPages.Controller(lang == "de", plcs);
        if (BuiltIn(lang)) return p;
        p["lang"] = "en"; p["texts"] = Load(lang, out _)["texts"]!.DeepClone();
        p = DiagPages.In(p, lang);
        p.Remove("lang"); p.Remove("texts");
        return p;
    }
}
