using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Franchise.Api.Tests;

/// <summary>Dish cards show a photo: a stock one for common dishes, or the restaurant's own.</summary>
[Collection("db")]
public class DishPhotoTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4];

    static MultipartFormDataContent File(byte[] bytes)
    {
        var part = new ByteArrayContent(bytes);
        part.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        return new MultipartFormDataContent { { part, "file", "dish.jpg" } };
    }

    static async Task<CentralMenuItemDto> Dish(HttpClient hq, string name) =>
        (await hq.GetFromJsonAsync<List<CentralMenuItemDto>>("/api/menu", Json))!.Single(m => m.Name == name);

    static async Task<string?> OnTill(HttpClient cashier, string name)
    {
        var outlet = (await cashier.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        return (await cashier.GetFromJsonAsync<List<OutletMenuItemDto>>($"/api/outlets/{outlet}/menu", Json))!.Single(m => m.Name == name).PhotoUrl;
    }

    [Fact]
    public async Task Every_dish_on_the_starting_menu_has_a_stock_photo_that_opens()
    {
        var hq = await factory.As("hq");
        var anyone = factory.CreateClient();
        foreach (var name in new[] { "Classic veg burger", "Crispy chicken burger", "Paneer tikka burger", "Margherita pizza", "Chicken tikka pizza",
            "Chicken biryani bowl", "Paneer rice bowl", "Peri peri fries", "Cold coffee" })
        {
            var dish = await Dish(hq, name);
            Assert.True(dish.PhotoIsSample, name);
            var res = await anyone.GetAsync(dish.PhotoUrl);
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
            Assert.Equal("image/jpeg", res.Content.Headers.ContentType!.MediaType);
            Assert.InRange((await res.Content.ReadAsByteArrayAsync()).Length, 5_000, 200_000);
        }
    }

    static async Task<string?> OnShop(HttpClient anyone, string name)
    {
        var outlet = (await anyone.GetFromJsonAsync<List<ShopOutletSummary>>("/api/shop/outlets", Json))!.Single(o => o.Name == "Thamel").Id;
        return (await anyone.GetFromJsonAsync<ShopOutlet>($"/api/shop/outlets/{outlet}", Json))!.Menu.Single(m => m.Name == name).PhotoUrl;
    }

    [Fact]
    public async Task Head_offices_own_photo_replaces_the_stock_one_and_can_be_removed()
    {
        var (hq, cashier, anyone) = (await factory.As("hq"), await factory.As("thamel.cashier"), factory.CreateClient());
        var id = (await Dish(hq, "Cold coffee")).Id;
        Assert.Equal((await Dish(hq, "Cold coffee")).PhotoUrl, await OnShop(anyone, "Cold coffee"));

        (await hq.PostAsync($"/api/menu/{id}/photo", File(Jpeg))).EnsureSuccessStatusCode();
        var first = await Dish(hq, "Cold coffee");
        Assert.False(first.PhotoIsSample);
        Assert.Equal(first.PhotoUrl, await OnTill(cashier, "Cold coffee"));
        Assert.Equal(first.PhotoUrl, await OnShop(anyone, "Cold coffee"));
        Assert.Equal(Jpeg, await anyone.GetByteArrayAsync(first.PhotoUrl));

        // A new one has a new address, and the old file is gone.
        (await hq.PostAsync($"/api/menu/{id}/photo", File(Jpeg))).EnsureSuccessStatusCode();
        var second = await Dish(hq, "Cold coffee");
        Assert.NotEqual(first.PhotoUrl, second.PhotoUrl);
        Assert.Equal(HttpStatusCode.NotFound, (await anyone.GetAsync(first.PhotoUrl)).StatusCode);

        // Removed means no photo at all: the stock one doesn't come back.
        (await hq.DeleteAsync($"/api/menu/{id}/photo")).EnsureSuccessStatusCode();
        Assert.Null(await OnTill(cashier, "Cold coffee"));
        Assert.Null(await OnShop(anyone, "Cold coffee"));
        Assert.Equal(HttpStatusCode.NotFound, (await anyone.GetAsync(second.PhotoUrl)).StatusCode);
    }

    [Fact]
    public async Task Customers_are_told_which_photos_are_stock_photos()
    {
        var (hq, anyone) = (await factory.As("hq"), factory.CreateClient());
        var outlet = (await hq.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.First(o => o.CountryCode == "NP").Id;
        async Task<ShopMenuItem> Seen(string name) =>
            (await anyone.GetFromJsonAsync<JsonElement>($"/api/shop/outlets/{outlet}", Json)).GetProperty("menu").Deserialize<List<ShopMenuItem>>(Json)!.Single(m => m.Name == name);

        var stock = await Seen("Peri peri fries");
        Assert.NotNull(stock.PhotoUrl);
        Assert.True(stock.PhotoIsSample);

        (await hq.PostAsync($"/api/menu/{stock.Id}/photo", File(Jpeg))).EnsureSuccessStatusCode();
        var own = await Seen("Peri peri fries");
        Assert.NotEqual(stock.PhotoUrl, own.PhotoUrl);
        Assert.False(own.PhotoIsSample);

        (await hq.DeleteAsync($"/api/menu/{stock.Id}/photo")).EnsureSuccessStatusCode();
        Assert.Null((await Seen("Peri peri fries")).PhotoUrl);
    }

    [Fact]
    public async Task Only_head_office_sends_photos_and_only_real_pictures()
    {
        var (hq, manager) = (await factory.As("hq"), await factory.As("thamel.manager"));
        var id = (await Dish(hq, "Margherita pizza")).Id;
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PostAsync($"/api/menu/{id}/photo", File(Jpeg))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await hq.PostAsync($"/api/menu/{id}/photo", File("<svg onload='x'/>"u8.ToArray()))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await hq.PostAsync("/api/menu/999999/photo", File(Jpeg))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await factory.CreateClient().GetAsync("/api/shop/dish-photos/..%2Fappsettings.json")).StatusCode);
    }
}
