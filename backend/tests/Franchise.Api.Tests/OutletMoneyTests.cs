using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Franchise.Api.Modules.MenuSupply;
using Franchise.Api.Modules.Reporting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Franchise.Api.Tests;

[Collection("db")]
public class OutletMoneyTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public async Task Price_spikes_three_way_match_and_vendor_record()
    {
        int outlet, ingredient;
        string dish;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDb>();
            outlet = (await db.Outlets.SingleAsync(o => o.Name == "Thamel")).Id;
            var use = await db.RecipeLines.Where(r => db.MenuItems.Any(m => m.Id == r.MenuItemId && m.Active && m.Prices.Any(p => p.CountryCode == "NP"))
                    && db.StockLevels.Any(s => s.OutletId == outlet && s.IngredientId == r.IngredientId))
                .Select(r => new { r.IngredientId, Dish = db.MenuItems.Where(m => m.Id == r.MenuItemId).Select(m => m.Name).First() }).FirstAsync();
            (ingredient, dish) = (use.IngredientId, use.Dish);
        }
        var hq = await factory.As("hq");
        var manager = await factory.As("thamel.manager");
        var cashier = await factory.As("thamel.cashier");

        // A pricey supplier (never the cheapest, so other costing stays the same) whose price jumps 25%.
        var name = "Spike Traders " + Random.Shared.Next(1000, 9999);
        var made = await hq.PostAsJsonAsync("/api/suppliers", new { name, countryCode = "NP", leadDays = 1, active = true,
            prices = new[] { new { ingredientId = ingredient, unitPrice = 8000m } } }, Json);
        var supplier = (await made.Content.ReadFromJsonAsync<SupplierDto>(Json))!;
        Assert.Equal(HttpStatusCode.OK, (await hq.PutAsJsonAsync($"/api/suppliers/{supplier.Id}", new { name, countryCode = "NP", leadDays = 1, active = true,
            prices = new[] { new { ingredientId = ingredient, unitPrice = 10000m } } }, Json)).StatusCode);

        // Order from them, receive less than ordered, and get an invoice at the new price.
        var po = await manager.PostAsJsonAsync($"/api/outlets/{outlet}/purchase-orders", new { ingredientId = ingredient, quantity = 10, supplierId = supplier.Id }, Json);
        Assert.Equal(HttpStatusCode.Created, po.StatusCode);
        var order = (await po.Content.ReadFromJsonAsync<PurchaseOrderDto>(Json))!;
        Assert.Equal(HttpStatusCode.OK, (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/purchase-orders/{order.Id}/receive", new { quantity = 8, note = "2 crates short" }, Json)).StatusCode);

        var view = (await manager.GetFromJsonAsync<ProcurementView>($"/api/outlets/{outlet}/procurement", Json))!;
        var row = view.Orders.Single(o => o.Id == order.Id);
        Assert.Equal("Waiting for invoice", row.Status);
        Assert.Contains(row.Issues, i => i.StartsWith("Short delivery"));
        var spike = view.Spikes.Single(s => s.Supplier == name);
        Assert.Equal(25, spike.ChangePercent);
        Assert.Contains(dish, spike.Dishes);

        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/purchase-orders/{order.Id}/invoice", new { number = "", quantity = 8, unitPrice = 1 }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/purchase-orders/{order.Id}/invoice", new { number = "INV-77", quantity = 10, unitPrice = 10500m }, Json)).StatusCode);
        view = (await manager.GetFromJsonAsync<ProcurementView>($"/api/outlets/{outlet}/procurement", Json))!;
        row = view.Orders.Single(o => o.Id == order.Id);
        Assert.Equal("Check", row.Status);
        Assert.Contains(row.Issues, i => i.StartsWith("Invoice is for 10"));
        Assert.Contains(row.Issues, i => i.StartsWith("Invoice price"));
        var vendor = view.Vendors.Single(v => v.Supplier == name);
        Assert.Equal(1, vendor.Delivered);
        Assert.Equal(80, vendor.FillPercent);
        Assert.Equal(1, vendor.InvoiceIssues);

        // The dish shows the spike on the menu engineering view; cashiers can't see either.
        var menu = (await manager.GetFromJsonAsync<MenuEngineering>($"/api/outlets/{outlet}/menu-engineering", Json))!;
        Assert.Contains(menu.Dishes, d => d.Name == dish && d.Spiked.Count > 0);
        Assert.All(menu.Dishes, d => Assert.Contains(d.Class, new[] { "Star", "Plowhorse", "Puzzle", "Dog" }));
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync($"/api/outlets/{outlet}/procurement")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync($"/api/outlets/{outlet}/menu-engineering")).StatusCode);

        await hq.PutAsJsonAsync($"/api/suppliers/{supplier.Id}", new { name, countryCode = "NP", leadDays = 1, active = false, prices = Array.Empty<object>() }, Json);
    }

    [Fact]
    public async Task Z_report_and_prime_cost_add_up_the_day()
    {
        int outlet;
        using (var scope = factory.Services.CreateScope())
            outlet = (await scope.ServiceProvider.GetRequiredService<AppDb>().Outlets.SingleAsync(o => o.Name == "Thamel")).Id;
        var manager = await factory.As("thamel.manager");
        var cashier = await factory.As("thamel.cashier");
        var item = (await cashier.GetFromJsonAsync<List<JsonElement>>($"/api/outlets/{outlet}/menu", Json))!.First(m => m.GetProperty("available").GetBoolean());
        var placed = await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/orders",
            new { type = "Takeaway", paymentMethod = "Cash", lines = new[] { new { menuItemId = item.GetProperty("id").GetInt32(), quantity = 2 } } }, Json);
        Assert.Equal(HttpStatusCode.Created, placed.StatusCode);

        var z = (await manager.GetFromJsonAsync<ZReport>($"/api/outlets/{outlet}/z-report", Json))!;
        Assert.Equal("VAT", z.Tax.Name);
        Assert.True(z.Bills >= 1);
        Assert.True(z.NetSales >= z.Tax.Taxable);
        Assert.Contains(z.Methods, m => m.Method == "Cash");
        // Nepal prices include VAT: tax is 13/113 of what the outlet collected itself.
        Assert.Equal(Math.Round((z.Tax.Taxable + z.Tax.Tax) * 13m / 113m, 0), Math.Round(z.Tax.Tax, 0));
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync($"/api/outlets/{outlet}/z-report")).StatusCode);

        var prime = (await manager.GetFromJsonAsync<PrimeCost>($"/api/outlets/{outlet}/prime-cost?days=7", Json))!;
        Assert.Equal(7, prime.Daily.Count);
        Assert.True(prime.Revenue > 0);
        Assert.Equal(prime.FoodCost + prime.Waste + prime.CountDifference + prime.Labour, prime.Prime);
        Assert.Contains(prime.Band, new[] { "Below range", "Healthy", "Too high" });
    }

    [Fact]
    public void Menu_engineering_classes()
    {
        Assert.Equal("Star", OutletMoney.Classify(true, true));
        Assert.Equal("Plowhorse", OutletMoney.Classify(true, false));
        Assert.Equal("Puzzle", OutletMoney.Classify(false, true));
        Assert.Equal("Dog", OutletMoney.Classify(false, false));
    }
}
