// Finding symbols by the words of their path and comment, and keeping the answer short (TcAgent-internal#647). A project with
// 200,000 symbols made ads_symbols return 16 MB in one answer, which no chat can read. Pure logic, linked into the unit tests.
//
// SPDX-License-Identifier: MIT
using System.Text;

namespace TcAgent;

public static class SymbolSearch
{
    /// <summary>Symbols in one answer unless the caller asks for another number.</summary>
    public const int DefaultMax = 500;

    public sealed record Symbol(string Path, string Type, string Comment);

    /// <summary>The symbols whose path or comment contains every word, those near the root first. When there is none, the ones with
    /// the most words (Partial = true): a question in plain language seldom hits every word.</summary>
    public static (List<Symbol> Hits, int Total, bool Partial) Find(IReadOnlyList<Symbol> all, string query, int max)
    {
        var words = (query ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var rated = all.Select(s => (Symbol: s, Count: words.Count(w => Has(s, w)))).Where(x => words.Length == 0 || x.Count > 0).ToList();
        var full = rated.Where(x => x.Count == words.Length).ToList();
        bool partial = full.Count == 0 && rated.Count > 0;
        var hits = (partial ? rated : full).OrderByDescending(x => x.Count).ThenBy(x => x.Symbol.Path.Count(c => c == '.')).ToList();
        return (hits.Take(max).Select(x => x.Symbol).ToList(), hits.Count, partial);
    }

    static bool Has(Symbol s, string word) =>
        s.Path.Contains(word, StringComparison.OrdinalIgnoreCase) || (s.Comment ?? "").Contains(word, StringComparison.OrdinalIgnoreCase);

    /// <summary>One line per symbol: path, type, comment; with a last line when there are more.</summary>
    public static string Text((List<Symbol> Hits, int Total, bool Partial) r)
    {
        if (r.Hits.Count == 0) return "no symbols - try another word (part of a name or of a comment)";
        var sb = new StringBuilder();
        if (r.Partial) sb.AppendLine("No symbol has all the words. Those with the most of them:");
        foreach (var s in r.Hits)
        {
            sb.Append(s.Path).Append('\t').Append(s.Type);
            var comment = (s.Comment ?? "").ReplaceLineEndings(" ").Trim();
            if (comment.Length > 0) sb.Append('\t').Append(comment.Length > 120 ? comment[..120] + "..." : comment);
            sb.AppendLine();
        }
        if (r.Total > r.Hits.Count) sb.AppendLine(More(r.Hits.Count, r.Total));
        return sb.ToString();
    }

    public static string More(int shown, int total) => $"({shown} of {total} symbols shown - use a narrower filter)";
}
