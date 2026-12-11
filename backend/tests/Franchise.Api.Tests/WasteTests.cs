using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Features;

namespace Franchise.Api.Tests;

[Collection("db")]
public class WasteTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    async Task<(HttpClient Http, int Outlet)> As(string user)
    {
        var http = await factory.As(user);
        return (http, (await http.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id);
    }

    static async Task<StockDto> Stock(HttpClient http, int outlet, string name) =>
        (await http.GetFromJsonAsync<List<StockDto>>($"/api/outlets/{outlet}/stock", Json))!.Single(s => s.Name == name);

    [Fact]
    public async Task Head_office_keeps_suppliers_and_prices_per_country()
    {
        var hq = await factory.As("hq");
        var all = (await hq.GetFromJsonAsync<List<SupplierDto>>("/api/suppliers", Json))!;
        Assert.Equal(4, all.Count);
        var ingredients = (await hq.GetFromJsonAsync<List<IngredientDto>>("/api/ingredients", Json))!;
        int Id(string n) => ingredients.Single(i => i.Name == n).Id;

        var (manager, outlet) = await As("koramangala.manager");
        var mine = (await manager.GetFromJsonAsync<List<SupplierDto>>($"/api/outlets/{outlet}/suppliers", Json))!;
        Assert.All(mine, s => Assert.Equal("IN", s.CountryCode));
        Assert.Equal(2, mine.Count);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PostAsJsonAsync("/api/suppliers", new { name = "X", countryCode = "IN", leadDays = 1, active = true }, Json)).StatusCode);
        var (cashier, _) = await As("koramangala.cashier");
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync($"/api/outlets/{outlet}/suppliers")).StatusCode);

        var res = await hq.PostAsJsonAsync("/api/suppliers", new
        {
            name = " Lake Dairy ", countryCode = "NP", phone = "9811111111", leadDays = 1, active = true,
            prices = new[] { new { ingredientId = Id("Milk"), unitPrice = 90m }, new { ingredientId = Id("Paneer"), unitPrice = 600m } },
        }, Json);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var dairy = (await res.Content.ReadFromJsonAsync<SupplierDto>(Json))!;
        Assert.Equal("Lake Dairy", dairy.Name);
        Assert.Equal("NPR", dairy.Currency);
        Assert.Equal(["Milk", "Paneer"], dairy.Prices.Select(p => p.Ingredient).ToArray());

        // Change one price, drop one, add one.
        var put = await hq.PutAsJsonAsync($"/api/suppliers/{dairy.Id}", new
        {
            name = "Lake Dairy", countryCode = "NP", leadDays = 2, active = true,
            prices = new[] { new { ingredientId = Id("Milk"), unitPrice = 85m }, new { ingredientId = Id("Cheese"), unitPrice = 700m } },
        }, Json);
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        var saved = (await put.Content.ReadFromJsonAsync<SupplierDto>(Json))!;
        Assert.Equal([("Cheese", 700m), ("Milk", 85m)], saved.Prices.Select(p => (p.Ingredient, p.UnitPrice)).ToArray());

        Assert.Equal(HttpStatusCode.BadRequest, (await hq.PutAsJsonAsync($"/api/suppliers/{dairy.Id}", new { name = "Lake Dairy", countryCode = "IN", leadDays = 2, active = true }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await hq.PostAsJsonAsync("/api/suppliers", new { name = "Lake Dairy", countryCode = "NP", leadDays = 1, active = true }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await hq.PostAsJsonAsync("/api/suppliers", new
        {
            name = "Bad", countryCode = "NP", leadDays = 1, active = true, prices = new[] { new { ingredientId = Id("Milk"), unitPrice = 0m } },
        }, Json)).StatusCode);
    }

    [Fact]
    public async Task A_manager_orders_stock_from_a_supplier_at_its_price()
    {
        var (manager, outlet) = await As("thamel.manager");
        var suppliers = (await manager.GetFromJsonAsync<List<SupplierDto>>($"/api/outlets/{outlet}/suppliers", Json))!;
        var fresh = suppliers.Single(s => s.Name == "Valley Fresh Traders");
        var chicken = fresh.Prices.Single(p => p.Ingredient == "Chicken");
        var dry = suppliers.Single(s => s.Name == "Himal Dry Goods");

        // Bring chicken below par by wasting some.
        Assert.Equal(HttpStatusCode.Created, (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/waste", new { ingredientId = chicken.IngredientId, quantity = 5, reason = "Spoiled" }, Json)).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/purchase-orders", new { ingredientId = chicken.IngredientId, supplierId = dry.Id }, Json)).StatusCode);
        var indian = (await (await factory.As("hq")).GetFromJsonAsync<List<SupplierDto>>("/api/suppliers", Json))!.First(s => s.CountryCode == "IN");
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/purchase-orders", new { ingredientId = chicken.IngredientId, supplierId = indian.Id }, Json)).StatusCode);

        var res = await manager.PostAsJsonAsync($"/api/outlets/{outlet}/purchase-orders", new { ingredientId = chicken.IngredientId, supplierId = fresh.Id }, Json);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var po = (await res.Content.ReadFromJsonAsync<PurchaseOrderDto>(Json))!;
        Assert.Equal(fresh.Name, po.Supplier);
        Assert.Equal(chicken.UnitPrice, po.UnitPrice);
        Assert.Equal(5, po.Quantity);
        Assert.Equal(chicken.UnitPrice * 5, po.Cost);
        var listed = (await manager.GetFromJsonAsync<List<PurchaseOrderDto>>($"/api/outlets/{outlet}/purchase-orders", Json))!;
        Assert.Equal(fresh.Name, listed.Single(p => p.Id == po.Id).Supplier);
    }

    [Fact]
    public async Task Cooks_log_waste_it_comes_off_stock_with_its_cost_and_a_manager_can_take_it_back()
    {
        var (cook, outlet) = await As("lakeside.cook");
        var before = await Stock(cook, outlet, "Paneer");
        Task<HttpResponseMessage> Log(object body) => cook.PostAsJsonAsync($"/api/outlets/{outlet}/waste", body, Json);

        Assert.Equal(HttpStatusCode.BadRequest, (await Log(new { ingredientId = before.IngredientId, quantity = before.Quantity + 1, reason = "Dropped" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Log(new { ingredientId = before.IngredientId, quantity = 0, reason = "Dropped" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Log(new { ingredientId = before.IngredientId, quantity = 1, reason = "Other" })).StatusCode);
        var (cashier, _) = await As("lakeside.cashier");
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/waste", new { ingredientId = before.IngredientId, quantity = 1, reason = "Dropped" }, Json)).StatusCode);

        var res = await Log(new { ingredientId = before.IngredientId, quantity = 1.5m, reason = "Expired", note = "  past date  " });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var entry = (await res.Content.ReadFromJsonAsync<WasteDto>(Json))!;
        // Paneer: the seed's cheapest Nepal price is 380 × 1.6 = 608 a kg.
        Assert.Equal(608m, entry.UnitCost);
        Assert.Equal(912m, entry.Cost);
        Assert.Equal("NPR", entry.Currency);
        Assert.Equal("past date", entry.Note);
        Assert.Equal("Lakeside cook", entry.LoggedBy);
        Assert.Equal(before.Quantity - 1.5m, (await Stock(cook, outlet, "Paneer")).Quantity);

        var today = (await cook.GetFromJsonAsync<WasteList>($"/api/outlets/{outlet}/waste", Json))!;
        Assert.Equal(912m, today.Cost);
        Assert.Contains(today.Entries, e => e.Id == entry.Id);

        Assert.Equal(HttpStatusCode.Forbidden, (await cook.PostAsync($"/api/outlets/{outlet}/waste/{entry.Id}/undo", null)).StatusCode);
        var (manager, _) = await As("lakeside.manager");
        Assert.Equal(HttpStatusCode.OK, (await manager.PostAsync($"/api/outlets/{outlet}/waste/{entry.Id}/undo", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PostAsync($"/api/outlets/{outlet}/waste/{entry.Id}/undo", null)).StatusCode);
        Assert.Equal(before.Quantity, (await Stock(cook, outlet, "Paneer")).Quantity);
        Assert.Equal(0m, (await cook.GetFromJsonAsync<WasteList>($"/api/outlets/{outlet}/waste", Json))!.Cost);

        // Counted in the report once logged again; undone entries are not.
        await Log(new { ingredientId = before.IngredientId, quantity = 1, reason = "Spoiled" });
        var report = (await (await factory.As("hq")).GetFromJsonAsync<WasteReport>("/api/reports/waste", Json))!;
        var row = report.Outlets.Single(o => o.Outlet == "Lakeside");
        Assert.Equal(1, row.Entries);
        Assert.Equal(608m, row.Cost);
        Assert.Equal(380m, row.CostInr);
        Assert.Contains(report.Reasons, r => r.Reason == "Spoiled");
        Assert.Contains(report.Items, i => i.Ingredient == "Paneer");

        var own = (await manager.GetFromJsonAsync<WasteReport>("/api/reports/waste", Json))!;
        Assert.Equal(["Lakeside"], own.Outlets.Select(o => o.Outlet).ToArray());
        Assert.Equal(HttpStatusCode.Forbidden, (await cook.GetAsync("/api/reports/waste")).StatusCode);
    }
}
