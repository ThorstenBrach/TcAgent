// Large arrays in ads_symbols (TcAgent-internal#5).
//
// SPDX-License-Identifier: MIT
using Xunit;

namespace TcAgent.Tests;

public sealed class SymbolFilterTests
{
    [Theory]
    [InlineData(100, "MAIN", true)]             // small: as before
    [InlineData(101, "MAIN", false)]
    [InlineData(100000, "", false)]
    [InlineData(100000, "MAIN.aData", false)]
    [InlineData(100000, "MAIN.aData[17]", true)]
    [InlineData(100000, "adata[", true)]
    [InlineData(100000, "MAIN.aOther[17]", false)]
    [InlineData(100000, "[17]", false)]         // names no array: would walk all of them again
    public void Elements_only_of_small_or_named_arrays(long count, string filter, bool expand) =>
        Assert.Equal(expand, SymbolFilter.Expand("MAIN.aData", count, filter));

    [Fact]
    public void An_array_inside_an_array_element_is_found() => Assert.True(SymbolFilter.Expand("MAIN.aUnits[3].aData", 5000, "aUnits[3].aData[7]"));

    [Theory]
    [InlineData("MAIN.aData[17]", "MAIN.aData[17]", true)]
    [InlineData("MAIN.aData[17]", "aData[17].bReady", true)]
    [InlineData("MAIN.aData[170]", "aData[17]", false)]
    [InlineData("MAIN.aData[170]", "aData[17", true)]
    [InlineData("MAIN.aData[18]", "aData[17]", false)]
    [InlineData("MAIN.aUnits[3].aData[7]", "aUnits[3].aData[7]", true)]
    [InlineData("MAIN.aUnits[3].aData[8]", "aUnits[3].aData[7]", false)]
    public void Only_the_named_element_is_walked(string element, string filter, bool wanted) => Assert.Equal(wanted, SymbolFilter.Wanted(element, filter));
}
