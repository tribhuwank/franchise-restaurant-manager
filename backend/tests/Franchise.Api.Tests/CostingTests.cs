using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Alerts;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Franchise.Api.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Franchise.Api.Tests;

[Collection("db")]
public class CostingTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public async Task Dish_cost_comes_from_the_recipe_and_the_cheapest_supplier()
    {
        var hq = await factory.As("hq");
        var india = (await hq.GetFromJsonAsync<CostingDto>("/api/costing?country=IN", Json))!;
        var burger = india.Dishes.Single(d => d.Name == "Classic veg burger");
        // Bun 8 + patty 22 + 0.03 kg cheese at 480.
        Assert.Equal(44.4m, burger.Cost);
        Assert.Equal(189m, burger.NetPrice);
        Assert.Equal(Math.Round(44.4m / 189m, 4), burger.Share);
        Assert.Empty(burger.Unpriced);
        Assert.Equal(0.30m, india.Target);

        // Nepal prices include 13% VAT, so the cost is judged against the price before it.
        var nepal = (await hq.GetFromJsonAsync<CostingDto>("/api/costing?country=NP", Json))!;
        var npBurger = nepal.Dishes.Single(d => d.Name == "Classic veg burger");
        Assert.Equal(Math.Round(npBurger.Price!.Value / 1.13m, 2), npBurger.NetPrice);
        Assert.Equal("NPR", nepal.Currency);

        var manager = await factory.As("thamel.manager");
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync("/api/costing")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await hq.GetAsync("/api/costing?country=XX")).StatusCode);
    }

    [Fact]
    public async Task Head_office_edits_recipes_and_adds_ingredients()
    {
        var hq = await factory.As("hq");
        var before = (await hq.GetFromJsonAsync<CostingDto>("/api/costing?country=IN", Json))!;
        var coffee = before.Dishes.Single(d => d.Name == "Cold coffee");
        var milk = before.Ingredients.Single(i => i.Name == "Milk");

        var created = await hq.PostAsJsonAsync("/api/ingredients", new { name = "Chocolate syrup", unit = "L" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var syrup = (await created.Content.ReadFromJsonAsync<IngredientDto>(Json))!;
        Assert.Equal(HttpStatusCode.Conflict, (await hq.PostAsJsonAsync("/api/ingredients", new { name = "chocolate syrup", unit = "L" })).StatusCode);

        var lines = coffee.Lines.Select(l => new { ingredientId = l.IngredientId, quantity = l.Quantity }).ToList();
        lines.Add(new { ingredientId = syrup.Id, quantity = 0.03m });
        Assert.Equal(HttpStatusCode.NoContent, (await hq.PutAsJsonAsync($"/api/menu/{coffee.Id}/recipe", new { lines })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await hq.PutAsJsonAsync($"/api/menu/{coffee.Id}/recipe",
            new { lines = new[] { new { ingredientId = milk.Id, quantity = 0.2m }, new { ingredientId = milk.Id, quantity = 0.1m } } })).StatusCode);

        var after = (await hq.GetFromJsonAsync<CostingDto>("/api/costing?country=IN", Json))!;
        var changed = after.Dishes.Single(d => d.Id == coffee.Id);
        Assert.Equal(coffee.Cost, changed.Cost); // the syrup has no supplier price yet
        Assert.Equal(["Chocolate syrup"], changed.Unpriced);

        // Every outlet now tracks the new ingredient, starting at zero with no par level.
        var manager = await factory.As("koramangala.manager");
        var outlet = (await manager.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        var stock = (await manager.GetFromJsonAsync<List<StockDto>>($"/api/outlets/{outlet}/stock", Json))!;
        var row = stock.Single(s => s.IngredientId == syrup.Id);
        Assert.Equal((0m, 0m, false), (row.Quantity, row.ParLevel, row.Low));
    }

    [Fact]
    public async Task Low_stock_becomes_a_draft_order_the_manager_approves()
    {
        var manager = await factory.As("connaughtplace.manager");
        var outlet = (await manager.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        var stock = (await manager.GetFromJsonAsync<List<StockDto>>($"/api/outlets/{outlet}/stock", Json))!;
        var fries = stock.Single(s => s.Name == "Frozen fries");
        var milk = stock.Single(s => s.Name == "Milk");
        Assert.Equal(12m, fries.ReorderAt); // 40% of par 30

        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PutAsJsonAsync($"/api/outlets/{outlet}/stock/{milk.IngredientId}", new { parLevel = 30, reorderAt = 30 })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await manager.PutAsJsonAsync($"/api/outlets/{outlet}/stock/{milk.IngredientId}", new { parLevel = 30, reorderAt = 20 })).StatusCode);

        string phone = "ExponentPushToken[cp-manager]";
        Assert.Equal(HttpStatusCode.NoContent, (await manager.PostAsJsonAsync("/api/devices", new { token = phone, platform = "android" })).StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDb>();
            (await db.StockLevels.FindAsync(outlet, fries.IngredientId))!.Quantity = 5;
            (await db.StockLevels.FindAsync(outlet, milk.IngredientId))!.Quantity = 18; // under its new reorder point of 20
            await db.SaveChangesAsync();
            // What the background check does: draft the orders and tell the managers.
            var o = (await db.Outlets.FindAsync(outlet))!;
            var made = await Costing.SuggestAsync(db, o, DateTimeOffset.UtcNow);
            Assert.Equal(2, made.Count);
            await Costing.NotifyAsync(db, scope.ServiceProvider.GetRequiredService<IPushSender>(), o, made.Count, TimeProvider.System, default);
        }
        Assert.Contains(factory.Alerts.To(phone), a => a.Text.Contains("2 items need ordering"));

        var drafts = (await manager.GetFromJsonAsync<ReorderDto>($"/api/outlets/{outlet}/reorder", Json))!;
        Assert.True(drafts.AutoReorder);
        var dry = drafts.Groups.Single(g => g.Supplier == "Capital Wholesale");
        var friesLine = dry.Lines.Single();
        Assert.Equal((25m, 150m, 3750m), (friesLine.Quantity, friesLine.UnitPrice!.Value, friesLine.Cost!.Value));
        Assert.Contains("25 kg Frozen fries", dry.Message);
        Assert.Equal(12m, drafts.Groups.Single(g => g.Supplier == "Southside Fresh Foods").Lines.Single().Quantity);

        // Checking again doesn't make a second draft for the same item.
        drafts = (await (await manager.PostAsync($"/api/outlets/{outlet}/reorder/suggest", null)).Content.ReadFromJsonAsync<ReorderDto>(Json))!;
        Assert.Equal(2, drafts.Drafts);

        // A draft can't be received, and only a supplier that sells the item can be picked.
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PostAsync($"/api/outlets/{outlet}/purchase-orders/{friesLine.Id}/receive", null)).StatusCode);
        var fresh = drafts.Groups.Single(g => g.Supplier == "Southside Fresh Foods").SupplierId;
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PutAsJsonAsync($"/api/outlets/{outlet}/purchase-orders/{friesLine.Id}", new { quantity = 30, supplierId = fresh })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await manager.PutAsJsonAsync($"/api/outlets/{outlet}/purchase-orders/{friesLine.Id}", new { quantity = 30, supplierId = dry.SupplierId })).StatusCode);

        drafts = (await (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/purchase-orders/approve", new { ids = new[] { friesLine.Id } })).Content.ReadFromJsonAsync<ReorderDto>(Json))!;
        Assert.Equal(1, drafts.Drafts);
        stock = (await manager.GetFromJsonAsync<List<StockDto>>($"/api/outlets/{outlet}/stock", Json))!;
        Assert.Equal(30m, stock.Single(s => s.Name == "Frozen fries").OnOrder);
        Assert.Equal(12m, stock.Single(s => s.Name == "Milk").Drafted);
        Assert.Equal(HttpStatusCode.Conflict, (await manager.DeleteAsync($"/api/outlets/{outlet}/purchase-orders/{friesLine.Id}")).StatusCode);

        var milkDraft = drafts.Groups.Single().Lines.Single().Id;
        Assert.Equal(HttpStatusCode.NoContent, (await manager.DeleteAsync($"/api/outlets/{outlet}/purchase-orders/{milkDraft}")).StatusCode);
        drafts = (await (await manager.PutAsJsonAsync($"/api/outlets/{outlet}/reorder", new { autoReorder = false })).Content.ReadFromJsonAsync<ReorderDto>(Json))!;
        Assert.False(drafts.AutoReorder);
        Assert.Equal(0, drafts.Drafts);

        var cook = await factory.As("connaughtplace.cook");
        Assert.Equal(HttpStatusCode.Forbidden, (await cook.PostAsync($"/api/outlets/{outlet}/reorder/suggest", null)).StatusCode);
    }
}
