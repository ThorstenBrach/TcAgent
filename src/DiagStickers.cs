// Sticker formats of a person for the QR codes of the I/Os (TcAgent-internal#652): the sheet or the roll of a label printer, the
// size and place of the labels and the lines of text on them. One file for all projects of this PC, since a format belongs to the
// paper and the printer. The four usual A4 sheets are in io.js. Pure rules and one file. SPDX-License-Identifier: MIT
using System.IO.Compression;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TcAgent;

public static class DiagStickers
{
    public const string Format = "tcagent.stickers/1";
    public const int MaxFormats = 50, MaxLines = 5, MaxName = 40, MaxText = 80, MaxOnSheet = 400;

    /// <summary>the numbers of a format in mm (columns, rows and copies of each label: how many), each with its limits</summary>
    static readonly (string Name, double From, double To)[] numbers =
    {
        ("pageWidth", 10, 450), ("pageHeight", 5, 450), ("columns", 1, 20), ("rows", 1, 40), ("width", 8, 450), ("height", 5, 450),
        ("left", 0, 200), ("top", 0, 200), ("gapX", 0, 100), ("gapY", 0, 100), ("qrSize", 0, 200), ("copies", 1, 10)
    };

    /// <summary>The format with nothing in it but what is known, or an ArgumentException that says what is wrong.</summary>
    public static JsonObject Check(JsonNode node)
    {
        if (node is not JsonObject o) throw new ArgumentException("no sticker format");
        var name = Str(o["name"])?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > MaxName || name.Any(char.IsControl)) throw new ArgumentException($"a name of 1 to {MaxName} characters is missing");
        var r = new JsonObject { ["name"] = name }; var v = new Dictionary<string, double>();
        foreach (var (key, from, to) in numbers)
        {
            if (o[key] is not JsonValue x || !x.TryGetValue<double>(out var d) || !(d >= from && d <= to)) throw new ArgumentException($"{key}: a number from {from} to {to}");
            if (key is "columns" or "rows" or "copies" && d != Math.Floor(d)) throw new ArgumentException($"{key}: a whole number");
            r[key] = v[key] = Math.Round(d, 2);
        }
        if (v["columns"] * v["rows"] > MaxOnSheet) throw new ArgumentException($"at most {MaxOnSheet} labels on a sheet");
        // what the makers of the sheets print is rounded: half a millimetre more is no mistake
        double Need(string at, string n, string size, string gap) => v[at] + v[n] * v[size] + (v[n] - 1) * v[gap];
        if (Need("left", "columns", "width", "gapX") is var w && w > v["pageWidth"] + .5) throw new ArgumentException($"the labels need {w:0.#} mm, the sheet is {v["pageWidth"]:0.#} mm wide");
        if (Need("top", "rows", "height", "gapY") is var h && h > v["pageHeight"] + .5) throw new ArgumentException($"the labels need {h:0.#} mm, the sheet is {v["pageHeight"]:0.#} mm high");
        r["qr"] = Str(o["qr"]) is "left" or "right" or "top" ? Str(o["qr"]) : throw new ArgumentException("qr: left, right or top");
        r["invert"] = o["invert"] is JsonValue inv && inv.TryGetValue<bool>(out var dark) && dark;
        var lines = new JsonArray();
        foreach (var l in (o["lines"] as JsonArray ?? new()).OfType<JsonObject>())
        {
            var text = Str(l["text"])?.Trim(); if (string.IsNullOrEmpty(text)) continue;
            if (text.Length > MaxText || text.Any(char.IsControl)) throw new ArgumentException($"lines: at most {MaxText} characters each");
            if (l["size"] is not JsonValue s || !s.TryGetValue<double>(out var size) || !(size >= 3 && size <= 72)) throw new ArgumentException("lines: a size from 3 to 72 pt");
            lines.Add(new JsonObject { ["text"] = text, ["size"] = Math.Round(size, 1), ["bold"] = l["bold"] is JsonValue b && b.TryGetValue<bool>(out var on) && on });
        }
        if (lines.Count > MaxLines) throw new ArgumentException($"at most {MaxLines} lines");
        r["lines"] = lines;
        return r;
    }

    // ---------------------------------------------------------------- a table for the software of a label printer
    /// <summary>An Excel file with text cells only: Excel would take a designation like +S1-611K4 of a CSV file for a formula.</summary>
    public static byte[] Table(IEnumerable<string[]> rows)
    {
        static string X(string s) => System.Security.SecurityElement.Escape(new string((s ?? "").Where(c => c is '\t' or '\n' || c >= ' ' && c is not ('\ufffe' or '\uffff')).ToArray()));
        const string Head = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>", Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main", Rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships", Pack = "http://schemas.openxmlformats.org/package/2006/";
        var sheet = string.Concat(rows.Select((r, i) => $"<row r=\"{i + 1}\">" + string.Concat(r.Select((c, k) => $"<c r=\"{(char)('A' + k)}{i + 1}\" t=\"inlineStr\"><is><t xml:space=\"preserve\">{X(c)}</t></is></c>")) + "</row>"));
        using var m = new MemoryStream();
        using (var z = new ZipArchive(m, ZipArchiveMode.Create, true))
            foreach (var (name, text) in new[]
            {
                ("[Content_Types].xml", $"<Types xmlns=\"{Pack}content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/><Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/></Types>"),
                ("_rels/.rels", $"<Relationships xmlns=\"{Pack}relationships\"><Relationship Id=\"rId1\" Type=\"{Rel}/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>"),
                ("xl/workbook.xml", $"<workbook xmlns=\"{Main}\" xmlns:r=\"{Rel}\"><sheets><sheet name=\"Labels\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>"),
                ("xl/_rels/workbook.xml.rels", $"<Relationships xmlns=\"{Pack}relationships\"><Relationship Id=\"rId1\" Type=\"{Rel}/worksheet\" Target=\"worksheets/sheet1.xml\"/></Relationships>"),
                ("xl/worksheets/sheet1.xml", $"<worksheet xmlns=\"{Main}\"><cols><col min=\"1\" max=\"8\" width=\"28\" customWidth=\"1\"/></cols><sheetData>{sheet}</sheetData></worksheet>")
            })
            { using var w = new StreamWriter(z.CreateEntry(name).Open(), new System.Text.UTF8Encoding(false)); w.Write(Head + text); }
        return m.ToArray();
    }

    static string Str(JsonNode n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
    static string NameOf(JsonNode o) => o["name"]!.ToString();

    /// <summary>What is wrong in the file (a person may have edited it) is left out.</summary>
    public static List<JsonObject> List(string file)
    {
        if (!File.Exists(file)) return new();
        JsonObject o;
        try { o = JsonNode.Parse(File.ReadAllText(file)) as JsonObject; } catch (JsonException ex) { throw new ArgumentException(file + ": " + ex.Message); }
        if (Str(o?["format"]) != Format) throw new ArgumentException(file + ": not the format " + Format);
        var r = new List<JsonObject>();
        foreach (var x in o["formats"] as JsonArray ?? new()) try { r.Add(Check(x)); } catch (ArgumentException) { }
        return r.DistinctBy(NameOf, StringComparer.OrdinalIgnoreCase).Take(MaxFormats).OrderBy(NameOf, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Keeps a format; one with the same name is replaced.</summary>
    public static void Save(string file, JsonNode format)
    {
        var f = Check(format); var all = List(file); all.RemoveAll(x => NameOf(x).Equals(NameOf(f), StringComparison.OrdinalIgnoreCase));
        if (all.Count >= MaxFormats) throw new ArgumentException($"at most {MaxFormats} formats");
        all.Add(f); Write(file, all);
    }

    public static void Delete(string file, string name)
    {
        var all = List(file); if (all.RemoveAll(x => NameOf(x).Equals(name, StringComparison.OrdinalIgnoreCase)) == 0) throw new ArgumentException("no such format: " + name);
        Write(file, all);
    }

    static void Write(string file, List<JsonObject> all)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!); var temp = file + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        File.WriteAllText(temp, new JsonObject { ["format"] = Format, ["formats"] = new JsonArray(all.Select(x => (JsonNode)x).ToArray()) }.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + "\n");
        File.Move(temp, file, true);
    }
}
