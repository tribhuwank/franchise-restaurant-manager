using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Franchise.Api.Data;
using Franchise.Api.Hosting;
using Franchise.Api.Modules.Selling;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Franchise.Api.Tests;

/// <summary>A restaurant that bought only the outlet core: the rest is refused and hidden, and selling still works from order to day close.</summary>
[Collection("db")]
public class PartsTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    WebApplicationFactory<Program> With(string parts) => api.WithWebHostBuilder(b => b.UseSetting("Parts", parts));

    static async Task<HttpClient> As(ApiFactory api, WebApplicationFactory<Program> app, string user)
    {
        var http = app.CreateClient();
        http.DefaultRequestHeaders.Authorization = (await api.As(user)).DefaultRequestHeaders.Authorization;
        return http;
    }

    [Theory]
    [InlineData(null, "all"), InlineData(" ", "all"), InlineData("ALL", "all"), InlineData("none", "none"), InlineData("online, stock", "Stock,Online")]
    public void The_list_of_parts_is_read(string? list, string says) => Assert.Equal(says, Parts.Write(Parts.Read(list)));

    [Theory]
    [InlineData("Stok"), InlineData("1"), InlineData("none,Stock"), InlineData("All,Stock")]
    public void A_typo_is_an_error_and_not_a_missing_part(string list) => Assert.Throws<FormatException>(() => Parts.Read(list));

    [Fact]
    public async Task Everything_that_belongs_to_a_part_is_refused_without_it()
    {
        await using var app = With("none");
        var owner = await As(api, app, "owner");
        var outlet = (await owner.GetFromJsonAsync<JsonElement>("/api/outlets"))[0].GetProperty("id").GetInt32();
        var seen = new HashSet<Part>();
        foreach (var e in app.Services.GetServices<EndpointDataSource>().SelectMany(s => s.Endpoints).OfType<RouteEndpoint>().Distinct())
        {
            if (e.Metadata.GetMetadata<PartTag>() is not { } tag) continue;
            var path = Regex.Replace(e.RoutePattern.RawText!.Replace("{outletId:int}", $"{outlet}"), @"\{[^}]*\}", m => m.Value.Contains("month") || m.Value.Contains("date") ? "2026-01-01" : "1");
            foreach (var method in e.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods)
            {
                var res = await owner.SendAsync(new HttpRequestMessage(new(method), "/" + path.TrimStart('/')) { Content = method == "GET" ? null : JsonContent.Create(new { }) });
                // Some belong to customers or outlet jobs only, so the owner is refused for that reason first.
                var body = await res.Content.ReadAsStringAsync();
                Assert.True(res.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized, $"{method} {path}: {(int)res.StatusCode} {body}");
                if (body.Contains("isn't part of this restaurant's package")) seen.Add(tag.Part);
            }
        }
        Assert.Equal(Parts.Each.Order(), seen.Order());
    }

    [Fact]
    public async Task One_part_can_be_added_without_the_others()
    {
        await using var app = With("Stock");
        var owner = await As(api, app, "owner");
        var o = (await owner.GetFromJsonAsync<JsonElement>("/api/outlets"))[0];
        Assert.Equal(["Online", "Staff", "Accounts", "Regulars", "Hotel", "Franchise"], o.GetProperty("off").EnumerateArray().Select(x => x.GetString()!));
        var id = o.GetProperty("id").GetInt32();
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync($"/api/outlets/{id}/prime-cost")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync("/api/reports/payroll")).StatusCode);
        // Nobody has to fill in the settings of something they don't have.
        async Task<List<string>> Groups(HttpClient http) => [.. (await http.GetFromJsonAsync<JsonElement>("/api/settings")).GetProperty("settings").EnumerateArray().Select(s => s.GetProperty("label").GetString()!)];
        Assert.DoesNotContain("Packaged food licence", await Groups(owner));
        Assert.Contains("Packaged food licence", await Groups(await api.As("owner")));
        // With everything, which is the default, nothing is hidden.
        Assert.Empty((await (await api.As("owner")).GetFromJsonAsync<JsonElement>("/api/outlets"))[0].GetProperty("off").EnumerateArray());
    }

    [Fact]
    public async Task The_core_sells_bills_and_closes_the_day_on_its_own()
    {
        await using var app = With("none");
        int thamel;
        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDb>();
            thamel = (await db.Outlets.SingleAsync(o => o.Name == "Thamel")).Id;
            await db.TillSessions.Where(t => t.OutletId == thamel).ExecuteDeleteAsync();
        }
        var cashier = await As(api, app, "thamel.cashier");
        var manager = await As(api, app, "thamel.manager");
        (await cashier.PostAsJsonAsync($"/api/outlets/{thamel}/till/open", new { openingFloat = 500 }, Json)).EnsureSuccessStatusCode();
        var item = (await cashier.GetFromJsonAsync<List<JsonElement>>($"/api/outlets/{thamel}/menu", Json))!.First(m => m.GetProperty("available").GetBoolean()).GetProperty("id").GetInt32();
        object Sale(int? discountId = null, int redeemPoints = 0) => new { type = "Takeaway", paymentMethod = "Cash", lines = new[] { new { menuItemId = item, quantity = 2 } },
            customerPhone = "9812345001", customerName = "Bina", discountId, redeemPoints };

        // The customer is remembered, but earns nothing, and offers and points are refused.
        var placed = await cashier.PostAsJsonAsync($"/api/outlets/{thamel}/orders", Sale(), Json);
        Assert.True(placed.StatusCode == HttpStatusCode.Created, await placed.Content.ReadAsStringAsync());
        var order = (await placed.Content.ReadFromJsonAsync<OrderDto>(Json))!;
        foreach (var offer in new[] { Sale(discountId: 1), Sale(redeemPoints: 100) })
        {
            var refused = await cashier.PostAsJsonAsync($"/api/outlets/{thamel}/orders", offer, Json);
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.Contains("isn't part of this restaurant's package", await refused.Content.ReadAsStringAsync());
        }
        for (var step = 1; step <= 3; step++)
        {
            var moved = await manager.PostAsJsonAsync($"/api/outlets/{thamel}/orders/{order.Id}/advance", new { }, Json);
            Assert.True(moved.IsSuccessStatusCode, $"step {step}: {(int)moved.StatusCode} {await moved.Content.ReadAsStringAsync()}");
        }
        using (var scope = api.Services.CreateScope())
        {
            var c = await scope.ServiceProvider.GetRequiredService<AppDb>().Customers.SingleAsync(x => x.Phone == "9812345001");
            Assert.Equal(("Bina", 0), (c.Name, c.Points));
        }

        // A tax invoice, once head office has filled in the seller.
        (await (await As(api, app, "hq")).PutAsJsonAsync($"/api/outlets/{thamel}/details", new { legalName = "Sample Foods Pvt Ltd", address = "Main Road", taxRegistration = "600000000" })).EnsureSuccessStatusCode();
        Assert.True((await cashier.PostAsJsonAsync($"/api/outlets/{thamel}/orders/{order.Id}/invoice", new { }, Json)).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.OK, (await manager.GetAsync($"/api/outlets/{thamel}/invoices")).StatusCode);
        var closed = await manager.PostAsJsonAsync($"/api/outlets/{thamel}/till/close", new { countedCash = 500 + order.Total }, Json);
        Assert.True(closed.IsSuccessStatusCode, await closed.Content.ReadAsStringAsync());
        Assert.Equal(0m, (await closed.Content.ReadFromJsonAsync<TillDto>(Json))!.Difference);
    }

    [Fact]
    public async Task What_customers_are_told_leaves_the_parts_out_but_they_can_still_stop_messages()
    {
        await using var app = With("none");
        var http = app.CreateClient();
        Assert.Equal(7, (await http.GetFromJsonAsync<JsonElement>("/api/shop/about")).GetProperty("off").GetArrayLength());
        // Someone who got a text while the restaurant still had campaigns: refused only because the code is made up.
        Assert.Equal(HttpStatusCode.NotFound, (await http.PostAsync("/api/shop/stop/made-up", null)).StatusCode);
    }
}
