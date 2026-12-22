using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.MenuSupply;

public record SaveRtc(string Name, string NetQuantity, string? Description, string IngredientsText, string? Allergens, bool Veg, string? Storage, string? CookingSteps,
    int? CookMinutes, int? Serves, decimal? PriceNP, decimal? PriceIN, bool Active = true);
public record RtcBatch(int Id, string Code, string Kitchen, decimal Remaining, DateOnly MadeOn, DateOnly UseBy, int DaysLeft);
public record RtcDto(int Id, string Sku, string Barcode, int IngredientId, int MenuItemId, string Name, string NetQuantity, string? Description, string IngredientsText,
    string? Allergens, bool Veg, string? Storage, string? CookingSteps, int? CookMinutes, int? Serves, decimal? PriceNP, decimal? PriceIN, bool Active,
    bool HasKitchenRecipe, int? ShelfLifeDays, decimal OutletStock, decimal KitchenStock, int SoldLast30Days, IReadOnlyList<RtcBatch> Batches);
public record RtcPublic(string Sku, string Name, string NetQuantity, string? Description, string IngredientsText, string? Allergens, bool Veg, string? Storage,
    string? CookingSteps, int? CookMinutes, int? Serves);

/// <summary>
/// Ready to Cook: packaged Nepali Grains products sold at the till and on the website, made in batches by the central kitchen.
/// Each product is an ingredient (unit "pack") so outlets stock and order it like anything else, a menu item (category "Ready to Cook")
/// whose recipe is one pack so a sale takes one off the shelf, and a label with barcode, batch code and use-by date.
/// </summary>
public static class ReadyToCook
{
    public const string Category = "Ready to Cook";
    public const string Unit = "pack";

    static IResult Problem(string message) => Results.ValidationProblem(new Dictionary<string, string[]> { ["product"] = [message] });
    static string? Clean(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim()[..Math.Min(max, s.Trim().Length)];

    /// <summary>
    /// An in-store EAN-13 barcode: prefix 200 (kept by GS1 for a shop's own use), the product number, and the check digit.
    /// To sell in other shops, buy a real GS1 company prefix and print that instead.
    /// </summary>
    public static string Barcode(int id)
    {
        var body = "200" + id.ToString("D9");
        var sum = body.Select((ch, i) => (ch - '0') * (i % 2 == 0 ? 1 : 3)).Sum();
        return body + ((10 - sum % 10) % 10);
    }

    static string? Validate(SaveRtc r) =>
        Clean(r.Name, 80) is null ? "Give the product a name."
        : Clean(r.NetQuantity, 30) is null ? "Give the net quantity, like 500 g."
        : Clean(r.IngredientsText, 1000) is null ? "List the ingredients: the law requires them on the label."
        : r.PriceNP is <= 0 || r.PriceIN is <= 0 ? "Prices must be above zero."
        : r.PriceNP is null && r.PriceIN is null ? "Set a price for Nepal, India or both."
        : r.CookMinutes is < 0 or > 600 || r.Serves is < 1 or > 100 ? "Check cooking time and servings."
        : null;

    static void Label(RtcProduct p, SaveRtc r)
    {
        p.NetQuantity = Clean(r.NetQuantity, 30)!; p.Description = Clean(r.Description, 300); p.IngredientsText = Clean(r.IngredientsText, 1000)!;
        p.Allergens = Clean(r.Allergens, 200); p.Veg = r.Veg; p.Storage = Clean(r.Storage, 200); p.CookingSteps = Clean(r.CookingSteps, 2000);
        p.CookMinutes = r.CookMinutes; p.Serves = r.Serves;
    }

    static void Prices(MenuItem m, SaveRtc r)
    {
        foreach (var (country, price) in new[] { ("NP", r.PriceNP), ("IN", r.PriceIN) })
        {
            var row = m.Prices.FirstOrDefault(x => x.CountryCode == country);
            if (price is decimal v) { if (row is null) m.Prices.Add(new MenuPrice { CountryCode = country, Price = v }); else row.Price = v; }
            else if (row is not null) m.Prices.Remove(row);
        }
    }

    static async Task<List<RtcDto>> ListAsync(AppDb db, TimeProvider clock)
    {
        var now = clock.GetUtcNow();
        var products = await db.RtcProducts.OrderBy(p => p.Sku).ToListAsync();
        var menuIds = products.Select(p => p.MenuItemId).ToList();
        var ingIds = products.Select(p => p.IngredientId).ToList();
        var items = await db.MenuItems.Include(m => m.Prices).Where(m => menuIds.Contains(m.Id)).ToDictionaryAsync(m => m.Id);
        var outletStock = await db.StockLevels.Where(s => ingIds.Contains(s.IngredientId)).GroupBy(s => s.IngredientId).Select(g => new { g.Key, Q = g.Sum(s => s.Quantity) }).ToDictionaryAsync(x => x.Key, x => x.Q);
        var recipes = await db.PrepRecipes.Where(r => ingIds.Contains(r.IngredientId)).ToDictionaryAsync(r => r.IngredientId, r => r.ShelfLifeDays);
        // Use-by dates are on each kitchen's own calendar (Nepal is ahead of UTC), as on the kitchen's pages.
        var kitchenList = await db.Kitchens.ToListAsync();
        var kitchens = kitchenList.ToDictionary(k => k.Id, k => k.Name);
        var todayAt = kitchenList.ToDictionary(k => k.Id, k => Loyalty.Today(Countries.Get(k.CountryCode), now));
        var utcToday = DateOnly.FromDateTime(now.UtcDateTime);
        DateOnly Today(int kitchenId) => todayAt.TryGetValue(kitchenId, out var d) ? d : utcToday;
        var batches = (await db.KitchenBatches.Where(b => ingIds.Contains(b.IngredientId) && b.Status == BatchStatus.Good && b.Remaining > 0).OrderBy(b => b.UseBy).ToListAsync())
            .ToLookup(b => b.IngredientId);
        var since = now.AddDays(-30);
        var sold = await db.OrderLines.Where(l => menuIds.Contains(l.MenuItemId) && db.Orders.Any(o => o.Id == l.OrderId && o.CreatedAt >= since
                && o.Status != OrderStatus.Cancelled && o.Status != OrderStatus.AwaitingPayment))
            .GroupBy(l => l.MenuItemId).Select(g => new { g.Key, Q = g.Sum(l => l.Quantity) }).ToDictionaryAsync(x => x.Key, x => x.Q);
        return products.Select(p =>
        {
            var m = items[p.MenuItemId];
            return new RtcDto(p.Id, p.Sku, Barcode(p.Id), p.IngredientId, p.MenuItemId, m.Name, p.NetQuantity, p.Description, p.IngredientsText, p.Allergens, p.Veg,
                p.Storage, p.CookingSteps, p.CookMinutes, p.Serves, m.Prices.FirstOrDefault(x => x.CountryCode == "NP")?.Price, m.Prices.FirstOrDefault(x => x.CountryCode == "IN")?.Price,
                m.Active, recipes.ContainsKey(p.IngredientId), recipes.TryGetValue(p.IngredientId, out var d) ? d : null, outletStock.GetValueOrDefault(p.IngredientId),
                batches[p.IngredientId].Where(b => b.UseBy >= Today(b.KitchenId)).Sum(b => b.Remaining), sold.GetValueOrDefault(p.MenuItemId),
                batches[p.IngredientId].Select(b => new RtcBatch(b.Id, b.Code, kitchens.GetValueOrDefault(b.KitchenId, "?"), b.Remaining,
                    DateOnly.FromDateTime(b.MadeAt.UtcDateTime), b.UseBy, b.UseBy.DayNumber - Today(b.KitchenId).DayNumber)).ToList());
        }).ToList();
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/ready-to-cook").WithTags("Ready to Cook").RequireAuthorization(Access.HeadOfficePolicy);

        g.MapGet("/", async (AppDb db, TimeProvider clock) => Results.Ok(await ListAsync(db, clock)));

        g.MapPost("/", async (SaveRtc req, AppDb db, TimeProvider clock) =>
        {
            if (Validate(req) is { } p) return Problem(p);
            var name = Clean(req.Name, 80)!;
            if (await db.MenuItems.AnyAsync(m => m.Name.ToLower() == name.ToLower()) || await db.Ingredients.AnyAsync(i => i.Name.ToLower() == name.ToLower()))
                return Problem("There is already a dish or ingredient with that name.");
            var now = clock.GetUtcNow();
            await using var tx = await db.Database.BeginTransactionAsync();
            var ing = new Ingredient { Name = name, Unit = Unit };
            db.Ingredients.Add(ing);
            await db.SaveChangesAsync();
            var item = new MenuItem { Name = name, Category = Category, Active = req.Active, Recipe = [new RecipeLine { IngredientId = ing.Id, Quantity = 1 }] };
            Prices(item, req);
            db.MenuItems.Add(item);
            await db.SaveChangesAsync();
            var product = new RtcProduct { Sku = "", IngredientId = ing.Id, MenuItemId = item.Id, NetQuantity = "", IngredientsText = "", CreatedAt = now };
            Label(product, req);
            db.RtcProducts.Add(product);
            await db.SaveChangesAsync();
            product.Sku = $"RTC-{product.Id:D3}";
            // Every outlet can stock it, starting empty with no par level: managers set one when they start selling it.
            var outlets = await db.Outlets.Select(o => o.Id).ToListAsync();
            db.StockLevels.AddRange(outlets.Select(o => new StockLevel { OutletId = o, IngredientId = ing.Id, Quantity = 0, ParLevel = 0 }));
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Results.Created($"/api/ready-to-cook/{product.Id}", (await ListAsync(db, clock)).Single(x => x.Id == product.Id));
        });

        g.MapPut("/{id:int}", async (int id, SaveRtc req, AppDb db, TimeProvider clock) =>
        {
            var p = await db.RtcProducts.FindAsync(id);
            if (p is null) return Results.NotFound();
            if (Validate(req) is { } problem) return Problem(problem);
            var item = await db.MenuItems.Include(m => m.Prices).SingleAsync(m => m.Id == p.MenuItemId);
            var ing = await db.Ingredients.SingleAsync(i => i.Id == p.IngredientId);
            var name = Clean(req.Name, 80)!;
            if (name != item.Name && (await db.MenuItems.AnyAsync(m => m.Id != item.Id && m.Name.ToLower() == name.ToLower())
                || await db.Ingredients.AnyAsync(i => i.Id != ing.Id && i.Name.ToLower() == name.ToLower()))) return Problem("There is already a dish or ingredient with that name.");
            item.Name = name; ing.Name = name; item.Active = req.Active;
            Prices(item, req);
            Label(p, req);
            await db.SaveChangesAsync();
            return Results.Ok((await ListAsync(db, clock)).Single(x => x.Id == id));
        });

        // The cooking-instructions page the QR code on the pack opens.
        app.MapGet("/api/shop/ready-to-cook/{sku}", async (string sku, AppDb db) =>
        {
            var p = await db.RtcProducts.SingleOrDefaultAsync(x => x.Sku == sku);
            if (p is null) return Results.NotFound();
            var name = await db.MenuItems.Where(m => m.Id == p.MenuItemId).Select(m => m.Name).SingleAsync();
            return Results.Ok(new RtcPublic(p.Sku, name, p.NetQuantity, p.Description, p.IngredientsText, p.Allergens, p.Veg, p.Storage, p.CookingSteps, p.CookMinutes, p.Serves));
        }).RequireRateLimiting(Shop.RateLimit).WithTags("Ready to Cook");
    }
}
