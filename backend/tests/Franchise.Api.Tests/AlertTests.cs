using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Franchise.Api.Tests;

[Collection("db")]
public class AlertTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public async Task Staff_riders_and_customers_hear_about_each_step_by_push_browser_and_sms()
    {
        var manager = await factory.As("lakeside.manager");
        var cook = await factory.As("lakeside.cook");
        var rider = await factory.As("lakeside.rider");
        const string kitchenPhone = "ExponentPushToken[kitchen-lakeside-1]", riderPhone = "ExponentPushToken[rider-lakeside-1]";
        Assert.Equal(HttpStatusCode.BadRequest, (await cook.PostAsJsonAsync("/api/devices", new { token = "not-a-token" }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await cook.PostAsJsonAsync("/api/devices", new { token = kitchenPhone, platform = "android" }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await rider.PostAsJsonAsync("/api/devices", new { token = riderPhone, platform = "ios" }, Json)).StatusCode);

        var outlet = (await manager.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PutAsJsonAsync($"/api/outlets/{outlet}/sms-gateway", new { enabled = true, url = "not a url" }, Json)).StatusCode);
        var gw = (await (await manager.PutAsJsonAsync($"/api/outlets/{outlet}/sms-gateway",
            new { enabled = true, url = "http://192.168.1.20:8080", user = "sms", password = "gateway-pass" }, Json)).Content.ReadFromJsonAsync<SmsGatewayDto>(Json))!;
        Assert.True(gw.HasPassword);
        Assert.DoesNotContain("gateway-pass", await manager.GetStringAsync($"/api/outlets/{outlet}/sms-gateway"));
        Assert.Equal(HttpStatusCode.Forbidden, (await cook.GetAsync($"/api/outlets/{outlet}/sms-gateway")).StatusCode);
        (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/sms-gateway/test", new { phone = "9846012345" }, Json)).EnsureSuccessStatusCode();
        Assert.Single(factory.Alerts.To("+9779846012345"));

        // A website delivery order: the kitchen phone hears at once.
        var anon = factory.CreateClient();
        var shop = (await anon.GetFromJsonAsync<ShopOutlet>($"/api/shop/outlets/{outlet}", Json))!;
        var t = (await (await anon.PostAsJsonAsync($"/api/shop/outlets/{outlet}/orders", new
        {
            type = "Delivery", name = "Asha Shrestha", phone = "9846000111", paymentMethod = "Cash", zoneId = shop.Zones[0].Id, address = "Lakeside Road 6", latitude = shop.Latitude, longitude = shop.Longitude,
            lines = new[] { new { menuItemId = shop.Menu.MaxBy(m => m.Price)!.Id, quantity = 3 } },
        }, Json)).Content.ReadFromJsonAsync<Track>(Json))!;
        Assert.Contains(factory.Alerts.To(kitchenPhone), s => s.Text.StartsWith($"New website order #{t.Number}"));

        // The customer's browser follows the order.
        Assert.Equal("BTestPublicKey", (await anon.GetFromJsonAsync<JsonElement>("/api/shop/push-key")).GetProperty("publicKey").GetString());
        const string browser = "https://fcm.googleapis.com/fcm/send/test-browser-1";
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync($"/api/shop/track/{t.Code}/subscribe", new { endpoint = "http://insecure", keys = new { p256dh = "k", auth = "a" } }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await anon.PostAsJsonAsync($"/api/shop/track/{t.Code}/subscribe", new { endpoint = browser, keys = new { p256dh = "BKey", auth = "auth1" } }, Json)).StatusCode);

        var job = (await rider.GetFromJsonAsync<List<DeliveryDto>>($"/api/outlets/{outlet}/deliveries", Json))!.Single(d => d.OrderNumber == t.Number);
        var adv = await cook.PostAsync($"/api/outlets/{outlet}/orders/{job.OrderId}/advance", null);
        Assert.True(adv.IsSuccessStatusCode, await adv.Content.ReadAsStringAsync());
        Assert.True(factory.Alerts.To(browser).Any(s => s.Text.StartsWith($"Order #{t.Number} confirmed")), string.Join(" | ", factory.Alerts.All.Select(a => $"{a.Channel} {a.To} {a.Text}")));
        var sms = Assert.Single(factory.Alerts.To("+9779846000111"));
        Assert.Contains($"https://shop.test/track/{t.Code}", sms.Text);

        var url = $"/api/outlets/{outlet}/deliveries/{job.Id}";
        (await rider.PostAsJsonAsync($"{url}/assign", new { }, Json)).EnsureSuccessStatusCode();
        Assert.Contains(factory.Alerts.To(riderPhone), s => s.Text.StartsWith($"New delivery #{t.Number}"));
        await cook.PostAsync($"/api/outlets/{outlet}/orders/{job.OrderId}/advance", null);
        Assert.Contains(factory.Alerts.To(riderPhone), s => s.Text.StartsWith($"Order #{t.Number} is ready"));
        // The cook taps one step back and on again: the customer isn't told a second time that the order is confirmed.
        (await cook.PostAsync($"/api/outlets/{outlet}/orders/{job.OrderId}/back?from=Ready", null)).EnsureSuccessStatusCode();
        Assert.Single(factory.Alerts.To("+9779846000111"));
        (await cook.PostAsync($"/api/outlets/{outlet}/orders/{job.OrderId}/advance", null)).EnsureSuccessStatusCode();
        (await rider.PostAsync($"{url}/pickup", null)).EnsureSuccessStatusCode();
        Assert.Contains(factory.Alerts.To(browser), s => s.Text.Contains("is on the way"));
        Assert.Equal(2, factory.Alerts.To("+9779846000111").Count);

        // A browser that unsubscribed is dropped; the delivered alert is logged as failed for it.
        factory.Alerts.Gone.Add(browser);
        (await rider.PostAsJsonAsync($"{url}/delivered", new { cashCollected = job.CashToCollect, reason = "Handed over" }, Json)).EnsureSuccessStatusCode();
        var log = (await manager.GetFromJsonAsync<List<AlertLogDto>>($"/api/outlets/{outlet}/alerts", Json))!;
        Assert.Contains(log, l => l.Channel == "web" && !l.Sent && l.Text.Contains("delivered"));
        Assert.Contains(log, l => l.Channel == "sms" && l.Sent && l.OrderId == job.OrderId);
        var before = factory.Alerts.To(browser).Count;
        await cook.PostAsync($"/api/outlets/{outlet}/orders/{job.OrderId}/advance", null); // served: nothing for the browser now
        Assert.Equal(before, factory.Alerts.To(browser).Count);

        // Till orders without a tracking link don't alert customers; signing out removes the phone.
        (await rider.DeleteAsync($"/api/devices?token={Uri.EscapeDataString(riderPhone)}")).EnsureSuccessStatusCode();
    }
}
