using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Franchise.Api.Modules.Selling;
using Franchise.Api.Modules.Workforce;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Reporting;

public record LabourHour(int Hour, decimal Orders, int Staff, string? Flag);
public record LabourDay(DateOnly Date, string Day, decimal? Forecast, decimal? Actual, decimal Hours, decimal Cost, double? LabourPercent,
    decimal? SuggestedHours, string Verdict, IReadOnlyList<LabourHour> ByHour);
public record LabourPlanDto(DateOnly WeekStart, DateOnly WeekEnd, string Currency, decimal Forecast, decimal Cost, double? LabourPercent,
    double TargetLow, double TargetHigh, decimal AverageRate, int Unpublished, IReadOnlyList<LabourDay> Days, IReadOnlyList<string> Tips, string Method);

/// <summary>
/// Labour against forecast sales for a rota week: what the rota will cost each day, what that is as a share of the sales the outlet
/// usually makes on that weekday, and hour by hour how many people are on against how busy it usually is.
/// The 25–30% target is a common guide for casual dining, not a rule.
/// </summary>
public static class LabourPlan
{
    public const double TargetLow = 25, TargetHigh = 30;
    const int Weeks = 8;

    static decimal R2(decimal v) => Math.Round(v, 2);

    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/outlets/{outletId:int}/labour-plan", async (int outletId, DateOnly? week, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var c = Countries.Get(o.CountryCode);
            var tz = TimeZoneInfo.FindSystemTimeZoneById(c.TimeZone);
            var now = clock.GetUtcNow();
            var today = Pos.Today(c, now);
            var w = Rota.WeekOf(week ?? today);
            var end = w.AddDays(6);
            var histFrom = (w < today ? w : today).AddDays(-7 * (Weeks + 1));
            var (start, _) = Pos.DayBounds(c, histFrom);
            var (_, stop) = Pos.DayBounds(c, end);

            var bills = await db.Orders.Where(x => x.OutletId == outletId && x.Kind != OrderKind.TabRound && x.Kind != OrderKind.GiftCardSale
                    && x.CreatedAt >= start && x.CreatedAt < stop && x.Status != OrderStatus.Cancelled && x.Status != OrderStatus.AwaitingPayment)
                .Select(x => new { x.CreatedAt, Net = x.Total - x.Tax }).ToListAsync();
            var local = bills.Select(b => { var t = TimeZoneInfo.ConvertTime(b.CreatedAt, tz); return (Day: DateOnly.FromDateTime(t.DateTime), t.Hour, b.Net); }).ToList();
            var byDay = local.GroupBy(b => b.Day).ToDictionary(g => g.Key, g => g.Sum(b => b.Net));
            var byDayHour = local.GroupBy(b => (b.Day, b.Hour)).ToDictionary(g => g.Key, g => g.Count());
            var firstSale = byDay.Count == 0 ? today : byDay.Keys.Min();
            var yesterday = today.AddDays(-1);

            var staff = await db.Staff.Where(s => s.OutletId == outletId).ToListAsync();
            var rate = staff.ToDictionary(s => s.Id, s => s.MonthlySalary is null ? s.HourlyRate : 0);
            decimal SalaryOn(DateOnly d) => staff.Where(s => s.MonthlySalary is not null && s.WorksOn(d)).Sum(s => s.MonthlySalary!.Value) / 30m;
            var hourlyStaff = staff.Where(s => s.MonthlySalary is null && s.HourlyRate > 0 && s.WorksBetween(w, end)).ToList();
            var avgRate = hourlyStaff.Count == 0 ? 0 : R2(hourlyStaff.Average(s => s.HourlyRate));
            var shifts = await db.RotaShifts.Where(r => r.OutletId == outletId && r.Date >= w && r.Date <= end).ToListAsync();

            var days = Enumerable.Range(0, 7).Select(i => w.AddDays(i)).Select(d =>
            {
                var salaryPerDay = SalaryOn(d);
                var (f, _, _, n) = Insights.SameWeekday(d, firstSale, yesterday, x => byDay.GetValueOrDefault(x));
                decimal? forecast = f is null ? null : R2(f.Value);
                decimal? actual = d <= today && d >= firstSale ? R2(byDay.GetValueOrDefault(d)) : null;
                var mine = shifts.Where(s => s.Date == d).ToList();
                var hours = mine.Sum(s => Rota.Hours(s.Date, s.Start, s.End, s.BreakMinutes));
                var cost = R2(mine.Sum(s => Rota.Hours(s.Date, s.Start, s.End, s.BreakMinutes) * rate.GetValueOrDefault(s.StaffId)) + salaryPerDay);
                var basis = actual is > 0 && d < today ? actual : forecast;
                double? pct = basis is > 0 ? Math.Round((double)(cost / basis.Value) * 100, 1) : null;
                decimal? suggested = forecast is > 0 && avgRate > 0
                    ? Math.Max(0, Math.Round((forecast.Value * (decimal)((TargetLow + TargetHigh) / 200) - salaryPerDay) / avgRate * 2, MidpointRounding.AwayFromZero) / 2)
                    : null;
                var verdict = pct is null ? (hours == 0 ? "Nobody on the rota" : "No sales history yet")
                    : pct > TargetHigh ? "Overstaffed" : pct < TargetLow ? "Lean" : "On target";

                // Hour by hour: orders usually placed in that hour on this weekday, against people on the rota then.
                var samples = Enumerable.Range(1, Weeks).Select(k => d.AddDays(-7 * k)).Where(x => x <= yesterday && x >= firstSale).ToList();
                var byHour = Enumerable.Range(6, 18).Select(h =>
                {
                    var orders = samples.Count == 0 ? 0 : Math.Round(samples.Sum(x => (decimal)byDayHour.GetValueOrDefault((x, h))) / samples.Count, 1);
                    var at = d.ToDateTime(new TimeOnly(h, 30));
                    var on = mine.Count(s => { var (a, b) = Rota.Span(s.Date, s.Start, s.End); return a <= at && at < b; });
                    var flag = orders >= 6 && on <= 1 ? "Busy, few on" : orders < 1 && on >= 3 ? "Quiet, many on" : null;
                    return new LabourHour(h, orders, on, flag);
                }).Where(x => x.Orders > 0 || x.Staff > 0).ToList();
                return new LabourDay(d, d.DayOfWeek.ToString()[..3], forecast, actual, hours, cost, pct, suggested, verdict, byHour);
            }).ToList();

            var totalForecast = days.Sum(d => d.Date < today && d.Actual is > 0 ? d.Actual!.Value : d.Forecast ?? 0);
            var totalCost = days.Sum(d => d.Cost);
            double? weekPct = totalForecast > 0 ? Math.Round((double)(totalCost / totalForecast) * 100, 1) : null;
            var tips = new List<string>();
            foreach (var d in days.Where(d => d.Date >= today))
            {
                if (d.Verdict == "Overstaffed" && d.SuggestedHours is decimal s && d.Hours > s)
                    tips.Add($"{d.Date:ddd d MMM}: about {d.Hours - s:0.#} hours more than sales need. Trim a quiet shift or shorten one.");
                else if (d.Verdict == "Lean" && d.SuggestedHours is decimal s2 && s2 > d.Hours)
                    tips.Add($"{d.Date:ddd d MMM}: lean for the sales expected. About {s2 - d.Hours:0.#} more hours would help service.");
                foreach (var h in d.ByHour.Where(h => h.Flag == "Busy, few on"))
                    tips.Add($"{d.Date:ddd} {h.Hour:00}:00 is usually busy ({h.Orders:0.#} orders) with only {h.Staff} on.");
            }
            return Results.Ok(new LabourPlanDto(w, end, c.Currency, R2(totalForecast), R2(totalCost), weekPct, TargetLow, TargetHigh, avgRate,
                shifts.Count(s => !s.Published), days, tips.Take(8).ToList(),
                $"Forecast is the weighted average of the same weekday over the last {Weeks} weeks, before tax. Cost is rota hours at each person's hourly rate, " +
                "plus monthly salaries spread over 30 days. Past days use what was actually sold."));
        }).WithTags("Labour").ForOutlet(Roles.Manager);
    }
}
