namespace Franchise.Api.Domain;

/// <summary>A date in Nepal's Bikram Sambat calendar. Month 1 is Baisakh, 4 is Shrawan, 12 is Chaitra.</summary>
public readonly record struct BsDate(int Year, int Month, int Day)
{
    static readonly string[] Names = ["Baisakh", "Jestha", "Ashadh", "Shrawan", "Bhadra", "Ashwin", "Kartik", "Mangsir", "Poush", "Magh", "Falgun", "Chaitra"];

    public string MonthName => Names[Month - 1];
    /// <summary>"2083-09-07", as Nepali bills write the miti.</summary>
    public override string ToString() => $"{Year}-{Month:D2}-{Day:D2}";
    /// <summary>"7 Poush 2083".</summary>
    public string Long => $"{Day} {MonthName} {Year}";
    /// <summary>"2083.09.07", the way the tax department's billing system takes dates.</summary>
    public string Dotted => $"{Year}.{Month:D2}.{Day:D2}";
}

/// <summary>
/// Converts between the Gregorian and Bikram Sambat calendars. Month lengths follow no formula, so they come from a table.
/// The years here are the ones on which two independent open-source tables (nepali-datetime and nepali-date-converter) agree;
/// they part ways from 2087. A date outside the table is an error, never a guess. Check each new year against the published patro.
/// </summary>
public static class BikramSambat
{
    const int FirstYear = 2080;
    static readonly DateOnly FirstDay = new(2023, 4, 14); // 1 Baisakh 2080

    static readonly int[][] Months =
    [
        [31, 32, 31, 32, 31, 30, 30, 30, 29, 29, 30, 30], // 2080
        [31, 32, 31, 32, 31, 30, 30, 30, 29, 30, 29, 31], // 2081
        [31, 31, 32, 31, 31, 31, 30, 29, 30, 29, 30, 30], // 2082
        [31, 31, 32, 31, 31, 31, 30, 29, 30, 29, 30, 30], // 2083
        [31, 31, 32, 31, 31, 30, 30, 30, 29, 30, 30, 30], // 2084
        [31, 32, 31, 32, 30, 31, 30, 30, 29, 30, 30, 30], // 2085
        [30, 32, 31, 32, 31, 30, 30, 30, 29, 30, 30, 30], // 2086
    ];

    /// <summary>The Bikram Sambat date, or null when the day is outside the table.</summary>
    public static BsDate? TryFrom(DateOnly date)
    {
        var left = date.DayNumber - FirstDay.DayNumber;
        if (left < 0) return null;
        for (var y = 0; y < Months.Length; y++)
            for (var m = 0; m < 12; m++)
            {
                if (left < Months[y][m]) return new BsDate(FirstYear + y, m + 1, left + 1);
                left -= Months[y][m];
            }
        return null;
    }

    public static DateOnly ToGregorian(BsDate bs)
    {
        var y = bs.Year - FirstYear;
        if (y < 0 || y >= Months.Length || bs.Month is < 1 or > 12 || bs.Day < 1 || bs.Day > Months[y][bs.Month - 1])
            throw new ArgumentOutOfRangeException(nameof(bs), $"{bs} is not in the Bikram Sambat table.");
        var days = Months.Take(y).Sum(x => x.Sum()) + Months[y].Take(bs.Month - 1).Sum() + bs.Day - 1;
        return FirstDay.AddDays(days);
    }

    /// <summary>1 Shrawan of every year in the table: the day each Nepali fiscal year starts.</summary>
    public static IReadOnlyList<(int BsYear, DateOnly Starts)> FiscalYearStarts { get; } =
        Enumerable.Range(FirstYear, Months.Length).Select(y => (y, ToGregorian(new BsDate(y, 4, 1)))).ToList();

    /// <summary>A moment as shown to people in Nepal: "7 Poush 2083". Null for other countries and for days outside the table.</summary>
    public static string? Miti(CountryRules country, DateTimeOffset at) =>
        country.Code != "NP" ? null
            : TryFrom(DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, TimeZoneInfo.FindSystemTimeZoneById(country.TimeZone)).DateTime))?.Long;
}
