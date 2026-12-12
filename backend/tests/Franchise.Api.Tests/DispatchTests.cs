using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Features;

namespace Franchise.Api.Tests;

[Collection("db")]
public class DispatchTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public async Task Deliveries_go_to_free_riders_on_duty_who_can_hand_them_back()
    {
        var manager = await factory.As("thamel.manager");
        var outlet = (await manager.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        var zone = (await manager.GetFromJsonAsync<List<ZoneDto>>($"/api/outlets/{outlet}/delivery-zones", Json))!.Single(z => z.Name == "Within 3 km");
        var item = (await manager.GetFromJsonAsync<List<OutletMenuItemDto>>($"/api/outlets/{outlet}/menu", Json))!.First(m => m.Available);
        var cashier = await factory.As("thamel.cashier");
        var cook = await factory.As("thamel.cook");
        async Task<OrderDto> Place(string phone) => (await (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/orders", new
        {
            type = "Delivery", paymentMethod = "Cash", deliveryZoneId = zone.Id, deliveryAddress = "Jyatha Marg 12", customerPhone = phone,
            lines = new[] { new { menuItemId = item.Id, quantity = 2 } },
        }, Json)).Content.ReadFromJsonAsync<OrderDto>(Json))!;
        async Task<List<DeliveryDto>> Jobs() => (await manager.GetFromJsonAsync<List<DeliveryDto>>($"/api/outlets/{outlet}/deliveries", Json))!;

        // A second rider, signed in with the password they chose.
        (await manager.PostAsJsonAsync("/api/users", new { username = "thamel.rider2", displayName = "Bikash Tamang", password = "Start-pass-99", role = "Rider", outletId = outlet }, Json)).EnsureSuccessStatusCode();
        var r2 = await factory.As("thamel.rider2", "Start-pass-99");
        var fresh = (await (await r2.PostAsJsonAsync("/api/auth/password", new { currentPassword = "Start-pass-99", newPassword = "Riding-Bikash-26" }, Json))
            .Content.ReadFromJsonAsync<LoginResponse>(Json))!;
        r2 = factory.CreateClient();
        r2.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", fresh.Token);
        var r1 = await factory.As("thamel.rider");

        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.PutAsJsonAsync($"/api/outlets/{outlet}/dispatch", new { on = true }, Json)).StatusCode);
        (await manager.PutAsJsonAsync($"/api/outlets/{outlet}/dispatch", new { on = true }, Json)).EnsureSuccessStatusCode();
        var a = await Place("9841000001");
        var b = await Place("9841000002");
        Assert.All((await Jobs()).Where(j => j.OrderId == a.Id || j.OrderId == b.Id), j => Assert.Equal("Waiting", j.Status)); // nobody on duty

        (await r1.PutAsJsonAsync($"/api/outlets/{outlet}/duty", new { onDuty = true }, Json)).EnsureSuccessStatusCode();
        var jobs = await Jobs();
        Assert.All(jobs.Where(j => j.OrderId == a.Id || j.OrderId == b.Id), j => { Assert.Equal("Assigned", j.Status); Assert.Equal("Thamel rider", j.RiderName); Assert.True(j.AutoAssigned); });

        (await r2.PutAsJsonAsync($"/api/outlets/{outlet}/duty", new { onDuty = true }, Json)).EnsureSuccessStatusCode();
        var c = await Place("9841000003");
        var third = (await Jobs()).Single(j => j.OrderId == c.Id);
        Assert.Equal("Bikash Tamang", third.RiderName); // Thamel rider already has two

        // Bikash hands it back; Thamel rider is full, so it waits, and isn't offered to Bikash again.
        (await r2.PostAsync($"/api/outlets/{outlet}/deliveries/{third.Id}/decline", null)).EnsureSuccessStatusCode();
        Assert.Equal("Waiting", (await Jobs()).Single(j => j.OrderId == c.Id).Status);
        Assert.Equal(0, (await (await cashier.PostAsync($"/api/outlets/{outlet}/deliveries/auto-assign", null)).Content.ReadFromJsonAsync<AssignedCount>(Json))!.Assigned);
        Assert.Equal(HttpStatusCode.Conflict, (await r1.PutAsJsonAsync($"/api/outlets/{outlet}/duty", new { onDuty = false }, Json)).StatusCode);
        var riders = (await manager.GetFromJsonAsync<List<RiderDto>>($"/api/outlets/{outlet}/riders", Json))!;
        Assert.All(riders, r => Assert.True(r.OnDuty));

        // Thamel rider delivers both and is then given the third.
        foreach (var o in new[] { a, b })
        {
            await cook.PostAsync($"/api/outlets/{outlet}/orders/{o.Id}/advance", null);
            await cook.PostAsync($"/api/outlets/{outlet}/orders/{o.Id}/advance", null);
        }
        foreach (var j in (await Jobs()).Where(j => j.OrderId == a.Id || j.OrderId == b.Id))
            (await r1.PostAsync($"/api/outlets/{outlet}/deliveries/{j.Id}/pickup", null)).EnsureSuccessStatusCode();
        Assert.Equal(0, (await (await cashier.PostAsync($"/api/outlets/{outlet}/deliveries/auto-assign", null)).Content.ReadFromJsonAsync<AssignedCount>(Json))!.Assigned); // on the road
        foreach (var j in (await Jobs()).Where(j => j.OrderId == a.Id || j.OrderId == b.Id))
            (await r1.PostAsJsonAsync($"/api/outlets/{outlet}/deliveries/{j.Id}/delivered", new { cashCollected = j.CashToCollect }, Json)).EnsureSuccessStatusCode();
        Assert.Equal("Thamel rider", (await Jobs()).Single(j => j.OrderId == c.Id).RiderName);

        // With automatic assignment off, deliveries wait for a person.
        (await manager.PutAsJsonAsync($"/api/outlets/{outlet}/dispatch", new { on = false }, Json)).EnsureSuccessStatusCode();
        var d = await Place("9841000004");
        Assert.Equal("Waiting", (await Jobs()).Single(j => j.OrderId == d.Id).Status);
        Assert.False((await r2.GetFromJsonAsync<DispatchSettings>($"/api/outlets/{outlet}/dispatch", Json))!.AutoAssign);
        (await r2.PutAsJsonAsync($"/api/outlets/{outlet}/duty", new { onDuty = false }, Json)).EnsureSuccessStatusCode();
        Assert.False((await r2.GetFromJsonAsync<DutyDto>($"/api/outlets/{outlet}/duty", Json))!.OnDuty);
    }
}
