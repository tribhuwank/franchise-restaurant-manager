using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.MenuSupply;

public record CentralMenuItemDto(int Id, string Name, string Category, decimal FoodCostInr, bool Active, IReadOnlyDictionary<string, decimal> Prices);
public record OutletMenuItemDto(int Id, string Name, string Category, decimal Price, string Currency, bool Available);
public record CreateMenuItem(string Name, string Category, decimal FoodCostInr, Dictionary<string, decimal> Prices);
public record SetPrice(decimal Price);
public record SetAvailability(bool Available);

public static class Menu
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var hq = app.MapGroup("/api/menu").WithTags("Menu").RequireAuthorization(Access.HeadOfficePolicy);

        hq.MapGet("/", async (AppDb db) =>
            (await db.MenuItems.Include(m => m.Prices).OrderBy(m => m.Category).ThenBy(m => m.Name).ToListAsync())
            .Select(m => new CentralMenuItemDto(m.Id, m.Name, m.Category, m.FoodCostInr, m.Active,
                m.Prices.ToDictionary(p => p.CountryCode, p => p.Price))));

        hq.MapPost("/", async (CreateMenuItem req, AppDb db) =>
        {
            if (string.IsNullOrWhiteSpace(req.Name) || string.IsNullOrWhiteSpace(req.Category))
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["name"] = ["Name and category are required."] });
            var missing = Countries.All.Keys.Where(k => !req.Prices.TryGetValue(k, out var p) || p <= 0).ToArray();
            if (missing.Length > 0)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["prices"] = [$"A price above zero is needed for: {string.Join(", ", missing)}."] });
            var item = new MenuItem
            {
                Name = req.Name.Trim(), Category = req.Category.Trim(), FoodCostInr = req.FoodCostInr,
                Prices = req.Prices.Where(p => Countries.All.ContainsKey(p.Key))
                    .Select(p => new MenuPrice { CountryCode = p.Key, Price = p.Value }).ToList(),
            };
            db.MenuItems.Add(item);
            await db.SaveChangesAsync();
            return Results.Created($"/api/menu/{item.Id}", new { item.Id });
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

        var outlet = app.MapGroup("/api/outlets/{outletId:int}/menu").WithTags("Menu").ForOutlet(Roles.OutletRoles);

        outlet.MapGet("/", async (int outletId, AppDb db) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var c = Countries.Get(o.CountryCode);
            var off = await db.MenuExclusions.Where(x => x.OutletId == outletId).Select(x => x.MenuItemId).ToListAsync();
            var items = await db.MenuItems.Where(m => m.Active)
                .Select(m => new { m.Id, m.Name, m.Category, Price = m.Prices.Where(p => p.CountryCode == o.CountryCode).Select(p => (decimal?)p.Price).FirstOrDefault() })
                .OrderBy(m => m.Category).ThenBy(m => m.Name).ToListAsync();
            return Results.Ok(items.Where(m => m.Price is not null)
                .Select(m => new OutletMenuItemDto(m.Id, m.Name, m.Category, m.Price!.Value, c.Currency, !off.Contains(m.Id))));
        });

        outlet.MapPut("/{itemId:int}/availability", async (int outletId, int itemId, SetAvailability req, AppDb db) =>
        {
            if (!await db.Outlets.AnyAsync(o => o.Id == outletId) || !await db.MenuItems.AnyAsync(m => m.Id == itemId))
                return Results.NotFound();
            var row = await db.MenuExclusions.FindAsync(outletId, itemId);
            if (req.Available && row is not null) db.MenuExclusions.Remove(row);
            if (!req.Available && row is null) db.MenuExclusions.Add(new OutletMenuExclusion { OutletId = outletId, MenuItemId = itemId });
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).ForOutlet(Roles.Manager);
    }
}
