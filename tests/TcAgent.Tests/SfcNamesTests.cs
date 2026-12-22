// Step names of tc_sfc action=renumber with an own prefix for jump targets (TcAgent-internal#554).
//
// SPDX-License-Identifier: MIT
using Xunit;

namespace TcAgent.Tests;

public sealed class SfcNamesTests
{
    static HashSet<string> Set(params string[] s) => new(s, StringComparer.OrdinalIgnoreCase);

    static string Run(string steps, HashSet<string> targets, string prefix = null, string jump = null, int start = 0)
    {
        var sel = steps.Split(' ');
        var (p, j) = SfcNames.Prefixes(sel, targets, prefix, jump);
        var map = SfcNames.Map(sel, targets, p, j, start, 10, 3);
        return string.Join(" ", sel.Select(s => map.TryGetValue(s, out var n) ? n : s));
    }

    [Fact]
    public void Jump_targets_keep_their_prefix_in_the_shared_number_range() =>
        Assert.Equal("J000 N010 J020 N030 N040", Run("J000 N005 J020 N021 N060", Set("J000", "J020")));

    [Fact]
    public void A_target_named_like_the_others_stays_like_the_others() =>
        Assert.Equal("N000 N010 N020", Run("N000 N005 N021", Set("N000")));

    [Fact]
    public void Mixed_names_of_the_targets_are_no_convention() =>
        Assert.Equal("N000 N010 N020 N030", Run("J000 N005 N021 N030", Set("J000", "N021")));

    [Fact]
    public void A_given_jumpPrefix_introduces_it() =>
        Assert.Equal("J000 N010 J020", Run("N000 N005 N021", Set("N000", "N021"), jump: "J"));

    [Fact]
    public void A_given_prefix_alone_counts_for_every_step()
    {
        Assert.Equal("S_000 S_010", Run("J000 N005", Set("J000"), prefix: "S_"));
        Assert.Equal("J020", Run("N020", Set("N020"), prefix: "J", start: 20));       // one jump target at a time, as before
    }

    [Fact]
    public void Only_jump_targets_selected_keep_their_prefix() => Assert.Equal("J000 J010", Run("J005 J020", Set("J005", "J020")));

    [Fact]
    public void Steps_without_a_number_need_a_prefix() => Assert.Null(SfcNames.Prefixes(new[] { "Init", "Move" }, Set(), null, null).Prefix);
}
