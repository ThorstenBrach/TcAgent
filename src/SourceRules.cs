// What a knowledge source (sources.json) and an installed item (skills.lock.json) may look like. Both files can come with a
// solution from somebody else, so every value is checked before it becomes a folder name or an argument of git.
// Pure logic (no IDE, no git), so the unit tests link this file.
//
// SPDX-License-Identifier: MIT
using System.Text.RegularExpressions;

namespace TcAgent;

public static class SourceRules
{
    static readonly Regex Name = new(@"^[\p{L}\p{N}][\p{L}\p{N}._ -]{0,63}\z"), Ref = new(@"^(?![-+])[^\s""'`\\^~:?*\[\x00-\x1F\x7F]+\z"),
                          Address = new(@"^(?!-)[^""'`\x00-\x1F\x7F]+\z"), Hash = new(@"^[0-9a-fA-F]{8,64}\z");

    /// <summary>A plain folder name: no separators, no "..", nothing Windows cuts off (dot or blank at the end).</summary>
    public static bool IsName(string s) => s != null && Name.IsMatch(s) && !s.Contains("..") && s[^1] is not ('.' or ' ');

    public static bool IsRef(string s) => s != null && Ref.IsMatch(s) && !s.Contains("..");

    // "transport::address" starts a helper program of git
    public static bool IsAddress(string s) => s != null && Address.IsMatch(s) && !Regex.IsMatch(s, @"^\s*[A-Za-z0-9+.-]*::") && s.Trim().Length > 0 && s.Trim()[0] != '-';

    public static bool IsCommit(string s) => s != null && Hash.IsMatch(s);

    /// <summary>kind/name of an installed item: two plain names.</summary>
    public static bool IsKey(string s) => s?.Split('/') is { Length: 2 } p && p.All(IsFileName);

    /// <summary>The path of an item inside its repository.</summary>
    public static bool IsItemPath(string s) => s != null && s.Length > 0 && s[0] is not ('/' or ':') && s.Split('/').All(IsFileName);

    static bool IsFileName(string s) => s.Length > 0 && s.Trim(' ', '.').Length > 0 && s.IndexOfAny(new[] { '\\', '/', ':', '*', '?', '"', '<', '>', '|' }) < 0 && !s.Any(char.IsControl);

    /// <summary>What is wrong with a source, null = fine.</summary>
    public static string SourceError(string name, string url, string gitRef) =>
        !IsName(name) ? $"'{name}' is not a name for a source" : !IsAddress(url) ? $"'{url}' is not a repository address" : !IsRef(gitRef) ? $"'{gitRef}' is not a branch, tag or commit" : null;

    /// <summary>What is wrong with an entry of skills.lock.json, null = fine.</summary>
    public static string LockError(string key, string source, string url, string path, string commit) =>
        !IsKey(key) ? $"'{key}' is not an item" : !IsName(source) ? $"'{source}' is not a name for a source" : !string.IsNullOrEmpty(url) && !IsAddress(url) ? $"'{url}' is not a repository address"
        : !IsItemPath(path) ? $"'{path}' is not a path in a repository" : !IsCommit(commit) ? $"'{commit}' is not a commit" : null;

    /// <summary>A share of another computer (\\server\..., file://server/...): Windows signs in there by itself.</summary>
    public static bool IsShare(string url)
    {
        var u = (url ?? "").Trim().Replace('\\', '/');
        if (u.StartsWith("//")) return true;
        if (!u.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) return false;
        var rest = u[5..];
        return rest.StartsWith("////") || rest.StartsWith("//") && !rest.StartsWith("///") && !rest.StartsWith("//localhost/", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>rel below root as a full path; null when it would leave root.</summary>
    public static string Below(string root, string rel)
    {
        if (string.IsNullOrEmpty(rel)) return null;
        var top = Path.GetFullPath(root).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(top, rel.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar)));
        return full.StartsWith(top, StringComparison.OrdinalIgnoreCase) && full.Length > top.Length ? full : null;
    }
}
