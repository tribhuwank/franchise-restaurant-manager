using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Features;

namespace Franchise.Api.Tests;

[Collection("db")]
public class OfflineOrderTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    async Task<(HttpClient Http, int Outlet, OutletMenuItemDto Item)> Setup()
    {
        var http = await factory.As("koramangala.cashier");
        var outlet = (await http.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        var item = (await http.GetFromJsonAsync<List<OutletMenuItemDto>>($"/api/outlets/{outlet}/menu", Json))!.First(m => m.Name == "Classic veg burger");
        return (http, outlet, item);
    }

    static object Body(int itemId, Guid id, DateTimeOffset? placedAt = null) =>
        new { type = "Takeaway", paymentMethod = "Cash", clientOrderId = id, placedAt, lines = new[] { new { menuItemId = itemId, quantity = 1 } } };

    async Task<decimal> Buns(HttpClient owner, int outlet) =>
        (await owner.GetFromJsonAsync<List<StockDto>>($"/api/outlets/{outlet}/stock", Json))!.First(s => s.Name == "Burger buns").Quantity;

    [Fact]
    public async Task Sending_the_same_order_twice_saves_it_once()
    {
        var (http, outlet, item) = await Setup();
        var owner = await factory.As("owner");
        var before = await Buns(owner, outlet);
        var id = Guid.NewGuid();

        var first = await http.PostAsJsonAsync($"/api/outlets/{outlet}/orders", Body(item.Id, id), Json);
        var again = await http.PostAsJsonAsync($"/api/outlets/{outlet}/orders", Body(item.Id, id), Json);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        var a = (await first.Content.ReadFromJsonAsync<OrderDto>(Json))!;
        var b = (await again.Content.ReadFromJsonAsync<OrderDto>(Json))!;
        Assert.Equal(a.Id, b.Id);
        Assert.Equal(id, b.ClientOrderId);
        Assert.Equal(before - 1, await Buns(owner, outlet));
    }

    [Fact]
    public async Task A_backlog_sent_all_at_once_gets_distinct_numbers_and_no_duplicates()
    {
        var (_, outlet, item) = await Setup();
        var ids = Enumerable.Range(0, 8).Select(_ => Guid.NewGuid()).ToList();
        // Each order is sent twice, all at the same time.
        var sends = ids.Concat(ids).Select(async id =>
        {
            var http = await factory.As("koramangala.cashier");
            var r = await http.PostAsJsonAsync($"/api/outlets/{outlet}/orders", Body(item.Id, id), Json);
            Assert.True(r.IsSuccessStatusCode, await r.Content.ReadAsStringAsync());
            return (await r.Content.ReadFromJsonAsync<OrderDto>(Json))!;
        });
        var results = await Task.WhenAll(sends);
        Assert.Equal(8, results.Select(r => r.Id).Distinct().Count());
        Assert.Equal(8, results.Select(r => r.Number).Distinct().Count());
    }

    [Fact]
    public async Task Offline_order_keeps_the_time_it_was_taken_within_limits()
    {
        var (http, outlet, item) = await Setup();
        var twoHoursAgo = DateTimeOffset.UtcNow.AddHours(-2);
        var kept = (await (await http.PostAsJsonAsync($"/api/outlets/{outlet}/orders", Body(item.Id, Guid.NewGuid(), twoHoursAgo), Json))
            .Content.ReadFromJsonAsync<OrderDto>(Json))!;
        Assert.True((kept.CreatedAt - twoHoursAgo).Duration() < TimeSpan.FromSeconds(1));

        var tooOld = (await (await http.PostAsJsonAsync($"/api/outlets/{outlet}/orders", Body(item.Id, Guid.NewGuid(), DateTimeOffset.UtcNow.AddDays(-10)), Json))
            .Content.ReadFromJsonAsync<OrderDto>(Json))!;
        Assert.True((DateTimeOffset.UtcNow - tooOld.CreatedAt).Duration() < TimeSpan.FromMinutes(1));

        var future = (await (await http.PostAsJsonAsync($"/api/outlets/{outlet}/orders", Body(item.Id, Guid.NewGuid(), DateTimeOffset.UtcNow.AddDays(1)), Json))
            .Content.ReadFromJsonAsync<OrderDto>(Json))!;
        Assert.True(future.CreatedAt <= DateTimeOffset.UtcNow.AddSeconds(1));
    }
}
