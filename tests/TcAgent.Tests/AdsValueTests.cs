// Unit tests: the text of ads_write for TIME/LTIME/TOD (TimeSpan) and DATE/DT (DateTime) variables (TcAgent-internal#555,
// feedback FB-845FE37C: every TIME value failed with "Invalid cast from 'System.String' to 'System.TimeSpan'").
// SPDX-License-Identifier: MIT
using TcAgent;
using Xunit;

public class AdsValueTests
{
    [Theory]
    [InlineData("T#100MS", 100)]
    [InlineData("T#1500ms", 1500)]
    [InlineData("t#1s500ms", 1500)]
    [InlineData("TIME#1.5s", 1500)]
    [InlineData("T#1m30s", 90_000)]
    [InlineData("T#1h", 3_600_000)]
    [InlineData("T#1d2h", 93_600_000)]
    [InlineData("T#1_000ms", 1000)]
    [InlineData("LTIME#2m", 120_000)]
    [InlineData("1s500ms", 1500)]
    [InlineData("00:00:00.1", 100)]          // the TimeSpan text
    [InlineData("00:00:01.5000000", 1500)]   // exactly what ads_read returns
    [InlineData("100", 100)]                 // plain number = milliseconds (raw TIME)
    [InlineData(" 250 ", 250)]
    [InlineData("TOD#12:30:15", 45_015_000)]
    [InlineData("TIME_OF_DAY#08:00", 28_800_000)]
    [InlineData("TOD#00:00:01.5", 1500)]
    public void Time_values_are_converted(string text, long ms)
    {
        var v = AdsValue.Parse(text, typeof(TimeSpan));
        Assert.Equal(TimeSpan.FromMilliseconds(ms), Assert.IsType<TimeSpan>(v));
    }

    [Fact]
    public void Microseconds_and_negative_literals()
    {
        Assert.Equal(TimeSpan.FromTicks(15), AdsValue.ParseTime("LTIME#1us500ns"));
        Assert.Equal(TimeSpan.FromMilliseconds(-200), AdsValue.ParseTime("T#-200ms"));
    }

    [Theory]
    [InlineData("T#")]
    [InlineData("T#5x")]
    [InlineData("fast")]
    [InlineData("")]
    public void Invalid_time_names_the_accepted_formats(string text)
    {
        var ex = Assert.Throws<FormatException>(() => AdsValue.Parse(text, typeof(TimeSpan)));
        Assert.Contains("T#1s500ms", ex.Message);
        Assert.DoesNotContain("Invalid cast", ex.Message);
    }

    [Theory]
    [InlineData("D#2026-12-13", 2026, 12, 13, 0, 0, 0)]
    [InlineData("DATE#2026-12-13", 2026, 12, 13, 0, 0, 0)]
    [InlineData("DT#2026-12-13-21:18:45", 2026, 12, 13, 21, 18, 45)]
    [InlineData("DATE_AND_TIME#2026-12-13-08:05", 2026, 12, 13, 8, 5, 0)]
    [InlineData("2026-12-13T21:18:45", 2026, 12, 13, 21, 18, 45)]
    [InlineData("2026-12-13 21:18:45", 2026, 12, 13, 21, 18, 45)]
    public void Date_values_are_converted(string text, int y, int mo, int d, int h, int mi, int s)
    {
        var v = AdsValue.Parse(text, typeof(DateTime));
        Assert.Equal(new DateTime(y, mo, d, h, mi, s), Assert.IsType<DateTime>(v));
    }

    [Fact]
    public void Invalid_date_names_the_accepted_formats()
    {
        var ex = Assert.Throws<FormatException>(() => AdsValue.Parse("DT#yesterday", typeof(DateTime)));
        Assert.Contains("DT#2026-12-13-21:18:45", ex.Message);
    }

    [Theory]
    [InlineData("TRUE", true)]
    [InlineData(" true ", true)]
    [InlineData("1", true)]
    [InlineData("FALSE", false)]
    [InlineData("0", false)]
    public void Bool_as_before(string text, bool expected) => Assert.Equal(expected, AdsValue.Parse(text, typeof(bool)));

    [Fact]
    public void Other_types_as_before()
    {
        Assert.Equal((short)-12, AdsValue.Parse("-12", typeof(short)));
        Assert.Equal(1.5f, AdsValue.Parse("1.5", typeof(float)));
        Assert.Equal(100000u, AdsValue.Parse("100000", typeof(uint)));
        Assert.Equal("Hello", AdsValue.Parse("Hello", typeof(string)));
    }
}
