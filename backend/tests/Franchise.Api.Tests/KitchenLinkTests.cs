using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Domain;
using Franchise.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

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

    async Task<(HttpClient Cook, int Outlet, OrderDto Order)> Ticket(string outlet)
    {
        var cashier = await factory.As($"{outlet}.cashier");
        var id = (await cashier.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        var item = (await cashier.GetFromJsonAsync<List<OutletMenuItemDto>>($"/api/outlets/{id}/menu", Json))!.First(m => m.Available);
        var res = await cashier.PostAsJsonAsync($"/api/outlets/{id}/orders", new { type = "Takeaway", paymentMethod = "Cash", lines = new[] { new { menuItemId = item.Id, quantity = 1 } } }, Json);
        return (await factory.As($"{outlet}.cook"), id, (await res.Content.ReadFromJsonAsync<OrderDto>(Json))!);
    }

    static async Task<OrderDto> Move(HttpClient http, string url) => (await (await http.PostAsync(url, null)).Content.ReadFromJsonAsync<OrderDto>(Json))!;

    [Fact]
    public async Task Tapping_start_twice_moves_a_ticket_one_step()
    {
        var (cook, outlet, order) = await Ticket("lakeside");
        var url = $"/api/outlets/{outlet}/orders/{order.Id}/advance";
        Assert.Equal("Preparing", (await Move(cook, $"{url}?from=New")).Status);
        Assert.Equal("Preparing", (await Move(cook, $"{url}?from=New")).Status);
        Assert.Equal("Ready", (await Move(cook, $"{url}?from=Preparing")).Status);
    }

    [Fact]
    public async Task A_wrong_tap_can_be_taken_back_one_step_at_a_time()
    {
        var (cook, outlet, order) = await Ticket("lakeside");
        var url = $"/api/outlets/{outlet}/orders/{order.Id}";
        Assert.Equal(HttpStatusCode.Conflict, (await cook.PostAsync($"{url}/back?from=New", null)).StatusCode);
        for (var i = 0; i < 3; i++) await cook.PostAsync($"{url}/advance", null);
        Assert.Equal("Ready", (await Move(cook, $"{url}/back?from=Served")).Status);
        var cooking = await Move(cook, $"{url}/back?from=Ready");
        Assert.Equal("Preparing", cooking.Status);
        Assert.Equal("Preparing", (await Move(cook, $"{url}/back?from=Ready")).Status); // the second tap does nothing
        using var scope = factory.Services.CreateScope();
        var saved = (await scope.ServiceProvider.GetRequiredService<AppDb>().Orders.FindAsync(order.Id))!;
        Assert.NotNull(saved.StartedAt);
        Assert.Null(saved.ReadyAt);
        Assert.Equal("New", (await Move(cook, $"{url}/back?from=Preparing")).Status);
    }

    [Fact]
    public async Task A_dish_served_a_while_ago_or_out_with_a_rider_cannot_be_taken_back()
    {
        var (cook, outlet, order) = await Ticket("lakeside");
        var url = $"/api/outlets/{outlet}/orders/{order.Id}";
        for (var i = 0; i < 3; i++) await cook.PostAsync($"{url}/advance", null);
        using (var scope = factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AppDb>().Orders.Where(o => o.Id == order.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.UpdatedAt, DateTimeOffset.UtcNow.AddHours(-1)));
        Assert.Equal(HttpStatusCode.Conflict, (await cook.PostAsync($"{url}/back?from=Served", null)).StatusCode);

        var (_, _, sent) = await Ticket("lakeside");
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDb>();
            db.DeliveryJobs.Add(new DeliveryJob { OutletId = outlet, OrderId = sent.Id, Phone = "9841000000", Address = "Baidam 6", Status = DeliveryStatus.OnTheWay, CreatedAt = DateTimeOffset.UtcNow });
            await db.Orders.Where(o => o.Id == sent.Id).ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, OrderStatus.Served).SetProperty(o => o.UpdatedAt, DateTimeOffset.UtcNow));
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.Conflict, (await cook.PostAsync($"/api/outlets/{outlet}/orders/{sent.Id}/back?from=Served", null)).StatusCode);
    }
}
