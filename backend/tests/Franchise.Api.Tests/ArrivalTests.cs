using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Franchise.Api.Tests;

/// <summary>A rider marks an order delivered at the customer's address, or says why not.</summary>
[Collection("db")]
public class ArrivalTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    const double Lat = 28.2200, Lng = 83.9586;
    const double Metre = 1 / 111_195.0; // of latitude

    /// <summary>An order that has left with the Lakeside rider.</summary>
    async Task<(HttpClient Rider, string List, int Id, decimal Cash)> OnTheWay(bool pin = true)
    {
        var manager = await factory.As("lakeside.manager");
        var outlet = (await manager.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        var item = (await manager.GetFromJsonAsync<List<OutletMenuItemDto>>($"/api/outlets/{outlet}/menu", Json))!.First(m => m.Available);
        var zone = (await manager.GetFromJsonAsync<List<ZoneDto>>($"/api/outlets/{outlet}/delivery-zones", Json))!.First();
        var placed = await manager.PostAsJsonAsync($"/api/outlets/{outlet}/orders", new
        {
            type = "Delivery", paymentMethod = "Cash", deliveryZoneId = zone.Id, deliveryAddress = "Lakeside Road 6", customerPhone = "9846000009", customerName = "Asha",
            deliveryLatitude = pin ? Lat : (double?)null, deliveryLongitude = pin ? Lng : (double?)null,
            lines = new[] { new { menuItemId = item.Id, quantity = 3 } },
        }, Json);
        Assert.Equal(HttpStatusCode.Created, placed.StatusCode);
        var order = (await placed.Content.ReadFromJsonAsync<OrderDto>(Json))!;
        var cook = await factory.As("lakeside.cook");
        await cook.PostAsync($"/api/outlets/{outlet}/orders/{order.Id}/advance", null);
        await cook.PostAsync($"/api/outlets/{outlet}/orders/{order.Id}/advance", null);
        var rider = await factory.As("lakeside.rider");
        var list = $"/api/outlets/{outlet}/deliveries";
        var job = (await rider.GetFromJsonAsync<List<DeliveryDto>>(list, Json))!.Single(d => d.OrderId == order.Id);
        (await rider.PostAsJsonAsync($"{list}/{job.Id}/assign", new { }, Json)).EnsureSuccessStatusCode();
        (await rider.PostAsync($"{list}/{job.Id}/pickup", null)).EnsureSuccessStatusCode();
        return (rider, list, job.Id, job.CashToCollect);
    }

    static Task<HttpResponseMessage> Deliver(HttpClient who, string list, int id, decimal cash, double? metresAway = null, string? reason = null) =>
        who.PostAsJsonAsync($"{list}/{id}/delivered", new
        {
            cashCollected = cash, latitude = metresAway is double m ? Lat + m * Metre : (double?)null, longitude = metresAway is null ? (double?)null : Lng, reason,
        }, Json);

    static async Task<DeliveryDto> Saved(HttpClient who, string list, int id) => (await who.GetFromJsonAsync<List<DeliveryDto>>(list, Json))!.Single(d => d.Id == id);

    [Fact]
    public async Task A_rider_at_the_address_marks_it_delivered_without_a_reason()
    {
        var (rider, list, id, cash) = await OnTheWay();
        Assert.Equal(100, (await Saved(rider, list, id)).DeliverWithin);
        Assert.Equal(HttpStatusCode.OK, (await Deliver(rider, list, id, cash, 80)).StatusCode);
        var done = await Saved(rider, list, id);
        Assert.Equal("Delivered", done.Status);
        Assert.InRange(done.AwayMeters!.Value, 79, 81);
        Assert.Null(done.AwayReason);
    }

    [Fact]
    public async Task A_rider_far_away_needs_a_reason_and_the_manager_sees_it()
    {
        var (rider, list, id, cash) = await OnTheWay();
        var refused = await Deliver(rider, list, id, cash, 600);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("600 m from the customer", await refused.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, (await Deliver(rider, list, id, cash, 600, "  ")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Deliver(rider, list, id, cash, 600, new string('x', 201))).StatusCode);
        Assert.Equal("OnTheWay", (await Saved(rider, list, id)).Status);

        Assert.Equal(HttpStatusCode.OK, (await Deliver(rider, list, id, cash, 600, " Map pin is wrong ")).StatusCode);
        var seen = await Saved(await factory.As("lakeside.manager"), list, id);
        Assert.Equal("Map pin is wrong", seen.AwayReason);
        Assert.InRange(seen.AwayMeters!.Value, 598, 602);
    }

    [Theory]
    [InlineData(true, null)] // the phone gave no position
    [InlineData(false, 0.0)] // the customer gave no pin
    public async Task Without_a_position_or_a_pin_a_reason_is_needed(bool pin, double? metresAway)
    {
        var (rider, list, id, cash) = await OnTheWay(pin);
        Assert.Equal(HttpStatusCode.BadRequest, (await Deliver(rider, list, id, cash, metresAway)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Deliver(rider, list, id, cash, metresAway, "Handed to the customer")).StatusCode);
        var done = await Saved(rider, list, id);
        Assert.Null(done.AwayMeters);
        Assert.Equal("Handed to the customer", done.AwayReason);
    }

    [Fact]
    public async Task A_manager_can_finish_it_from_the_outlet()
    {
        var (_, list, id, cash) = await OnTheWay();
        Assert.Equal(HttpStatusCode.OK, (await Deliver(await factory.As("lakeside.manager"), list, id, cash)).StatusCode);
    }

    [Fact]
    public async Task Head_office_changes_the_distance_or_switches_the_check_off()
    {
        var hq = await factory.As("hq");
        async Task Set(string value) =>
            (await hq.PutAsJsonAsync("/api/settings", new { values = new[] { new { key = "rider.deliverWithin", scope = "", value } } }, Json)).EnsureSuccessStatusCode();
        var (rider, list, id, cash) = await OnTheWay();
        try
        {
            await Set("50");
            Assert.Equal(HttpStatusCode.BadRequest, (await Deliver(rider, list, id, cash, 80)).StatusCode);
            await Set("0");
            Assert.Equal(0, (await Saved(rider, list, id)).DeliverWithin);
            Assert.Equal(HttpStatusCode.OK, (await Deliver(rider, list, id, cash)).StatusCode);
        }
        finally { await Set("100"); }
    }
}
