using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Franchise.Api.Hosting;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.MenuSupply;

public record IngredientCost(int Id, string Name, string Unit, decimal? UnitCost, string? Supplier);
/// <param name="SubRecipe">Made in house from a sub-recipe (sauce, dough): its cost comes from that recipe's own ingredients.</param>
public record CostLine(int IngredientId, string Ingredient, string Unit, decimal Quantity, decimal? UnitCost, decimal? Cost, bool SubRecipe = false);
public record DishCost(int Id, string Name, string Category, bool Active, decimal? Price, decimal? NetPrice, decimal Cost, decimal? Share, decimal? Margin,
    IReadOnlyList<string> Unpriced, IReadOnlyList<CostLine> Lines);
public record CostingDto(string Country, string Currency, string TaxNote, decimal Target, IReadOnlyList<DishCost> Dishes, IReadOnlyList<IngredientCost> Ingredients,
    decimal? AverageShare);
public record RecipeInput(int IngredientId, decimal Quantity);
public record SaveRecipe(List<RecipeInput> Lines);
public record NewIngredient(string Name, string Unit);

public record DraftLine(int Id, int IngredientId, string Ingredient, string Unit, decimal Quantity, decimal Stock, decimal ReorderAt, decimal ParLevel,
    decimal? UnitPrice, decimal? Cost);
public record DraftGroup(int? SupplierId, string Supplier, string? Phone, int LeadDays, decimal Total, IReadOnlyList<DraftLine> Lines, string Message);
public record ReorderDto(bool AutoReorder, string Currency, IReadOnlyList<DraftGroup> Groups, int Drafts);
public record SetAutoReorder(bool AutoReorder);
public record EditDraft(decimal Quantity, int? SupplierId);
public record ApproveDrafts(List<int> Ids);
public record SetStockLevels(decimal ParLevel, decimal? ReorderAt);

/// <summary>
/// Recipe costing (what each dish costs to make, from its recipe and the cheapest supplier prices) and
/// automatic reordering (draft purchase orders when stock falls to its reorder point, approved by a manager).
/// </summary>
public static class Costing
{
    /// <summary>Food cost as a share of the price before tax that head office aims for. Dishes above it are flagged.</summary>
    public const decimal DefaultTarget = 0.30m;

    static decimal R2(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    /// <summary>The cheapest active supplier's price per ingredient in a country.</summary>
    public static async Task<Dictionary<int, (decimal Price, Supplier Supplier)>> CheapestAsync(AppDb db, string country)
    {
        var rows = await db.SupplierPrices.Join(db.Suppliers.Where(s => s.Active && s.CountryCode == country), p => p.SupplierId, s => s.Id, (p, s) => new { p, s })
            .ToListAsync();
        return rows.GroupBy(x => x.p.IngredientId)
            .ToDictionary(g => g.Key, g => g.OrderBy(x => x.p.UnitPrice).ThenBy(x => x.s.LeadDays).Select(x => (x.p.UnitPrice, x.s)).First());
    }

    /// <summary>
    /// What a unit of each in-house item (sauce, dough, stock) costs, from its sub-recipe at the cheapest supplier prices.
    /// Only items whose every ingredient has a price get a cost.
    /// </summary>
    public static async Task<Dictionary<int, decimal>> SubRecipeCostsAsync(AppDb db, Dictionary<int, (decimal Price, Supplier Supplier)> prices)
    {
        var preps = await db.PrepRecipes.Include(p => p.Lines).Where(p => p.BatchYield > 0).ToListAsync();
        var result = new Dictionary<int, decimal>();
        foreach (var p in preps)
            if (p.Lines.Count > 0 && p.Lines.All(l => prices.ContainsKey(l.IngredientId)))
                result[p.IngredientId] = Math.Round(p.Lines.Sum(l => prices[l.IngredientId].Price * l.Quantity) / p.BatchYield, 4);
        return result;
    }

    /// <summary>Each ingredient's cost per unit: the cheapest supplier price, or for in-house items their sub-recipe cost.</summary>
    public static async Task<Dictionary<int, (decimal Cost, bool SubRecipe)>> UnitCostsAsync(AppDb db, string country)
    {
        var prices = await CheapestAsync(db, country);
        var result = prices.ToDictionary(p => p.Key, p => (p.Value.Price, false));
        foreach (var (id, cost) in await SubRecipeCostsAsync(db, prices)) result.TryAdd(id, (cost, true));
        return result;
    }

    public static async Task<CostingDto> BuildAsync(AppDb db, string country, decimal target)
    {
        var c = Countries.Get(country);
        var prices = await CheapestAsync(db, country);
        var sub = await SubRecipeCostsAsync(db, prices);
        var items = await db.MenuItems.Include(m => m.Prices).Include(m => m.Recipe).ThenInclude(r => r.Ingredient)
            .OrderBy(m => m.Category).ThenBy(m => m.Name).ToListAsync();
        var dishes = items.Select(m =>
        {
            var price = m.Prices.FirstOrDefault(p => p.CountryCode == country)?.Price;
            // Nepal menu prices include VAT; India adds GST on top. Food cost is judged against the price before tax.
            decimal? net = price is null ? null : c.TaxMode == TaxMode.Inclusive ? R2(price.Value / (1 + c.TaxRate)) : price;
            var lines = m.Recipe.OrderBy(r => r.Ingredient!.Name).Select(r =>
            {
                var made = !prices.ContainsKey(r.IngredientId) && sub.ContainsKey(r.IngredientId);
                decimal? unit = prices.TryGetValue(r.IngredientId, out var p) ? p.Price : made ? sub[r.IngredientId] : null;
                return new CostLine(r.IngredientId, r.Ingredient!.Name, r.Ingredient.Unit, r.Quantity, unit, unit is decimal u ? R2(u * r.Quantity) : null, made);
            }).ToList();
            var cost = lines.Sum(l => l.Cost ?? 0);
            // A share from a partly priced recipe would look better than it is, so it is left out until every ingredient has a price.
            var complete = lines.Count > 0 && lines.All(l => l.UnitCost is not null);
            decimal? share = net is > 0 && complete ? Math.Round(cost / net.Value, 4) : null;
            return new DishCost(m.Id, m.Name, m.Category, m.Active, price, net, cost, share, net is null || !complete ? null : net - cost,
                lines.Where(l => l.UnitCost is null).Select(l => l.Ingredient).ToList(), lines);
        }).ToList();
        var ingredients = (await db.Ingredients.OrderBy(i => i.Name).ToListAsync())
            .Select(i => new IngredientCost(i.Id, i.Name, i.Unit, prices.TryGetValue(i.Id, out var p) ? p.Price : null, prices.TryGetValue(i.Id, out var q) ? q.Supplier.Name : null))
            .ToList();
        var priced = dishes.Where(d => d.Share is not null && d.Active).ToList();
        return new CostingDto(country, c.Currency, c.TaxMode == TaxMode.Inclusive ? $"Prices include {c.TaxRate * 100:0}% {c.TaxName}; cost is compared with the price before it."
            : $"{c.TaxName} is added on top of these prices.", target, dishes, ingredients,
            priced.Count == 0 ? null : Math.Round(priced.Average(d => d.Share!.Value), 4));
    }

    /// <summary>
    /// Makes draft orders for stock at or below its reorder point that isn't already on order or in a draft.
    /// Each tops the item up to par from the cheapest supplier that sells it, or from the central kitchen when none does.
    /// </summary>
    public static async Task<List<PurchaseOrder>> SuggestAsync(AppDb db, Outlet outlet, DateTimeOffset now)
    {
        var levels = await db.StockLevels.Include(s => s.Ingredient).Where(s => s.OutletId == outlet.Id && s.ParLevel > 0).ToListAsync();
        var open = await db.PurchaseOrders.Where(p => p.OutletId == outlet.Id && (p.Status == PurchaseOrderStatus.Ordered || p.Status == PurchaseOrderStatus.Draft))
            .Select(p => p.IngredientId).Distinct().ToListAsync();
        var prices = await CheapestAsync(db, outlet.CountryCode);
        var made = new List<PurchaseOrder>();
        foreach (var s in levels.Where(s => s.IsLow && !open.Contains(s.IngredientId)))
        {
            var qty = Math.Ceiling(s.ParLevel - s.Quantity);
            if (qty <= 0) continue;
            var has = prices.TryGetValue(s.IngredientId, out var best);
            var po = new PurchaseOrder { OutletId = outlet.Id, IngredientId = s.IngredientId, Ingredient = s.Ingredient, Quantity = qty,
                Status = PurchaseOrderStatus.Draft, OrderedAt = now, SupplierId = has ? best.Supplier.Id : null, UnitPrice = has ? best.Price : null };
            db.PurchaseOrders.Add(po);
            made.Add(po);
        }
        if (made.Count > 0) await db.SaveChangesAsync();
        return made;
    }

    /// <summary>Tells the outlet's managers on their phones that draft orders are waiting.</summary>
    public static async Task NotifyAsync(AppDb db, IPushSender push, Outlet outlet, int count, TimeProvider clock, CancellationToken ct)
    {
        var ids = await db.Users.Where(u => u.OutletId == outlet.Id && u.Active && u.Role == Roles.Manager).Select(u => u.Id).ToListAsync(ct);
        var devices = await db.PushDevices.Where(d => ids.Contains(d.UserId)).ToListAsync(ct);
        if (devices.Count == 0) return;
        var title = "Stock running low";
        var body = count == 1 ? "1 item needs ordering. A draft order is ready to approve." : $"{count} items need ordering. Draft orders are ready to approve.";
        var results = await push.SendAsync(devices.Select(d => d.Token).ToList(), title, body, "/stock", ct);
        for (var i = 0; i < devices.Count && i < results.Count; i++)
        {
            db.AlertLogs.Add(new AlertLog { OutletId = outlet.Id, At = clock.GetUtcNow(), Channel = "push", To = "Managers' phones", Text = $"{title}. {body}",
                Sent = results[i].Sent, Error = results[i].Error is { Length: > 300 } e ? e[..300] : results[i].Error });
            if (results[i].Gone) db.PushDevices.Remove(devices[i]);
        }
        await db.SaveChangesAsync(ct);
    }

    static async Task<ReorderDto> DraftsAsync(AppDb db, Outlet o)
    {
        var drafts = await db.PurchaseOrders.Include(p => p.Ingredient).Include(p => p.Supplier)
            .Where(p => p.OutletId == o.Id && p.Status == PurchaseOrderStatus.Draft).ToListAsync();
        var levels = await db.StockLevels.Where(s => s.OutletId == o.Id).ToDictionaryAsync(s => s.IngredientId);
        var cur = Countries.Get(o.CountryCode).Currency;
        var groups = drafts.GroupBy(p => p.SupplierId).Select(g =>
        {
            var sup = g.First().Supplier;
            var lines = g.OrderBy(p => p.Ingredient!.Name).Select(p =>
            {
                var s = levels.GetValueOrDefault(p.IngredientId);
                return new DraftLine(p.Id, p.IngredientId, p.Ingredient!.Name, p.Ingredient.Unit, p.Quantity, s?.Quantity ?? 0, s?.ReorderPoint ?? 0, s?.ParLevel ?? 0,
                    p.UnitPrice, p.UnitPrice is decimal u ? R2(u * p.Quantity) : null);
            }).ToList();
            var msg = $"Order from {o.Name} ({o.City}), {Brand.Name}:\n" + string.Join("\n", lines.Select(l => $"- {l.Quantity:0.###} {l.Unit} {l.Ingredient}"))
                + (o.Phone is null ? "" : $"\nPlease call {o.Phone} to confirm.");
            return new DraftGroup(sup?.Id, sup?.Name ?? "Central kitchen", sup?.Phone, sup?.LeadDays ?? 1, lines.Sum(l => l.Cost ?? 0), lines, msg);
        }).OrderBy(g => g.Supplier).ToList();
        return new ReorderDto(o.AutoReorder, cur, groups, drafts.Count);
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        // ---- Head office: recipes and dish costs ----
        var hq = app.MapGroup("/api").WithTags("Costing").RequireAuthorization(Access.HeadOfficePolicy);

        hq.MapGet("/costing", async (string? country, decimal? target, AppDb db) =>
        {
            var cc = (country ?? "IN").ToUpperInvariant();
            if (!Countries.All.ContainsKey(cc)) return Results.BadRequest($"Unsupported country '{country}'.");
            if (target is <= 0 or >= 1) return Results.BadRequest("Target must be between 0 and 1.");
            return Results.Ok(await BuildAsync(db, cc, target ?? DefaultTarget));
        });

        // The outlet's view of the same recipes and costs, in its own country's prices. Read-only: head office owns the menu.
        app.MapGet("/api/outlets/{outletId:int}/recipes", async (int outletId, AppDb db) =>
            await db.Outlets.FindAsync(outletId) is { } o ? Results.Ok(await BuildAsync(db, o.CountryCode, DefaultTarget)) : Results.NotFound())
            .WithTags("Costing").ForOutlet(Roles.Manager);

        hq.MapPut("/menu/{id:int}/recipe", async (int id, SaveRecipe req, AppDb db) =>
        {
            var item = await db.MenuItems.Include(m => m.Recipe).FirstOrDefaultAsync(m => m.Id == id);
            if (item is null) return Results.NotFound();
            var lines = req.Lines ?? [];
            if (lines.Count > 30) return Results.BadRequest("At most 30 ingredients.");
            if (lines.Any(l => l.Quantity is <= 0 or > 100)) return Results.BadRequest("Each amount must be above 0 and at most 100 units.");
            if (lines.Select(l => l.IngredientId).Distinct().Count() != lines.Count) return Results.BadRequest("Each ingredient once only.");
            var ids = lines.Select(l => l.IngredientId).ToList();
            if (await db.Ingredients.CountAsync(i => ids.Contains(i.Id)) != ids.Count) return Results.BadRequest("Unknown ingredient.");
            db.RemoveRange(item.Recipe);
            item.Recipe = lines.Select(l => new RecipeLine { MenuItemId = id, IngredientId = l.IngredientId, Quantity = Math.Round(l.Quantity, 3) }).ToList();
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        hq.MapPost("/ingredients", async (NewIngredient req, AppDb db) =>
        {
            var name = (req.Name ?? "").Trim();
            var unit = (req.Unit ?? "").Trim();
            if (name.Length is < 2 or > 60 || unit.Length is < 1 or > 10) return Results.BadRequest("Give a name and a short unit such as kg, L or pcs.");
            if (await db.Ingredients.AnyAsync(i => i.Name.ToLower() == name.ToLower())) return Results.Conflict("That ingredient already exists.");
            var ing = new Ingredient { Name = name, Unit = unit };
            db.Ingredients.Add(ing);
            await db.SaveChangesAsync();
            // Every outlet tracks it from zero; managers set a par level to start reordering it.
            foreach (var oid in await db.Outlets.Select(o => o.Id).ToListAsync())
                db.StockLevels.Add(new StockLevel { OutletId = oid, IngredientId = ing.Id, Quantity = 0, ParLevel = 0 });
            await db.SaveChangesAsync();
            return Results.Created($"/api/ingredients/{ing.Id}", new IngredientDto(ing.Id, ing.Name, ing.Unit));
        });

        // ---- Outlet managers: reorder points and draft orders ----
        var m = app.MapGroup("/api/outlets/{outletId:int}").WithTags("Inventory").ForOutlet(Roles.Manager);

        m.MapPut("/stock/{ingredientId:int}", async (int outletId, int ingredientId, SetStockLevels req, AppDb db) =>
        {
            var s = await db.StockLevels.FindAsync(outletId, ingredientId);
            if (s is null) return Results.NotFound();
            if (req.ParLevel is < 0 or > 100000) return Results.BadRequest("Par level must be 0 or more.");
            if (req.ReorderAt is < 0 || req.ReorderAt >= req.ParLevel && req.ParLevel > 0) return Results.BadRequest("Reorder point must be below par.");
            s.ParLevel = req.ParLevel;
            s.ReorderAt = req.ReorderAt;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        m.MapGet("/reorder", async (int outletId, AppDb db) =>
            await db.Outlets.FindAsync(outletId) is { } o ? Results.Ok(await DraftsAsync(db, o)) : Results.NotFound());

        m.MapPut("/reorder", async (int outletId, SetAutoReorder req, AppDb db) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            o.AutoReorder = req.AutoReorder;
            await db.SaveChangesAsync();
            return Results.Ok(await DraftsAsync(db, o));
        });

        m.MapPost("/reorder/suggest", async (int outletId, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            await SuggestAsync(db, o, clock.GetUtcNow());
            return Results.Ok(await DraftsAsync(db, o));
        });

        m.MapPut("/purchase-orders/{id:int}", async (int outletId, int id, EditDraft req, AppDb db) =>
        {
            var po = await db.PurchaseOrders.FirstOrDefaultAsync(p => p.Id == id && p.OutletId == outletId);
            var o = await db.Outlets.FindAsync(outletId);
            if (po is null || o is null) return Results.NotFound();
            if (po.Status != PurchaseOrderStatus.Draft) return Results.Conflict("Only draft orders can be changed.");
            if (req.Quantity is <= 0 or > 100000) return Results.BadRequest("Quantity must be above zero.");
            decimal? price = null;
            if (req.SupplierId is int sid)
            {
                price = await db.SupplierPrices.Where(p => p.SupplierId == sid && p.IngredientId == po.IngredientId
                    && db.Suppliers.Any(s => s.Id == sid && s.Active && s.CountryCode == o.CountryCode)).Select(p => (decimal?)p.UnitPrice).FirstOrDefaultAsync();
                if (price is null) return Results.BadRequest("That supplier doesn't sell this here.");
            }
            po.Quantity = Math.Round(req.Quantity, 3);
            po.SupplierId = req.SupplierId;
            po.UnitPrice = price;
            await db.SaveChangesAsync();
            return Results.Ok(await DraftsAsync(db, o));
        });

        m.MapPost("/purchase-orders/approve", async (int outletId, ApproveDrafts req, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var ids = req.Ids ?? [];
            var drafts = await db.PurchaseOrders.Where(p => p.OutletId == outletId && ids.Contains(p.Id) && p.Status == PurchaseOrderStatus.Draft).ToListAsync();
            if (drafts.Count == 0) return Results.BadRequest("No draft orders to approve.");
            foreach (var p in drafts) { p.Status = PurchaseOrderStatus.Ordered; p.OrderedAt = clock.GetUtcNow(); }
            await db.SaveChangesAsync();
            return Results.Ok(await DraftsAsync(db, o));
        });

        m.MapDelete("/purchase-orders/{id:int}", async (int outletId, int id, AppDb db) =>
        {
            var po = await db.PurchaseOrders.FirstOrDefaultAsync(p => p.Id == id && p.OutletId == outletId);
            if (po is null) return Results.NotFound();
            if (po.Status != PurchaseOrderStatus.Draft) return Results.Conflict("Only draft orders can be discarded.");
            db.PurchaseOrders.Remove(po);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
    }
}

/// <summary>Checks every outlet's stock now and then and drafts orders for what is running low.</summary>
public class ReorderSweeper(IServiceScopeFactory scopes, Hosting.Restaurants restaurants, IConfiguration cfg, TimeProvider clock, ILogger<ReorderSweeper> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var minutes = cfg.GetValue("Inventory:ReorderMinutes", 30);
        if (minutes <= 0) return;
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(minutes));
        do
        {
            try
            {
                await restaurants.ForEachAsync("Reorder check", async () =>
                {
                    if (!Parts.Has(Part.Stock)) return;
                    using var scope = scopes.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<AppDb>();
                    var push = scope.ServiceProvider.GetRequiredService<IPushSender>();
                    foreach (var o in await db.Outlets.Where(o => o.AutoReorder).ToListAsync(ct))
                    {
                        var made = await Costing.SuggestAsync(db, o, clock.GetUtcNow());
                        if (made.Count > 0) await Costing.NotifyAsync(db, push, o, made.Count, clock, ct);
                    }
                }, ct);
            }
            catch (Exception e) when (e is not OperationCanceledException) { log.LogWarning(e, "Reorder check failed"); }
        } while (await timer.WaitForNextTickAsync(ct));
    }
}
