// New step names for tc_sfc action=renumber: prefix + zero-padded number, one shared number range. Charts can name the targets
// of jumps differently from the other steps (e.g. J020 among N000, N010, N030), so they are seen at a glance: jump targets keep
// that prefix (TcAgent-internal#554). Pure logic, linked into the unit tests.
//
// SPDX-License-Identifier: MIT
using System.Text.RegularExpressions;

namespace TcAgent;

public static class SfcNames
{
    static string PrefixOf(string step) => Regex.Match(step ?? "", @"^([A-Za-z_][A-Za-z0-9_]*?)(\d+)$") is { Success: true } m ? m.Groups[1].Value : null;

    /// <summary>The most frequent prefix of names like N010, null when no name has this form.</summary>
    public static string CommonPrefix(IEnumerable<string> steps) =>
        steps.Select(PrefixOf).Where(p => p != null).GroupBy(p => p).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();

    /// <summary>The prefixes to use. prefix and jumpPrefix as given by the caller; empty = from the chart. The chart has a prefix of its own
    /// for jump targets when all selected targets share it and no other selected step uses it. A given prefix alone counts for every
    /// step. Prefix is null when the steps are not named &lt;prefix&gt;&lt;number&gt;, Jump is null when targets are named like the others.</summary>
    public static (string Prefix, string Jump) Prefixes(IReadOnlyList<string> selected, IReadOnlySet<string> targets, string prefix, string jumpPrefix)
    {
        if (string.IsNullOrEmpty(prefix))
        {
            var normal = selected.Where(s => !targets.Contains(s)).ToList();
            var jumps = selected.Where(targets.Contains).ToList();
            prefix = CommonPrefix(normal) ?? CommonPrefix(selected);
            if (string.IsNullOrEmpty(jumpPrefix) && normal.Count > 0 && jumps.Count > 0 && PrefixOf(jumps[0]) is { } own
                && jumps.All(s => PrefixOf(s) == own) && normal.All(s => PrefixOf(s) != own)) jumpPrefix = own;
        }
        return (prefix, string.IsNullOrEmpty(jumpPrefix) || jumpPrefix == prefix ? null : jumpPrefix);
    }

    /// <summary>Old name -> new name of the selected steps (in this order) that get another name.</summary>
    public static Dictionary<string, string> Map(IReadOnlyList<string> selected, IReadOnlySet<string> targets, string prefix, string jumpPrefix, int start, int step, int digits)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < selected.Count; i++)
        {
            var name = (jumpPrefix != null && targets.Contains(selected[i]) ? jumpPrefix : prefix) + (start + (long)i * step).ToString("D" + digits);
            if (!name.Equals(selected[i], StringComparison.Ordinal)) map[selected[i]] = name;
        }
        return map;
    }
}
