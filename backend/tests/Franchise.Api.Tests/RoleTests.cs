using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Data;
using Franchise.Api.Modules.Reporting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Franchise.Api.Tests;

/// <summary>Each job at an outlet reaches its own work and no more, and the manager decides who has which job.</summary>
[Collection("db")]
public class RoleTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    static int names;

    static async Task<T> Read<T>(HttpResponseMessage res)
    {
        Assert.True(res.IsSuccessStatusCode, $"{(int)res.StatusCode} {await res.Content.ReadAsStringAsync()}");
        return (await res.Content.ReadFromJsonAsync<T>(Json))!;
    }
    static async Task Refused(HttpStatusCode code, Task<HttpResponseMessage> res) => Assert.Equal(code, (await res).StatusCode);

    async Task<(HttpClient Tables, HttpClient Manager, HttpClient Cook, string Url, int Dish)> Outlet(string slug)
    {
        var tables = await factory.As($"{slug}.tablemanager");
        var url = $"/api/outlets/{(await tables.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id}";
        return (tables, await factory.As($"{slug}.manager"), await factory.As($"{slug}.cook"), url, (await tables.GetFromJsonAsync<List<OutletMenuItemDto>>($"{url}/menu", Json))![0].Id);
    }

    static object Round(int? tab, int dish, string pay = "Tab") => new { type = "DineIn", paymentMethod = pay, tabId = tab, lines = new[] { new { menuItemId = dish, quantity = 2 } } };

    [Fact]
    public async Task A_table_manager_seats_orders_and_serves_but_takes_no_money()
    {
        var (http, manager, cook, url, dish) = await Outlet("thamel");
        var free = (await http.GetFromJsonAsync<List<TableDto>>($"{url}/tables", Json))!.Where(t => t.Tab is null).ToList();
        var tab = await Read<TabDto>(await http.PostAsJsonAsync($"{url}/tables/{free[0].Id}/tabs", new { covers = 3 }));
        await Read<TabDto>(await http.PutAsJsonAsync($"{url}/tabs/{tab.Id}", new { tableId = free[1].Id, covers = 4 }));
        var round = await Read<OrderDto>(await http.PostAsJsonAsync($"{url}/orders", Round(tab.Id, dish)));

        // Only the kitchen marks food as cooked; the table manager marks it served.
        await Refused(HttpStatusCode.Forbidden, http.PostAsync($"{url}/orders/{round.Id}/advance", null));
        await cook.PostAsync($"{url}/orders/{round.Id}/advance", null);
        await Refused(HttpStatusCode.Forbidden, http.PostAsync($"{url}/orders/{round.Id}/advance", null));
        await cook.PostAsync($"{url}/orders/{round.Id}/advance", null);
        Assert.Contains((await http.GetFromJsonAsync<List<OrderDto>>($"{url}/orders?open=true", Json))!, o => o.Id == round.Id && o.Status == "Ready");
        Assert.Equal("Served", (await Read<OrderDto>(await http.PostAsync($"{url}/orders/{round.Id}/advance", null))).Status);

        // No counter sales, bills, refunds or written-off tables.
        await Refused(HttpStatusCode.Forbidden, http.PostAsJsonAsync($"{url}/orders", Round(null, dish, "Cash")));
        await Refused(HttpStatusCode.Forbidden, http.PostAsJsonAsync($"{url}/tabs/{tab.Id}/bills", new { bills = new[] { new { paymentMethod = "Cash" } } }));
        await Refused(HttpStatusCode.Conflict, http.PostAsJsonAsync($"{url}/tabs/{tab.Id}/close", new { force = false }));
        await Refused(HttpStatusCode.Forbidden, http.PostAsJsonAsync($"{url}/tabs/{tab.Id}/close", new { force = true }));

        // Counter orders are not theirs to see or finish.
        var counter = await Read<OrderDto>(await manager.PostAsJsonAsync($"{url}/orders", Round(null, dish, "Cash")));
        await cook.PostAsync($"{url}/orders/{counter.Id}/advance", null);
        await cook.PostAsync($"{url}/orders/{counter.Id}/advance", null);
        Assert.DoesNotContain((await http.GetFromJsonAsync<List<OrderDto>>($"{url}/orders", Json))!, o => o.Id == counter.Id);
        await Refused(HttpStatusCode.Forbidden, http.PostAsync($"{url}/orders/{counter.Id}/advance", null));

        await Read<TabDto>(await manager.PostAsJsonAsync($"{url}/tabs/{tab.Id}/bills", new { bills = new[] { new { paymentMethod = "Cash" } } }));
        Assert.Null((await http.GetFromJsonAsync<List<TableDto>>($"{url}/tables", Json))!.Single(t => t.Id == free[1].Id).Tab);
    }

    /// <summary>All a table manager may ask the server for, apart from the pages that need no sign-in.</summary>
    static readonly string[] TableManagerMay =
    [
        "/api/auth/*", "/api/me", "/api/me/*", "/api/devices", "/api/devices/*", "/api/assistant", "/api/outlets", "/api/outlets/{id:int}", "/api/outlets/{outletId:int}/rota", "/api/outlets/{outletId:int}/kitchen-link", "/api/outlets/{outletId:int}/hotel/settings",
        "/api/outlets/{outletId:int}/menu", "/api/outlets/{outletId:int}/tables", "/api/outlets/{outletId:int}/tables/{tableId:int}/tabs", "/api/outlets/{outletId:int}/tables/{tableId:int}/call/done",
        "/api/outlets/{outletId:int}/tabs/{tabId:int}", "/api/outlets/{outletId:int}/tabs/{tabId:int}/close", "/api/outlets/{outletId:int}/orders", "/api/outlets/{outletId:int}/orders/{orderId:int}/advance",
        "/api/outlets/{outletId:int}/bookings", "/api/outlets/{outletId:int}/bookings/*", "/api/outlets/{outletId:int}/waitlist", "/api/outlets/{outletId:int}/waitlist/*", "/api/outlets/{outletId:int}/booking-settings",
    ];
    /// <summary>On an address above, but a manager's to change.</summary>
    static readonly string[] ManagerOnly = ["POST /api/outlets/{outletId:int}/tables", "PUT /api/outlets/{outletId:int}/booking-settings"];

    [Fact]
    public async Task A_table_manager_reaches_nothing_but_the_tables()
    {
        var (http, _, _, url, _) = await Outlet("thamel");
        var outlet = int.Parse(url.Split('/')[^1]);
        var random = new Random(Isolation.Seed);
        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>();
        var open = endpoints.Endpoints.OfType<RouteEndpoint>().Where(e => e.Metadata.GetMetadata<IAuthorizeData>() is null).Select(e => "/" + e.RoutePattern.RawText!.TrimStart('/')).ToHashSet();
        bool Allowed(string path) => TableManagerMay.Contains(path) || TableManagerMay.Any(a => a.EndsWith("/*") && path.StartsWith(a[..^1]));
        var (problems, refused) = (new List<string>(), 0);
        foreach (var (method, pattern) in Isolation.Routes(endpoints, "GET", "POST", "PUT", "PATCH", "DELETE"))
        {
            var path = pattern.TrimEnd('/');
            if (open.Contains(pattern) || (Allowed(path) && !ManagerOnly.Contains($"{method} {path}"))) continue;
            var to = Isolation.Fill(pattern, random, outlet, "NP");
            var res = await http.SendAsync(Isolation.Request(method, to, random, outlet));
            // Two kinds of request are turned down for their shape before anybody asks who sent them: uploads, and waste without a real reason.
            if (res.StatusCode == HttpStatusCode.UnsupportedMediaType) res = await http.PostAsync(to, new MultipartFormDataContent { { new ByteArrayContent([1, 2, 3]), "file", "a.png" } });
            else if (method == "POST" && pattern.EndsWith("/waste")) res = await http.PostAsJsonAsync(to, new { ingredientId = 1, quantity = 1, reason = "Spoiled" });
            if (res.StatusCode == HttpStatusCode.Forbidden) refused++; else problems.Add($"{method} {pattern} gave {(int)res.StatusCode}");
        }
        Assert.True(problems.Count == 0, $"seed {Isolation.Seed}\n" + string.Join("\n", problems));
        Assert.True(refused > 300, $"only {refused} requests refused");
    }

    [Fact]
    public async Task A_cook_gets_the_prep_list_and_switches_dishes_off_without_seeing_sales()
    {
        var (tables, _, cook, url, dish) = await Outlet("lakeside");
        Assert.NotEqual(default, (await cook.GetFromJsonAsync<KitchenPrep>($"{url}/prep", Json))!.PrepFor);
        await Refused(HttpStatusCode.Forbidden, cook.GetAsync("/api/insights"));
        await Refused(HttpStatusCode.Forbidden, cook.GetAsync($"{url}/dashboard"));
        (await cook.PutAsJsonAsync($"{url}/menu/{dish}/availability", new { available = false })).EnsureSuccessStatusCode();
        Assert.False((await tables.GetFromJsonAsync<List<OutletMenuItemDto>>($"{url}/menu", Json))!.Single(m => m.Id == dish).Available);
        (await cook.PutAsJsonAsync($"{url}/menu/{dish}/availability", new { available = true })).EnsureSuccessStatusCode();
        await Refused(HttpStatusCode.Forbidden, tables.PutAsJsonAsync($"{url}/menu/{dish}/availability", new { available = false }));
        await Refused(HttpStatusCode.Forbidden, tables.GetAsync($"{url}/prep"));
    }

    [Fact]
    public async Task A_manager_gives_out_sign_ins_and_changes_jobs_at_their_own_outlet_only()
    {
        var (_, manager, _, url, _) = await Outlet("thamel");
        var outlet = int.Parse(url.Split('/')[^1]);
        var name = $"asha{Interlocked.Increment(ref names)}";
        object New(int at, string role) => new { username = name, displayName = "Asha Rai", password = "Momo-tables-83", role, outletId = at };
        await Refused(HttpStatusCode.Forbidden, manager.PostAsJsonAsync("/api/users", New(outlet + 1, "TableManager")));
        await Refused(HttpStatusCode.Forbidden, manager.PostAsJsonAsync("/api/users", New(outlet, "Manager")));
        var user = await Read<UserDto>(await manager.PostAsJsonAsync("/api/users", New(outlet, "Cook")));

        // The person picks their own password first, then the manager moves them to the tables: the old session ends.
        var first = await Read<LoginResponse>(await factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { username = name, password = "Momo-tables-83" }));
        Assert.True(first.User.MustChangePassword);
        Assert.Equal("TableManager", (await Read<UserDto>(await manager.PutAsJsonAsync($"/api/users/{user.Id}/role", new { role = "TableManager" }))).Role);
        var old = factory.CreateClient();
        old.DefaultRequestHeaders.Authorization = new("Bearer", first.Token);
        await Refused(HttpStatusCode.Unauthorized, old.GetAsync("/api/auth/me"));
        Assert.Equal("TableManager", (await Read<LoginResponse>(await factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { username = name, password = "Momo-tables-83" }))).User.Role);

        await Refused(HttpStatusCode.Forbidden, manager.PutAsJsonAsync($"/api/users/{user.Id}/role", new { role = "Manager" }));
        await Refused(HttpStatusCode.BadRequest, manager.PutAsJsonAsync($"/api/users/{user.Id}/role", new { role = "Owner" }));
        await Refused(HttpStatusCode.Forbidden, (await factory.As("lakeside.manager")).PutAsJsonAsync($"/api/users/{user.Id}/role", new { role = "Cook" }));
        await Refused(HttpStatusCode.Forbidden, (await factory.As("thamel.cashier")).PutAsJsonAsync($"/api/users/{user.Id}/role", new { role = "Cashier" }));
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var self = await db.Users.SingleAsync(u => u.Username == "thamel.manager");
        await Refused(HttpStatusCode.BadRequest, manager.PutAsJsonAsync($"/api/users/{self.Id}/role", new { role = "Cook" }));
        Assert.Contains(await db.AuditEntries.Where(a => a.Action == "User's role changed").ToListAsync(), a => a.Note!.Contains($"{name}: Cook to TableManager"));
    }

    [Fact]
    public async Task A_rider_changes_jobs_only_after_settling_up()
    {
        var (_, manager, _, url, _) = await Outlet("lakeside");
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var rider = await db.Users.SingleAsync(u => u.Username == "lakeside.rider");
        var menu = (await manager.GetFromJsonAsync<List<OutletMenuItemDto>>($"{url}/menu", Json))!;
        var zone = (await manager.GetFromJsonAsync<List<ZoneDto>>($"{url}/delivery-zones", Json))![0].Id;
        await Read<OrderDto>(await manager.PostAsJsonAsync($"{url}/orders", new { type = "Delivery", paymentMethod = "Cash", deliveryZoneId = zone, deliveryAddress = "Lakeside Road 6", customerPhone = "9846000009",
            lines = new[] { new { menuItemId = menu[0].Id, quantity = 5 } } }));
        var job = (await manager.GetFromJsonAsync<List<DeliveryDto>>($"{url}/deliveries", Json))!.Last();
        await Read<DeliveryDto>(await manager.PostAsJsonAsync($"{url}/deliveries/{job.Id}/assign", new { riderId = rider.Id }));
        await Refused(HttpStatusCode.Conflict, manager.PutAsJsonAsync($"/api/users/{rider.Id}/role", new { role = "Cashier" }));
        // Finished, with nothing owed either way.
        await db.DeliveryJobs.Where(j => j.Id == job.Id).ExecuteUpdateAsync(s => s.SetProperty(j => j.Status, Domain.DeliveryStatus.Failed).SetProperty(j => j.FinishedAt, DateTimeOffset.UtcNow));
        Assert.Equal("Cashier", (await Read<UserDto>(await manager.PutAsJsonAsync($"/api/users/{rider.Id}/role", new { role = "Cashier" }))).Role);
    }
}
