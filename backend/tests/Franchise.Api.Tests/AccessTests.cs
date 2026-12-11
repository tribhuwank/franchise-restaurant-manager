using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Features;

namespace Franchise.Api.Tests;

[Collection("db")]
public class AccessTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    async Task<(int Thamel, int Delhi)> OutletIds()
    {
        var all = (await (await factory.As("owner")).GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!;
        return (all.First(o => o.Name == "Thamel").Id, all.First(o => o.Name == "Connaught Place").Id);
    }

    static object Order(int menuItemId, string pay = "Cash") => new { type = "Takeaway", paymentMethod = pay, lines = new[] { new { menuItemId, quantity = 1 } } };

    [Fact]
    public async Task Everything_but_sign_in_needs_a_token()
    {
        var anon = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/outlets")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/reports/today")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anon.GetAsync("/health")).StatusCode);
    }

    [Fact]
    public async Task Wrong_password_and_unknown_user_get_the_same_answer()
    {
        var anon = factory.CreateClient();
        var a = await anon.PostAsJsonAsync("/api/auth/login", new { username = "owner", password = "nope-nope" });
        var b = await anon.PostAsJsonAsync("/api/auth/login", new { username = "nobody", password = "nope-nope" });
        Assert.Equal(HttpStatusCode.Unauthorized, a.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, b.StatusCode);
        static async Task<string?> Detail(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString();
        Assert.Equal(await Detail(a), await Detail(b));
    }

    [Fact]
    public async Task Sign_in_returns_the_users_role_and_outlet()
    {
        var res = await factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { username = "Thamel.Cashier", password = Data.Seed.DemoPassword });
        var body = (await res.Content.ReadFromJsonAsync<LoginResponse>(Json))!;
        Assert.Equal("Cashier", body.User.Role);
        Assert.Equal((await OutletIds()).Thamel, body.User.OutletId);
        Assert.False(string.IsNullOrEmpty(body.Token));
    }

    [Fact]
    public async Task Outlet_staff_only_see_their_own_outlet()
    {
        var (thamel, delhi) = await OutletIds();
        var cashier = await factory.As("thamel.cashier");
        var list = (await cashier.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!;
        Assert.Equal([thamel], list.Select(o => o.Id));
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync($"/api/outlets/{delhi}/menu")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync($"/api/outlets/{delhi}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cashier.GetAsync($"/api/outlets/{thamel}/menu")).StatusCode);
    }

    [Fact]
    public async Task Cashier_takes_orders_but_cook_cannot()
    {
        var (thamel, _) = await OutletIds();
        var cashier = await factory.As("thamel.cashier");
        var item = (await cashier.GetFromJsonAsync<List<OutletMenuItemDto>>($"/api/outlets/{thamel}/menu", Json))!.First(m => m.Available);
        var placed = await cashier.PostAsJsonAsync($"/api/outlets/{thamel}/orders", Order(item.Id), Json);
        Assert.Equal(HttpStatusCode.Created, placed.StatusCode);

        var cook = await factory.As("thamel.cook");
        Assert.Equal(HttpStatusCode.Forbidden, (await cook.PostAsJsonAsync($"/api/outlets/{thamel}/orders", Order(item.Id), Json)).StatusCode);
        var order = (await placed.Content.ReadFromJsonAsync<OrderDto>(Json))!;
        Assert.Equal(HttpStatusCode.OK, (await cook.PostAsync($"/api/outlets/{thamel}/orders/{order.Id}/advance", null)).StatusCode);
    }

    [Fact]
    public async Task Only_head_office_sees_reports_and_edits_central_prices()
    {
        var manager = await factory.As("thamel.manager");
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync("/api/reports/today")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PutAsJsonAsync("/api/menu/1/prices/NP", new { price = 1 })).StatusCode);
        var hq = await factory.As("hq");
        Assert.Equal(HttpStatusCode.OK, (await hq.GetAsync("/api/reports/today")).StatusCode);
    }

    [Fact]
    public async Task Staff_and_stock_follow_the_role()
    {
        var (thamel, _) = await OutletIds();
        Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.As("thamel.cashier")).GetAsync($"/api/outlets/{thamel}/staff")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.As("thamel.cashier")).GetAsync($"/api/outlets/{thamel}/stock")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await (await factory.As("thamel.cook")).GetAsync($"/api/outlets/{thamel}/stock")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.As("thamel.cook")).GetAsync($"/api/outlets/{thamel}/purchase-orders")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await (await factory.As("thamel.manager")).GetAsync($"/api/outlets/{thamel}/staff")).StatusCode);
    }

    [Fact]
    public async Task Manager_adds_cashiers_at_their_own_outlet_only()
    {
        var (thamel, delhi) = await OutletIds();
        var manager = await factory.As("thamel.manager");
        var ok = await manager.PostAsJsonAsync("/api/users", new { username = "thamel.newcashier", displayName = "New cashier", password = "longenough1", role = "Cashier", outletId = thamel });
        Assert.Equal(HttpStatusCode.Created, ok.StatusCode);
        var other = await manager.PostAsJsonAsync("/api/users", new { username = "delhi.x", displayName = "X", password = "longenough1", role = "Cashier", outletId = delhi });
        Assert.Equal(HttpStatusCode.Forbidden, other.StatusCode);
        var promote = await manager.PostAsJsonAsync("/api/users", new { username = "thamel.boss", displayName = "Boss", password = "longenough1", role = "Manager", outletId = thamel });
        Assert.Equal(HttpStatusCode.Forbidden, promote.StatusCode);
        var weak = await manager.PostAsJsonAsync("/api/users", new { username = "thamel.weak", displayName = "Weak", password = "short", role = "Cashier", outletId = thamel });
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
    }

    [Fact]
    public async Task Disabled_account_stops_working_straight_away()
    {
        var (thamel, _) = await OutletIds();
        var owner = await factory.As("owner");
        var created = (await (await owner.PostAsJsonAsync("/api/users", new { username = "thamel.temp", displayName = "Temp", password = "longenough1", role = "Cook", outletId = thamel }))
            .Content.ReadFromJsonAsync<UserDto>(Json))!;
        var temp = await factory.As("thamel.temp", "longenough1");
        Assert.Equal(HttpStatusCode.OK, (await temp.GetAsync("/api/auth/me")).StatusCode);
        await owner.PutAsJsonAsync($"/api/users/{created.Id}/active", new { active = false });
        Assert.Equal(HttpStatusCode.Unauthorized, (await temp.GetAsync("/api/auth/me")).StatusCode);
        var login = await factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { username = "thamel.temp", password = "longenough1" });
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }
}
