using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Features;

namespace Franchise.Api.Tests;

[Collection("db")]
public class RiderPayTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public async Task Riders_earn_per_delivery_and_per_km_keep_every_tip_and_get_paid_out()
    {
        var anon = factory.CreateClient();
        var all = (await anon.GetFromJsonAsync<List<ShopOutletSummary>>("/api/shop/outlets", Json))!;
        var shop = (await anon.GetFromJsonAsync<ShopOutlet>($"/api/shop/outlets/{all.Single(o => o.Name == "Lakeside").Id}", Json))!;
        Assert.Equal([20m, 50m, 100m], shop.TipChoices);
        var zone = shop.Zones.Single(z => z.Name == "Within 3 km").Id;
        object Body(string type, decimal tip, string phone) => new
        {
            type, name = "Asha Shrestha", phone, paymentMethod = "Cash", tip,
            zoneId = type == "Delivery" ? zone : (int?)null, address = type == "Delivery" ? "Lakeside Road 6, Pokhara" : null,
            latitude = type == "Delivery" ? 28.2096 + 0.018 : (double?)null, longitude = type == "Delivery" ? 83.9586 : (double?)null, // about 2 km north
            lines = new[] { new { menuItemId = shop.Menu[0].Id, quantity = 2 } },
        };
        Task<HttpResponseMessage> Order(object body) => anon.PostAsJsonAsync($"/api/shop/outlets/{shop.Id}/orders", body, Json);

        Assert.Equal(HttpStatusCode.BadRequest, (await Order(Body("Pickup", 50, "9846000001"))).StatusCode); // tips are for riders
        Assert.Equal(HttpStatusCode.BadRequest, (await Order(Body("Delivery", 5000, "9846000001"))).StatusCode);
        var placed = await Order(Body("Delivery", 50, "9846000001"));
        Assert.Equal(HttpStatusCode.Created, placed.StatusCode);
        var track = (await placed.Content.ReadFromJsonAsync<Track>(Json))!;
        Assert.Equal(50, track.Tip);

        var manager = await factory.As("lakeside.manager");
        var rider = await factory.As("lakeside.rider");
        var cook = await factory.As("lakeside.cook");
        var terms = (await rider.GetFromJsonAsync<RiderPayTerms>($"/api/outlets/{shop.Id}/rider-pay/terms", Json))!;
        Assert.True(terms.Default);
        Assert.Equal(HttpStatusCode.Forbidden, (await rider.PutAsJsonAsync($"/api/outlets/{shop.Id}/rider-pay/terms", new { basePay = 500, perKm = 100 }, Json)).StatusCode);
        terms = (await (await manager.PutAsJsonAsync($"/api/outlets/{shop.Id}/rider-pay/terms", new { basePay = 60, perKm = 20 }, Json)).Content.ReadFromJsonAsync<RiderPayTerms>(Json))!;
        Assert.Equal((60m, 20m, false), (terms.BasePay, terms.PerKm, terms.Default));

        var job = (await rider.GetFromJsonAsync<List<DeliveryDto>>($"/api/outlets/{shop.Id}/deliveries", Json))!.Single(d => d.OrderNumber == track.Number);
        Assert.Equal(track.Total + 50, job.CashToCollect); // the rider collects the tip with the bill
        var order = job.OrderId;
        await cook.PostAsync($"/api/outlets/{shop.Id}/orders/{order}/advance", null);
        await cook.PostAsync($"/api/outlets/{shop.Id}/orders/{order}/advance", null);
        var url = $"/api/outlets/{shop.Id}/deliveries/{job.Id}";
        (await rider.PostAsJsonAsync($"{url}/assign", new { }, Json)).EnsureSuccessStatusCode();
        (await rider.PostAsync($"{url}/pickup", null)).EnsureSuccessStatusCode();
        var done = (await (await rider.PostAsJsonAsync($"{url}/delivered", new { cashCollected = job.CashToCollect }, Json)).Content.ReadFromJsonAsync<DeliveryDto>(Json))!;
        Assert.InRange(done.Km!.Value, 2.6, 3.0); // 2 km straight, times the road factor
        Assert.Equal(60 + Math.Round(20 * (decimal)done.Km.Value, 0, MidpointRounding.AwayFromZero), done.RiderPay);
        Assert.Equal(50, done.Tip);

        // The bill and sales don't include the tip.
        var sheet = (await rider.GetFromJsonAsync<RiderPaySheet>($"/api/outlets/{shop.Id}/rider-pay", Json))!;
        var me = Assert.Single(sheet.Riders);
        Assert.Equal((1, done.RiderPay, 50m, done.RiderPay + 50), (me.Deliveries, me.Pay, me.Tips, me.Total));
        Assert.Equal(job.CashToCollect, me.CashHeld);
        Assert.Single(sheet.Unpaid);

        Assert.Equal(HttpStatusCode.Forbidden, (await rider.PostAsJsonAsync($"/api/outlets/{shop.Id}/riders/{me.RiderId}/payouts", new { method = "Cash" }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsJsonAsync($"/api/outlets/{shop.Id}/riders/{me.RiderId}/payouts", new { method = "Gold" }, Json)).StatusCode);
        var payout = (await (await manager.PostAsJsonAsync($"/api/outlets/{shop.Id}/riders/{me.RiderId}/payouts", new { method = "eSewa", note = "Week 50" }, Json))
            .Content.ReadFromJsonAsync<PayoutDto>(Json))!;
        Assert.Equal((done.RiderPay + 50, 1, "eSewa"), (payout.Total, payout.Deliveries, payout.Method));
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PostAsJsonAsync($"/api/outlets/{shop.Id}/riders/{me.RiderId}/payouts", new { method = "Cash" }, Json)).StatusCode);

        sheet = (await rider.GetFromJsonAsync<RiderPaySheet>($"/api/outlets/{shop.Id}/rider-pay", Json))!;
        Assert.Equal(0, sheet.Riders.Single().Total);
        Assert.Equal(payout.Id, Assert.Single(sheet.Payouts).Id);

        var hq = await factory.As("hq");
        var report = (await hq.GetFromJsonAsync<RiderPayReport>("/api/reports/rider-pay", Json))!;
        var row = report.Rows.Single(r => r.OutletId == shop.Id);
        Assert.Equal((done.RiderPay, 50m, done.RiderPay + 50, 0m), (row.Pay, row.Tips, row.Paid, row.Owed));
        Assert.Equal(HttpStatusCode.Forbidden, (await rider.GetAsync("/api/reports/rider-pay")).StatusCode);
    }
}
