using System.Security.Claims;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Franchise.Api.Hosting;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Selling;

public record ChannelDto(int Id, string Code, string Name, string CountryCode, decimal CommissionRate, decimal CommissionTaxRate, bool CollectsTax, bool Active);
public record SaveChannel(decimal CommissionRate, decimal CommissionTaxRate, bool CollectsTax, bool Active);
/// <summary>
/// What a delivery app should pay an outlet for a period: the order totals, less tax the app pays itself, less its commission and
/// the tax on that commission. Refunds made through the app are the app's to settle and aren't counted here.
/// </summary>
public record PayoutRow(int OutletId, string Outlet, string Channel, string ChannelName, string Currency, int Orders, decimal Gross, decimal Tax,
    decimal TaxPaidByPlatform, decimal Commission, decimal CommissionTax, decimal ExpectedPayout, decimal ExpectedPayoutInr);
public record PayoutReport(DateOnly From, DateOnly To, IReadOnlyList<PayoutRow> Rows, decimal GrossInr, decimal CommissionInr, decimal ExpectedPayoutInr);

/// <summary>Orders from delivery apps (Zomato and Swiggy in India, Foodmandu and Pathao Food in Nepal) and what each app owes.</summary>
public static class Delivery
{
    static ChannelDto ToDto(DeliveryChannel c) => new(c.Id, c.Code, c.Name, c.CountryCode, c.CommissionRate, c.CommissionTaxRate, c.CollectsTax, c.Active);

    sealed record Row(int OutletId, string Channel, int Orders, decimal Gross, decimal Tax, decimal TaxByPlatform, decimal Commission);

    public static async Task<PayoutReport> PayoutsAsync(AppDb db, DateOnly from, DateOnly to, int? onlyOutlet)
    {
        var outlets = await db.Outlets.Where(o => onlyOutlet == null || o.Id == onlyOutlet).OrderBy(o => o.Id).ToListAsync();
        var channels = await db.Channels.ToDictionaryAsync(c => c.Code);
        var rows = new List<PayoutRow>();
        foreach (var o in outlets)
        {
            var c = Countries.Get(o.CountryCode);
            var start = new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddDays(-1);
            var end = new DateTimeOffset(to.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddDays(2);
            var data = await db.Database.SqlQuery<Row>($"""
                SELECT "OutletId", "Channel", count(*)::int AS "Orders", sum("Total") AS "Gross", sum("Tax") AS "Tax",
                       sum(CASE WHEN "TaxPaidByPlatform" THEN "Tax" ELSE 0 END) AS "TaxByPlatform", sum("Commission") AS "Commission"
                FROM selling."Orders"
                WHERE "OutletId" = {o.Id} AND "Channel" IS NOT NULL AND "Status" NOT IN ('Cancelled', 'AwaitingPayment')
                  AND "CreatedAt" >= {start} AND "CreatedAt" < {end}
                  AND ("CreatedAt" AT TIME ZONE {c.TimeZone})::date BETWEEN {from} AND {to}
                GROUP BY "OutletId", "Channel"
                ORDER BY "Channel"
                """).ToListAsync();
            foreach (var r in data)
            {
                var ch = channels.GetValueOrDefault(r.Channel);
                var commissionTax = Math.Round(r.Commission * (ch?.CommissionTaxRate ?? 0), 2, MidpointRounding.AwayFromZero);
                var payout = r.Gross - r.TaxByPlatform - r.Commission - commissionTax;
                rows.Add(new PayoutRow(o.Id, o.Name, r.Channel, ch?.Name ?? r.Channel, c.Currency, r.Orders, r.Gross, r.Tax, r.TaxByPlatform,
                    r.Commission, commissionTax, payout, Billing.ToInr(c, payout)));
            }
        }
        decimal Inr(PayoutRow r, decimal v) => Billing.ToInr(Countries.All.Values.Single(x => x.Currency == r.Currency), v);
        return new PayoutReport(from, to, rows, rows.Sum(r => Inr(r, r.Gross)), rows.Sum(r => Inr(r, r.Commission + r.CommissionTax)), rows.Sum(r => r.ExpectedPayoutInr));
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        // Tills list the apps their country uses.
        app.MapGet("/api/outlets/{outletId:int}/channels", async (int outletId, AppDb db) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            return Results.Ok((await db.Channels.Where(c => c.Active && c.CountryCode == o.CountryCode).OrderBy(c => c.Name).ToListAsync()).Select(ToDto));
        }).WithTags("Delivery").ForOutlet(Roles.OutletRoles);

        var hq = app.MapGroup("/api").WithTags("Delivery").RequireAuthorization(Access.HeadOfficePolicy);
        hq.MapGet("/channels", async (AppDb db) => (await db.Channels.OrderBy(c => c.CountryCode).ThenBy(c => c.Name).ToListAsync()).Select(ToDto));
        hq.MapPut("/channels/{id:int}", async (int id, SaveChannel req, AppDb db) =>
        {
            var c = await db.Channels.FindAsync(id);
            if (c is null) return Results.NotFound();
            if (req.CommissionRate is < 0 or > 0.6m || req.CommissionTaxRate is < 0 or > 0.3m)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["channel"] = ["Commission must be 0% to 60%, and tax on it 0% to 30%."] });
            (c.CommissionRate, c.CommissionTaxRate, c.CollectsTax, c.Active) = (req.CommissionRate, req.CommissionTaxRate, req.CollectsTax, req.Active);
            await db.SaveChangesAsync();
            return Results.Ok(ToDto(c));
        });

        // Head office sees every outlet; a manager sees their own.
        app.In(Part.Online).MapGet("/api/reports/delivery", async (DateOnly? from, DateOnly? to, int? outletId, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            // The latest local date of any country, so today's orders are always in the default range.
            var today = Countries.All.Values.Max(c => Loyalty.Today(c, clock.GetUtcNow()));
            var (f, t) = (from ?? today.AddDays(-6), to ?? today);
            if (t < f || t.DayNumber - f.DayNumber > SalesReport.MaxDays)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["dates"] = ["Pick a range of up to a year, ending after it starts."] });
            if (!Roles.IsHeadOffice(user.Role()))
            {
                if (user.Role() != Roles.Manager || (outletId is int asked && asked != user.OutletId())) return Results.Forbid();
                outletId = user.OutletId();
            }
            return Results.Ok(await PayoutsAsync(db, f, t, outletId));
        }).WithTags("Delivery").RequireAuthorization();
    }
}
