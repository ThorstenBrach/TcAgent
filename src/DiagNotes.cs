// Documents a person kept from the web Advisor chat, and the categories of the tab Knowledge (TcAgent-internal#669): they are the folders. An answer
// with its diagrams is kept as Markdown, in a folder per category; the agent writes nothing, the person presses the button.
// What the AI wrote says so until a person marks it as checked - else a wrong explanation would become the source of the next
// answer. Pure files and text, linked into the unit tests. SPDX-License-Identifier: MIT
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace TcAgent;

public static class DiagNotes
{
    public const int MaxTextChars = 40_000, MaxTitleChars = 100, MaxNotes = 500, MaxCategoryChars = 40;
    const string Source = "source: TcAgent web Advisor, written by the AI";

    public sealed record Note(string Title, string Question, DateTime Created, DateTime? Checked, string Text);

    // ---------------------------------------------------------------- where they are
    /// <summary>The setting TCAGENT_WEB_DOC_FOLDER: empty = a folder of TcAgent per project, "project" = with the PLC project, else a folder.</summary>
    public static string Folder(string setting, string solution, string userRoot)
    {
        var s = Environment.ExpandEnvironmentVariables((setting ?? "").Trim().Trim('"'));
        if (s.Length == 0 || s.Equals("project", StringComparison.OrdinalIgnoreCase) && solution == null)
            return Path.Combine(userRoot, "web-advisor", "documents", solution == null ? "page" : DiagPages.Slug(Path.GetFileName(solution.TrimEnd('\\', '/'))));
        if (s.Equals("project", StringComparison.OrdinalIgnoreCase)) return Path.Combine(solution, ".tcagent", "knowledge");
        return Path.IsPathFullyQualified(s) ? s : throw new ArgumentException("the folder of the setting \"Where documents are kept\" needs a full path: " + s);
    }

    // ---------------------------------------------------------------- categories
    static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
        { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" };

    /// <summary>A category is a folder, with / between a folder and the one in it; as a person typed it -> usable as such.</summary>
    public static string Category(string name)
    {
        var parts = (name ?? "").Split('/', '\\').Select(p => Regex.Replace(p.Trim(), @"\s+", " ")).ToArray();
        if (parts.Length > 3 || parts.Any(p => p.Length is 0 or > MaxCategoryChars || Reserved.Contains(p.Split('.')[0]) || !Regex.IsMatch(p, @"\A[\p{L}\p{N}](?:[\p{L}\p{N}\p{M} _\-(),&+.]*[\p{L}\p{N}\p{M})_])?\z", RegexOptions.CultureInvariant)))
            throw new ArgumentException($"a category is the name of a folder: 1 to {MaxCategoryChars} letters, digits, spaces and - _ ( ) , & + .");
        return string.Join("/", parts);
    }

    /// <summary>The folders below the registered one, as they are called; a document directly in it has the name of the registered
    /// folder itself, in the folder for kept documents (own) it has none.</summary>
    public static string CategoryOf(string path, string root, bool own)
    {
        var dir = Path.GetRelativePath(root, Path.GetDirectoryName(path)!).Replace('\\', '/');
        if (dir != "." && !dir.StartsWith("..", StringComparison.Ordinal)) return dir;
        return own ? "" : Path.GetFileName(root.TrimEnd('\\', '/'));
    }

    // ---------------------------------------------------------------- the documents
    static readonly Regex Head = new(@"\A---\r?\n(?<head>.*?)\r?\n---\r?\n", RegexOptions.Singleline | RegexOptions.CultureInvariant);

    public static bool IsNote(string path)
    {
        if (!Path.GetExtension(path).Equals(".md", StringComparison.OrdinalIgnoreCase)) return false;
        try { using var r = new StreamReader(path, Encoding.UTF8); return r.ReadLine() == "---" && r.ReadLine() == Source; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    static string Line(string s) => Regex.Replace(s ?? "", @"[\p{Cc}\p{Cf}\s]+", " ").Trim();

    static string ToFile(Note n) =>
        $"---\n{Source}\ntitle: {n.Title}\nquestion: {n.Question}\ncreated: {n.Created:yyyy-MM-dd HH:mm}\nchecked: {(n.Checked is { } c ? c.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : "no, not checked by a person")}\n---\n\n{n.Text.Trim()}\n";

    public static Note Read(string path)
    {
        var t = File.ReadAllText(path, Encoding.UTF8);
        var m = Head.Match(t);
        if (!m.Success) throw new ArgumentException("no document of the web Advisor");
        string S(string k) => Regex.Match(m.Groups["head"].Value, "^" + k + ": (.*?)\r?$", RegexOptions.Multiline) is { Success: true } x ? x.Groups[1].Value.Trim() : "";
        DateTime? D(string k) => DateTime.TryParseExact(S(k), "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
        return new Note(S("title") is { Length: > 0 } title ? title : Path.GetFileNameWithoutExtension(path), S("question"), D("created") ?? File.GetLastWriteTime(path), D("checked"), t[m.Length..].Trim());
    }

    static string Title(string title)
    {
        var t = Line(title);
        return t.Length is > 0 and <= MaxTitleChars ? t : throw new ArgumentException($"a name of 1 to {MaxTitleChars} characters is missing");
    }

    /// <summary>Keeps an answer as a new document; one with the same name stays, the new one gets a number.</summary>
    public static string Save(string folder, string category, string title, string question, string text, DateTime now)
    {
        title = Title(title); category = Category(category);
        if (string.IsNullOrWhiteSpace(text) || text.Length > MaxTextChars) throw new ArgumentException($"a text of 1 to {MaxTextChars} characters is missing");
        if (Directory.Exists(folder) && Directory.EnumerateFiles(folder, "*.md", SearchOption.AllDirectories).Take(MaxNotes).Count() >= MaxNotes) throw new ArgumentException($"at most {MaxNotes} documents");
        var q = Line(question);
        var f = Free(Path.Combine(folder, category.Replace('/', Path.DirectorySeparatorChar)), title);
        Write(f, ToFile(new Note(title, q.Length > 500 ? q[..500] : q, now, null, text.Replace("\r\n", "\n"))));
        return f;
    }

    static string Free(string dir, string title)
    {
        var slug = DiagPages.Slug(title);
        for (int i = 1; ; i++) { var f = Path.Combine(dir, slug + (i == 1 ? "" : "-" + i) + ".md"); if (!File.Exists(f)) return f; }
    }

    /// <summary>Another name, or checked by a person; null = stays as it is.</summary>
    public static void Change(string path, string title, bool? isChecked, DateTime now)
    {
        var n = Read(path);
        if (title != null) n = n with { Title = Title(title) };
        if (isChecked is { } c) n = n with { Checked = c ? now : null };
        Write(path, ToFile(n));
    }

    /// <summary>Into the folder of another category; the new path.</summary>
    public static string Move(string path, string folder, string category)
    {
        var dir = Path.Combine(folder, Category(category).Replace('/', Path.DirectorySeparatorChar));
        if (string.Equals(Path.GetDirectoryName(path), dir, StringComparison.OrdinalIgnoreCase)) return path;
        Directory.CreateDirectory(dir);
        var to = Free(dir, Read(path).Title);
        File.Move(path, to);
        return to;
    }

    static void Write(string file, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file + ".tmp", text, new UTF8Encoding(false));
        File.Move(file + ".tmp", file, true);
    }
}
