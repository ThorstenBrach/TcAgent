// Text -> .NET value for ads_write. The ADS client maps TIME, LTIME and TOD to System.TimeSpan and DATE and DT to
// System.DateTime; Convert.ChangeType cannot turn a string into a TimeSpan at all, so ads_write failed for every TIME value
// with "Invalid cast from 'System.String' to 'System.TimeSpan'" (feedback FB-845FE37C). This class accepts the IEC
// literals an agent writes (T#1s500ms, TOD#12:30:00, D#2026-12-13, DT#2026-12-13-21:18:45), the format ads_read returns
// (00:00:01.5000000, 2026-12-13T21:18:45) and a plain number as milliseconds for the time types.
//
// SPDX-License-Identifier: MIT
using System.Globalization;
using System.Text.RegularExpressions;

namespace TcAgent;

public static class AdsValue
{
    public const string TimeFormats = "T#1s500ms, TIME#100ms, LTIME#2m, TOD#12:30:00, 00:00:01.5 (as ads_read shows it) or a plain number of milliseconds";
    public const string DateFormats = "D#2026-12-13, DT#2026-12-13-21:18:45, DATE#..., DATE_AND_TIME#... or ISO 2026-12-13T21:18:45 (as ads_read shows it)";

    /// <summary>Converts the text of ads_write into a value of <paramref name="target"/> (the type ReadValue returned).</summary>
    public static object Parse(string text, Type target)
    {
        text = (text ?? "").Trim();
        if (target == typeof(bool)) return text.ToUpperInvariant() is "TRUE" or "1";
        if (target == typeof(TimeSpan))
            return ParseTime(text) ?? throw new FormatException($"'{text}' is not a time value. Accepted: {TimeFormats}.");
        if (target == typeof(DateTime))
            return ParseDate(text) ?? throw new FormatException($"'{text}' is not a date value. Accepted: {DateFormats}.");
        return Convert.ChangeType(text, target, CultureInfo.InvariantCulture);
    }

    static readonly Regex TimePrefix = new(@"^(?:LTIME|TIME|T|LTOD|LTIME_OF_DAY|TOD|TIME_OF_DAY)#", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex Component = new(@"\G(\d+(?:\.\d+)?)(ms|us|ns|d|h|m|s)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>TIME / LTIME / TOD text as TimeSpan, null if it is none of the accepted formats.</summary>
    public static TimeSpan? ParseTime(string text)
    {
        var t = (text ?? "").Trim();
        if (t.Length == 0) return null;
        var m = TimePrefix.Match(t);
        if (m.Success)
        {
            var body = t.Substring(m.Length).Replace("_", "");
            // TOD#12:30:15.5 - a time of day as hh:mm:ss
            if (body.Contains(':')) return ClockTime(body);
            var neg = body.StartsWith("-");
            if (neg) body = body.Substring(1);
            return Duration(body) is TimeSpan d ? (neg ? d.Negate() : d) : null;
        }
        // a plain number = milliseconds (the raw value of TIME)
        if (Regex.IsMatch(t, @"^-?\d+(?:\.\d+)?$"))
            return TimeSpan.FromTicks((long)Math.Round(double.Parse(t, CultureInfo.InvariantCulture) * TimeSpan.TicksPerMillisecond));
        // 1s500ms without prefix
        if (Duration(t.Replace("_", "")) is TimeSpan plain) return plain;
        // what ads_read shows: 00:00:01.5000000, 1.02:03:04
        return TimeSpan.TryParse(t, CultureInfo.InvariantCulture, out var ts) ? ts : null;
    }

    static TimeSpan? Duration(string body)
    {
        if (body.Length == 0) return null;
        long ticks = 0; int pos = 0;
        while (pos < body.Length)
        {
            var c = Component.Match(body, pos);
            if (!c.Success) return null;
            var n = double.Parse(c.Groups[1].Value, CultureInfo.InvariantCulture);
            ticks += (long)Math.Round(n * c.Groups[2].Value.ToLowerInvariant() switch
            {
                "d" => TimeSpan.TicksPerDay,
                "h" => TimeSpan.TicksPerHour,
                "m" => TimeSpan.TicksPerMinute,
                "s" => TimeSpan.TicksPerSecond,
                "ms" => TimeSpan.TicksPerMillisecond,
                "us" => 10.0,
                _ => 0.01   // ns: below the resolution of TimeSpan (100 ns), rounded
            });
            pos += c.Length;
        }
        return TimeSpan.FromTicks(ticks);
    }

    static TimeSpan? ClockTime(string body) =>
        TimeSpan.TryParseExact(body, new[] { @"h\:m\:s\.FFFFFFF", @"h\:m\:s", @"h\:m" }, CultureInfo.InvariantCulture, out var ts) ? ts : null;

    static readonly Regex DatePrefix = new(@"^(?:LDATE_AND_TIME|DATE_AND_TIME|LDT|DT|LDATE|DATE|LD|D)#", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>DATE / DT text as DateTime, null if it is none of the accepted formats.</summary>
    public static DateTime? ParseDate(string text)
    {
        var t = (text ?? "").Trim();
        if (t.Length == 0) return null;
        var m = DatePrefix.Match(t);
        if (m.Success)
        {
            var body = t.Substring(m.Length);
            // IEC DT#2026-12-13-21:18:45(.123): the time follows the date after a '-'
            var iec = Regex.Match(body, @"^(\d{4}-\d{1,2}-\d{1,2})(?:-(\d{1,2}:\d{1,2}(?::\d{1,2}(?:\.\d+)?)?))?$");
            if (iec.Success) body = iec.Groups[2].Success ? iec.Groups[1].Value + "T" + iec.Groups[2].Value : iec.Groups[1].Value;
            t = body;
        }
        return DateTime.TryParse(t, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.RoundtripKind, out var dt) ? dt : null;
    }
}
