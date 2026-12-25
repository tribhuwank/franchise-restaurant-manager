using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Franchise.Api.Tests;

/// <summary>Head office adds dishes, renames them, and takes them off the menu without losing what they sold.</summary>
[Collection("db")]
public class MenuEditTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    static Dictionary<string, decimal> Both(decimal np = 220, decimal inr = 140) => new() { ["NP"] = np, ["IN"] = inr };

    static async Task<int> Add(HttpClient hq, object dish)
    {
        var res = await hq.PostAsJsonAsync("/api/menu", dish, Json);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
    }

    static async Task<CentralMenuItemDto> Dish(HttpClient hq, int id) =>
        (await hq.GetFromJsonAsync<List<CentralMenuItemDto>>("/api/menu", Json))!.Single(m => m.Id == id);

    async Task<(HttpClient Http, int Outlet)> As(string user)
    {
        var http = await factory.As(user);
        return (http, (await http.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id);
    }

    static async Task<bool> OnMenu(HttpClient http, int outlet, int id) =>
        (await http.GetFromJsonAsync<List<OutletMenuItemDto>>($"/api/outlets/{outlet}/menu", Json))!.Any(m => m.Id == id);

    [Fact]
    public async Task A_new_dish_reaches_outlets_with_its_price_allergens_and_diet()
    {
        var hq = await factory.As("hq");
        var id = await Add(hq, new { name = "  Veg momo ", category = " Momo ", prices = Both(), allergens = new[] { "gluten", "Soy" }, diet = "Vegan" });

        var (cashier, outlet) = await As("thamel.cashier");
        var item = (await cashier.GetFromJsonAsync<List<OutletMenuItemDto>>($"/api/outlets/{outlet}/menu", Json))!.Single(m => m.Id == id);
        Assert.Equal(("Veg momo", "Momo", 220m, "NPR", "Vegan"), (item.Name, item.Category, item.Price, item.Currency, item.Diet));
        Assert.Equal(["Gluten", "Soy"], item.Allergens!);
    }

    [Fact]
    public async Task Wrong_dish_details_are_refused()
    {
        var hq = await factory.As("hq");
        async Task Refused(object dish) => Assert.Equal(HttpStatusCode.BadRequest, (await hq.PostAsJsonAsync("/api/menu", dish, Json)).StatusCode);
        await Refused(new { name = " ", category = "Momo", prices = Both() });
        await Refused(new { name = "Jhol momo", category = "", prices = Both() });
        await Refused(new { name = new string('x', 81), category = "Momo", prices = Both() });
        await Refused(new { name = "Jhol momo", category = new string('x', 41), prices = Both() });
        await Refused(new { name = "Jhol momo", category = "Momo", prices = Both(np: 0) });
        await Refused(new { name = "Jhol momo", category = "Momo", prices = Both(np: 1_000_001) });
        await Refused(new { name = "Jhol momo", category = "Momo", prices = new Dictionary<string, decimal> { ["NP"] = 220 } });
        await Refused(new { name = "Jhol momo", category = "Momo" });
        await Refused(new { name = "Jhol momo", category = "Momo", prices = Both(), allergens = new[] { "Kryptonite" } });
        await Refused(new { name = "Jhol momo", category = "Momo", prices = Both(), diet = "Keto" });
        // Packaged products have labels and stock of their own, so they are made on the Ready to Cook page.
        await Refused(new { name = "Jhol momo", category = "ready to cook", prices = Both() });
        Assert.DoesNotContain((await hq.GetFromJsonAsync<List<CentralMenuItemDto>>("/api/menu", Json))!, m => m.Name == "Jhol momo");
    }

    [Fact]
    public async Task The_same_dish_is_not_added_twice()
    {
        var hq = await factory.As("hq");
        await Add(hq, new { name = "Thukpa", category = "Noodles", prices = Both() });
        Assert.Equal(HttpStatusCode.Conflict, (await hq.PostAsJsonAsync("/api/menu", new { name = "thukpa", category = "Noodles", prices = Both() }, Json)).StatusCode);
    }

    [Fact]
    public async Task Renaming_a_dish_keeps_the_old_name_on_past_orders()
    {
        var hq = await factory.As("hq");
        var id = await Add(hq, new { name = "Sel roti", category = "Snacks", prices = Both() });
        var (cashier, outlet) = await As("thamel.cashier");
        var sold = await Sell(cashier, outlet, id);

        Assert.Equal(HttpStatusCode.NoContent, (await hq.PutAsJsonAsync($"/api/menu/{id}", new { name = " Sel roti set ", category = "Breakfast" })).StatusCode);
        var dish = await Dish(hq, id);
        Assert.Equal(("Sel roti set", "Breakfast"), (dish.Name, dish.Category));
        Assert.Equal("Sel roti", await LineName(sold));

        Assert.Equal(HttpStatusCode.NoContent, (await hq.PutAsJsonAsync($"/api/menu/{id}", new { name = "SEL ROTI SET", category = "Breakfast" })).StatusCode); // its own name is not a clash
        Assert.Equal(HttpStatusCode.Conflict, (await hq.PutAsJsonAsync($"/api/menu/{id}", new { name = "cold coffee", category = "Drinks" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await hq.PutAsJsonAsync($"/api/menu/{id}", new { name = "", category = "Drinks" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await hq.PutAsJsonAsync("/api/menu/999999", new { name = "Nothing", category = "Drinks" })).StatusCode);
    }

    [Fact]
    public async Task A_dish_taken_off_the_menu_stops_selling_keeps_its_sales_and_can_come_back()
    {
        var hq = await factory.As("hq");
        var id = await Add(hq, new { name = "Yomari", category = "Sweets", prices = Both() });
        var (cashier, outlet) = await As("thamel.cashier");
        var sold = await Sell(cashier, outlet, id);

        Assert.Equal(HttpStatusCode.NoContent, (await hq.PutAsJsonAsync($"/api/menu/{id}/active", new { active = false })).StatusCode);
        Assert.False((await Dish(hq, id)).Active);
        Assert.False(await OnMenu(cashier, outlet, id));
        Assert.Equal(HttpStatusCode.BadRequest, (await Order(cashier, outlet, id)).StatusCode);
        Assert.Equal("Yomari", await LineName(sold));
        var sales = (await hq.GetFromJsonAsync<JsonElement>("/api/reports/sales")).GetProperty("topItems").EnumerateArray().Select(i => i.GetProperty("name").GetString());
        Assert.Contains("Yomari", sales);

        Assert.Equal(HttpStatusCode.NoContent, (await hq.PutAsJsonAsync($"/api/menu/{id}/active", new { active = true })).StatusCode);
        Assert.True(await OnMenu(cashier, outlet, id));
        Assert.Equal(HttpStatusCode.NotFound, (await hq.PutAsJsonAsync("/api/menu/999999/active", new { active = false })).StatusCode);
    }

    [Fact]
    public async Task Only_head_office_changes_the_menu()
    {
        var hq = await factory.As("hq");
        var id = (await hq.GetFromJsonAsync<List<CentralMenuItemDto>>("/api/menu", Json))!.First().Id;
        foreach (var user in new[] { "thamel.manager", "thamel.cook", "thamel.cashier" })
        {
            var http = await factory.As(user);
            Assert.Equal(HttpStatusCode.Forbidden, (await http.PostAsJsonAsync("/api/menu", new { name = "Mine", category = "Mine", prices = Both() })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await http.PutAsJsonAsync($"/api/menu/{id}", new { name = "Mine", category = "Mine" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await http.PutAsJsonAsync($"/api/menu/{id}/active", new { active = false })).StatusCode);
        }
    }

    [Fact]
    public async Task Packaged_products_are_changed_on_their_own_page()
    {
        var hq = await factory.As("hq");
        int id;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDb>();
            var item = new Domain.MenuItem { Name = "Momo pack", Category = ReadyToCook.Category };
            var pack = new Domain.Ingredient { Name = "Momo pack", Unit = "pack" };
            db.AddRange(item, pack);
            await db.SaveChangesAsync();
            db.RtcProducts.Add(new Domain.RtcProduct { Sku = "RTC-900", MenuItemId = item.Id, IngredientId = pack.Id, NetQuantity = "500 g", IngredientsText = "Flour" });
            await db.SaveChangesAsync();
            id = item.Id;
        }
        Assert.Equal(HttpStatusCode.Conflict, (await hq.PutAsJsonAsync($"/api/menu/{id}", new { name = "Other pack", category = "Momo" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await hq.PutAsJsonAsync($"/api/menu/{id}/active", new { active = false })).StatusCode);
    }

    static Task<HttpResponseMessage> Order(HttpClient http, int outlet, int dish) =>
        http.PostAsJsonAsync($"/api/outlets/{outlet}/orders", new { type = "Takeaway", paymentMethod = "Cash", lines = new[] { new { menuItemId = dish, quantity = 1 } } }, Json);

    static async Task<int> Sell(HttpClient http, int outlet, int dish)
    {
        var res = await Order(http, outlet, dish);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
    }

    async Task<string> LineName(int order)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDb>().OrderLines.Where(l => l.OrderId == order).Select(l => l.Name).SingleAsync();
    }
}

/// <summary>A restaurant in one country is only asked for that country's price.</summary>
[Collection("db")]
public class OneCountryMenuTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task A_Nepal_only_restaurant_adds_a_dish_with_a_Nepal_price()
    {
        using (var scope = factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AppDb>().Outlets.Where(o => o.CountryCode == "IN").ExecuteUpdateAsync(s => s.SetProperty(o => o.CountryCode, "NP"));
        var hq = await factory.As("hq");
        Assert.Equal(HttpStatusCode.Created, (await hq.PostAsJsonAsync("/api/menu", new { name = "Dal bhat", category = "Thali", prices = new Dictionary<string, decimal> { ["NP"] = 350 } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await hq.PostAsJsonAsync("/api/menu", new { name = "Dal bhat 2", category = "Thali", prices = new Dictionary<string, decimal> { ["IN"] = 200 } })).StatusCode);
    }
}
