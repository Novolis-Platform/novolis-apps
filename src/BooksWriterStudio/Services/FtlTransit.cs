using System.Globalization;
using System.Text.RegularExpressions;

namespace BooksWriterStudio.Services;

/// <summary>
/// Civilian ST timing. Design cruise is 3 hours per light-year.
/// Each flythrough costs 6 hours. Leaving and arriving cost 4 hours each.
/// </summary>
internal static partial class FtlTransit
{
    public const double HoursPerLy = 3;
    public const double EmergencyCruise = 2;
    public const double TurnaroundHours = 6;
    public const double EndpointHours = 4;

    public static double Hours(IReadOnlyList<double> hops, double cruise)
    {
        if (hops.Count == 0 || cruise <= 0)
            return 0;
        var jumpspace = 0d;
        foreach (var hop in hops)
            jumpspace += HoursPerLy * hop / cruise;
        return jumpspace + (TurnaroundHours * (hops.Count - 1)) + (EndpointHours * 2);
    }

    public static int DaysShort(double windowHours, double neededHours)
    {
        if (windowHours >= neededHours)
            return 0;
        return (int)Math.Ceiling((neededHours - windowHours) / 24d);
    }

    public static bool TryWindow(string? leaveDate, string? leaveTime, string? arriveDate, string? arriveTime, out double hours)
    {
        hours = 0;
        if (!TryDay(leaveDate, out var leaveDay) || !TryDay(arriveDate, out var arriveDay))
            return false;
        var leaveClock = Clock(leaveTime) ?? 0;
        var arriveClock = Clock(arriveTime) ?? 24;
        hours = ((arriveDay - leaveDay) * 24d) + arriveClock - leaveClock;
        return true;
    }

    public static string AddDays(string date, int days)
    {
        var dot = date.IndexOf('.');
        if (dot <= 0 || dot >= date.Length - 1)
            return date;
        if (!int.TryParse(date[..dot], NumberStyles.Integer, CultureInfo.InvariantCulture, out var year))
            return date;
        if (!int.TryParse(date[(dot + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var dayOfYear))
            return date;
        var absolute = (year * 365) + dayOfYear + days;
        if (absolute < 1)
            absolute = 1;
        var nextYear = absolute / 365;
        var nextDay = absolute % 365;
        if (nextDay == 0)
        {
            nextYear--;
            nextDay = 365;
        }

        var width = Math.Max(3, date.Length - dot - 1);
        return nextYear.ToString(CultureInfo.InvariantCulture) + "." + nextDay.ToString("D" + width.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
    }

    public static bool TryCalendarDays(string? leaveDate, string? arriveDate, out int days)
    {
        days = 0;
        if (!TryDay(leaveDate, out var leave) || !TryDay(arriveDate, out var arrive))
            return false;
        days = arrive - leave;
        return true;
    }

    public static string ShiftFrontmatter(string text, int days)
    {
        if (days == 0 || !text.StartsWith("---", StringComparison.Ordinal))
            return text;
        var end = text.IndexOf("\n---", 3, StringComparison.Ordinal);
        if (end < 0)
            return text;
        var head = text[..(end + 1)];
        var match = DateField().Match(head);
        if (!match.Success)
            return text;
        var value = match.Groups["date"].Value;
        var shifted = StoryDate().Replace(value, date => AddDays(date.Value, days));
        var nextHead = string.Concat(head.AsSpan(0, match.Groups["date"].Index), shifted, head.AsSpan(match.Groups["date"].Index + match.Groups["date"].Length));
        return nextHead + text[(end + 1)..];
    }

    static bool TryDay(string? date, out int day)
    {
        day = 0;
        if (string.IsNullOrWhiteSpace(date))
            return false;
        var dot = date.IndexOf('.');
        if (dot <= 0 || dot >= date.Length - 1)
            return false;
        if (!int.TryParse(date[..dot], NumberStyles.Integer, CultureInfo.InvariantCulture, out var year))
            return false;
        if (!int.TryParse(date[(dot + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var dayOfYear))
            return false;
        day = (year * 365) + dayOfYear;
        return true;
    }

    static double? Clock(string? time)
    {
        if (string.IsNullOrWhiteSpace(time))
            return null;
        return TimeSpan.TryParse(time, CultureInfo.InvariantCulture, out var span) ? span.TotalHours : null;
    }

    [GeneratedRegex(@"(?m)^date:\s*""?(?<date>\d+\.\d+(?:-\d+\.\d+)?)""?")]
    private static partial Regex DateField();

    [GeneratedRegex(@"\d+\.\d+")]
    private static partial Regex StoryDate();
}
