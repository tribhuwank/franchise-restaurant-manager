using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Domain;

namespace Franchise.Api.Tests;

[Collection("db")]
public class KitchenLinkTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public void Only_private_wifi_addresses_are_accepted()
    {
        Assert.Equal("192.168.1.20:8899", KitchenLink.Clean(" 192.168.1.20:8899 "));
        Assert.Equal("10.0.0.5:8899", KitchenLink.Clean("10.0.0.5:8899"));
        Assert.Equal("172.20.1.1:9000", KitchenLink.Clean("172.20.1.1:9000"));
        Assert.Null(KitchenLink.Clean("8.8.8.8:8899"));
        Assert.Null(KitchenLink.Clean("192.168.1.20"));
        Assert.Null(KitchenLink.Clean("192.168.1.20:80"));
        Assert.Null(KitchenLink.Clean("evil.example.com:8899"));
    }

    [Fact]
    public async Task Kitchen_tablet_shares_its_address_and_catches_up_with_what_it_did_offline()
    {
        var cook = await factory.As("thamel.cook");
        var cashier = await factory.As("thamel.cashier");
        var otherCook = await factory.As("lakeside.cook");
        var outlet = (await cook.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;

        Assert.Equal(HttpStatusCode.Forbidden, (await otherCook.GetAsync($"/api/outlets/{outlet}/kitchen-link")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.PutAsJsonAsync($"/api/outlets/{outlet}/kitchen-link", new { address = "192.168.1.20:8899" }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await cook.PutAsJsonAsync($"/api/outlets/{outlet}/kitchen-link", new { address = "8.8.8.8:8899" }, Json)).StatusCode);
        (await cook.PutAsJsonAsync($"/api/outlets/{outlet}/kitchen-link", new { address = "192.168.1.20:8899" }, Json)).EnsureSuccessStatusCode();
        var link = (await cashier.GetFromJsonAsync<KitchenLinkDto>($"/api/outlets/{outlet}/kitchen-link", Json))!;
        // A table manager's rounds reach the kitchen over the Wi-Fi too.
        Assert.Equal(HttpStatusCode.OK, (await (await factory.As("thamel.tablemanager")).GetAsync($"/api/outlets/{outlet}/kitchen-link")).StatusCode);
        Assert.Equal("192.168.1.20:8899", link.Address);
        Assert.Equal(44, link.Key.Length);

        // A till sends an order later than the kitchen saw it over Wi-Fi.
        var client = Guid.NewGuid();
        var placed = DateTimeOffset.UtcNow.AddMinutes(-20);
        var ready = DateTimeOffset.UtcNow.AddMinutes(-8);
        var early = await cook.PostAsJsonAsync($"/api/outlets/{outlet}/orders/kitchen-status", new { clientOrderId = client, status = "Ready", at = ready }, Json);
        Assert.Equal(HttpStatusCode.NotFound, early.StatusCode);

        var menu = (await cashier.GetFromJsonAsync<List<OutletMenuItemDto>>($"/api/outlets/{outlet}/menu", Json))!;
        var item = menu.First(m => m.Available);
        var res = await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/orders", new { type = "Takeaway", paymentMethod = "Cash",
            lines = new[] { new { menuItemId = item.Id, quantity = 1 } }, clientOrderId = client, placedAt = placed }, Json);
        res.EnsureSuccessStatusCode();
        var order = (await res.Content.ReadFromJsonAsync<OrderDto>(Json))!;
        Assert.Equal("New", order.Status);

        var done = await cook.PostAsJsonAsync($"/api/outlets/{outlet}/orders/kitchen-status", new { clientOrderId = client, status = "Ready", at = ready }, Json);
        done.EnsureSuccessStatusCode();
        Assert.Equal("Ready", (await done.Content.ReadFromJsonAsync<OrderDto>(Json))!.Status);
        // Sending it again, or an older step, changes nothing.
        var again = await cook.PostAsJsonAsync($"/api/outlets/{outlet}/orders/kitchen-status", new { orderId = order.Id, status = "Preparing" }, Json);
        Assert.Equal("Ready", (await again.Content.ReadFromJsonAsync<OrderDto>(Json))!.Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await cook.PostAsJsonAsync($"/api/outlets/{outlet}/orders/kitchen-status", new { orderId = order.Id, status = "Cancelled" }, Json)).StatusCode);

        var served = await cook.PostAsJsonAsync($"/api/outlets/{outlet}/orders/kitchen-status", new { orderId = order.Id, status = "Served", at = DateTimeOffset.UtcNow.AddDays(1) }, Json);
        Assert.Equal("Served", (await served.Content.ReadFromJsonAsync<OrderDto>(Json))!.Status);
    }
}
