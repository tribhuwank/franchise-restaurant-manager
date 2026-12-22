using System.Globalization;
using System.Security.Claims;
using System.Text;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Reporting;

public enum SalesGroup { Day, Week, Month }

public record SalesOutletDto(int OutletId, string Outlet, string CountryCode, string Currency,
    decimal Gross, decimal Refunds, decimal Net, decimal Tax, int Orders, decimal AverageTicket, decimal NetInr, decimal Target, decimal OfTarget);
public record SalesPeriodOutletDto(int OutletId, decimal Net, decimal NetInr, int Orders);
public record SalesPeriodDto(DateOnly Start, DateOnly End, string Label, decimal NetInr, int Orders, IReadOnlyList<SalesPeriodOutletDto> Outlets);
public record PaymentMixDto(string Method, decimal AmountInr, int Orders, decimal Share);
public record TopItemDto(string Name, int Quantity, decimal AmountInr);
public record HourDto(int Hour, int Orders, decimal NetInr);
public record SalesTotalsDto(decimal GrossInr, decimal RefundsInr, decimal NetInr, decimal TaxInr, int Orders, decimal AverageTicketInr);
public record SalesReportDto(DateOnly From, DateOnly To, SalesGroup GroupBy, string ReportingCurrency, SalesTotalsDto Totals,
    /// <summary>The same number of days just before From, for comparison.</summary>
    SalesTotalsDto Previous, decimal? NetChange, decimal? OrdersChange,
    IReadOnlyList<SalesPeriodDto> Periods, IReadOnlyList<SalesOutletDto> Outlets,
    IReadOnlyList<PaymentMixDto> PaymentMix, IReadOnlyList<TopItemDto> TopItems, IReadOnlyList<HourDto> Hours);

/// <summary>
/// Sales over any date range. Each outlet counts days on its own local calendar (Kathmandu is 15 minutes ahead of India),
/// cancelled and unpaid orders are left out, and refunds come off on the day they were made. Totals are in INR at the fixed peg.
/// </summary>
public static class SalesReport
{
    public const int MaxDays = 366;

    sealed record DayRow(DateOnly Day, int Orders, decimal Gross, decimal Tax);
    sealed record RefundRow(DateOnly Day, decimal Amount);
    sealed record MethodRow(string Method, int Orders, decimal Amount);
    sealed record ItemRow(string Name, int Quantity, decimal Amount);
    sealed record HourRow(int Hour, int Orders, decimal Gross);

    /// <summary>One outlet's figures, day by day, for a range of its local dates.</summary>
    sealed record OutletData(Outlet Outlet, CountryRules Country, List<DayRow> Days, List<RefundRow> Refunds, List<MethodRow> Methods, List<ItemRow> Items, List<HourRow> Hours);

    static async Task<OutletData> LoadAsync(AppDb db, Outlet o, DateOnly from, DateOnly to, bool detail)
    {
        var c = Countries.Get(o.CountryCode);
        var tz = c.TimeZone;
        // Generous UTC bounds; the local-date filter in SQL does the exact cut.
        var start = new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddDays(-1);
        var end = new DateTimeOffset(to.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddDays(2);

        var days = await db.Database.SqlQuery<DayRow>($"""
            SELECT ("CreatedAt" AT TIME ZONE {tz})::date AS "Day", count(*)::int AS "Orders", sum("Total") AS "Gross", sum("Tax") AS "Tax"
            FROM selling."Orders"
            WHERE "OutletId" = {o.Id} AND "Status" NOT IN ('Cancelled', 'AwaitingPayment') AND "Kind" NOT IN ('TabRound', 'GiftCardSale', 'StayBill')
              AND "CreatedAt" >= {start} AND "CreatedAt" < {end}
              AND ("CreatedAt" AT TIME ZONE {tz})::date BETWEEN {from} AND {to}
            GROUP BY 1
            """).ToListAsync();
        var refunds = await db.Database.SqlQuery<RefundRow>($"""
            SELECT (r."CreatedAt" AT TIME ZONE {tz})::date AS "Day", sum(r."Amount") AS "Amount"
            FROM selling."Refunds" r JOIN selling."Orders" o ON o."Id" = r."OrderId"
            WHERE r."OutletId" = {o.Id} AND r."Status" <> 'Failed' AND o."Status" <> 'Cancelled' AND o."Kind" <> 'StayBill'
              AND r."CreatedAt" >= {start} AND r."CreatedAt" < {end}
              AND (r."CreatedAt" AT TIME ZONE {tz})::date BETWEEN {from} AND {to}
            GROUP BY 1
            """).ToListAsync();
        if (!detail) return new OutletData(o, c, days, refunds, [], [], []);

        var methods = await db.Database.SqlQuery<MethodRow>($"""
            SELECT "PaymentMethod" AS "Method", count(*)::int AS "Orders", sum("Total") AS "Amount"
            FROM selling."Orders"
            WHERE "OutletId" = {o.Id} AND "Status" NOT IN ('Cancelled', 'AwaitingPayment') AND "Kind" NOT IN ('TabRound', 'GiftCardSale', 'StayBill')
              AND "CreatedAt" >= {start} AND "CreatedAt" < {end}
              AND ("CreatedAt" AT TIME ZONE {tz})::date BETWEEN {from} AND {to}
            GROUP BY 1
            """).ToListAsync();
        var items = await db.Database.SqlQuery<ItemRow>($"""
            SELECT l."Name" AS "Name", sum(l."Quantity")::int AS "Quantity", sum(l."UnitPrice" * l."Quantity") AS "Amount"
            FROM selling."OrderLines" l JOIN selling."Orders" o ON o."Id" = l."OrderId"
            WHERE o."OutletId" = {o.Id} AND o."Status" NOT IN ('Cancelled', 'AwaitingPayment') AND o."Kind" NOT IN ('TabRound', 'GiftCardSale', 'StayBill')
              AND o."CreatedAt" >= {start} AND o."CreatedAt" < {end}
              AND (o."CreatedAt" AT TIME ZONE {tz})::date BETWEEN {from} AND {to}
            GROUP BY 1
            """).ToListAsync();
        var hours = await db.Database.SqlQuery<HourRow>($"""
            SELECT extract(hour FROM "CreatedAt" AT TIME ZONE {tz})::int AS "Hour", count(*)::int AS "Orders", sum("Total") AS "Gross"
            FROM selling."Orders"
            WHERE "OutletId" = {o.Id} AND "Status" NOT IN ('Cancelled', 'AwaitingPayment') AND "Kind" NOT IN ('TabRound', 'GiftCardSale', 'StayBill')
              AND "CreatedAt" >= {start} AND "CreatedAt" < {end}
              AND ("CreatedAt" AT TIME ZONE {tz})::date BETWEEN {from} AND {to}
            GROUP BY 1
            """).ToListAsync();
        return new OutletData(o, c, days, refunds, methods, items, hours);
    }

    /// <summary>First day of the period a date falls in. Weeks start on Monday.</summary>
    public static DateOnly PeriodStart(DateOnly d, SalesGroup g) => g switch
    {
        SalesGroup.Week => d.AddDays(-(((int)d.DayOfWeek + 6) % 7)),
        SalesGroup.Month => new DateOnly(d.Year, d.Month, 1),
        _ => d,
    };

    static DateOnly PeriodEnd(DateOnly start, SalesGroup g) => g switch
    {
        SalesGroup.Week => start.AddDays(6),
        SalesGroup.Month => start.AddMonths(1).AddDays(-1),
        _ => start,
    };

    static string Label(DateOnly start, SalesGroup g) => g switch
    {
        SalesGroup.Month => start.ToString("MMM yyyy", CultureInfo.InvariantCulture),
        SalesGroup.Week => "Week of " + start.ToString("d MMM", CultureInfo.InvariantCulture),
        _ => start.ToString("ddd d MMM", CultureInfo.InvariantCulture),
    };

    static decimal Inr(CountryRules c, decimal v) => Billing.ToInr(c, v);
    static decimal Round(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    static SalesTotalsDto Totals(IEnumerable<OutletData> data)
    {
        decimal gross = 0, refunds = 0, tax = 0; var orders = 0;
        foreach (var d in data)
        {
            gross += Inr(d.Country, d.Days.Sum(x => x.Gross));
            tax += Inr(d.Country, d.Days.Sum(x => x.Tax));
            refunds += Inr(d.Country, d.Refunds.Sum(x => x.Amount));
            orders += d.Days.Sum(x => x.Orders);
        }
        return new SalesTotalsDto(gross, refunds, gross - refunds, tax, orders, orders == 0 ? 0 : Round((gross - refunds) / orders));
    }

    /// <summary>Just each outlet's net sales (after refunds) and orders for a range of local dates, without the detail.</summary>
    public static async Task<IReadOnlyList<SalesPeriodOutletDto>> OutletTotalsAsync(AppDb db, IReadOnlyList<Outlet> outlets, DateOnly from, DateOnly to)
    {
        var rows = new List<SalesPeriodOutletDto>();
        foreach (var o in outlets)
        {
            var d = await LoadAsync(db, o, from, to, detail: false);
            var net = d.Days.Sum(x => x.Gross) - d.Refunds.Sum(x => x.Amount);
            rows.Add(new SalesPeriodOutletDto(o.Id, net, Inr(d.Country, net), d.Days.Sum(x => x.Orders)));
        }
        return rows;
    }

    public sealed record OutletDay(DateOnly Day, int Orders, decimal Net);
    public sealed record OutletAmount(string Name, int Count, decimal Amount);
    /// <summary>One outlet's sales in its own currency, net of refunds, for a range of its local dates.</summary>
    public sealed record OutletDetail(IReadOnlyList<OutletDay> Days, decimal Net, int Orders, IReadOnlyList<OutletAmount> Methods,
        IReadOnlyList<OutletAmount> Items, IReadOnlyList<OutletAmount> Hours);

    /// <summary>One outlet's sales day by day, by payment method, by dish and by hour, in the outlet's own currency.</summary>
    public static async Task<OutletDetail> OutletDetailAsync(AppDb db, Outlet o, DateOnly from, DateOnly to)
    {
        var d = await LoadAsync(db, o, from, to, detail: true);
        var days = new List<OutletDay>();
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            var row = d.Days.SingleOrDefault(x => x.Day == day);
            days.Add(new OutletDay(day, row?.Orders ?? 0, (row?.Gross ?? 0) - d.Refunds.Where(x => x.Day == day).Sum(x => x.Amount)));
        }
        return new OutletDetail(days, days.Sum(x => x.Net), days.Sum(x => x.Orders),
            [.. d.Methods.OrderByDescending(m => m.Amount).Select(m => new OutletAmount(m.Method, m.Orders, m.Amount))],
            [.. d.Items.OrderByDescending(i => i.Quantity).ThenByDescending(i => i.Amount).Select(i => new OutletAmount(i.Name, i.Quantity, i.Amount))],
            [.. d.Hours.OrderBy(h => h.Hour).Select(h => new OutletAmount(h.Hour.ToString(CultureInfo.InvariantCulture), h.Orders, h.Gross))]);
    }

    public static async Task<SalesReportDto> BuildAsync(AppDb db, IReadOnlyList<Outlet> outlets, DateOnly from, DateOnly to, SalesGroup groupBy)
    {
        var days = to.DayNumber - from.DayNumber + 1;
        var data = new List<OutletData>();
        var previous = new List<OutletData>();
        foreach (var o in outlets)
        {
            data.Add(await LoadAsync(db, o, from, to, detail: true));
            previous.Add(await LoadAsync(db, o, from.AddDays(-days), from.AddDays(-1), detail: false));
        }

        var periods = new List<SalesPeriodDto>();
        for (var start = PeriodStart(from, groupBy); start <= to; start = PeriodEnd(start, groupBy).AddDays(1))
        {
            var (a, b) = (start < from ? from : start, PeriodEnd(start, groupBy) > to ? to : PeriodEnd(start, groupBy));
            var per = data.Select(d =>
            {
                var net = d.Days.Where(x => x.Day >= a && x.Day <= b).Sum(x => x.Gross) - d.Refunds.Where(x => x.Day >= a && x.Day <= b).Sum(x => x.Amount);
                return new SalesPeriodOutletDto(d.Outlet.Id, net, Inr(d.Country, net), d.Days.Where(x => x.Day >= a && x.Day <= b).Sum(x => x.Orders));
            }).ToList();
            periods.Add(new SalesPeriodDto(a, b, Label(start, groupBy), per.Sum(p => p.NetInr), per.Sum(p => p.Orders), per));
        }

        var outletRows = data.Select(d =>
        {
            var gross = d.Days.Sum(x => x.Gross);
            var refunds = d.Refunds.Sum(x => x.Amount);
            var orders = d.Days.Sum(x => x.Orders);
            var target = d.Outlet.DailyTarget * days;
            return new SalesOutletDto(d.Outlet.Id, d.Outlet.Name, d.Country.Code, d.Country.Currency, gross, refunds, gross - refunds,
                d.Days.Sum(x => x.Tax), orders, orders == 0 ? 0 : Round((gross - refunds) / orders), Inr(d.Country, gross - refunds),
                target, target == 0 ? 0 : Math.Round((gross - refunds) / target, 4));
        }).ToList();

        var methods = data.SelectMany(d => d.Methods.Select(m => (m.Method, m.Orders, Inr: Inr(d.Country, m.Amount))))
            .GroupBy(m => m.Method).Select(g => (Method: g.Key, Orders: g.Sum(x => x.Orders), Inr: g.Sum(x => x.Inr))).ToList();
        var methodTotal = methods.Sum(m => m.Inr);
        var mix = methods.OrderByDescending(m => m.Inr)
            .Select(m => new PaymentMixDto(m.Method, m.Inr, m.Orders, methodTotal == 0 ? 0 : Math.Round(m.Inr / methodTotal, 4))).ToList();

        var top = data.SelectMany(d => d.Items.Select(i => (i.Name, i.Quantity, Inr: Inr(d.Country, i.Amount))))
            .GroupBy(i => i.Name).Select(g => new TopItemDto(g.Key, g.Sum(x => x.Quantity), g.Sum(x => x.Inr)))
            .OrderByDescending(i => i.AmountInr).Take(10).ToList();

        var hours = Enumerable.Range(0, 24).Select(h => new HourDto(h,
            data.Sum(d => d.Hours.Where(x => x.Hour == h).Sum(x => x.Orders)),
            data.Sum(d => Inr(d.Country, d.Hours.Where(x => x.Hour == h).Sum(x => x.Gross))))).ToList();

        var totals = Totals(data);
        var prev = Totals(previous);
        decimal? Change(decimal now, decimal before) => before == 0 ? null : Math.Round((now - before) / before, 4);
        return new SalesReportDto(from, to, groupBy, "INR", totals, prev, Change(totals.NetInr, prev.NetInr), Change(totals.Orders, prev.Orders),
            periods, outletRows, mix, top, hours);
    }

    /// <summary>Day-by-day rows per outlet, in each outlet's own currency, for spreadsheets and the accountant.</summary>
    public static async Task<string> CsvAsync(AppDb db, IReadOnlyList<Outlet> outlets, DateOnly from, DateOnly to)
    {
        var sb = new StringBuilder("Date,Outlet,Country,Currency,Orders,Gross,Tax,Refunds,Net,Net INR\n");
        foreach (var o in outlets)
        {
            var d = await LoadAsync(db, o, from, to, detail: false);
            for (var day = from; day <= to; day = day.AddDays(1))
            {
                var row = d.Days.SingleOrDefault(x => x.Day == day);
                var refund = d.Refunds.Where(x => x.Day == day).Sum(x => x.Amount);
                var gross = row?.Gross ?? 0;
                string F(decimal v) => v.ToString("0.00", CultureInfo.InvariantCulture);
                sb.Append(CultureInfo.InvariantCulture, $"{day:yyyy-MM-dd},{Csv(o.Name)},{d.Country.Name},{d.Country.Currency},{row?.Orders ?? 0},{F(gross)},{F(row?.Tax ?? 0)},{F(refund)},{F(gross - refund)},{F(Inr(d.Country, gross - refund))}\n");
            }
        }
        return sb.ToString();
    }

    static string Csv(string s) => s.IndexOfAny([',', '"', '\n']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;

    /// <summary>Checks the range and picks the outlets the caller may see: head office sees all, a manager only their own.</summary>
    static async Task<(IReadOnlyList<Outlet>? Outlets, DateOnly From, DateOnly To, IResult? Error)> Scope(
        AppDb db, ClaimsPrincipal user, DateOnly? from, DateOnly? to, int? outletId, TimeProvider clock)
    {
        if (!Roles.IsHeadOffice(user.Role()))
        {
            if (outletId is int asked && asked != user.OutletId()) return (null, default, default, Results.Forbid());
            outletId = user.OutletId();
        }
        var outlets = await db.Outlets.Where(o => outletId == null || o.Id == outletId).OrderBy(o => o.Id).ToListAsync();
        if (outletId is not null && outlets.Count == 0) return (null, default, default, Results.NotFound());

        // "Today" is the outlets' own local date; across countries, the latest one, so nothing sold today is left out.
        var now = clock.GetUtcNow();
        var zones = outlets.Count > 0 ? outlets.Select(o => Countries.Get(o.CountryCode).TimeZone).Distinct() : [Countries.India.TimeZone];
        var today = zones.Max(z => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(z)).DateTime));
        var t = to ?? today;
        var f = from ?? t.AddDays(-29);
        if (f > t) return (null, f, t, Results.BadRequest("The start date is after the end date."));
        if (t.DayNumber - f.DayNumber + 1 > MaxDays) return (null, f, t, Results.BadRequest($"Pick at most {MaxDays} days."));
        return (outlets, f, t, null);
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/reports").WithTags("Reports").RequireAuthorization(p => p.RequireRole([.. Roles.HeadOfficeRoles, Roles.Manager]));

        g.MapGet("/sales", async (DateOnly? from, DateOnly? to, int? outletId, SalesGroup? groupBy, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var (outlets, f, t, error) = await Scope(db, user, from, to, outletId, clock);
            if (error is not null) return error;
            var group = groupBy ?? (t.DayNumber - f.DayNumber > 92 ? SalesGroup.Month : t.DayNumber - f.DayNumber > 31 ? SalesGroup.Week : SalesGroup.Day);
            return Results.Ok(await BuildAsync(db, outlets!, f, t, group));
        });

        g.MapGet("/sales.csv", async (DateOnly? from, DateOnly? to, int? outletId, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var (outlets, f, t, error) = await Scope(db, user, from, to, outletId, clock);
            if (error is not null) return error;
            return Results.File(Encoding.UTF8.GetBytes(await CsvAsync(db, outlets!, f, t)), "text/csv", $"sales-{f:yyyy-MM-dd}-to-{t:yyyy-MM-dd}.csv");
        });
    }
}
