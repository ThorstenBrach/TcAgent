// Tests for the search of the Modules tab (ModuleSearch.cs, internal#494).
//
// SPDX-License-Identifier: MIT
using Xunit;

namespace TcAgent.Tests;

public sealed class ModuleSearchTests
{
    static readonly string[] Motion = { "motion", "Motion", "NC axes and their links", "tc_motion", "tc_motion_add" };

    [Theory]
    [InlineData("", true)]
    [InlineData("   ", true)]
    [InlineData(null, true)]
    [InlineData("MOTION", true)]              // case does not matter
    [InlineData("axes", true)]                // the description
    [InlineData("motion_add", true)]          // a tool name
    [InlineData("nc links", true)]            // several words: all must match, in any text and order
    [InlineData("nc scope", false)]           // one word does not match
    [InlineData("hmi", false)]
    public void MatchesIdNameDescriptionAndToolNames(string filter, bool expected) =>
        Assert.Equal(expected, ModuleSearch.Matches(filter, Motion));

    [Fact]
    public void EveryBuiltInModuleIsFoundByItsIdAndNothingByNonsense()
    {
        foreach (var d in Modules.All)
        {
            var texts = new[] { d.Id, d.Name, d.Description }.Concat(Modules.ToolsOf(d.Id));
            Assert.True(ModuleSearch.Matches(d.Id, texts), d.Id);
            Assert.False(ModuleSearch.Matches("zzz-nothing", texts), d.Id);
        }
        Assert.False(ModuleSearch.Matches("x", null));
    }
}
