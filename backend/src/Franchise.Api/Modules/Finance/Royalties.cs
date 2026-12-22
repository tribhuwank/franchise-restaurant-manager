using System.Globalization;
using System.Security.Claims;
using System.Text;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Finance;

public record SaveAgreement(string FranchiseeName, decimal RoyaltyRate, decimal MarketingRate, decimal MonthlyFee, decimal FeeTaxRate,
    DateOnly StartDate, DateOnly? EndDate = null);
public record AgreementDto(int OutletId, string Outlet, string CountryCode, string Currency, string FranchiseeName, decimal RoyaltyRate,
    decimal MarketingRate, decimal MonthlyFee, decimal FeeTaxRate, string FeeTaxName, DateOnly StartDate, DateOnly? EndDate);
public record GenerateStatements(DateOnly Month);
public record MarkPaid(string? Reference);
public record StatementDto(int Id, int OutletId, string Outlet, string? FranchiseeName, DateOnly Month, string Currency, int Orders, decimal NetSales,
    decimal RoyaltyRate, decimal Royalty, decimal MarketingRate, decimal Marketing, decimal Fee, decimal FeeTaxRate, decimal Tax, decimal Total,
    decimal TotalInr, string Status, DateTimeOffset? IssuedAt, DateTimeOffset? PaidAt, string? PaymentReference, string Text);
public record GenerateResult(int Made, int Updated, IReadOnlyList<string> Skipped, IReadOnlyList<StatementDto> Statements);

/// <summary>
/// Monthly royalty, marketing fund and fixed fee each franchised outlet owes head office. Net sales are sales before tax on the
/// outlet's own calendar month, less refunds before tax, the same basis as the sales report. Drafts are worked out again on demand;
/// issued statements are fixed.
/// </summary>
public static class Royalties
{
    sealed record MonthRow(int Orders, decimal Sales);
    sealed record RefundRow(decimal Amount);

    public static async Task<(int Orders, decimal NetSales)> NetSalesAsync(AppDb db, Outlet o, DateOnly month)
    {
        var tz = Countries.Get(o.CountryCode).TimeZone;
        var next = month.AddMonths(1);
        var start = new DateTimeOffset(month.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddDays(-1);
        var end = new DateTimeOffset(next.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddDays(1);
        var sales = (await db.Database.SqlQuery<MonthRow>($"""
            SELECT count(*)::int AS "Orders", coalesce(sum("Subtotal"), 0) AS "Sales"
            FROM selling."Orders"
            WHERE "OutletId" = {o.Id} AND "Status" NOT IN ('Cancelled', 'AwaitingPayment') AND "Kind" NOT IN ('TabRound', 'GiftCardSale', 'StayBill')
              AND "CreatedAt" >= {start} AND "CreatedAt" < {end}
              AND ("CreatedAt" AT TIME ZONE {tz})::date >= {month} AND ("CreatedAt" AT TIME ZONE {tz})::date < {next}
            """).ToListAsync()).Single();
        // A refund gives back tax too, so only its share before tax comes off net sales.
        var refunds = (await db.Database.SqlQuery<RefundRow>($"""
            SELECT coalesce(sum(round(r."Amount" * o."Subtotal" / nullif(o."Total", 0), 2)), 0) AS "Amount"
            FROM selling."Refunds" r JOIN selling."Orders" o ON o."Id" = r."OrderId"
            WHERE r."OutletId" = {o.Id} AND r."Status" <> 'Failed' AND o."Status" <> 'Cancelled' AND o."Kind" <> 'StayBill'
              AND r."CreatedAt" >= {start} AND r."CreatedAt" < {end}
              AND (r."CreatedAt" AT TIME ZONE {tz})::date >= {month} AND (r."CreatedAt" AT TIME ZONE {tz})::date < {next}
            """).ToListAsync()).Single();
        return (sales.Orders, sales.Sales - refunds.Amount);
    }

    static decimal R(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    /// <summary>Fills a statement's money from the agreement. The fixed fee is due for any month the agreement covers.</summary>
    public static void Compute(RoyaltyStatement s, FranchiseAgreement a, int orders, decimal netSales)
    {
        s.Orders = orders;
        s.NetSales = netSales;
        s.RoyaltyRate = a.RoyaltyRate;
        s.MarketingRate = a.MarketingRate;
        s.FeeTaxRate = a.FeeTaxRate;
        s.Royalty = R(Math.Max(0, netSales) * a.RoyaltyRate);
        s.Marketing = R(Math.Max(0, netSales) * a.MarketingRate);
        s.Fee = a.MonthlyFee;
        s.Tax = R((s.Royalty + s.Marketing + s.Fee) * a.FeeTaxRate);
        s.Total = s.Royalty + s.Marketing + s.Fee + s.Tax;
    }

    static bool Covers(FranchiseAgreement a, DateOnly month) =>
        a.StartDate < month.AddMonths(1) && (a.EndDate is null || a.EndDate >= month);

    static AgreementDto ToDto(FranchiseAgreement a, Outlet o)
    {
        var c = Countries.Get(o.CountryCode);
        return new(o.Id, o.Name, o.CountryCode, c.Currency, a.FranchiseeName, a.RoyaltyRate, a.MarketingRate, a.MonthlyFee, a.FeeTaxRate,
            c.Code == "IN" ? "GST" : "VAT", a.StartDate, a.EndDate);
    }

    static StatementDto ToDto(RoyaltyStatement s, Outlet o, FranchiseAgreement? a)
    {
        var c = Countries.Get(o.CountryCode);
        var dto = new StatementDto(s.Id, s.OutletId, o.Name, a?.FranchiseeName, s.Month, s.Currency, s.Orders, s.NetSales, s.RoyaltyRate, s.Royalty,
            s.MarketingRate, s.Marketing, s.Fee, s.FeeTaxRate, s.Tax, s.Total, Billing.ToInr(c, s.Total), s.Status.ToString(),
            s.IssuedAt, s.PaidAt, s.PaymentReference, "");
        return dto with { Text = ToText(dto, c) };
    }

    static string ToText(StatementDto d, CountryRules c)
    {
        var sb = new StringBuilder();
        string M(decimal v) => v.ToString("#,##0.00", CultureInfo.InvariantCulture);
        string P(decimal r) => (r * 100).ToString("0.##", CultureInfo.InvariantCulture) + "%";
        void Pair(string l, string r) => sb.AppendLine(l.PadRight(Math.Max(l.Length + 1, 42 - r.Length)) + r);
        sb.AppendLine($"Royalty statement {d.Month:MMMM yyyy}");
        sb.AppendLine($"{d.FranchiseeName ?? d.Outlet} ({d.Outlet})");
        if (d.Status == nameof(StatementStatus.Draft)) sb.AppendLine("DRAFT: figures can still change");
        sb.AppendLine(new string('-', 42));
        Pair($"Net sales before tax ({d.Orders} bills)", M(d.NetSales));
        Pair($"Royalty {P(d.RoyaltyRate)}", M(d.Royalty));
        Pair($"Marketing fund {P(d.MarketingRate)}", M(d.Marketing));
        Pair("Monthly fee", M(d.Fee));
        Pair($"{(c.Code == "IN" ? "GST" : "VAT")} {P(d.FeeTaxRate)}", M(d.Tax));
        Pair($"Total due {d.Currency}", M(d.Total));
        if (d.PaidAt is not null) sb.AppendLine($"Paid {d.PaidAt:dd MMM yyyy}{(d.PaymentReference is null ? "" : $", ref {d.PaymentReference}")}");
        return sb.ToString();
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var hq = app.MapGroup("/api").WithTags("Royalties").RequireAuthorization(Access.HeadOfficePolicy);

        hq.MapGet("/agreements", async (AppDb db) =>
        {
            var outlets = await db.Outlets.OrderBy(o => o.Id).ToListAsync();
            var all = await db.Agreements.ToDictionaryAsync(a => a.OutletId);
            return outlets.Where(o => all.ContainsKey(o.Id)).Select(o => ToDto(all[o.Id], o));
        });

        hq.MapPut("/outlets/{outletId:int}/agreement", async (int outletId, SaveAgreement req, AppDb db) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var e = new List<string>();
            if (string.IsNullOrWhiteSpace(req.FranchiseeName) || req.FranchiseeName.Trim().Length > 120) e.Add("Enter the franchisee's name.");
            if (req.RoyaltyRate is < 0 or > 0.5m) e.Add("Royalty must be between 0% and 50%.");
            if (req.MarketingRate is < 0 or > 0.2m) e.Add("Marketing fund must be between 0% and 20%.");
            if (req.FeeTaxRate is < 0 or > 0.3m) e.Add("Tax on fees must be between 0% and 30%.");
            if (req.MonthlyFee < 0) e.Add("The monthly fee can't be negative.");
            if (req.EndDate is { } end && end < req.StartDate) e.Add("The end date is before the start date.");
            if (e.Count > 0) return Results.ValidationProblem(new Dictionary<string, string[]> { ["agreement"] = e.ToArray() });
            var a = await db.Agreements.FindAsync(outletId);
            if (a is null) db.Agreements.Add(a = new FranchiseAgreement { OutletId = outletId, FranchiseeName = "" });
            (a.FranchiseeName, a.RoyaltyRate, a.MarketingRate, a.MonthlyFee, a.FeeTaxRate, a.StartDate, a.EndDate) =
                (req.FranchiseeName.Trim(), req.RoyaltyRate, req.MarketingRate, req.MonthlyFee, req.FeeTaxRate, req.StartDate, req.EndDate);
            await db.SaveChangesAsync();
            return Results.Ok(ToDto(a, o));
        });

        // Works out every franchised outlet's statement for a finished month. Drafts are refreshed; issued ones stay as they are.
        hq.MapPost("/royalties/generate", async (GenerateStatements req, AppDb db, TimeProvider clock) =>
        {
            var month = new DateOnly(req.Month.Year, req.Month.Month, 1);
            var now = clock.GetUtcNow();
            var outlets = await db.Outlets.OrderBy(o => o.Id).ToListAsync();
            var agreements = await db.Agreements.ToDictionaryAsync(a => a.OutletId);
            var existing = await db.RoyaltyStatements.Where(s => s.Month == month).ToDictionaryAsync(s => s.OutletId);
            var (made, updated, skipped) = (0, 0, new List<string>());
            foreach (var o in outlets)
            {
                var today = Loyalty.Today(Countries.Get(o.CountryCode), now);
                if (month.AddMonths(1) > today) return Results.ValidationProblem(new Dictionary<string, string[]> { ["month"] = [$"{month:MMMM yyyy} hasn't finished yet."] });
                if (!agreements.TryGetValue(o.Id, out var a) || !Covers(a, month)) { skipped.Add($"{o.Name}: no agreement for that month"); continue; }
                if (existing.TryGetValue(o.Id, out var s) && s.Status != StatementStatus.Draft) { skipped.Add($"{o.Name}: already issued"); continue; }
                var (orders, net) = await NetSalesAsync(db, o, month);
                if (s is null)
                {
                    s = new RoyaltyStatement { OutletId = o.Id, Month = month, Currency = Countries.Get(o.CountryCode).Currency, CreatedAt = now };
                    db.RoyaltyStatements.Add(s);
                    made++;
                }
                else updated++;
                Compute(s, a, orders, net);
            }
            await db.SaveChangesAsync();
            var list = await db.RoyaltyStatements.Where(s => s.Month == month).OrderBy(s => s.OutletId).ToListAsync();
            var byId = outlets.ToDictionary(o => o.Id);
            return Results.Ok(new GenerateResult(made, updated, skipped, list.Select(s => ToDto(s, byId[s.OutletId], agreements.GetValueOrDefault(s.OutletId))).ToList()));
        });

        hq.MapGet("/royalties", async (DateOnly? month, AppDb db) =>
        {
            var q = db.RoyaltyStatements.AsQueryable();
            if (month is { } m) q = q.Where(s => s.Month == new DateOnly(m.Year, m.Month, 1));
            var list = await q.OrderByDescending(s => s.Month).ThenBy(s => s.OutletId).Take(500).ToListAsync();
            var outlets = await db.Outlets.ToDictionaryAsync(o => o.Id);
            var agreements = await db.Agreements.ToDictionaryAsync(a => a.OutletId);
            return list.Select(s => ToDto(s, outlets[s.OutletId], agreements.GetValueOrDefault(s.OutletId)));
        });

        hq.MapPost("/royalties/{id:int}/issue", async (int id, AppDb db, TimeProvider clock) =>
        {
            var s = await db.RoyaltyStatements.FindAsync(id);
            if (s is null) return Results.NotFound();
            if (s.Status != StatementStatus.Draft) return Results.Conflict("This statement has already been issued.");
            s.Status = StatementStatus.Issued;
            s.IssuedAt = clock.GetUtcNow();
            await db.SaveChangesAsync();
            return Results.Ok(ToDto(s, (await db.Outlets.FindAsync(s.OutletId))!, await db.Agreements.FindAsync(s.OutletId)));
        });

        hq.MapPost("/royalties/{id:int}/paid", async (int id, MarkPaid req, AppDb db, TimeProvider clock) =>
        {
            var s = await db.RoyaltyStatements.FindAsync(id);
            if (s is null) return Results.NotFound();
            if (s.Status != StatementStatus.Issued) return Results.Conflict(s.Status == StatementStatus.Paid ? "Already marked paid." : "Issue the statement first.");
            s.Status = StatementStatus.Paid;
            s.PaidAt = clock.GetUtcNow();
            s.PaymentReference = string.IsNullOrWhiteSpace(req.Reference) ? null : req.Reference.Trim()[..Math.Min(80, req.Reference.Trim().Length)];
            await db.SaveChangesAsync();
            return Results.Ok(ToDto(s, (await db.Outlets.FindAsync(s.OutletId))!, await db.Agreements.FindAsync(s.OutletId)));
        });

        // An outlet's manager sees what head office has billed them (not drafts).
        app.MapGet("/api/outlets/{outletId:int}/royalties", async (int outletId, AppDb db, ClaimsPrincipal user) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var a = await db.Agreements.FindAsync(outletId);
            var list = await db.RoyaltyStatements.Where(s => s.OutletId == outletId && s.Status != StatementStatus.Draft)
                .OrderByDescending(s => s.Month).Take(24).ToListAsync();
            return Results.Ok(list.Select(s => ToDto(s, o, a)));
        }).WithTags("Royalties").ForOutlet(Roles.Manager);
    }
}
