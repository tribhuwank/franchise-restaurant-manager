using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Domain;
using Franchise.Api.Features;

namespace Franchise.Api.Tests;

[Collection("db")]
public class MapAreaTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public void Points_inside_and_outside_a_drawn_area()
    {
        double[][] square = [[27.0, 85.0], [27.0, 85.1], [27.1, 85.1], [27.1, 85.0]];
        Assert.True(Areas.Inside(square, 27.05, 85.05));
        Assert.False(Areas.Inside(square, 27.15, 85.05));
        Assert.Equal("Draw the area with 3 to 60 points.", Areas.Clean([[27, 85], [27.1, 85]]).Error);
    }

    [Fact]
    public async Task A_shared_spot_picks_the_area_it_is_in_and_the_charge_grows_with_distance()
    {
        // Connaught Place sits at 28.6315, 77.2167 in the demo data.
        var manager = await factory.As("connaughtplace.manager");
        var outlet = (await manager.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        var zones = (await manager.GetFromJsonAsync<List<ZoneDto>>($"/api/outlets/{outlet}/delivery-zones", Json))!;
        var near = zones.Single(z => z.Name == "Within 3 km");
        var far = zones.Single(z => z.Name == "3 to 6 km");
        // Near: a box about 2 km each way. Far: anything up to 6 km by road, ₹5 a km on top of its charge.
        double[][] box = [[28.6135, 77.1967], [28.6135, 77.2367], [28.6495, 77.2367], [28.6495, 77.1967]];
        var saved = (await (await manager.PutAsJsonAsync($"/api/outlets/{outlet}/delivery-zones/{near.Id}",
            new { near.Name, near.Fee, near.MinOrder, near.Minutes, near.Active, sortOrder = 1, shape = box }, Json)).Content.ReadFromJsonAsync<ZoneDto>(Json))!;
        Assert.Equal(4, saved.Shape!.Count);
        (await manager.PutAsJsonAsync($"/api/outlets/{outlet}/delivery-zones/{far.Id}",
            new { far.Name, far.Fee, far.MinOrder, far.Minutes, far.Active, sortOrder = 2, maxKm = 6.0, feePerKm = 5 }, Json)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PutAsJsonAsync($"/api/outlets/{outlet}/delivery-zones/{far.Id}",
            new { far.Name, far.Fee, far.MinOrder, far.Minutes, far.Active, shape = new[] { new[] { 28.6, 77.2 }, new[] { 28.7, 77.3 } } }, Json)).StatusCode);

        var anon = factory.CreateClient();
        var shop = (await anon.GetFromJsonAsync<ShopOutlet>($"/api/shop/outlets/{outlet}", Json))!;
        Assert.Equal(28.6315, shop.Latitude);
        Assert.NotNull(shop.Zones.Single(z => z.Id == near.Id).Shape);
        var item = shop.Menu.MaxBy(m => m.Price)!;
        async Task<ShopQuote> Quote(double lat, double lng) => (await (await anon.PostAsJsonAsync($"/api/shop/outlets/{outlet}/quote",
            new { lines = new[] { new { menuItemId = item.Id, quantity = 4 } }, latitude = lat, longitude = lng }, Json)).Content.ReadFromJsonAsync<ShopQuote>(Json))!;

        var inBox = await Quote(28.6400, 77.2167);
        Assert.Equal((near.Id, near.Fee), (inBox.ZoneId, inBox.DeliveryFee));
        var outside = await Quote(28.6315, 77.2567); // about 3.9 km east, 5.5 km by road
        Assert.Equal(far.Id, outside.ZoneId);
        Assert.Equal(far.Fee + Math.Round(5 * (decimal)outside.Km!.Value, 0, MidpointRounding.AwayFromZero), outside.DeliveryFee);
        var tooFar = await Quote(28.70, 77.2167);
        Assert.Null(tooFar.ZoneId);
        Assert.StartsWith("We don't deliver to that spot", tooFar.Problem);

        // Ordering: the spot decides the area; a picked area that doesn't contain the spot is refused.
        object Body(int? zone, double lat, double lng, string phone) => new
        {
            type = "Delivery", name = "Ravi Kumar", phone, paymentMethod = "Cash", zoneId = zone, address = "Barakhamba Road 4", latitude = lat, longitude = lng,
            lines = new[] { new { menuItemId = item.Id, quantity = 4 } },
        };
        var placed = await anon.PostAsJsonAsync($"/api/shop/outlets/{outlet}/orders", Body(null, 28.6315, 77.2567, "9811000001"), Json);
        Assert.Equal(HttpStatusCode.Created, placed.StatusCode);
        Assert.Equal(outside.DeliveryFee, (await placed.Content.ReadFromJsonAsync<Track>(Json))!.DeliveryFee);
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync($"/api/shop/outlets/{outlet}/orders", Body(near.Id, 28.6315, 77.2567, "9811000002"), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync($"/api/shop/outlets/{outlet}/orders", Body(null, 28.70, 77.2167, "9811000003"), Json)).StatusCode);
    }
}
