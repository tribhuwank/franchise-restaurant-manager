using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.MenuSupply;

/// <param name="Counted">A manager has counted it before, so "first count" no longer explains a change.</param>
public record StockDto(int IngredientId, string Name, string Unit, decimal Quantity, decimal ParLevel, bool Low, decimal OnOrder, decimal ReorderAt = 0, decimal Drafted = 0, bool Counted = false);
/// <summary>SupplierId null orders from the central kitchen.</summary>
public record CreatePurchaseOrder(int IngredientId, decimal? Quantity, int? SupplierId = null);
public record PurchaseOrderDto(int Id, int IngredientId, string Ingredient, decimal Quantity, string Status, DateTimeOffset OrderedAt, DateTimeOffset? ReceivedAt,
    int? SupplierId, string Supplier, decimal? UnitPrice, decimal? Cost, decimal? ReceivedQuantity = null, string? InvoiceNumber = null);
/// <summary>Goods received: what actually came in (defaults to what was ordered) and any remark.</summary>
public record ReceivePo(decimal? Quantity, string? Note);

public static class Inventory
{
    static PurchaseOrderDto ToDto(PurchaseOrder p) =>
        new(p.Id, p.IngredientId, p.Ingredient?.Name ?? "", p.Quantity, p.Status.ToString(), p.OrderedAt, p.ReceivedAt,
            p.SupplierId, p.Supplier?.Name ?? "Central kitchen", p.UnitPrice, p.UnitPrice is decimal u ? Math.Round(u * p.Quantity, 2) : null, p.ReceivedQuantity, p.InvoiceNumber);

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/outlets/{outletId:int}").WithTags("Inventory").ForOutlet(Roles.Manager, Roles.Cook);

        g.MapGet("/stock", async (int outletId, AppDb db) =>
        {
            var onOrder = await db.PurchaseOrders.Where(p => p.OutletId == outletId && p.Status == PurchaseOrderStatus.Ordered)
                .GroupBy(p => p.IngredientId).Select(x => new { x.Key, Qty = x.Sum(p => p.Quantity) }).ToDictionaryAsync(x => x.Key, x => x.Qty);
            var drafted = await db.PurchaseOrders.Where(p => p.OutletId == outletId && p.Status == PurchaseOrderStatus.Draft)
                .GroupBy(p => p.IngredientId).Select(x => new { x.Key, Qty = x.Sum(p => p.Quantity) }).ToDictionaryAsync(x => x.Key, x => x.Qty);
            var counted = (await db.StockCounts.Where(x => x.OutletId == outletId && x.UndoneAt == null).Select(x => x.IngredientId).Distinct().ToListAsync()).ToHashSet();
            return (await db.StockLevels.Include(s => s.Ingredient).Where(s => s.OutletId == outletId).OrderBy(s => s.Ingredient!.Name).ToListAsync())
                .Select(s => new StockDto(s.IngredientId, s.Ingredient!.Name, s.Ingredient.Unit, s.Quantity, s.ParLevel, s.IsLow, onOrder.GetValueOrDefault(s.IngredientId),
                    s.ReorderPoint, drafted.GetValueOrDefault(s.IngredientId), counted.Contains(s.IngredientId)));
        });

        g.MapGet("/purchase-orders", async (int outletId, AppDb db) =>
            (await db.PurchaseOrders.Include(p => p.Ingredient).Include(p => p.Supplier).Where(p => p.OutletId == outletId)
                .OrderByDescending(p => p.OrderedAt).Take(100).ToListAsync()).Select(ToDto)).ForOutlet(Roles.Manager);

        // Orders from the central kitchen. With no quantity given, tops the item up to its par level.
        g.MapPost("/purchase-orders", async (int outletId, CreatePurchaseOrder req, AppDb db, TimeProvider clock) =>
        {
            var stock = await db.StockLevels.Include(s => s.Ingredient).SingleOrDefaultAsync(s => s.OutletId == outletId && s.IngredientId == req.IngredientId);
            if (stock is null) return Results.NotFound();
            var qty = req.Quantity ?? Math.Ceiling(stock.ParLevel - stock.Quantity);
            if (qty <= 0) return Results.BadRequest("Stock is already at or above par.");
            Supplier? supplier = null;
            decimal? price = null;
            if (req.SupplierId is int sid)
            {
                var outlet = await db.Outlets.FindAsync(outletId);
                supplier = await db.Suppliers.Include(s => s.Prices).SingleOrDefaultAsync(s => s.Id == sid && s.Active && s.CountryCode == outlet!.CountryCode);
                price = supplier?.Prices.SingleOrDefault(p => p.IngredientId == req.IngredientId)?.UnitPrice;
                if (supplier is null || price is null) return Results.BadRequest("That supplier doesn't sell this here.");
            }
            var po = new PurchaseOrder { OutletId = outletId, IngredientId = req.IngredientId, Ingredient = stock.Ingredient, Quantity = qty,
                Status = PurchaseOrderStatus.Ordered, OrderedAt = clock.GetUtcNow(), Supplier = supplier, UnitPrice = price,
                ExpectedAt = clock.GetUtcNow().AddDays(supplier?.LeadDays ?? 1) };
            db.PurchaseOrders.Add(po);
            await db.SaveChangesAsync();
            return Results.Created($"/api/outlets/{outletId}/purchase-orders/{po.Id}", ToDto(po));
        }).ForOutlet(Roles.Manager);

        g.MapPost("/purchase-orders/{id:int}/receive", async (int outletId, int id, ReceivePo? req, AppDb db, TimeProvider clock) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            await StockCounts.LockAsync(db, outletId);
            var po = await db.PurchaseOrders.Include(p => p.Ingredient).Include(p => p.Supplier).SingleOrDefaultAsync(p => p.Id == id && p.OutletId == outletId);
            if (po is null) return Results.NotFound();
            if (po.Status == PurchaseOrderStatus.Received) return Results.Conflict("Already received.");
            if (po.Status == PurchaseOrderStatus.Draft) return Results.Conflict("Approve the draft order first.");
            // With a central kitchen in the country, its orders come in through the kitchen's delivery (batch, use-by and cost).
            if (po.SupplierId is null && await db.Kitchens.AnyAsync(k => k.Active && db.Outlets.Any(o => o.Id == outletId && o.CountryCode == k.CountryCode)))
                return Results.Conflict("This comes from the central kitchen. Receive it from the kitchen's delivery.");
            var got = req?.Quantity ?? po.Quantity;
            if (got < 0 || got > po.Quantity * 10) return Results.ValidationProblem(new Dictionary<string, string[]> { ["quantity"] = ["Enter what came in."] });
            var stock = await db.StockLevels.FindAsync(outletId, po.IngredientId);
            stock!.Quantity += got;
            po.Status = PurchaseOrderStatus.Received;
            po.ReceivedAt = clock.GetUtcNow();
            po.ReceivedQuantity = got;
            po.ReceiveNote = string.IsNullOrWhiteSpace(req?.Note) ? null : req.Note.Trim()[..Math.Min(req.Note.Trim().Length, 200)];
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Results.Ok(ToDto(po));
        }).ForOutlet(Roles.Manager);
    }
}
