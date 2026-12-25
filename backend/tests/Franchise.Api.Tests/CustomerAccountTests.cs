using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Franchise.Api.Tests;

[Collection("db")]
public class CustomerAccountTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    async Task<ShopOutlet> Outlet(HttpClient anon, string name)
    {
        var all = (await anon.GetFromJsonAsync<List<ShopOutletSummary>>("/api/shop/outlets", Json))!;
        return (await anon.GetFromJsonAsync<ShopOutlet>($"/api/shop/outlets/{all.Single(o => o.Name == name).Id}", Json))!;
    }

    HttpClient Signed(string token)
    {
        var c = factory.CreateClient();
        c.DefaultRequestHeaders.Add(Customers.Header, token);
        return c;
    }

    [Fact]
    public async Task Customers_sign_up_keep_addresses_and_see_only_their_own_orders()
    {
        var anon = factory.CreateClient();
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync("/api/shop/account/register", new { countryCode = "NP", phone = "123", name = "Gita", password = "long-enough" }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync("/api/shop/account/register", new { countryCode = "NP", phone = "9841234500", name = "Gita", password = "short" }, Json)).StatusCode);
        var reg = (await (await anon.PostAsJsonAsync("/api/shop/account/register", new { countryCode = "NP", phone = "98412 34500", name = "Gita Rai", password = "momo-lover-1" }, Json))
            .Content.ReadFromJsonAsync<CustomerSessionDto>(Json))!;
        Assert.Equal("9841234500", reg.Account.Phone);
        Assert.Equal(HttpStatusCode.Conflict, (await anon.PostAsJsonAsync("/api/shop/account/register", new { countryCode = "NP", phone = "9841234500", name = "Someone", password = "another-pass" }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsJsonAsync("/api/shop/account/login", new { countryCode = "NP", phone = "9841234500", password = "wrong-pass" }, Json)).StatusCode);
        var login = (await (await anon.PostAsJsonAsync("/api/shop/account/login", new { countryCode = "NP", phone = "9841234500", password = "momo-lover-1" }, Json))
            .Content.ReadFromJsonAsync<CustomerSessionDto>(Json))!;
        var me = Signed(login.Token);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/shop/account")).StatusCode);
        Assert.Equal("Gita Rai", (await me.GetFromJsonAsync<AccountDto>("/api/shop/account", Json))!.Name);

        var withHome = (await (await me.PostAsJsonAsync("/api/shop/account/addresses", new { label = "Home", address = "Baluwatar 4, Kathmandu", note = "Green gate", latitude = 27.73, longitude = 85.33 }, Json))
            .Content.ReadFromJsonAsync<AccountDto>(Json))!;
        Assert.Single(withHome.Addresses);
        var after = (await (await me.DeleteAsync($"/api/shop/account/addresses/{withHome.Addresses[0].Id}")).Content.ReadFromJsonAsync<AccountDto>(Json))!;
        Assert.Empty(after.Addresses);

        // An order while signed in shows up; one placed by anyone else with the same number doesn't, until claimed with its link.
        var o = await Outlet(anon, "Thamel");
        object Body(string phone) => new { type = "Pickup", name = "Gita Rai", phone, paymentMethod = "Cash", lines = new[] { new { menuItemId = o.Menu[0].Id, quantity = 1 } } };
        var mine = (await (await me.PostAsJsonAsync($"/api/shop/outlets/{o.Id}/orders", Body("9841234500"), Json)).Content.ReadFromJsonAsync<Track>(Json))!;
        var guest = (await (await anon.PostAsJsonAsync($"/api/shop/outlets/{o.Id}/orders", Body("9841234500"), Json)).Content.ReadFromJsonAsync<Track>(Json))!;
        var other = (await (await anon.PostAsJsonAsync($"/api/shop/outlets/{o.Id}/orders", Body("9841234599"), Json)).Content.ReadFromJsonAsync<Track>(Json))!;
        var orders = (await me.GetFromJsonAsync<List<PastOrder>>("/api/shop/account/orders", Json))!;
        Assert.Equal([mine.Code], orders.Select(x => x.Code));
        Assert.Equal(HttpStatusCode.BadRequest, (await me.PostAsJsonAsync("/api/shop/account/claim", new { code = other.Code }, Json)).StatusCode);
        (await me.PostAsJsonAsync("/api/shop/account/claim", new { code = $"https://shop.test/track/{guest.Code}" }, Json)).EnsureSuccessStatusCode();
        Assert.Equal(2, (await me.GetFromJsonAsync<List<PastOrder>>("/api/shop/account/orders", Json))!.Count);

        (await me.PostAsync("/api/shop/account/logout", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await me.GetAsync("/api/shop/account")).StatusCode);
    }

    [Fact]
    public async Task Customers_delete_their_own_account_and_its_details()
    {
        var anon = factory.CreateClient();
        var phone = "9841234577";
        var reg = (await (await anon.PostAsJsonAsync("/api/shop/account/register", new { countryCode = "NP", phone, name = "Maya Lama", password = "momo-lover-1" }, Json))
            .Content.ReadFromJsonAsync<CustomerSessionDto>(Json))!;
        var me = Signed(reg.Token);
        var o = await Outlet(anon, "Thamel");
        object Body() => new { type = "Delivery", name = "Maya Lama", phone, paymentMethod = "Cash", zoneId = o.Zones[0].Id, address = "Baluwatar 4, Kathmandu", note = "Green gate", latitude = o.Latitude, longitude = o.Longitude,
            lines = new[] { new { menuItemId = o.Menu[0].Id, quantity = 5 } } };
        async Task<Track> Place(HttpClient c) => (await (await c.PostAsJsonAsync($"/api/shop/outlets/{o.Id}/orders", Body(), Json)).Content.ReadFromJsonAsync<Track>(Json))!;
        Task<HttpResponseMessage> Delete(HttpClient c, string password) => c.PostAsJsonAsync("/api/shop/account/delete", new { password }, Json);
        var mine = await Place(me);
        var guest = await Place(anon);

        Assert.Equal(HttpStatusCode.Unauthorized, (await Delete(anon, "momo-lover-1")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Delete(me, "wrong-pass")).StatusCode);
        // Not while an order is still going.
        Assert.Equal(HttpStatusCode.Conflict, (await Delete(me, "momo-lover-1")).StatusCode);
        (await anon.PostAsync($"/api/shop/track/{mine.Code}/cancel", null)).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.NoContent, (await Delete(me, "momo-lover-1")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await me.GetAsync("/api/shop/account")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsJsonAsync("/api/shop/account/login", new { countryCode = "NP", phone, password = "momo-lover-1" }, Json)).StatusCode);
        var after = (await anon.GetFromJsonAsync<Track>($"/api/shop/track/{mine.Code}", Json))!;
        Assert.Equal(("", "Removed", mine.Total), (after.Name, after.Delivery!.Address, after.Total));
        // The number isn't proven, so an order placed without the account is left alone.
        Assert.Equal("Baluwatar 4, Kathmandu", (await anon.GetFromJsonAsync<Track>($"/api/shop/track/{guest.Code}", Json))!.Delivery!.Address);
    }

    [Fact]
    public async Task Finished_orders_get_food_and_rider_stars_once_and_head_office_sees_them()
    {
        var anon = factory.CreateClient();
        var o = await Outlet(anon, "Lakeside");
        var t = (await (await anon.PostAsJsonAsync($"/api/shop/outlets/{o.Id}/orders", new
        {
            type = "Delivery", name = "Hari", phone = "9846000111", paymentMethod = "Cash", zoneId = o.Zones.Single(z => z.Name == "Within 3 km").Id,
            address = "Lakeside Road 6", latitude = o.Latitude, longitude = o.Longitude, lines = new[] { new { menuItemId = o.Menu[0].Id, quantity = 3 } },
        }, Json)).Content.ReadFromJsonAsync<Track>(Json))!;
        Assert.Equal(HttpStatusCode.Conflict, (await anon.PostAsJsonAsync($"/api/shop/track/{t.Code}/rate", new { food = 5 }, Json)).StatusCode);

        var manager = await factory.As("lakeside.manager");
        var cook = await factory.As("lakeside.cook");
        var rider = await factory.As("lakeside.rider");
        var order = (await manager.GetFromJsonAsync<List<OrderDto>>($"/api/outlets/{o.Id}/orders?open=true", Json))!.Single(x => x.TrackingCode == t.Code);
        await cook.PostAsync($"/api/outlets/{o.Id}/orders/{order.Id}/advance", null);
        await cook.PostAsync($"/api/outlets/{o.Id}/orders/{order.Id}/advance", null);
        var job = (await rider.GetFromJsonAsync<List<DeliveryDto>>($"/api/outlets/{o.Id}/deliveries", Json))!.Single(d => d.OrderId == order.Id);
        var url = $"/api/outlets/{o.Id}/deliveries/{job.Id}";
        (await rider.PostAsJsonAsync($"{url}/assign", new { }, Json)).EnsureSuccessStatusCode();
        (await rider.PostAsync($"{url}/pickup", null)).EnsureSuccessStatusCode();
        (await rider.PostAsJsonAsync($"{url}/delivered", new { cashCollected = t.Total, reason = "Handed over" }, Json)).EnsureSuccessStatusCode();

        Assert.True((await anon.GetFromJsonAsync<Track>($"/api/shop/track/{t.Code}", Json))!.CanRate);
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync($"/api/shop/track/{t.Code}/rate", new { food = 6 }, Json)).StatusCode);
        var rated = (await (await anon.PostAsJsonAsync($"/api/shop/track/{t.Code}/rate", new { food = 4, rider = 5, comment = "Hot and on time" }, Json)).Content.ReadFromJsonAsync<Track>(Json))!;
        Assert.Equal(4, rated.Rating!.Food);
        Assert.False(rated.CanRate);
        Assert.Equal(HttpStatusCode.Conflict, (await anon.PostAsJsonAsync($"/api/shop/track/{t.Code}/rate", new { food = 1 }, Json)).StatusCode);

        var riders = (await manager.GetFromJsonAsync<List<RiderDto>>($"/api/outlets/{o.Id}/riders", Json))!;
        Assert.Equal(5, riders.Single().Stars);
        var hq = await factory.As("hq");
        var report = (await hq.GetFromJsonAsync<RatingsReport>("/api/reports/ratings", Json))!;
        Assert.Contains(report.Outlets, x => x.Outlet == "Lakeside" && x.Food == 4);
        Assert.Contains(report.Riders, x => x.Rider == "Lakeside rider" && x.Stars == 5);
        Assert.Contains(report.Comments, x => x.Comment == "Hot and on time" && x.OrderNumber == t.Number);
        Assert.Single((await manager.GetFromJsonAsync<RatingsReport>("/api/reports/ratings", Json))!.Outlets);
        Assert.Equal(HttpStatusCode.Forbidden, (await cook.GetAsync("/api/reports/ratings")).StatusCode);
    }
}
