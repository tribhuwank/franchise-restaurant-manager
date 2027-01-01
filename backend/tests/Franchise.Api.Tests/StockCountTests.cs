using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Franchise.Api.Tests;

/// <summary>A manager corrects stock to what was counted. The difference is kept and shown as missing or found, never as sales.</summary>
[Collection("db")]
public class StockCountTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    async Task<(HttpClient Http, int Outlet)> As(string user)
    {
        var http = await factory.As(user);
        return (http, (await http.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id);
    }

    static async Task<StockDto> Stock(HttpClient http, int outlet, string name) =>
        (await http.GetFromJsonAsync<List<StockDto>>($"/api/outlets/{outlet}/stock", Json))!.Single(s => s.Name == name);

    static Task<HttpResponseMessage> Count(HttpClient http, int outlet, int ingredient, decimal quantity, string reason, string? note = null) =>
        http.PostAsJsonAsync($"/api/outlets/{outlet}/stock/{ingredient}/count", new { quantity, reason, note }, Json);

    static async Task<StockCountDto> Counted(HttpResponseMessage res)
    {
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<StockCountDto>(Json))!;
    }

    [Fact]
    public async Task A_count_sets_the_stock_and_keeps_old_new_who_and_why()
    {
        var (manager, outlet) = await As("lakeside.manager");
        var paneer = await Stock(manager, outlet, "Paneer"); // 15 kg at the start, 608 a kg
        var c = await Counted(await Count(manager, outlet, paneer.IngredientId, 13.5m, "Routine", "  Friday count "));

        Assert.Equal((15m, 13.5m, -1.5m), (c.OldQuantity, c.NewQuantity, c.Difference));
        Assert.Equal((608m, -912m, "NPR"), (c.UnitCost, c.Cost, c.Currency));
        Assert.Equal(("Routine", "Friday count", "Lakeside manager", false), (c.Reason, c.Note, c.CountedBy, c.Undone));
        Assert.True(DateTimeOffset.UtcNow - c.At < TimeSpan.FromMinutes(1));
        Assert.Equal(13.5m, (await Stock(manager, outlet, "Paneer")).Quantity);

        var list = (await manager.GetFromJsonAsync<StockCountList>($"/api/outlets/{outlet}/stock-counts", Json))!;
        Assert.Contains(list.Entries, e => e.Id == c.Id);
    }

    [Fact]
    public async Task Wrong_counts_are_refused_and_change_nothing()
    {
        var (manager, outlet) = await As("thamel.manager");
        var rice = await Stock(manager, outlet, "Basmati rice");
        async Task Refused(decimal q, string reason, string? note = null) =>
            Assert.Equal(HttpStatusCode.BadRequest, (await Count(manager, outlet, rice.IngredientId, q, reason, note)).StatusCode);
        await Refused(-1, "Routine");
        await Refused(100_001, "Routine");
        await Refused(10, "Whatever");
        await Refused(10, "Other");
        await Refused(10, "Other", "   ");
        await Refused(10, "Routine", new string('x', 201));
        // These two only explain stock that was never entered, so they can't explain a loss away.
        await Refused(rice.Quantity - 1, "Delivery");
        await Refused(rice.Quantity - 1, "Opening");
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/stock/{rice.IngredientId}/count", new { reason = "Routine" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Count(manager, outlet, 999999, 1, "Routine")).StatusCode);
        Assert.Equal(rice.Quantity, (await Stock(manager, outlet, "Basmati rice")).Quantity);
    }

    [Fact]
    public async Task Only_the_outlets_own_manager_counts_and_undoes()
    {
        var (manager, outlet) = await As("thamel.manager");
        var milk = await Stock(manager, outlet, "Milk");
        var c = await Counted(await Count(manager, outlet, milk.IngredientId, milk.Quantity, "Routine"));
        foreach (var user in new[] { "thamel.cook", "thamel.cashier", "lakeside.manager" })
        {
            var http = await factory.As(user);
            Assert.Equal(HttpStatusCode.Forbidden, (await Count(http, outlet, milk.IngredientId, 1, "Routine")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await http.GetAsync($"/api/outlets/{outlet}/stock-counts")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await http.PostAsync($"/api/outlets/{outlet}/stock-counts/{c.Id}/undo", null)).StatusCode);
        }
        Assert.Equal(milk.Quantity, (await Stock(manager, outlet, "Milk")).Quantity);
    }

    [Fact]
    public async Task Undo_puts_the_difference_back_and_keeps_what_moved_since()
    {
        var (manager, outlet) = await As("thamel.manager");
        var chicken = await Stock(manager, outlet, "Chicken");
        var c = await Counted(await Count(manager, outlet, chicken.IngredientId, chicken.Quantity - 10, "Routine")); // typed wrong
        await manager.PostAsJsonAsync($"/api/outlets/{outlet}/waste", new { ingredientId = chicken.IngredientId, quantity = 2, reason = "Spoiled" }, Json);

        var res = await manager.PostAsync($"/api/outlets/{outlet}/stock-counts/{c.Id}/undo", null);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.True((await res.Content.ReadFromJsonAsync<StockCountDto>(Json))!.Undone);
        Assert.Equal(chicken.Quantity - 2, (await Stock(manager, outlet, "Chicken")).Quantity);
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PostAsync($"/api/outlets/{outlet}/stock-counts/{c.Id}/undo", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await manager.PostAsync($"/api/outlets/{outlet}/stock-counts/999999/undo", null)).StatusCode);
        // It stays in the list, marked, and out of the totals.
        var list = (await manager.GetFromJsonAsync<StockCountList>($"/api/outlets/{outlet}/stock-counts", Json))!;
        Assert.True(list.Entries.Single(e => e.Id == c.Id).Undone);
        Assert.Equal(list.Entries.Where(e => !e.Undone && e.Difference < 0).Sum(e => -e.Cost!.Value), list.Missing);
    }

    [Fact]
    public async Task Missing_stock_is_a_cost_in_the_reports_and_never_sales()
    {
        var (manager, outlet) = await As("connaughtplace.manager");
        var before = (await manager.GetFromJsonAsync<PrimeCost>($"/api/outlets/{outlet}/prime-cost?days=7", Json))!;
        var buns = await Stock(manager, outlet, "Burger buns");   // 120 at 8
        var patties = await Stock(manager, outlet, "Veg patties"); // 100 at 22
        var cheese = await Stock(manager, outlet, "Cheese");       // 20 at 480
        await Counted(await Count(manager, outlet, buns.IngredientId, 100, "Missing"));       // 160 gone
        await Counted(await Count(manager, outlet, patties.IngredientId, 102, "Routine"));    // 44 found
        await Counted(await Count(manager, outlet, cheese.IngredientId, 30, "Delivery"));     // bought, not found: left out

        var after = (await manager.GetFromJsonAsync<PrimeCost>($"/api/outlets/{outlet}/prime-cost?days=7", Json))!;
        Assert.Equal(before.Revenue, after.Revenue);
        Assert.Equal(116m, after.CountDifference); // 160 missing less 44 found
        Assert.Equal(116m, after.Daily.Sum(d => d.CountDifference));
        Assert.Equal(after.FoodCost + after.Waste + after.CountDifference + after.Labour, after.Prime);

        var hq = await factory.As("hq");
        var report = (await hq.GetFromJsonAsync<StockCountReport>("/api/reports/stock-counts", Json))!;
        var row = report.Outlets.Single(o => o.OutletId == outlet);
        Assert.Equal((3, 160m, 44m), (row.Counts, row.Missing, row.Found));
        Assert.Contains(report.Items, i => i.Ingredient == "Burger buns" && i.Quantity == 20 && i.CostInr == 160);
        Assert.DoesNotContain(report.Items, i => i.Ingredient == "Cheese");

        Assert.Equal([outlet], (await manager.GetFromJsonAsync<StockCountReport>("/api/reports/stock-counts", Json))!.Outlets.Select(o => o.OutletId));
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync($"/api/reports/stock-counts?outletId={outlet + 1}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.As("connaughtplace.cook")).GetAsync("/api/reports/stock-counts")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await hq.GetAsync("/api/reports/stock-counts?from=2026-02-01&to=2026-01-01")).StatusCode);
    }

    [Fact]
    public async Task The_first_count_sets_stock_up_once_and_is_not_found_stock()
    {
        var (manager, outlet) = await As("koramangala.manager");
        var coffee = await Stock(manager, outlet, "Coffee beans");
        Assert.False(coffee.Counted);
        var first = await Counted(await Count(manager, outlet, coffee.IngredientId, coffee.Quantity + 4, "Opening"));
        Assert.True((await Stock(manager, outlet, "Coffee beans")).Counted);
        Assert.Equal(0m, (await manager.GetFromJsonAsync<StockCountList>($"/api/outlets/{outlet}/stock-counts", Json))!.Found);
        Assert.Equal(HttpStatusCode.BadRequest, (await Count(manager, outlet, coffee.IngredientId, coffee.Quantity + 9, "Opening")).StatusCode);
        // A mistyped first count can be undone and done again.
        await manager.PostAsync($"/api/outlets/{outlet}/stock-counts/{first.Id}/undo", null);
        await Counted(await Count(manager, outlet, coffee.IngredientId, coffee.Quantity + 1, "Opening"));
    }

    [Fact]
    public async Task Waste_logged_and_taken_back_at_the_same_moment_all_counts()
    {
        var (manager, outlet) = await As("koramangala.manager");
        var milk = await Stock(manager, outlet, "Milk");
        var logged = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => manager.PostAsJsonAsync($"/api/outlets/{outlet}/waste", new { ingredientId = milk.IngredientId, quantity = 0.5, reason = "Spoiled" }, Json)));
        Assert.All(logged, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
        Assert.Equal(milk.Quantity - 5, (await Stock(manager, outlet, "Milk")).Quantity);
        // The same entry taken back from several phones goes back once.
        var id = (await logged[0].Content.ReadFromJsonAsync<WasteDto>(Json))!.Id;
        var undone = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => manager.PostAsync($"/api/outlets/{outlet}/waste/{id}/undo", null)));
        Assert.Single(undone, r => r.IsSuccessStatusCode);
        Assert.Equal(milk.Quantity - 4.5m, (await Stock(manager, outlet, "Milk")).Quantity);
    }

    [Fact]
    public async Task An_order_received_or_cancelled_on_two_phones_at_once_moves_stock_once()
    {
        var (manager, outlet) = await As("connaughtplace.manager");
        var supplier = (await manager.GetFromJsonAsync<List<SupplierDto>>($"/api/outlets/{outlet}/suppliers", Json))!.First(s => s.Prices.Count > 0);
        var price = supplier.Prices[0];
        async Task<decimal> Left() => (await manager.GetFromJsonAsync<List<StockDto>>($"/api/outlets/{outlet}/stock", Json))!.Single(s => s.IngredientId == price.IngredientId).Quantity;
        var start = await Left();
        var po = (await (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/purchase-orders", new { ingredientId = price.IngredientId, quantity = 10, supplierId = supplier.Id }, Json)).Content.ReadFromJsonAsync<PurchaseOrderDto>(Json))!;
        var got = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => manager.PostAsJsonAsync($"/api/outlets/{outlet}/purchase-orders/{po.Id}/receive", new { quantity = 10 }, Json)));
        Assert.Single(got, r => r.IsSuccessStatusCode);
        Assert.Equal(start + 10, await Left());

        async Task<decimal> All() => (await manager.GetFromJsonAsync<List<StockDto>>($"/api/outlets/{outlet}/stock", Json))!.Sum(s => s.Quantity);
        var before = await All();
        var item = (await manager.GetFromJsonAsync<List<OutletMenuItemDto>>($"/api/outlets/{outlet}/menu", Json))!.First(m => m.Name == "Margherita pizza");
        var order = (await (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/orders", new { type = "Takeaway", paymentMethod = "Cash", lines = new[] { new { menuItemId = item.Id, quantity = 1 } } }, Json)).Content.ReadFromJsonAsync<OrderDto>(Json))!;
        Assert.NotEqual(before, await All());
        await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => manager.PostAsync($"/api/outlets/{outlet}/orders/{order.Id}/cancel", null)));
        Assert.Equal(before, await All());
    }
}
