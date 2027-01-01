using System.Globalization;
using Franchise.Api.Domain;

namespace Franchise.Api.Modules.Selling;

/// <summary>When the website takes orders at an outlet, local time, as "11:00-21:30". Closing after midnight works too: "18:00-02:00".</summary>
public static class OrderHours
{
    static (TimeOnly From, TimeOnly To)? Parse(string? hours)
    {
        var parts = (hours ?? "").Split('-', StringSplitOptions.TrimEntries);
        return parts.Length == 2 && TimeOnly.TryParseExact(parts[0], "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var a)
            && TimeOnly.TryParseExact(parts[1], "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var b) && a != b ? (a, b) : null;
    }

    /// <summary>The hours as they are kept, or null when they can't be read.</summary>
    public static string? Clean(string hours) => Parse(hours) is var (a, b) ? $"{a:HH\\:mm}-{b:HH\\:mm}" : null;

    /// <summary>No hours means open at any time.</summary>
    public static bool OpenAt(string? hours, TimeOnly at) => Parse(hours) is not var (a, b) || at.IsBetween(a, b);

    /// <summary>The website takes orders now: the manager has it switched on, and it is within the hours.</summary>
    public static bool OpenNow(Outlet o, DateTimeOffset now) =>
        o.OnlineOrdering && OpenAt(o.OrderHours, TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, Bookings.Zone(o)).DateTime));
}
