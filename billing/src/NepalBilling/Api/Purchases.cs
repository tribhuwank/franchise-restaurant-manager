using System.ComponentModel;
using Microsoft.EntityFrameworkCore;
using NepalBilling.Data;
using NepalBilling.Rules;

namespace NepalBilling.Api;

public record PurchaseRequest(DateOnly Date, [property: Description("The number on the supplier's bill, or the customs declaration's for an import")] string Number, string SupplierName,
    [property: Description("Needed when there's VAT to claim back, except on an import")] string? SupplierPan,
    decimal Exempt = 0, [property: Description("Before VAT, bought in Nepal")] decimal Taxable = 0, [property: Description("Before VAT, brought in from abroad")] decimal TaxableImport = 0,
    [property: Description("Before VAT, for machines, furniture and other things kept for years")] decimal Capital = 0,
    [property: Description("As on the supplier's bill")] decimal Vat = 0, string? Branch = null);
public record PurchaseReturnRequest(DateOnly Date, [property: Description("The number of the debit note, or of the supplier's credit note")] string Number, string Reason,
    decimal Exempt = 0, decimal Taxable = 0, decimal TaxableImport = 0, decimal Capital = 0, decimal Vat = 0);
public record PurchaseDto(int Id, PurchaseKind Kind, DateOnly Date, string? Miti, string Number, string SupplierName, string? SupplierPan, decimal Exempt, decimal Taxable, decimal TaxableImport, decimal Capital, decimal Vat, decimal Total,
    [property: Description("What hasn't been given back yet")] decimal Left, string? Reason, string EnteredBy);

/// <summary>What the company buys, for the purchase and purchase return books. Entries can't be changed: a wrong one is taken back in full and entered again.</summary>
public static class PurchaseBook
{
    public static IQueryable<Purchase> Mine(BillingDb db, string? branch, Caller me)
    {
        var q = db.Purchases.AsQueryable();
        if (me.BranchId is int only) q = q.Where(p => p.BranchId == only);
        if (!string.IsNullOrWhiteSpace(branch)) { var code = branch.Trim().ToUpperInvariant(); q = q.Where(p => db.Branches.Any(x => x.Id == p.BranchId && x.Code == code)); }
        return q;
    }

    static string Need(string? s, int max, string what) => Bills.Clean(s, max) ?? throw new BillProblem($"{what} is needed.");

    static decimal Check(decimal exempt, decimal taxable, decimal import, decimal capital, decimal vat)
    {
        foreach (var v in new[] { exempt, taxable, import, capital, vat })
            if (v < 0 || v > 10_000_000_000m || v != Rules.Vat.Round(v)) throw new BillProblem("Amounts must be zero or more, with at most 2 decimals.");
        var before = exempt + taxable + import + capital;
        if (before <= 0) throw new BillProblem("Enter the amount before VAT.");
        // Suppliers round in their own way, so a rupee either way is fine.
        var due = Rules.Vat.Round((taxable + import + capital) * Rules.Vat.Rate);
        return Math.Abs(vat - due) > 1 ? throw new BillProblem($"13% VAT on these amounts is {due:0.00}, not {vat:0.00}. Put what has no VAT under exempt.") : before + vat;
    }

    static string Year(DateOnly day, TimeProvider clock)
    {
        if (day > Nepal.Day(clock.GetUtcNow())) throw new BillProblem("That date hasn't come yet.");
        return FiscalYear.Of(day)?.Label ?? throw new BillProblem("That date is outside the Nepali calendar this program knows.");
    }

    public static async Task<Purchase> AddAsync(BillingDb db, PurchaseRequest r, Caller me, TimeProvider clock)
    {
        var (number, supplier, pan) = (Need(r.Number, 60, "The bill's number"), Need(r.SupplierName, 120, "The supplier's name"), Bills.Clean(r.SupplierPan, 20));
        if (pan is not null && !Nepal.IsPan(pan)) throw new BillProblem("The supplier's PAN must be 9 digits.");
        var total = Check(r.Exempt, r.Taxable, r.TaxableImport, r.Capital, r.Vat);
        if (r.Vat > 0 && pan is null && r.TaxableImport == 0) throw new BillProblem("VAT can only be claimed back with the supplier's PAN.");
        var code = r.Branch?.Trim().ToUpperInvariant();
        var branch = string.IsNullOrEmpty(code) ? me.BranchId : await db.Branches.Where(b => b.Code == code).Select(b => (int?)b.Id).SingleOrDefaultAsync() ?? throw new BillProblem($"There's no branch with the code {code}.");
        if (me.BranchId is int only && only != branch) throw new BillProblem("This key is for another branch.", 403);
        var year = Year(r.Date, clock);
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(2, 0)");
        // The same bill twice would claim its VAT twice.
        var same = await db.Purchases.Where(p => p.Kind == PurchaseKind.Purchase && p.FiscalYear == year && p.Number.ToLower() == number.ToLower() && (pan != null ? p.SupplierPan == pan : p.SupplierName.ToLower() == supplier.ToLower()))
            .Where(p => p.Total > (db.Purchases.Where(x => x.AgainstId == p.Id).Sum(x => (decimal?)x.Total) ?? 0)).FirstOrDefaultAsync();
        if (same is not null) throw new BillProblem($"Bill {same.Number} from {same.SupplierName} is in the book already.", 409);
        var p = new Purchase { Kind = PurchaseKind.Purchase, BranchId = branch, Date = r.Date, FiscalYear = year, Number = number, SupplierName = supplier, SupplierPan = pan, Exempt = r.Exempt, Taxable = r.Taxable,
            TaxableImport = r.TaxableImport, Capital = r.Capital, Vat = r.Vat, Total = total, EnteredAt = clock.GetUtcNow(), EnteredBy = me.Name };
        db.Purchases.Add(p);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return p;
    }

    public static async Task<Purchase> ReturnAsync(BillingDb db, int id, PurchaseReturnRequest r, Caller me, TimeProvider clock)
    {
        var (number, reason) = (Need(r.Number, 60, "The debit note's number"), Need(r.Reason, 200, "A reason"));
        var total = Check(r.Exempt, r.Taxable, r.TaxableImport, r.Capital, r.Vat);
        var year = Year(r.Date, clock);
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(2, 0)");
        var bought = await db.Purchases.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id && p.Kind == PurchaseKind.Purchase && (me.BranchId == null || p.BranchId == me.BranchId)) ?? throw new BillProblem("There's no such purchase.", 404);
        if (r.Date < bought.Date) throw new BillProblem("The return is dated before the purchase.");
        var back = await db.Purchases.AsNoTracking().Where(p => p.AgainstId == id).ToListAsync();
        bool Over(Func<Purchase, decimal> of, decimal now) => back.Sum(of) + now > of(bought);
        if (Over(p => p.Exempt, r.Exempt) || Over(p => p.Taxable, r.Taxable) || Over(p => p.TaxableImport, r.TaxableImport) || Over(p => p.Capital, r.Capital) || Over(p => p.Vat, r.Vat))
            throw new BillProblem("That's more than what's left of this purchase.", 409);
        var p = new Purchase { Kind = PurchaseKind.Return, AgainstId = id, BranchId = bought.BranchId, Date = r.Date, FiscalYear = year, Number = number, SupplierName = bought.SupplierName, SupplierPan = bought.SupplierPan, Exempt = r.Exempt,
            Taxable = r.Taxable, TaxableImport = r.TaxableImport, Capital = r.Capital, Vat = r.Vat, Total = total, Reason = reason, EnteredAt = clock.GetUtcNow(), EnteredBy = me.Name };
        db.Purchases.Add(p);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return p;
    }

    static PurchaseDto Show(Purchase p, decimal back) => new(p.Id, p.Kind, p.Date, BikramSambat.TryFrom(p.Date)?.ToString(), p.Number, p.SupplierName, p.SupplierPan, p.Exempt, p.Taxable, p.TaxableImport, p.Capital, p.Vat, p.Total, p.Total - back, p.Reason, p.EnteredBy);

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/purchases").WithTags("Purchases");
        string[] write = [Role.Admin, Role.Accountant, Role.Software];

        g.MapGet("/", async (string? search, int? before, BillingDb db, Caller me) =>
        {
            var q = Mine(db, null, me).AsNoTracking().Where(p => p.Kind == PurchaseKind.Purchase);
            if (!string.IsNullOrWhiteSpace(search)) { var s = search.Trim().ToLower(); q = q.Where(p => p.Number.ToLower().Contains(s) || p.SupplierName.ToLower().Contains(s) || p.SupplierPan == s); }
            if (before is int last) q = q.Where(p => p.Id < last);
            var list = await q.OrderByDescending(p => p.Id).Take(100).Select(p => new { p, Back = db.Purchases.Where(x => x.AgainstId == p.Id).Sum(x => (decimal?)x.Total) ?? 0 }).ToListAsync();
            return list.Select(x => Show(x.p, x.Back));
        }).For([.. write, Role.Auditor]).WithSummary("Purchases, newest first");

        g.MapPost("/", async (PurchaseRequest r, BillingDb db, Caller me, TimeProvider clock) => Results.Ok(Show(await AddAsync(db, r, me, clock), 0)))
            .For(write).Produces<PurchaseDto>().ProducesProblem(400).ProducesProblem(409).WithSummary("Enter a supplier's bill").WithDescription("The same bill from the same supplier in one fiscal year is refused with 409.");

        g.MapPost("/{id:int}/returns", async (int id, PurchaseReturnRequest r, BillingDb db, Caller me, TimeProvider clock) => Results.Ok(Show(await ReturnAsync(db, id, r, me, clock), 0)))
            .For(write).Produces<PurchaseDto>().ProducesProblem(409).WithSummary("Give goods back, or take back a wrong entry");
    }
}
