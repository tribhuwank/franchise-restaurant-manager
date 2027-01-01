using System.Text.Json;

namespace Franchise.Api.Domain;

/// <summary>
/// A provident or social security fund. Each side pays a share of basic pay (regular pay, before overtime and bonus),
/// on at most <see cref="WageCap"/> a month, and only for people whose gross pay is at most <see cref="OnlyUpTo"/> when that is set.
/// </summary>
public sealed record Contribution(string Name, decimal EmployeePct, decimal EmployerPct, decimal? WageCap = null, decimal? OnlyUpTo = null);

/// <summary>Overtime and fund rules for one outlet's payroll.</summary>
public sealed record PayrollTerms(decimal DayHours, decimal WeekHours, decimal OvertimeRate,
    /// <summary>Hours a month that a monthly salary pays for, to price overtime for salaried staff.</summary>
    decimal SalaryHours,
    IReadOnlyList<Contribution> Contributions);

public sealed record ClockSpan(DateTimeOffset In, DateTimeOffset Out);

public sealed record ContributionAmount(string Name, decimal Employee, decimal Employer);

public sealed record PaySums(int DaysWorked, decimal RegularHours, decimal OvertimeHours, decimal RegularPay, decimal OvertimePay,
    decimal Gross, IReadOnlyList<ContributionAmount> Contributions, decimal EmployeeContributions, decimal EmployerContributions, decimal Net);

/// <summary>
/// Pay from clock-ins. Hours over the day limit count as overtime, then any regular hours over the week limit in the same
/// Monday-to-Sunday week. The starting values follow the usual national rules but are placeholders: check them with an accountant.
/// </summary>
public static class Payroll
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Nepal: Labour Act 2074, 8 hours a day and 48 a week, overtime at 1.5 times; Social Security Fund 11% from the worker
    /// and 20% from the employer on basic pay.
    /// India: labour codes (in force 21 Nov 2025), 8 and 48 hours, overtime at twice the wage; EPF 12% + 12% on basic pay up to
    /// ₹15,000; ESI 0.75% + 3.25% for people earning up to ₹21,000 a month.
    /// </summary>
    public static PayrollTerms Defaults(string countryCode) => countryCode == "NP"
        ? new(8, 48, 1.5m, 208, [new("SSF", 0.11m, 0.20m)])
        : new(8, 48, 2m, 208, [new("PF", 0.12m, 0.12m, WageCap: 15000), new("ESI", 0.0075m, 0.0325m, OnlyUpTo: 21000)]);

    public static PayrollTerms Terms(Outlet o) =>
        string.IsNullOrEmpty(o.PayrollTerms) ? Defaults(o.CountryCode) : Parse(o.PayrollTerms) ?? Defaults(o.CountryCode);

    public static PayrollTerms? Parse(string json)
    {
        try { return JsonSerializer.Deserialize<PayrollTerms>(json, Json); } catch (JsonException) { return null; }
    }

    public static string ToJson<T>(T value) => JsonSerializer.Serialize(value, Json);

    public static string? Problem(PayrollTerms t)
    {
        if (t.DayHours is < 4 or > 12) return "Hours a day before overtime must be 4 to 12.";
        if (t.WeekHours is < 20 or > 72) return "Hours a week before overtime must be 20 to 72.";
        if (t.OvertimeRate is < 1 or > 3) return "Overtime rate must be 1 to 3 times.";
        if (t.SalaryHours is < 100 or > 320) return "Salary hours a month must be 100 to 320.";
        if (t.Contributions is null || t.Contributions.Count > 5) return "At most 5 funds.";
        foreach (var c in t.Contributions)
        {
            if (string.IsNullOrWhiteSpace(c.Name) || c.Name.Length > 20) return "Each fund needs a short name.";
            if (c.EmployeePct is < 0 or > 0.5m || c.EmployerPct is < 0 or > 0.5m) return $"{c.Name}: shares must be 0% to 50%.";
            if (c.WageCap is <= 0 || c.OnlyUpTo is <= 0) return $"{c.Name}: limits must be above zero.";
        }
        return null;
    }

    static decimal R(decimal v) => Math.Round(v, 0, MidpointRounding.AwayFromZero);

    /// <summary>Hours per local day split into regular and overtime.</summary>
    public static (int Days, decimal Regular, decimal Overtime) Hours(IEnumerable<ClockSpan> spans, TimeZoneInfo tz, PayrollTerms t)
    {
        // Each clock-in counts on the local day it started.
        var days = spans.Where(s => s.Out > s.In)
            .GroupBy(s => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(s.In, tz).DateTime))
            .Select(g => (Day: g.Key, Hours: Math.Round((decimal)g.Sum(s => (s.Out - s.In).TotalHours), 2)))
            .OrderBy(d => d.Day).ToList();
        decimal regular = 0, overtime = 0;
        foreach (var week in days.GroupBy(d => d.Day.AddDays(-(((int)d.Day.DayOfWeek + 6) % 7))))
        {
            decimal weekRegular = 0;
            foreach (var d in week)
            {
                var r = Math.Min(d.Hours, t.DayHours);
                overtime += d.Hours - r;
                weekRegular += r;
            }
            var over = Math.Max(0, weekRegular - t.WeekHours);
            overtime += over;
            regular += weekRegular - over;
        }
        return (days.Count, regular, overtime);
    }

    /// <summary>The part of a month someone worked here, by calendar days: 1 for the whole month, 0 for none of it.</summary>
    public static decimal Share(Staff s, DateOnly month)
    {
        var (first, last) = (month, month.AddMonths(1).AddDays(-1));
        var from = s.JoinedOn > first ? s.JoinedOn.Value : first;
        var to = s.LeftOn < last ? s.LeftOn.Value : last;
        return Math.Max(0, to.DayNumber - from.DayNumber + 1) / (decimal)(last.Day);
    }

    /// <param name="share">The part of the month a salary is paid for (<see cref="Share"/>).</param>
    public static PaySums Compute(Staff s, IEnumerable<ClockSpan> spans, TimeZoneInfo tz, PayrollTerms t, decimal bonus, decimal advance, decimal share = 1)
    {
        var (days, reg, ot) = Hours(spans, tz, t);
        decimal regularPay, hourly;
        if (s.MonthlySalary is { } salary)
        {
            regularPay = share == 1 ? salary : R(salary * share);
            hourly = salary / t.SalaryHours;
        }
        else
        {
            regularPay = R(reg * s.HourlyRate);
            hourly = s.HourlyRate;
        }
        var otPay = R(ot * hourly * t.OvertimeRate);
        var gross = regularPay + otPay + bonus;
        var funds = new List<ContributionAmount>();
        if (s.InContributions)
            foreach (var c in t.Contributions)
            {
                if (c.OnlyUpTo is { } limit && gross > limit) continue;
                var basis = c.WageCap is { } cap ? Math.Min(regularPay, cap) : regularPay;
                funds.Add(new(c.Name, R(basis * c.EmployeePct), R(basis * c.EmployerPct)));
            }
        var emp = funds.Sum(f => f.Employee);
        var er = funds.Sum(f => f.Employer);
        return new(days, reg, ot, regularPay, otPay, gross, funds, emp, er, gross - emp - advance);
    }
}
