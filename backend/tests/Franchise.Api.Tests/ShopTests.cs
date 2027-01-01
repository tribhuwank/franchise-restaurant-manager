using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Franchise.Api.Tests;

[Collection("db")]
public class ShopTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    async Task<ShopOutlet> Outlet(HttpClient anon, string name)
    {
        var all = (await anon.GetFromJsonAsync<List<ShopOutletSummary>>("/api/shop/outlets", Json))!;
        return (await anon.GetFromJsonAsync<ShopOutlet>($"/api/shop/outlets/{all.Single(o => o.Name == name).Id}", Json))!;
    }

    static Task<HttpResponseMessage> Order(HttpClient anon, ShopOutlet o, object body) =>
        anon.PostAsJsonAsync($"/api/shop/outlets/{o.Id}/orders", body, Json);

    static object Delivery(ShopOutlet o, int qty, string phone, string pay = "Cash", Guid? clientId = null) => new
    {
        type = "Delivery", name = "Asha Shrestha", phone, paymentMethod = pay, zoneId = o.Zones.Single(z => z.Name == "Within 3 km").Id,
        address = "House 12, Jyatha Marg", note = "Blue gate", clientOrderId = clientId, latitude = o.Latitude + 0.01, longitude = o.Longitude,
        lines = new[] { new { menuItemId = o.Menu[0].Id, quantity = qty } },
    };

    [Fact]
    public async Task A_delivery_order_needs_a_place_on_the_map_unless_head_office_switches_that_off()
    {
        var anon = factory.CreateClient();
        var o = await Outlet(anon, "Koramangala");
        Assert.True(o.NeedsPin);
        object Body(string type, string phone) => new
        {
            type, name = "Asha Shrestha", phone, paymentMethod = "Cash", lines = new[] { new { menuItemId = o.Menu[0].Id, quantity = 4 } },
            zoneId = type == "Delivery" ? o.Zones[0].Id : (int?)null, address = type == "Delivery" ? "House 12, 4th Block" : null,
        };
        var refused = await Order(anon, o, Body("Delivery", "9876500001"));
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("on the map", await refused.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Created, (await Order(anon, o, Body("Pickup", "9876500002"))).StatusCode);

        var hq = await factory.As("hq");
        async Task Set(string value) =>
            (await hq.PutAsJsonAsync("/api/settings", new { values = new[] { new { key = "orders.needsPin", scope = "", value } } }, Json)).EnsureSuccessStatusCode();
        try
        {
            await Set("0");
            Assert.False((await Outlet(anon, "Koramangala")).NeedsPin);
            Assert.Equal(HttpStatusCode.Created, (await Order(anon, o, Body("Delivery", "9876500003"))).StatusCode);
        }
        finally { await Set("1"); }
    }

    [Fact]
    public async Task Customers_see_the_menu_areas_and_a_quote_without_signing_in()
    {
        var anon = factory.CreateClient();
        var o = await Outlet(anon, "Koramangala");
        Assert.True(o.Open);
        Assert.Equal("INR", o.Currency);
        Assert.Equal(["Cash", "UPI"], o.PaymentMethods); // no card online
        Assert.NotEmpty(o.Menu);
        var near = o.Zones.Single(z => z.Name == "Within 3 km");

        var item = o.Menu[0];
        var q = (await (await anon.PostAsJsonAsync($"/api/shop/outlets/{o.Id}/quote", new { lines = new[] { new { menuItemId = item.Id, quantity = 2 } }, zoneId = near.Id }, Json))
            .Content.ReadFromJsonAsync<ShopQuote>(Json))!;
        Assert.Equal(item.Price * 2, q.Items);
        Assert.Equal(30m, q.DeliveryFee);
        Assert.Equal(Math.Round((item.Price * 2 + 30) * 0.05m, 2), q.Tax);
        Assert.Equal(q.Problem is null, item.Price * 2 >= near.MinOrder);

        var far = o.Zones.Single(z => z.Name == "3 to 6 km");
        var small = (await (await anon.PostAsJsonAsync($"/api/shop/outlets/{o.Id}/quote", new { lines = new[] { new { menuItemId = o.Menu.MinBy(m => m.Price)!.Id, quantity = 1 } }, zoneId = far.Id }, Json))
            .Content.ReadFromJsonAsync<ShopQuote>(Json))!;
        Assert.Contains("at least", small.Problem);
        Assert.Equal(HttpStatusCode.NotFound, (await anon.GetAsync("/api/shop/track/nope12345")).StatusCode);
    }

    [Fact]
    public async Task A_cash_delivery_order_goes_to_the_kitchen_and_the_riders_and_can_be_tracked()
    {
        var anon = factory.CreateClient();
        var o = await Outlet(anon, "Thamel");
        var clientId = Guid.NewGuid();
        var res = await Order(anon, o, Delivery(o, 3, "9841111111", clientId: clientId));
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var t = (await res.Content.ReadFromJsonAsync<Track>(Json))!;
        Assert.Equal(10, t.Code.Length);
        Assert.Equal("New", t.Status);
        Assert.Equal("Delivery", t.Type);
        Assert.Equal(100m, t.DeliveryFee);
        Assert.Equal(o.Menu[0].Price * 3 + 100, t.Total); // Nepal: VAT is inside the price
        Assert.Equal("Waiting", t.Delivery!.Status);
        Assert.Equal("Asha", t.Name); // first name only on a public link

        // Sending the same order again (a phone that lost signal) doesn't make a second one.
        var again = (await (await Order(anon, o, Delivery(o, 3, "9841111111", clientId: clientId))).Content.ReadFromJsonAsync<Track>(Json))!;
        Assert.Equal(t.Code, again.Code);

        var cashier = await factory.As("thamel.cashier");
        var orders = (await cashier.GetFromJsonAsync<List<OrderDto>>($"/api/outlets/{t.OutletId}/orders?open=true", Json))!;
        var mine = orders.Single(x => x.Number == t.Number);
        Assert.True(mine.Online);
        Assert.Equal("Asha Shrestha", mine.ContactName);
        Assert.Equal("9841111111", mine.ContactPhone);
        var jobs = (await cashier.GetFromJsonAsync<List<DeliveryDto>>($"/api/outlets/{t.OutletId}/deliveries", Json))!;
        Assert.Contains(jobs, j => j.OrderNumber == t.Number && j.Address == "House 12, Jyatha Marg");

        // A few open orders per number at most.
        Assert.Equal(HttpStatusCode.Created, (await Order(anon, o, Delivery(o, 3, "9841111111"))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Order(anon, o, Delivery(o, 3, "9841111111"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Order(anon, o, Delivery(o, 3, "9841111111"))).StatusCode);
    }

    [Fact]
    public async Task Bad_orders_are_refused_and_a_manager_can_pause_online_orders()
    {
        var anon = factory.CreateClient();
        var o = await Outlet(anon, "Lakeside");
        Assert.Equal(HttpStatusCode.BadRequest, (await Order(anon, o, Delivery(o, 3, "9841222222", pay: "Card"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Order(anon, o, Delivery(o, 3, "12345"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Order(anon, o, new { type = "Pickup", name = "Ram", phone = "9841222222", paymentMethod = "Cash", address = "Somewhere 1", lines = new[] { new { menuItemId = o.Menu[0].Id, quantity = 1 } } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Order(anon, o, new { type = "Delivery", name = "Ram", phone = "9841222222", paymentMethod = "Cash", lines = new[] { new { menuItemId = o.Menu[0].Id, quantity = 3 } } })).StatusCode); // no area

        var cashier = await factory.As("lakeside.cashier");
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.PutAsJsonAsync($"/api/outlets/{o.Id}/online-ordering", new { open = false }, Json)).StatusCode);
        var manager = await factory.As("lakeside.manager");
        (await manager.PutAsJsonAsync($"/api/outlets/{o.Id}/online-ordering", new { open = false }, Json)).EnsureSuccessStatusCode();
        Assert.False((await Outlet(anon, "Lakeside")).Open);
        var paused = await Order(anon, o, Delivery(o, 3, "9841222222"));
        Assert.Equal(HttpStatusCode.BadRequest, paused.StatusCode);
        Assert.Contains("isn't taking online orders", await paused.Content.ReadAsStringAsync());
        (await manager.PutAsJsonAsync($"/api/outlets/{o.Id}/online-ordering", new { open = true }, Json)).EnsureSuccessStatusCode();
        Assert.True((await cashier.GetFromJsonAsync<SetOnline>($"/api/outlets/{o.Id}/online-ordering", Json))!.Open);
    }

    [Fact]
    public async Task An_esewa_pickup_waits_for_payment_then_sends_the_customer_back_to_their_tracking_page()
    {
        var anon = factory.CreateClient(new() { AllowAutoRedirect = false });
        var o = await Outlet(anon, "Thamel");
        var res = await Order(anon, o, new { type = "Pickup", name = "Ram Thapa", phone = "9851333333", paymentMethod = "eSewa", lines = new[] { new { menuItemId = o.Menu[0].Id, quantity = 1 } } });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var t = (await res.Content.ReadFromJsonAsync<Track>(Json))!;
        Assert.Equal("AwaitingPayment", t.Status);
        Assert.Equal("Pickup", t.Type);
        Assert.Null(t.Delivery);
        Assert.Equal("Pending", t.Payment!.Status);

        var uuid = new Uri(t.Payment.CheckoutUrl!).Segments[^1];
        var total = t.Total.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        var names = "transaction_code,status,total_amount,transaction_uuid,product_code,signed_field_names";
        var sig = EsewaGateway.Sign("8gBm/:&EnhH.1/q(", $"transaction_code=000Y,status=COMPLETE,total_amount={total},transaction_uuid={uuid},product_code=EPAYTEST,signed_field_names={names}");
        var data = Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["transaction_code"] = "000Y", ["status"] = "COMPLETE", ["total_amount"] = total, ["transaction_uuid"] = uuid,
            ["product_code"] = "EPAYTEST", ["signed_field_names"] = names, ["signature"] = sig,
        })));
        var back = await anon.GetAsync($"/pay/esewa/return?data={Uri.EscapeDataString(data)}");
        Assert.Equal(HttpStatusCode.Redirect, back.StatusCode);
        Assert.Equal($"https://shop.test/track/{t.Code}", back.Headers.Location!.ToString());

        var after = (await anon.GetFromJsonAsync<Track>($"/api/shop/track/{t.Code}", Json))!;
        Assert.Equal("New", after.Status);
        Assert.Equal("Paid", after.Payment!.Status);
    }

    [Fact]
    public async Task The_tracking_page_follows_kitchen_and_rider_with_times_phones_and_an_estimate()
    {
        var anon = factory.CreateClient();
        var o = await Outlet(anon, "Lakeside");
        var hq = await factory.As("hq");
        (await hq.PutAsJsonAsync($"/api/outlets/{o.Id}/details", new { phone = "061-123456" }, Json)).EnsureSuccessStatusCode();
        var manager = await factory.As("lakeside.manager");
        var riderUser = (await manager.GetFromJsonAsync<List<UserDto>>("/api/users", Json))!.Single(u => u.Username == "lakeside.rider");
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PutAsJsonAsync($"/api/users/{riderUser.Id}/phone", new { phone = "12" }, Json)).StatusCode);
        (await manager.PutAsJsonAsync($"/api/users/{riderUser.Id}/phone", new { phone = "98 4677 7777" }, Json)).EnsureSuccessStatusCode();

        var t = (await (await Order(anon, o, Delivery(o, 3, "9846444444"))).Content.ReadFromJsonAsync<Track>(Json))!;
        Assert.Equal("061-123456", t.OutletPhone);
        Assert.Equal(1, t.Step);
        Assert.NotNull(t.Steps[0].At);
        Assert.Null(t.Steps[1].At);
        Assert.True(t.EtaAt >= t.CreatedAt.AddMinutes(t.Delivery!.PromisedMinutes));
        Assert.True(t.CanCancel);
        Assert.Null(t.Delivery.RiderPhone);

        var cook = await factory.As("lakeside.cook");
        var order = (await manager.GetFromJsonAsync<List<OrderDto>>($"/api/outlets/{o.Id}/orders?open=true", Json))!.Single(x => x.TrackingCode == t.Code);
        await cook.PostAsync($"/api/outlets/{o.Id}/orders/{order.Id}/advance", null);
        var cooking = (await anon.GetFromJsonAsync<Track>($"/api/shop/track/{t.Code}", Json))!;
        Assert.NotNull(cooking.Steps[1].At);
        Assert.False(cooking.CanCancel); // the kitchen has started
        Assert.Equal(HttpStatusCode.Conflict, (await anon.PostAsync($"/api/shop/track/{t.Code}/cancel", null)).StatusCode);
        await cook.PostAsync($"/api/outlets/{o.Id}/orders/{order.Id}/advance", null);

        var rider = await factory.As("lakeside.rider");
        var job = (await rider.GetFromJsonAsync<List<DeliveryDto>>($"/api/outlets/{o.Id}/deliveries", Json))!.Single(d => d.OrderId == order.Id);
        Assert.Equal(t.Code, job.TrackingCode);
        var url = $"/api/outlets/{o.Id}/deliveries/{job.Id}";
        (await rider.PostAsJsonAsync($"{url}/assign", new { }, Json)).EnsureSuccessStatusCode();
        var assigned = (await anon.GetFromJsonAsync<Track>($"/api/shop/track/{t.Code}", Json))!;
        Assert.Equal(2, assigned.Step);
        Assert.Equal("Lakeside", assigned.Delivery!.RiderName); // first word of "Lakeside rider"
        Assert.Equal("9846777777", assigned.Delivery.RiderPhone);
        (await rider.PostAsync($"{url}/pickup", null)).EnsureSuccessStatusCode();
        var onTheWay = (await anon.GetFromJsonAsync<Track>($"/api/shop/track/{t.Code}", Json))!;
        Assert.Equal(3, onTheWay.Step);
        (await rider.PostAsJsonAsync($"{url}/delivered", new { cashCollected = t.Total, reason = "Handed over" }, Json)).EnsureSuccessStatusCode();
        var done = (await anon.GetFromJsonAsync<Track>($"/api/shop/track/{t.Code}", Json))!;
        Assert.Equal(4, done.Step);
        Assert.All(done.Steps, s => Assert.NotNull(s.At));
        Assert.Null(done.EtaAt);
        Assert.Null(done.Delivery!.RiderPhone); // not shown once the job is over
    }

    [Fact]
    public async Task A_customer_can_cancel_a_cash_order_before_cooking_and_till_delivery_orders_get_a_link_too()
    {
        var anon = factory.CreateClient();
        var o = await Outlet(anon, "Koramangala");
        var t = (await (await Order(anon, o, Delivery(o, 3, "9876500000"))).Content.ReadFromJsonAsync<Track>(Json))!;
        var cancelled = (await (await anon.PostAsync($"/api/shop/track/{t.Code}/cancel", null)).Content.ReadFromJsonAsync<Track>(Json))!;
        Assert.Equal("Cancelled", cancelled.Status);
        Assert.Equal("Failed", cancelled.Delivery!.Status);
        Assert.Equal("Cancelled by the customer", cancelled.Delivery.FailReason);
        Assert.False(cancelled.CanCancel);

        // An own-delivery order taken at the till: trackable, but not a website order.
        var cashier = await factory.As("koramangala.cashier");
        var zone = o.Zones.Single(z => z.Name == "Within 3 km");
        var res = await cashier.PostAsJsonAsync($"/api/outlets/{o.Id}/orders", new
        {
            type = "Delivery", paymentMethod = "Cash", deliveryZoneId = zone.Id, deliveryAddress = "12 MG Road", customerPhone = "9876511111", customerName = "Priya Rao",
            lines = new[] { new { menuItemId = o.Menu[0].Id, quantity = 3 } },
        }, Json);
        var till = (await res.Content.ReadFromJsonAsync<OrderDto>(Json))!;
        Assert.False(till.Online);
        Assert.NotNull(till.TrackingCode);
        var tracked = (await anon.GetFromJsonAsync<Track>($"/api/shop/track/{till.TrackingCode}", Json))!;
        Assert.Equal("Priya", tracked.Name);
        Assert.False(tracked.CanCancel); // only website orders cancel themselves
    }

    [Fact]
    public async Task The_rider_position_shows_on_the_customer_map_only_while_they_carry_the_order()
    {
        var anon = factory.CreateClient();
        var o = await Outlet(anon, "Connaught Place");
        var manager = await factory.As("connaughtplace.manager");
        (await manager.PutAsJsonAsync($"/api/outlets/{o.Id}/online-ordering", new { open = true }, Json)).EnsureSuccessStatusCode();
        var res = await Order(anon, o, new
        {
            type = "Delivery", name = "Aman Verma", phone = "9811100000", paymentMethod = "Cash", zoneId = o.Zones.Single(z => z.Name == "Within 3 km").Id,
            address = "B-12, Barakhamba Road", latitude = 28.6290, longitude = 77.2240, lines = new[] { new { menuItemId = o.Menu[0].Id, quantity = 3 } },
        });
        var t = (await res.Content.ReadFromJsonAsync<Track>(Json))!;
        Assert.Equal(28.6315, t.Map!.OutletLat);
        Assert.Equal(28.6290, t.Map.DropLat);
        Assert.Null(t.Map.RiderLat);

        var rider = await factory.As("connaughtplace.rider");
        Assert.Equal(HttpStatusCode.BadRequest, (await rider.PostAsJsonAsync($"/api/outlets/{o.Id}/rider-location", new { latitude = 0, longitude = 0 }, Json)).StatusCode);
        (await rider.PostAsJsonAsync($"/api/outlets/{o.Id}/rider-location", new { latitude = 28.6300, longitude = 77.2200, accuracy = 12 }, Json)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PostAsJsonAsync($"/api/outlets/{o.Id}/rider-location", new { latitude = 28.63, longitude = 77.22 }, Json)).StatusCode);

        var job = (await rider.GetFromJsonAsync<List<DeliveryDto>>($"/api/outlets/{o.Id}/deliveries", Json))!.Single(d => d.TrackingCode == t.Code);
        Assert.Equal(77.2240, job.Longitude);
        var url = $"/api/outlets/{o.Id}/deliveries/{job.Id}";
        (await rider.PostAsJsonAsync($"{url}/assign", new { }, Json)).EnsureSuccessStatusCode();
        Assert.Null((await anon.GetFromJsonAsync<Track>($"/api/shop/track/{t.Code}", Json))!.Map!.RiderLat); // not on the way yet
        var cook = await factory.As("connaughtplace.cook");
        var order = (await manager.GetFromJsonAsync<List<OrderDto>>($"/api/outlets/{o.Id}/orders?open=true", Json))!.Single(x => x.TrackingCode == t.Code);
        await cook.PostAsync($"/api/outlets/{o.Id}/orders/{order.Id}/advance", null);
        await cook.PostAsync($"/api/outlets/{o.Id}/orders/{order.Id}/advance", null);
        (await rider.PostAsync($"{url}/pickup", null)).EnsureSuccessStatusCode();
        var moving = (await anon.GetFromJsonAsync<Track>($"/api/shop/track/{t.Code}", Json))!;
        Assert.Equal(28.6300, moving.Map!.RiderLat);

        // The manager's and head office's maps.
        var riders = (await manager.GetFromJsonAsync<List<RiderDto>>($"/api/outlets/{o.Id}/riders", Json))!;
        Assert.Equal(77.2200, riders.Single().Longitude);
        var map = (await manager.GetFromJsonAsync<DeliveryMap>("/api/delivery-map", Json))!;
        Assert.Single(map.Outlets);
        Assert.Contains(map.Riders, r => r.Active == 1);
        Assert.Contains(map.Drops, d => d.OrderNumber == t.Number && d.Status == "OnTheWay");
        var hq = await factory.As("hq");
        Assert.Equal(4, (await hq.GetFromJsonAsync<DeliveryMap>("/api/delivery-map", Json))!.Outlets.Count);
        var cashierElsewhere = await factory.As("thamel.cashier");
        Assert.DoesNotContain((await cashierElsewhere.GetFromJsonAsync<DeliveryMap>("/api/delivery-map", Json))!.Outlets, x => x.Id == o.Id);
    }

    [Fact]
    public async Task Website_orders_are_taken_only_in_the_hours_the_manager_set()
    {
        var anon = factory.CreateClient();
        var manager = await factory.As("lakeside.manager");
        var o = await Outlet(anon, "Lakeside");
        Assert.True(o.Open);
        Assert.Null(o.OrderHours);
        var url = $"/api/outlets/{o.Id}/online-ordering";
        string Hours(int from, int to)
        {
            var now = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Asia/Kathmandu"));
            return $"{now.AddHours(from):HH:mm}-{now.AddHours(to):HH:mm}";
        }
        object Body(string phone) => new { type = "Pickup", name = "Asha Shrestha", phone, paymentMethod = "Cash", lines = new[] { new { menuItemId = o.Menu[0].Id, quantity = 1 } } };
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PutAsJsonAsync(url, new { open = true, hours = "11 to 9" }, Json)).StatusCode);

        var shut = Hours(2, 5);
        (await manager.PutAsJsonAsync(url, new { open = true, hours = shut }, Json)).EnsureSuccessStatusCode();
        o = await Outlet(anon, "Lakeside");
        Assert.Equal((false, shut), (o.Open, o.OrderHours));
        Assert.Equal(shut, (await manager.GetFromJsonAsync<PosSettings>($"/api/outlets/{o.Id}/pos/settings", Json))!.OrderHours);
        var refused = await Order(anon, o, Body("9841000061"));
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains(shut[..5], await refused.Content.ReadAsStringAsync());
        // Switching the website on or off from an app that doesn't know about hours keeps them.
        (await manager.PutAsJsonAsync(url, new { open = true }, Json)).EnsureSuccessStatusCode();
        Assert.Equal(shut, (await manager.GetFromJsonAsync<SetOnline>(url, Json))!.Hours);

        // These hours are open now, and run past midnight at some times of the day.
        (await manager.PutAsJsonAsync(url, new { open = true, hours = Hours(-2, 10) }, Json)).EnsureSuccessStatusCode();
        Assert.True((await Outlet(anon, "Lakeside")).Open);
        Assert.Equal(HttpStatusCode.Created, (await Order(anon, o, Body("9841000062"))).StatusCode);
        (await manager.PutAsJsonAsync(url, new { open = true, hours = "" }, Json)).EnsureSuccessStatusCode();
        Assert.Null((await Outlet(anon, "Lakeside")).OrderHours);
    }

    [Theory]
    [InlineData("11:00-21:30", "10:59", false)]
    [InlineData("11:00-21:30", "11:00", true)]
    [InlineData("11:00-21:30", "21:30", false)]
    [InlineData("18:00-02:00", "23:59", true)]
    [InlineData("18:00-02:00", "01:59", true)]
    [InlineData("18:00-02:00", "02:00", false)]
    [InlineData(null, "03:00", true)]
    public void Order_hours_can_run_past_midnight(string? hours, string at, bool open) =>
        Assert.Equal(open, OrderHours.OpenAt(hours, TimeOnly.Parse(at)));
}
