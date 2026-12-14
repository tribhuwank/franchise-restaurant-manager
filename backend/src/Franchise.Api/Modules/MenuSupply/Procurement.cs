using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.MenuSupply;

public record VendorInvoice(string Number, decimal Quantity, decimal UnitPrice);
public record PoMatch(int Id, string Ingredient, string Unit, string Supplier, DateTimeOffset OrderedAt, DateTimeOffset ExpectedAt, DateTimeOffset? ReceivedAt,
    decimal Ordered, decimal? Received, decimal? Invoiced, decimal? OrderPrice, decimal? InvoicePrice, decimal? OrderCost, decimal? InvoiceTotal, string? InvoiceNumber,
    string? ReceiveNote, string Status, IReadOnlyList<string> Issues);
public record VendorSla(int? SupplierId, string Supplier, int LeadDays, int Orders, int Delivered, int OnTime, double? OnTimePercent, double? AverageLateDays,
    double? FillPercent, int InvoiceIssues, decimal Spend);
public record PriceSpike(int IngredientId, string Ingredient, string Unit, string Supplier, decimal OldPrice, decimal NewPrice, double ChangePercent, DateTimeOffset At,
    IReadOnlyList<string> Dishes);
public record ProcurementView(string Currency, int Days, IReadOnlyList<PoMatch> Orders, IReadOnlyList<VendorSla> Vendors, IReadOnlyList<PriceSpike> Spikes,
    int ToCheck, int Late);

/// <summary>
/// Buying for an outlet beyond the order itself: three-way matching (purchase order vs goods received vs the vendor's invoice),
/// each vendor's delivery record (on time, filled in full) and supplier prices that jumped.
/// </summary>
public static class Procurement
{
    /// <summary>A rise of this much or more in the last 30 days is a spike.</summary>
    public const double SpikePercent = 10;
    /// <summary>Invoice price may differ from the order price by this much (rounding, small changes) before it's flagged.</summary>
    public const decimal PriceTolerance = 0.02m;

    public static string Status(PurchaseOrder p, DateTimeOffset expected, DateTimeOffset now, List<string> issues)
    {
        if (p.Status == PurchaseOrderStatus.Ordered)
            return now > expected.AddHours(12) ? "Late" : "On the way";
        var received = p.ReceivedQuantity ?? p.Quantity;
        if (received < p.Quantity) issues.Add($"Short delivery: {received:0.##} of {p.Quantity:0.##} came in.");
        if (p.ReceivedAt is { } r && r > expected.AddHours(12)) issues.Add($"Arrived {Math.Ceiling((r - expected).TotalDays):0} day(s) late.");
        if (p.SupplierId is null) return issues.Count > 0 ? "Check" : "Matched";
        if (p.InvoiceNumber is null) return "Waiting for invoice";
        if (p.InvoiceQuantity is decimal iq && iq != received) issues.Add($"Invoice is for {iq:0.##} but {received:0.##} came in.");
        if (p.InvoiceUnitPrice is decimal ip && p.UnitPrice is decimal op && op > 0 && Math.Abs(ip - op) / op > PriceTolerance)
            issues.Add($"Invoice price {ip:0.##} vs ordered at {op:0.##}.");
        return issues.Any(i => i.StartsWith("Invoice")) ? "Check" : "Matched";
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/outlets/{outletId:int}").WithTags("Procurement").ForOutlet(Roles.Manager);

        // The vendor's invoice for a delivery, entered from the paper or PDF they send.
        g.MapPost("/purchase-orders/{id:int}/invoice", async (int outletId, int id, VendorInvoice req, AppDb db, TimeProvider clock) =>
        {
            var po = await db.PurchaseOrders.SingleOrDefaultAsync(p => p.Id == id && p.OutletId == outletId);
            if (po is null) return Results.NotFound();
            if (po.Status == PurchaseOrderStatus.Draft) return Results.Conflict("Approve the draft order first.");
            if (po.SupplierId is null) return Results.Conflict("The central kitchen doesn't send invoices for transfers.");
            if (string.IsNullOrWhiteSpace(req.Number) || req.Number.Trim().Length > 40 || req.Quantity <= 0 || req.UnitPrice <= 0 || req.UnitPrice > 1_000_000)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["invoice"] = ["Enter the invoice number, quantity and unit price."] });
            (po.InvoiceNumber, po.InvoiceQuantity, po.InvoiceUnitPrice, po.InvoicedAt) = (req.Number.Trim(), req.Quantity, req.UnitPrice, clock.GetUtcNow());
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        g.MapGet("/procurement", async (int outletId, int? days, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var span = Math.Clamp(days ?? 60, 7, 365);
            var now = clock.GetUtcNow();
            var since = now.AddDays(-span);
            var pos = await db.PurchaseOrders.Include(p => p.Ingredient).Include(p => p.Supplier)
                .Where(p => p.OutletId == outletId && p.Status != PurchaseOrderStatus.Draft && p.OrderedAt >= since)
                .OrderByDescending(p => p.OrderedAt).ToListAsync();

            var rows = pos.Select(p =>
            {
                var expected = p.ExpectedAt ?? p.OrderedAt.AddDays(p.Supplier?.LeadDays ?? 1);
                var issues = new List<string>();
                var status = Status(p, expected, now, issues);
                return new PoMatch(p.Id, p.Ingredient?.Name ?? "", p.Ingredient?.Unit ?? "", p.Supplier?.Name ?? "Central kitchen", p.OrderedAt, expected, p.ReceivedAt,
                    p.Quantity, p.Status == PurchaseOrderStatus.Received ? p.ReceivedQuantity ?? p.Quantity : null, p.InvoiceQuantity, p.UnitPrice, p.InvoiceUnitPrice,
                    p.UnitPrice is decimal u ? Math.Round(u * p.Quantity, 2) : null,
                    p.InvoiceUnitPrice is decimal ip && p.InvoiceQuantity is decimal iq ? Math.Round(ip * iq, 2) : null, p.InvoiceNumber, p.ReceiveNote, status, issues);
            }).ToList();

            var vendors = pos.GroupBy(p => p.SupplierId).Select(v =>
            {
                var first = v.First();
                var done = v.Where(p => p.Status == PurchaseOrderStatus.Received).ToList();
                var lateness = done.Select(p => (p.ReceivedAt!.Value - (p.ExpectedAt ?? p.OrderedAt.AddDays(first.Supplier?.LeadDays ?? 1))).TotalDays).ToList();
                var onTime = lateness.Count(d => d <= 0.5);
                var ordered = done.Sum(p => p.Quantity);
                return new VendorSla(v.Key, first.Supplier?.Name ?? "Central kitchen", first.Supplier?.LeadDays ?? 1, v.Count(), done.Count, onTime,
                    done.Count == 0 ? null : Math.Round(100.0 * onTime / done.Count, 1),
                    lateness.Count(d => d > 0.5) == 0 ? (done.Count == 0 ? null : 0) : Math.Round(lateness.Where(d => d > 0.5).Average(), 1),
                    ordered == 0 ? null : Math.Round((double)(done.Sum(p => p.ReceivedQuantity ?? p.Quantity) / ordered) * 100, 1),
                    rows.Count(r => v.Any(p => p.Id == r.Id) && r.Status == "Check"),
                    Math.Round(v.Sum(p => (p.InvoiceUnitPrice ?? p.UnitPrice ?? 0) * (p.InvoiceQuantity ?? p.ReceivedQuantity ?? p.Quantity)), 2));
            }).OrderBy(v => v.OnTimePercent ?? 101).ToList();

            return Results.Ok(new ProcurementView(Countries.Get(o.CountryCode).Currency, span, rows, vendors, await SpikesAsync(db, o.CountryCode, now),
                rows.Count(r => r.Status == "Check"), rows.Count(r => r.Status == "Late")));
        });
    }

    /// <summary>Supplier price rises of <see cref="SpikePercent"/> or more in the last 30 days, with the dishes they hit.</summary>
    public static async Task<List<PriceSpike>> SpikesAsync(AppDb db, string country, DateTimeOffset now)
    {
        var since = now.AddDays(-30);
        var changes = await db.PriceChanges.Where(c => c.ChangedAt >= since && c.OldPrice > 0
                && db.Suppliers.Any(s => s.Id == c.SupplierId && s.CountryCode == country))
            .OrderByDescending(c => c.ChangedAt).ToListAsync();
        var spikes = changes.Where(c => (double)((c.NewPrice - c.OldPrice) / c.OldPrice) * 100 >= SpikePercent)
            .GroupBy(c => (c.SupplierId, c.IngredientId)).Select(x => x.First()).ToList();
        if (spikes.Count == 0) return [];
        var ingIds = spikes.Select(s => s.IngredientId).Distinct().ToList();
        var ings = await db.Ingredients.Where(i => ingIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id);
        var supIds = spikes.Select(s => s.SupplierId).Distinct().ToList();
        var sups = await db.Suppliers.Where(s => supIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Name);
        // Dishes that use it directly, or through an in-house sub-recipe.
        var preps = await db.PrepRecipes.Include(p => p.Lines).ToListAsync();
        var uses = await db.RecipeLines.Where(r => db.MenuItems.Any(m => m.Id == r.MenuItemId && m.Active))
            .Select(r => new { r.IngredientId, Dish = db.MenuItems.Where(m => m.Id == r.MenuItemId).Select(m => m.Name).First() }).ToListAsync();
        List<string> DishesFor(int ing)
        {
            var via = preps.Where(p => p.Lines.Any(l => l.IngredientId == ing)).Select(p => p.IngredientId).Append(ing).ToHashSet();
            return uses.Where(u => via.Contains(u.IngredientId)).Select(u => u.Dish).Distinct().OrderBy(d => d).ToList();
        }
        return spikes.Select(s => new PriceSpike(s.IngredientId, ings[s.IngredientId].Name, ings[s.IngredientId].Unit, sups.GetValueOrDefault(s.SupplierId) ?? "?",
            s.OldPrice, s.NewPrice, Math.Round((double)((s.NewPrice - s.OldPrice) / s.OldPrice) * 100, 1), s.ChangedAt, DishesFor(s.IngredientId)))
            .OrderByDescending(s => s.ChangePercent).ToList();
    }
}
