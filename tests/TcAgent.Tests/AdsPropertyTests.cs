using TcAgent;
using Xunit;

namespace TcAgent.Tests;

/// <summary>A property is not read at its address (internal#689).</summary>
public class AdsPropertyTests
{
    [Theory]
    [InlineData(false, null, null)]
    [InlineData(true, null, "MAIN.fb.Status")]
    [InlineData(true, "call", "MAIN.fb.Status")]
    [InlineData(true, "variable", null)]
    [InlineData(true, "'Variable'", null)]
    public void A_property_and_what_lies_below_it_has_no_value_over_ADS(bool property, string monitoring, string expected) =>
        Assert.Equal(expected, AdsProperty.In(new[] { ("MAIN.fb.Status.nCode", false, null), ("MAIN.fb.Status", property, monitoring), ("MAIN.fb", false, null), ("MAIN", false, (string)null) }));

    [Fact]
    public void The_value_of_the_IDE_comes_before_ADS()
    {
        var ide = new List<string> { "FALSE", null, "" };
        Assert.Equal("FALSE", WatchLists.Shown(ide, 0, () => "True"));
        Assert.Equal("3", WatchLists.Shown(ide, 1, () => "3"));
        Assert.Equal("3", WatchLists.Shown(ide, 2, () => "3"));
        Assert.Equal("3", WatchLists.Shown(ide, 7, () => "3"));
        Assert.Null(WatchLists.Shown(null, 0, () => null));
    }

    [Fact]
    public void Without_a_value_the_reason_of_the_IDE_is_said()
    {
        Assert.Contains("the IDE has no value: Not logged in)", WatchLists.PropertyValue("<Not logged in>"));
        Assert.Contains("must be open", WatchLists.PropertyValue(null));
        Assert.Null(WatchLists.At(new[] { "a" }, 1));
    }
}
