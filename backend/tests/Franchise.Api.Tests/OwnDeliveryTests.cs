using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Features;

namespace Franchise.Api.Tests;

[Collection("db")]
public class OwnDeliveryTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    async Task<(HttpClient Http, int Outlet)> As(string user)
    {
        var http = await factory.As(user);
        return (http, (await http.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id);
    }

    static async Task<(OutletMenuItemDto Item, List<ZoneDto> Zones)> Menu(HttpClient http, int outlet) =>
        ((await http.GetFromJsonAsync<List<OutletMenuItemDto>>($"/api/outlets/{outlet}/menu", Json))!.First(m => m.Available),
         (await http.GetFromJsonAsync<List<ZoneDto>>($"/api/outlets/{outlet}/delivery-zones", Json))!);

    static Task<HttpResponseMessage> Place(HttpClient http, int outlet, int itemId, int qty, int? zone, string? address, string? phone, string pay = "Cash") =>
        http.PostAsJsonAsync($"/api/outlets/{outlet}/orders", new
        {
            type = "Delivery", paymentMethod = pay, deliveryZoneId = zone, deliveryAddress = address, customerPhone = phone, customerName = "Asha",
            deliveryNote = "Blue gate", lines = new[] { new { menuItemId = itemId, quantity = qty } },
        }, Json);

    [Fact]
    public async Task Our_delivery_needs_an_area_address_and_phone_and_adds_the_delivery_charge()
    {
        var (http, outlet) = await As("koramangala.cashier");
        var (item, zones) = await Menu(http, outlet);
        var near = zones.Single(z => z.Name == "Within 3 km");
        Assert.Equal(HttpStatusCode.BadRequest, (await Place(http, outlet, item.Id, 2, null, "12 MG Road", "9812345678")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Place(http, outlet, item.Id, 2, near.Id, "", "9812345678")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Place(http, outlet, item.Id, 2, near.Id, "12 MG Road", "123")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Place(http, outlet, item.Id, 1, zones.Single(z => z.Name == "3 to 6 km").Id, "12 MG Road", "9812345678")).StatusCode); // under ₹400

        var res = await Place(http, outlet, item.Id, 2, near.Id, " 12 MG Road, 4th Block ", "98123 45678");
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var order = (await res.Content.ReadFromJsonAsync<OrderDto>(Json))!;
        // India: the ₹30 charge is taxed at 5% like the food.
        var food = item.Price * 2;
        Assert.Equal(30m, order.DeliveryFee);
        Assert.Equal(food + 30, order.Subtotal);
        Assert.Equal(Math.Round((food + 30) * 0.05m, 2), order.Tax);

        var receipt = (await http.GetFromJsonAsync<ReceiptDto>($"/api/outlets/{outlet}/orders/{order.Id}/receipt", Json))!;
        Assert.Contains(receipt.Lines, l => l.Name == "Delivery charge" && l.Amount == 30);
        Assert.Contains("Deliver to:", receipt.Text);
        Assert.Contains("12 MG Road, 4th Block", receipt.Text);
        Assert.Contains("9812345678", receipt.DeliverTo);
        Assert.Contains("Blue gate", receipt.DeliverTo);

        // The tax invoice bills the charge as a line of its own.
        var hq = await factory.As("hq");
        (await hq.PutAsJsonAsync($"/api/outlets/{outlet}/details", new { legalName = "Sample Foods Pvt Ltd", address = "Main Road", taxRegistration = "29ABCDE1234F1Z5" })).EnsureSuccessStatusCode();
        var inv = (await (await http.PostAsJsonAsync($"/api/outlets/{outlet}/orders/{order.Id}/invoice", new { }, Json)).Content.ReadFromJsonAsync<InvoiceDto>(Json))!;
        Assert.Contains(inv.Lines, l => l.Name == "Delivery charge" && l.Amount == 30);
        Assert.Equal(order.Total, inv.Total);

        var last = (await http.GetFromJsonAsync<LastAddress>($"/api/outlets/{outlet}/deliveries/last-address?phone=9812345678", Json))!;
        Assert.Equal("12 MG Road, 4th Block", last.Address);
        Assert.Equal(near.Id, last.ZoneId);
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync($"/api/outlets/{outlet}/deliveries/last-address?phone=9898989898")).StatusCode);

        // Takeaway orders don't take an address.
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsJsonAsync($"/api/outlets/{outlet}/orders", new
        {
            type = "Takeaway", paymentMethod = "Cash", deliveryAddress = "12 MG Road", lines = new[] { new { menuItemId = item.Id, quantity = 1 } },
        }, Json)).StatusCode);
    }

    [Fact]
    public async Task A_rider_takes_it_leaves_when_the_kitchen_is_done_collects_cash_and_hands_it_in()
    {
        var (cashier, outlet) = await As("thamel.cashier");
        var (item, zones) = await Menu(cashier, outlet);
        var near = zones.Single(z => z.Name == "Within 3 km");
        var order = (await (await Place(cashier, outlet, item.Id, 3, near.Id, "Jyatha Road, Thamel", "9841000000")).Content.ReadFromJsonAsync<OrderDto>(Json))!;
        // Nepal: the Rs 100 charge already includes VAT.
        Assert.Equal(item.Price * 3 + 100, order.Total);

        var (rider, _) = await As("thamel.rider");
        Assert.Equal(HttpStatusCode.Forbidden, (await rider.GetAsync($"/api/outlets/{outlet}/orders")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Place(rider, outlet, item.Id, 3, near.Id, "Somewhere 1", "9841000000")).StatusCode);
        var waiting = (await rider.GetFromJsonAsync<List<DeliveryDto>>($"/api/outlets/{outlet}/deliveries", Json))!.Single(d => d.OrderId == order.Id);
        Assert.Equal("Waiting", waiting.Status);
        Assert.Equal(order.Total, waiting.CashToCollect);
        Assert.EndsWith("9841000000", waiting.Phone);

        var url = $"/api/outlets/{outlet}/deliveries/{waiting.Id}";
        var taken = (await (await rider.PostAsJsonAsync($"{url}/assign", new { }, Json)).Content.ReadFromJsonAsync<DeliveryDto>(Json))!;
        Assert.Equal("Assigned", taken.Status);
        Assert.Equal("Thamel rider", taken.RiderName);
        Assert.Equal(HttpStatusCode.Conflict, (await rider.PostAsJsonAsync($"{url}/assign", new { }, Json)).StatusCode);

        // A rider from another outlet can't touch it.
        var (other, _) = await As("lakeside.rider");
        Assert.Equal(HttpStatusCode.Forbidden, (await other.PostAsync($"{url}/pickup", null)).StatusCode);

        Assert.Equal(HttpStatusCode.Conflict, (await rider.PostAsync($"{url}/pickup", null)).StatusCode); // kitchen not done
        var (cook, _) = await As("thamel.cook");
        await cook.PostAsync($"/api/outlets/{outlet}/orders/{order.Id}/advance", null);
        await cook.PostAsync($"/api/outlets/{outlet}/orders/{order.Id}/advance", null);
        var out_ = (await (await rider.PostAsync($"{url}/pickup", null)).Content.ReadFromJsonAsync<DeliveryDto>(Json))!;
        Assert.Equal("OnTheWay", out_.Status);
        Assert.Equal("Served", out_.OrderStatus);

        Assert.Equal(HttpStatusCode.BadRequest, (await rider.PostAsJsonAsync($"{url}/delivered", new { }, Json)).StatusCode);
        var done = (await (await rider.PostAsJsonAsync($"{url}/delivered", new { cashCollected = order.Total }, Json)).Content.ReadFromJsonAsync<DeliveryDto>(Json))!;
        Assert.Equal("Delivered", done.Status);

        var (manager, _) = await As("thamel.manager");
        var riders = (await manager.GetFromJsonAsync<List<RiderDto>>($"/api/outlets/{outlet}/riders", Json))!;
        var me = riders.Single(r => r.Name == "Thamel rider");
        Assert.Equal(order.Total, me.CashHeld);
        Assert.Equal(1, me.DeliveredToday);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.PostAsync($"/api/outlets/{outlet}/riders/{me.UserId}/cash-in", null)).StatusCode);
        var cash = (await (await manager.PostAsync($"/api/outlets/{outlet}/riders/{me.UserId}/cash-in", null)).Content.ReadFromJsonAsync<CashIn>(Json))!;
        Assert.Equal(order.Total, cash.Amount);
        Assert.Equal(0, (await manager.GetFromJsonAsync<List<RiderDto>>($"/api/outlets/{outlet}/riders", Json))!.Single(r => r.UserId == me.UserId).CashHeld);

        var report = (await (await factory.As("hq")).GetFromJsonAsync<OwnDeliveryReport>("/api/reports/own-delivery", Json))!;
        var row = report.Rows.Single(r => r.Outlet == "Thamel");
        Assert.Equal(1, row.Delivered);
        Assert.Equal(100m, row.Fees);
        Assert.Equal(1, row.OnTime);
        Assert.Equal(0m, row.CashNotHandedIn);
        Assert.Equal(HttpStatusCode.Forbidden, (await rider.GetAsync("/api/reports/own-delivery")).StatusCode);
    }

    [Fact]
    public async Task A_cashier_hands_a_delivery_to_a_rider_and_a_failed_one_says_why()
    {
        var (cashier, outlet) = await As("connaughtplace.cashier");
        var (item, zones) = await Menu(cashier, outlet);
        var order = (await (await Place(cashier, outlet, item.Id, 2, zones[0].Id, "Barakhamba Road 5", "9811111111", pay: "Card")).Content.ReadFromJsonAsync<OrderDto>(Json))!;
        var job = (await cashier.GetFromJsonAsync<List<DeliveryDto>>($"/api/outlets/{outlet}/deliveries", Json))!.Single(d => d.OrderId == order.Id);
        Assert.Equal(0m, job.CashToCollect); // card: nothing to collect in cash

        var (manager, _) = await As("connaughtplace.manager");
        var rider = (await manager.GetFromJsonAsync<List<RiderDto>>($"/api/outlets/{outlet}/riders", Json))!.Single();
        var url = $"/api/outlets/{outlet}/deliveries/{job.Id}";
        Assert.Equal(HttpStatusCode.BadRequest, (await cashier.PostAsJsonAsync($"{url}/assign", new { riderId = 999999 }, Json)).StatusCode);
        Assert.Equal("Assigned", (await (await cashier.PostAsJsonAsync($"{url}/assign", new { riderId = rider.UserId }, Json)).Content.ReadFromJsonAsync<DeliveryDto>(Json))!.Status);

        var (r, _) = await As("connaughtplace.rider");
        Assert.Equal(HttpStatusCode.BadRequest, (await r.PostAsJsonAsync($"{url}/failed", new { reason = " " }, Json)).StatusCode);
        var failed = (await (await r.PostAsJsonAsync($"{url}/failed", new { reason = "Phone off, nobody at the gate" }, Json)).Content.ReadFromJsonAsync<DeliveryDto>(Json))!;
        Assert.Equal("Failed", failed.Status);
        Assert.Equal(HttpStatusCode.Conflict, (await r.PostAsJsonAsync($"{url}/failed", new { reason = "again" }, Json)).StatusCode);
        Assert.Contains((await r.GetFromJsonAsync<List<DeliveryDto>>($"/api/outlets/{outlet}/deliveries", Json))!, d => d.Id == job.Id && d.FailReason == "Phone off, nobody at the gate");
    }

    [Fact]
    public async Task Managers_set_delivery_areas_and_add_riders()
    {
        var (manager, outlet) = await As("lakeside.manager");
        var created = await manager.PostAsJsonAsync($"/api/outlets/{outlet}/delivery-zones", new { name = "Damside", fee = 120, minOrder = 600, minutes = 45, active = true }, Json);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var zone = (await created.Content.ReadFromJsonAsync<ZoneDto>(Json))!;
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/delivery-zones", new { name = "Damside", fee = 1, minOrder = 0, minutes = 30, active = true }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PutAsJsonAsync($"/api/outlets/{outlet}/delivery-zones/{zone.Id}", new { name = "Damside", fee = -1, minOrder = 0, minutes = 30, active = true }, Json)).StatusCode);
        var off = (await (await manager.PutAsJsonAsync($"/api/outlets/{outlet}/delivery-zones/{zone.Id}", new { name = "Damside", fee = 120, minOrder = 600, minutes = 45, active = false }, Json)).Content.ReadFromJsonAsync<ZoneDto>(Json))!;
        Assert.False(off.Active);

        var (cashier, _) = await As("lakeside.cashier");
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/delivery-zones", new { name = "X", fee = 1, minOrder = 0, minutes = 30, active = true }, Json)).StatusCode);
        var (item, _) = await Menu(cashier, outlet);
        Assert.Equal(HttpStatusCode.BadRequest, (await Place(cashier, outlet, item.Id, 5, zone.Id, "Damside road 3", "9841000001")).StatusCode); // area switched off

        var user = await manager.PostAsJsonAsync("/api/users", new { username = "lakeside.rider2", displayName = "Second rider", password = "Pokhara-rides-2026", role = "Rider", outletId = outlet }, Json);
        Assert.Equal(HttpStatusCode.Created, user.StatusCode);
    }
}
