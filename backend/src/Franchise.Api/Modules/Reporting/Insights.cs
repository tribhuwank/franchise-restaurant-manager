using Franchise.Api.Hosting;
using System.Security.Claims;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Reporting;

public record ForecastDay(DateOnly Date, string Weekday, decimal? Sales, decimal? SalesInr, int? Orders, decimal? Low, decimal? High, int Weeks);
public record PrepLine(int MenuItemId, string Name, int Quantity);
/// <summary>What the kitchen gets ready for the next day. No sales figures, so cooks may see it.</summary>
public record KitchenPrep(DateOnly PrepFor, string? BusiestTime, IReadOnlyList<PrepLine> Prep);
public record OutletInsight(int OutletId, string Outlet, string CountryCode, string Currency, decimal Sales, decimal SalesInr, int Orders, decimal AverageTicketInr,
    decimal? Change, double? Rating, int Ratings, string? BestDish, string? BusiestTime, IReadOnlyList<ForecastDay> Forecast, decimal? NextWeekInr,
    DateOnly PrepFor, IReadOnlyList<PrepLine> Prep);
public record DishInsight(int MenuItemId, string Name, string Category, int Quantity, decimal SalesInr, decimal? MarginInr, decimal? FoodShare, bool OverTarget);
public record InsightsDto(DateOnly From, DateOnly To, int Days, string ReportingCurrency, decimal SalesInr, decimal? Change, int Orders,
    decimal? NextWeekInr, IReadOnlyList<OutletInsight> Outlets, IReadOnlyList<DishInsight> Best, IReadOnlyList<DishInsight> Worst,
    IReadOnlyList<DishInsight> LowMargin, int[][] Heat, string Method);

/// <summary>
/// The owner's dashboard: how each outlet is doing against the period before, which dishes sell and earn the most and least,
/// when the outlets are busiest, and a forecast of the next seven days with what to prep tomorrow. The forecast is a weighted
/// average of the same weekday over the last eight weeks (recent weeks count more); it needs a few weeks of sales to mean much.
/// </summary>
public static class Insights
{
    public const int History = 56, Weeks = 8, PrepLines = 10;
    public const string Method = "Average of the same weekday over the last 8 weeks, recent weeks counted more. The range is the lowest and highest of those weeks.";

    sealed record DayRow(DateOnly Day, int Orders, decimal Gross);
    sealed record DishDayRow(DateOnly Day, int MenuItemId, string Name, int Quantity, decimal Amount);
    sealed record HeatRow(int Dow, int Hour, int Orders);

    /// <summary>Weighted same-weekday average. Days before the outlet's first sale don't count; days after it with no sales count as zero.</summary>
    public static (decimal? Value, decimal? Low, decimal? High, int Weeks) SameWeekday(DateOnly target, DateOnly firstSale, DateOnly lastClosedDay, Func<DateOnly, decimal> value)
    {
        decimal sum = 0, weights = 0;
        var samples = new List<decimal>();
        for (var k = 1; k <= Weeks + 2 && samples.Count < Weeks; k++)
        {
            var d = target.AddDays(-7 * k);
            if (d > lastClosedDay) continue;
            if (d < firstSale) break;
            var v = value(d);
            var w = Weeks - samples.Count;
            sum += v * w; weights += w;
            samples.Add(v);
        }
        return samples.Count == 0 ? (null, null, null, 0) : (sum / weights, samples.Min(), samples.Max(), samples.Count);
    }

    static decimal R(decimal v) => Math.Round(v, 0, MidpointRounding.AwayFromZero);

    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/insights", async (int? outletId, int? days, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            if (!Roles.IsHeadOffice(user.Role()))
            {
                if (outletId is int asked && asked != user.OutletId()) return Results.Forbid();
                outletId = user.OutletId();
            }
            var outlets = await db.Outlets.Where(o => outletId == null || o.Id == outletId).OrderBy(o => o.Id).ToListAsync();
            if (outletId is not null && outlets.Count == 0) return Results.NotFound();
            return Results.Ok(await BuildAsync(db, outlets, days ?? 28, clock.GetUtcNow()));
        }).WithTags("Reports").RequireAuthorization(p => p.RequireRole([.. Roles.HeadOfficeRoles, Roles.Manager]));

        app.MapGet("/api/outlets/{outletId:int}/prep", async (int outletId, AppDb db, TimeProvider clock) =>
        {
            if (await db.Outlets.FindAsync(outletId) is not { } o) return Results.NotFound();
            var i = (await BuildAsync(db, [o], 28, clock.GetUtcNow())).Outlets[0];
            return Results.Ok(new KitchenPrep(i.PrepFor, i.BusiestTime, i.Prep));
        }).WithTags("Reports").ForOutlet(Roles.Manager, Roles.Cook);
    }

    /// <summary>The dashboard's numbers for these outlets. Callers check who may see them.</summary>
    public static async Task<InsightsDto> BuildAsync(AppDb db, IReadOnlyList<Outlet> outlets, int days, DateTimeOffset now)
    {
        var period = Math.Clamp(days, 7, 182);
        var menu = await db.MenuItems.ToListAsync();
        var costs = new Dictionary<string, Dictionary<int, DishCost>>();
        foreach (var cc in outlets.Select(o => o.CountryCode).Distinct())
            costs[cc] = Parts.Has(Part.Stock) ? (await Costing.BuildAsync(db, cc, Costing.DefaultTarget)).Dishes.ToDictionary(d => d.Id) : [];

        var heat = Enumerable.Range(0, 7).Select(_ => new int[24]).ToArray();
        var dishes = new Dictionary<int, (string Name, int Qty, decimal Inr, decimal Margin, bool AllPriced, decimal ShareSum, int ShareN)>();
        var result = new List<OutletInsight>();
        DateOnly? from = null, to = null;
        decimal salesInr = 0, prevInr = 0; int orders = 0;

        foreach (var o in outlets)
        {
            var c = Countries.Get(o.CountryCode);
            var tz = c.TimeZone;
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(tz)).DateTime);
            var last = today.AddDays(-1);
            var first = today.AddDays(-Math.Max(History, period * 2));
            (from, to) = (today.AddDays(-period), last);
            var start = new DateTimeOffset(first.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddDays(-1);
            var end = new DateTimeOffset(today.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddDays(1);

            var dayRows = await db.Database.SqlQuery<DayRow>($"""
                SELECT ("CreatedAt" AT TIME ZONE {tz})::date AS "Day", count(*)::int AS "Orders", sum("Total") AS "Gross"
                FROM selling."Orders"
                WHERE "OutletId" = {o.Id} AND "Status" NOT IN ('Cancelled', 'AwaitingPayment') AND "Kind" NOT IN ('TabRound', 'GiftCardSale', 'StayBill')
                  AND "CreatedAt" >= {start} AND "CreatedAt" < {end}
                  AND ("CreatedAt" AT TIME ZONE {tz})::date BETWEEN {first} AND {last}
                GROUP BY 1
                """).ToListAsync();
            var dishRows = await db.Database.SqlQuery<DishDayRow>($"""
                SELECT (o."CreatedAt" AT TIME ZONE {tz})::date AS "Day", l."MenuItemId" AS "MenuItemId", min(l."Name") AS "Name",
                       sum(l."Quantity")::int AS "Quantity", sum(l."UnitPrice" * l."Quantity") AS "Amount"
                FROM selling."OrderLines" l JOIN selling."Orders" o ON o."Id" = l."OrderId"
                WHERE o."OutletId" = {o.Id} AND o."Status" NOT IN ('Cancelled', 'AwaitingPayment') AND o."Kind" NOT IN ('TabRound', 'GiftCardSale', 'StayBill')
                  AND o."CreatedAt" >= {start} AND o."CreatedAt" < {end}
                  AND (o."CreatedAt" AT TIME ZONE {tz})::date BETWEEN {first} AND {last}
                GROUP BY 1, 2
                """).ToListAsync();
            var pStart = new DateTimeOffset(from.Value.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddDays(-1);
            var heatRows = await db.Database.SqlQuery<HeatRow>($"""
                SELECT extract(isodow FROM "CreatedAt" AT TIME ZONE {tz})::int - 1 AS "Dow", extract(hour FROM "CreatedAt" AT TIME ZONE {tz})::int AS "Hour", count(*)::int AS "Orders"
                FROM selling."Orders"
                WHERE "OutletId" = {o.Id} AND "Status" NOT IN ('Cancelled', 'AwaitingPayment') AND "Kind" NOT IN ('TabRound', 'GiftCardSale', 'StayBill')
                  AND "CreatedAt" >= {pStart} AND "CreatedAt" < {end}
                  AND ("CreatedAt" AT TIME ZONE {tz})::date BETWEEN {from.Value} AND {last}
                GROUP BY 1, 2
                """).ToListAsync();
            var ratings = Parts.Has(Part.Regulars) ? await db.OrderRatings.Where(r => r.OutletId == o.Id && r.At >= pStart).Select(r => r.Food).ToListAsync() : [];

            var byDay = dayRows.ToDictionary(r => r.Day);
            var inPeriod = dayRows.Where(r => r.Day >= from).ToList();
            var before = dayRows.Where(r => r.Day < from && r.Day >= from.Value.AddDays(-period)).ToList();
            var sales = inPeriod.Sum(r => r.Gross);
            var count = inPeriod.Sum(r => r.Orders);
            var prev = before.Sum(r => r.Gross);
            foreach (var h in heatRows) heat[h.Dow][h.Hour] += h.Orders;
            var busiest = heatRows.OrderByDescending(h => h.Orders).FirstOrDefault();

            var firstSale = dayRows.Count == 0 ? today : dayRows.Min(r => r.Day);
            var forecast = Enumerable.Range(1, 7).Select(i =>
            {
                var d = today.AddDays(i);
                var (v, lo, hi, n) = SameWeekday(d, firstSale, last, x => byDay.TryGetValue(x, out var r) ? r.Gross : 0);
                var (ov, _, _, _) = SameWeekday(d, firstSale, last, x => byDay.TryGetValue(x, out var r) ? r.Orders : 0);
                return new ForecastDay(d, d.DayOfWeek.ToString()[..3], v is null ? null : R(v.Value), v is null ? null : R(Billing.ToInr(c, v.Value)),
                    ov is null ? null : (int)Math.Round(ov.Value), lo is null ? null : R(lo.Value), hi is null ? null : R(hi.Value), n);
            }).ToList();

            var tomorrow = today.AddDays(1);
            var dishByDay = dishRows.GroupBy(r => r.MenuItemId).ToDictionary(g => g.Key, g => g.ToDictionary(r => r.Day, r => r.Quantity));
            var prep = dishRows.Select(r => (r.MenuItemId, r.Name)).DistinctBy(x => x.MenuItemId)
                .Select(x => new PrepLine(x.MenuItemId, menu.FirstOrDefault(m => m.Id == x.MenuItemId)?.Name ?? x.Name,
                    (int)Math.Ceiling(SameWeekday(tomorrow, firstSale, last, d => dishByDay[x.MenuItemId].TryGetValue(d, out var q) ? q : 0).Value ?? 0)))
                .Where(p => p.Quantity > 0).OrderByDescending(p => p.Quantity).ThenBy(p => p.Name).Take(PrepLines).ToList();

            var periodDishes = dishRows.Where(r => r.Day >= from).GroupBy(r => r.MenuItemId)
                .Select(g => (Id: g.Key, Name: g.First().Name, Qty: g.Sum(r => r.Quantity), Amount: g.Sum(r => r.Amount))).ToList();
            foreach (var d in periodDishes)
            {
                costs[o.CountryCode].TryGetValue(d.Id, out var cost);
                var cur = dishes.TryGetValue(d.Id, out var x) ? x : (Name: menu.FirstOrDefault(m => m.Id == d.Id)?.Name ?? d.Name, Qty: 0, Inr: 0m, Margin: 0m, AllPriced: true, ShareSum: 0m, ShareN: 0);
                var priced = cost?.Share is not null && cost.Margin is not null;
                dishes[d.Id] = (cur.Name, cur.Qty + d.Qty, cur.Inr + Billing.ToInr(c, d.Amount),
                    cur.Margin + (priced ? Billing.ToInr(c, cost!.Margin!.Value * d.Qty) : 0), cur.AllPriced && priced,
                    cur.ShareSum + (priced ? cost!.Share!.Value : 0), cur.ShareN + (priced ? 1 : 0));
            }

            var salesInrO = Billing.ToInr(c, sales);
            salesInr += salesInrO; prevInr += Billing.ToInr(c, prev); orders += count;
            result.Add(new OutletInsight(o.Id, o.Name, o.CountryCode, c.Currency, R(sales), R(salesInrO), count, count == 0 ? 0 : R(salesInrO / count),
                prev > 0 ? Math.Round((sales - prev) / prev, 3) : null, ratings.Count == 0 ? null : Math.Round(ratings.Average(), 1), ratings.Count,
                periodDishes.OrderByDescending(d => d.Qty).Select(d => menu.FirstOrDefault(m => m.Id == d.Id)?.Name ?? d.Name).FirstOrDefault(),
                busiest is null ? null : $"{(DayOfWeek)((busiest.Dow + 1) % 7)} {busiest.Hour:00}:00",
                forecast, forecast.All(f => f.SalesInr is null) ? null : forecast.Sum(f => f.SalesInr ?? 0), tomorrow, prep));
        }

        DishInsight Dish(int id, (string Name, int Qty, decimal Inr, decimal Margin, bool AllPriced, decimal ShareSum, int ShareN) d)
        {
            var share = d.ShareN > 0 ? Math.Round(d.ShareSum / d.ShareN, 3) : (decimal?)null;
            return new(id, d.Name, menu.FirstOrDefault(m => m.Id == id)?.Category ?? "", d.Qty, R(d.Inr), d.AllPriced && d.Qty > 0 ? R(d.Margin) : null, share,
                share > Costing.DefaultTarget);
        }
        // Active dishes nobody ordered are the worst sellers of all.
        foreach (var m in menu.Where(m => m.Active && !dishes.ContainsKey(m.Id)))
            dishes[m.Id] = (m.Name, 0, 0, 0, false, 0, 0);
        var all = dishes.Select(kv => Dish(kv.Key, kv.Value)).ToList();
        var activeIds = menu.Where(m => m.Active).Select(m => m.Id).ToHashSet();
        var best = all.Where(d => d.Quantity > 0).OrderByDescending(d => d.SalesInr).ThenBy(d => d.Name).Take(5).ToList();
        return new InsightsDto(from ?? DateOnly.MinValue, to ?? DateOnly.MinValue, period, "INR", R(salesInr),
            prevInr > 0 ? Math.Round((salesInr - prevInr) / prevInr, 3) : null, orders,
            result.All(r => r.NextWeekInr is null) ? null : result.Sum(r => r.NextWeekInr ?? 0),
            result,
            best,
            all.Where(d => activeIds.Contains(d.MenuItemId) && !best.Any(b => b.MenuItemId == d.MenuItemId)).OrderBy(d => d.Quantity).ThenBy(d => d.SalesInr).ThenBy(d => d.Name).Take(5).ToList(),
            all.Where(d => d.OverTarget && d.Quantity > 0).OrderByDescending(d => d.FoodShare).Take(5).ToList(),
            heat, Method);
    }
}
