using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.MenuSupply;

public record CentralMenuItemDto(int Id, string Name, string Category, decimal FoodCostInr, bool Active, IReadOnlyDictionary<string, decimal> Prices,
    string[]? Allergens = null, string? Diet = null, string? PhotoUrl = null, bool PhotoIsSample = false);
public record OutletMenuItemDto(int Id, string Name, string Category, decimal Price, string Currency, bool Available,
    string[]? Allergens = null, string? Diet = null, int? Spice = null, string? PhotoUrl = null);
/// <summary>Allergens from the fixed list, and a diet from the fixed list or null.</summary>
public record SetDishTags(string[]? Allergens, string? Diet);
/// <summary>A price is needed for each country the restaurant has outlets in. The food cost comes from the recipe once there is one.</summary>
public record CreateMenuItem(string Name, string Category, Dictionary<string, decimal>? Prices, decimal FoodCostInr = 0, string[]? Allergens = null, string? Diet = null);
public record EditMenuItem(string Name, string Category);
public record SetActive(bool Active);
public record SetPrice(decimal Price);
public record SetAvailability(bool Available);

public static class Menu
{
    const decimal MaxPrice = 1_000_000;

    static IResult Invalid(string field, string message) => Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

    // A packaged product's name is also on its label and its stock item, so only its own page changes it.
    static IResult Packaged() => Results.Conflict("This is a packaged product. Change it on the Ready to Cook page.");

    /// <summary>What's wrong with a dish's name or category, or null when they are fine.</summary>
    static async Task<IResult?> NameProblemAsync(AppDb db, int? id, string? name, string? category)
    {
        (name, category) = (name?.Trim() ?? "", category?.Trim() ?? "");
        if (name.Length is 0 or > 80) return Invalid("name", "Give the dish a name of up to 80 characters.");
        if (category.Length is 0 or > 40) return Invalid("category", "Give the dish a category of up to 40 characters.");
        if (category.Equals(ReadyToCook.Category, StringComparison.OrdinalIgnoreCase)) return Invalid("category", "Packaged products are added on the Ready to Cook page. Pick another category.");
        var same = await db.MenuItems.FirstOrDefaultAsync(m => m.Id != id && m.Name.ToLower() == name.ToLower());
        return same is null ? null : Results.Conflict(same.Active ? $"{same.Name} is already on the menu." : $"{same.Name} is already there, off the menu. Bring it back instead.");
    }

    /// <summary>Sets a dish's allergens and diet, or says what's wrong with them.</summary>
    static IResult? Tag(MenuItem item, string[]? allergens, string? diet)
    {
        var joined = Allergens.Join(allergens, out var unknown);
        if (unknown.Length > 0) return Invalid("allergens", $"Not on the list: {string.Join(", ", unknown)}.");
        var known = Allergens.Diet(diet);
        if (!string.IsNullOrWhiteSpace(diet) && known is null) return Invalid("diet", "Diet is Vegan, Vegetarian, Non-vegetarian or empty.");
        (item.Allergens, item.Diet) = (joined, known);
        return null;
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var hq = app.MapGroup("/api/menu").WithTags("Menu").RequireAuthorization(Access.HeadOfficePolicy);

        hq.MapGet("/", async (AppDb db) =>
            (await db.MenuItems.Include(m => m.Prices).OrderBy(m => m.Category).ThenBy(m => m.Name).ToListAsync())
            .Select(m =>
            {
                var photo = DishPhotos.For(m.Name, m.Photo);
                return new CentralMenuItemDto(m.Id, m.Name, m.Category, m.FoodCostInr, m.Active,
                    m.Prices.ToDictionary(p => p.CountryCode, p => p.Price), Allergens.Parse(m.Allergens), m.Diet, photo.PhotoUrl, photo.PhotoIsSample);
            }));

        hq.MapGet("/allergens", () => new { Allergens = Allergens.All, Diets = Allergens.Diets });

        hq.MapPut("/{id:int}/tags", async (int id, SetDishTags req, AppDb db) =>
        {
            var item = await db.MenuItems.FindAsync(id);
            if (item is null) return Results.NotFound();
            if (Tag(item, req.Allergens, req.Diet) is { } problem) return problem;
            await db.SaveChangesAsync();
            return Results.Ok(new { Allergens = Allergens.Parse(item.Allergens), item.Diet });
        });

        hq.MapPost("/", async (CreateMenuItem req, AppDb db) =>
        {
            if (await NameProblemAsync(db, null, req.Name, req.Category) is { } problem) return problem;
            var prices = req.Prices ?? [];
            var here = await db.Outlets.Select(o => o.CountryCode).Distinct().ToListAsync();
            var needed = Countries.All.Keys.Where(k => here.Count == 0 || here.Contains(k));
            var missing = needed.Where(k => !prices.ContainsKey(k)).Concat(prices.Where(p => p.Value is <= 0 or > MaxPrice).Select(p => p.Key))
                .Select(k => Countries.All.TryGetValue(k, out var c) ? c.Name : k).ToArray();
            if (missing.Length > 0) return Invalid("prices", $"Enter a price above zero for {string.Join(" and ", missing)}.");
            var item = new MenuItem
            {
                Name = req.Name.Trim(), Category = req.Category.Trim(), FoodCostInr = req.FoodCostInr,
                Prices = prices.Where(p => Countries.All.ContainsKey(p.Key))
                    .Select(p => new MenuPrice { CountryCode = p.Key, Price = p.Value }).ToList(),
            };
            if (Tag(item, req.Allergens, req.Diet) is { } badTag) return badTag;
            db.MenuItems.Add(item);
            await db.SaveChangesAsync();
            return Results.Created($"/api/menu/{item.Id}", new { item.Id });
        });

        // Past orders, receipts and invoices keep the name the dish was sold under.
        hq.MapPut("/{id:int}", async (int id, EditMenuItem req, AppDb db, HttpContext http) =>
        {
            var item = await db.MenuItems.FindAsync(id);
            if (item is null) return Results.NotFound();
            if (await db.RtcProducts.AnyAsync(p => p.MenuItemId == id)) return Packaged();
            if (await NameProblemAsync(db, id, req.Name, req.Category) is { } problem) return problem;
            http.AuditNote($"{item.Name} ({item.Category}) to {req.Name.Trim()} ({req.Category.Trim()})");
            (item.Name, item.Category) = (req.Name.Trim(), req.Category.Trim());
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        // Off the menu at every outlet, for good or for a season. The dish itself stays, so its sales, recipe and prices do too.
        hq.MapPut("/{id:int}/active", async (int id, SetActive req, AppDb db, HttpContext http) =>
        {
            var item = await db.MenuItems.FindAsync(id);
            if (item is null) return Results.NotFound();
            if (await db.RtcProducts.AnyAsync(p => p.MenuItemId == id)) return Packaged();
            item.Active = req.Active;
            await db.SaveChangesAsync();
            http.AuditNote($"{item.Name} {(req.Active ? "back on" : "off")} the menu");
            return Results.NoContent();
        });

        hq.MapPut("/{id:int}/prices/{country}", async (int id, string country, SetPrice req, AppDb db) =>
        {
            if (!Countries.All.ContainsKey(country)) return Results.BadRequest($"Unsupported country '{country}'.");
            if (req.Price <= 0) return Results.BadRequest("Price must be above zero.");
            var price = await db.MenuPrices.SingleOrDefaultAsync(p => p.MenuItemId == id && p.CountryCode == country);
            if (price is null)
            {
                if (!await db.MenuItems.AnyAsync(m => m.Id == id)) return Results.NotFound();
                db.MenuPrices.Add(new MenuPrice { MenuItemId = id, CountryCode = country, Price = req.Price });
            }
            else price.Price = req.Price;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        var outlet = app.MapGroup("/api/outlets/{outletId:int}/menu").WithTags("Menu").ForOutlet([.. Roles.OutletRoles, Roles.TableManager]);

        outlet.MapGet("/", async (int outletId, AppDb db) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var c = Countries.Get(o.CountryCode);
            var off = await db.MenuExclusions.Where(x => x.OutletId == outletId).Select(x => x.MenuItemId).ToListAsync();
            var items = await db.MenuItems.Where(m => m.Active)
                .Select(m => new { m.Id, m.Name, m.Category, m.Allergens, m.Diet, m.Spice, m.Photo, Price = m.Prices.Where(p => p.CountryCode == o.CountryCode).Select(p => (decimal?)p.Price).FirstOrDefault() })
                .OrderBy(m => m.Category).ThenBy(m => m.Name).ToListAsync();
            return Results.Ok(items.Where(m => m.Price is not null)
                .Select(m => new OutletMenuItemDto(m.Id, m.Name, m.Category, m.Price!.Value, c.Currency, !off.Contains(m.Id), Allergens.Parse(m.Allergens), m.Diet, m.Spice,
                    DishPhotos.For(m.Name, m.Photo).PhotoUrl)));
        });

        // The kitchen is the first to know a dish has run out, so cooks switch dishes off and on too.
        outlet.MapPut("/{itemId:int}/availability", async (int outletId, int itemId, SetAvailability req, AppDb db) =>
        {
            if (!await db.Outlets.AnyAsync(o => o.Id == outletId) || !await db.MenuItems.AnyAsync(m => m.Id == itemId))
                return Results.NotFound();
            var row = await db.MenuExclusions.FindAsync(outletId, itemId);
            if (req.Available && row is not null) db.MenuExclusions.Remove(row);
            if (!req.Available && row is null) db.MenuExclusions.Add(new OutletMenuExclusion { OutletId = outletId, MenuItemId = itemId });
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).ForOutlet(Roles.Manager, Roles.Cook);
    }
}
