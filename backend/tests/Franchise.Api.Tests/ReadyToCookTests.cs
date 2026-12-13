using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Features;

namespace Franchise.Api.Tests;

[Collection("db")]
public class ReadyToCookTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public void Barcodes_are_valid_in_store_ean13() => Assert.Equal("2000000000015", ReadyToCook.Barcode(1));

    [Fact]
    public async Task A_product_is_made_in_the_kitchen_delivered_sold_at_the_till_and_has_a_public_cooking_page()
    {
        var hq = await factory.As("hq");
        var body = new { name = "Himalayan khichdi kit", netQuantity = "500 g", description = "Rice, lentils and spices for 4", ingredientsText = "Rice (60%), moong dal (30%), spices",
            allergens = (string?)null, veg = true, storage = "Cool, dry place", cookingSteps = "Rinse. Add 1.2 L water. Pressure cook 3 whistles.", cookMinutes = 20, serves = 4,
            priceNP = 450m, priceIN = (decimal?)null, active = true };
        Assert.Equal(HttpStatusCode.BadRequest, (await hq.PostAsJsonAsync("/api/ready-to-cook", body with { ingredientsText = "" }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.As("thamel.manager")).PostAsJsonAsync("/api/ready-to-cook", body, Json)).StatusCode);
        var res = await hq.PostAsJsonAsync("/api/ready-to-cook", body, Json);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var p = (await res.Content.ReadFromJsonAsync<RtcDto>(Json))!;
        Assert.StartsWith("RTC-", p.Sku);
        Assert.Equal(13, p.Barcode.Length);
        Assert.Equal(HttpStatusCode.BadRequest, (await hq.PostAsJsonAsync("/api/ready-to-cook", body, Json)).StatusCode); // same name

        // On Thamel's website menu (Nepal price), not on Delhi's (no India price).
        var web = factory.CreateClient();
        var manager = await factory.As("thamel.manager");
        var thamel = (await manager.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        var delhi = (await (await factory.As("connaughtplace.manager")).GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        Assert.Contains((await web.GetFromJsonAsync<ShopOutlet>($"/api/shop/outlets/{thamel}", Json))!.Menu, m => m.Id == p.MenuItemId && m.Category == "Ready to Cook" && m.Price == 450);
        Assert.DoesNotContain((await web.GetFromJsonAsync<ShopOutlet>($"/api/shop/outlets/{delhi}", Json))!.Menu, m => m.Id == p.MenuItemId);

        // The central kitchen makes a batch; the outlet orders and receives packs.
        var k = (await (await hq.PostAsJsonAsync("/api/kitchens", new { name = "Kathmandu kitchen", city = "Kathmandu", countryCode = "NP", prefix = "KTM" }, Json)).Content.ReadFromJsonAsync<KitchenSummaryDto>(Json))!;
        var rice = (await hq.GetFromJsonAsync<List<JsonElement>>("/api/ingredients", Json))!.First(i => i.GetProperty("unit").GetString() == "kg").GetProperty("id").GetInt32();
        (await hq.PutAsJsonAsync("/api/kitchens/recipes", new { ingredientId = p.IngredientId, batchYield = 20, shelfLifeDays = 180, lines = new[] { new { ingredientId = rice, quantity = 10m } } }, Json)).EnsureSuccessStatusCode();
        (await hq.PostAsJsonAsync($"/api/kitchens/{k.Id}/goods-in", new { ingredientId = rice, quantity = 10, unitCost = 100 }, Json)).EnsureSuccessStatusCode();
        (await hq.PostAsJsonAsync($"/api/kitchens/{k.Id}/batches", new { ingredientId = p.IngredientId, batches = 1 }, Json)).EnsureSuccessStatusCode();
        var list = (await hq.GetFromJsonAsync<List<RtcDto>>("/api/ready-to-cook", Json))!;
        var batch = Assert.Single(list.Single(x => x.Id == p.Id).Batches);
        Assert.Equal(180, batch.DaysLeft);
        Assert.True(list.Single(x => x.Id == p.Id).HasKitchenRecipe);
        Assert.Equal(20, list.Single(x => x.Id == p.Id).KitchenStock); // packs waiting in good batches
        var po = (await (await manager.PostAsJsonAsync($"/api/outlets/{thamel}/purchase-orders", new { ingredientId = p.IngredientId, quantity = 5 }, Json)).Content.ReadFromJsonAsync<PurchaseOrderDto>(Json))!;
        (await hq.PostAsJsonAsync($"/api/kitchens/{k.Id}/deliveries", new { outletId = thamel, lines = new[] { new { ingredientId = p.IngredientId, quantity = 5m, purchaseOrderId = (int?)po.Id } } }, Json)).EnsureSuccessStatusCode();
        var del = (await manager.GetFromJsonAsync<OutletKitchenDeliveriesDto>($"/api/outlets/{thamel}/kitchen-deliveries", Json))!.Deliveries.Single();
        (await manager.PostAsJsonAsync($"/api/outlets/{thamel}/kitchen-deliveries/{del.Id}/receive", new { }, Json)).EnsureSuccessStatusCode();
        Assert.Equal(5, (await hq.GetFromJsonAsync<List<RtcDto>>("/api/ready-to-cook", Json))!.Single(x => x.Id == p.Id).OutletStock);

        // Selling two at the till takes two packs off the shelf.
        var cashier = await factory.As("thamel.cashier");
        (await cashier.PostAsJsonAsync($"/api/outlets/{thamel}/orders", new { type = "Takeaway", paymentMethod = "Cash", lines = new[] { new { menuItemId = p.MenuItemId, quantity = 2 } } }, Json)).EnsureSuccessStatusCode();
        var after = (await hq.GetFromJsonAsync<List<RtcDto>>("/api/ready-to-cook", Json))!.Single(x => x.Id == p.Id);
        Assert.Equal(3, after.OutletStock);
        Assert.Equal(2, after.SoldLast30Days);

        var page = (await web.GetFromJsonAsync<RtcPublic>($"/api/shop/ready-to-cook/{p.Sku}", Json))!;
        Assert.Equal("Himalayan khichdi kit", page.Name);
        Assert.Equal(20, page.CookMinutes);
    }
}
