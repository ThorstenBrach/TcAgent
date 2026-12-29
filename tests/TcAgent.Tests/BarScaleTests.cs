using System.Linq;
using TcAgentBridge;
using Xunit;

namespace TcAgent.Tests;

// the axis and the heatmap of the bar charts (TcAgent-internal#684)
public class BarScaleTests
{
    [Fact]
    public void The_axis_ends_at_a_round_number_above_the_largest_value()
    {
        Assert.Equal(4000, BarScale.Top(new double[] { 3121, 245, 1578, 1090, 3377 }, 1), 6);
        Assert.Equal(1000, BarScale.Top(new double[] { 1000 }, 1), 6);
        Assert.Equal(2.5, BarScale.Top(new[] { 2.09, 0.13 }, 0.01), 6);
    }

    [Fact]
    public void One_very_large_value_does_not_press_the_others_flat()
    {
        var usual = Enumerable.Range(1, 20).Select(i => 1000.0 + 100 * i).ToList();
        var top = BarScale.Top(usual.Append(50000), 1);
        Assert.InRange(top, usual.Max(), 5000);
    }

    [Fact]
    public void Few_values_are_never_cut() => Assert.True(BarScale.Top(new double[] { 1, 1, 1, 900 }, 1) >= 900);

    [Theory]
    [InlineData(1, 1, 2)]           // counts: the middle label is a whole number
    [InlineData(5, 1, 6)]
    [InlineData(0.01, 0.01, 0.02)]  // money: whole cents
    public void The_middle_of_the_axis_can_be_written_with_the_smallest_unit(double max, double step, double top)
        => Assert.Equal(top, BarScale.Top(new[] { max }, step), 6);

    [Fact]
    public void Nothing_to_draw_gives_no_axis()
    {
        Assert.Equal(0, BarScale.Top(new double[0], 1));
        Assert.Equal(0, BarScale.Top(new[] { 0, double.NaN }, 1));
    }

    [Fact]
    public void The_heatmap_runs_from_amber_to_dark_red_and_stays_there()
    {
        Assert.Equal(((byte)242, (byte)182, (byte)60), BarScale.Heat(0));
        Assert.Equal(((byte)232, (byte)117, (byte)42), BarScale.Heat(0.5));
        Assert.Equal(((byte)183, (byte)28, (byte)28), BarScale.Heat(1));
        Assert.Equal(BarScale.Heat(1), BarScale.Heat(7));
        Assert.Equal(BarScale.Heat(0), BarScale.Heat(double.NaN));
    }
}
