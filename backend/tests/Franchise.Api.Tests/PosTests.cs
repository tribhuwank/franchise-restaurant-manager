using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Franchise.Api.Modules.Finance;
using Franchise.Api.Modules.Selling;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Franchise.Api.Tests;

[Collection("db")]
public class PosTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public async Task Till_opens_counts_cash_and_closes_with_a_note_when_short()
    {
        int thamel, delhi;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDb>();
            thamel = (await db.Outlets.SingleAsync(o => o.Name == "Thamel")).Id;
            delhi = (await db.Outlets.SingleAsync(o => o.Name == "Connaught Place")).Id;
            db.TillSessions.RemoveRange(db.TillSessions.Where(t => t.OutletId == thamel));
            await db.SaveChangesAsync();
        }
        var cashier = await factory.As("thamel.cashier");
        var manager = await factory.As("thamel.manager");

        Assert.Equal(HttpStatusCode.Conflict, (await cashier.PostAsJsonAsync($"/api/outlets/{thamel}/till/moves", new { @in = false, amount = 50, reason = "Milk" }, Json)).StatusCode);
        var opened = await cashier.PostAsJsonAsync($"/api/outlets/{thamel}/till/open", new { openingFloat = 1000 }, Json);
        Assert.Equal(HttpStatusCode.OK, opened.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await cashier.PostAsJsonAsync($"/api/outlets/{thamel}/till/open", new { openingFloat = 5 }, Json)).StatusCode);

        // A cash sale while the drawer is open counts towards what should be in it.
        var item = (await cashier.GetFromJsonAsync<List<JsonElement>>($"/api/outlets/{thamel}/menu", Json))!.First(m => m.GetProperty("available").GetBoolean());
        var placed = await cashier.PostAsJsonAsync($"/api/outlets/{thamel}/orders",
            new { type = "Takeaway", paymentMethod = "Cash", lines = new[] { new { menuItemId = item.GetProperty("id").GetInt32(), quantity = 1 } } }, Json);
        Assert.Equal(HttpStatusCode.Created, placed.StatusCode);
        var order = (await placed.Content.ReadFromJsonAsync<OrderDto>(Json))!;

        Assert.Equal(HttpStatusCode.BadRequest, (await cashier.PostAsJsonAsync($"/api/outlets/{thamel}/till/moves", new { @in = false, amount = 50, reason = " " }, Json)).StatusCode);
        var moved = await cashier.PostAsJsonAsync($"/api/outlets/{thamel}/till/moves", new { @in = false, amount = 50, reason = "Milk" }, Json);
        var till = (await moved.Content.ReadFromJsonAsync<TillDto>(Json))!;
        Assert.Equal(order.Total, till.CashSales);
        Assert.Equal(1000 + order.Total - 50, till.ExpectedCash);

        // The manager sees the bill on today's list, and the cashier can't see the day view.
        var day = (await manager.GetFromJsonAsync<PosDay>($"/api/outlets/{thamel}/pos/day", Json))!;
        Assert.Contains(day.List, b => b.Id == order.Id && b.Method == "Cash");
        Assert.Contains(day.Methods, m => m.Method == "Cash");
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync($"/api/outlets/{thamel}/pos/day")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync($"/api/outlets/{delhi}/till")).StatusCode);

        // Twenty short: a note is needed.
        var counted = till.ExpectedCash - 20;
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsJsonAsync($"/api/outlets/{thamel}/till/close", new { countedCash = counted }, Json)).StatusCode);
        var closed = await manager.PostAsJsonAsync($"/api/outlets/{thamel}/till/close", new { countedCash = counted, note = "Gave wrong change" }, Json);
        Assert.Equal(HttpStatusCode.OK, closed.StatusCode);
        var done = (await closed.Content.ReadFromJsonAsync<TillDto>(Json))!;
        Assert.Equal(-20m, done.Difference);

        var state = (await manager.GetFromJsonAsync<TillState>($"/api/outlets/{thamel}/till", Json))!;
        Assert.Null(state.Open);
        Assert.Equal(done.Id, state.Recent[0].Id);

        // The books: the pay-out and the shortfall are journals against the cash in the till.
        Assert.Equal(HttpStatusCode.OK, (await manager.GetAsync($"/api/accounting/{thamel}/ledger?account=1000")).StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDb>();
            var moveId = till.Movements.Single().Id;
            Assert.True(await db.Journals.AnyAsync(j => j.SourceKey == $"till-move:{moveId}"));
            Assert.True(await db.Journals.AnyAsync(j => j.SourceKey == $"till:{done.Id}"));
        }
    }

    [Fact]
    public async Task The_books_use_the_count_of_a_till_closed_while_they_are_being_written()
    {
        using var writing = factory.Services.CreateScope();
        var db = writing.ServiceProvider.GetRequiredService<AppDb>();
        var outlet = (await db.Outlets.SingleAsync(o => o.Name == "Thamel")).Id;
        var till = new TillSession { OutletId = outlet, OpenedAt = DateTimeOffset.UtcNow, OpeningFloat = 100, Currency = "NPR" };
        db.TillSessions.Add(till);
        await db.SaveChangesAsync();
        // The one writing the books has already seen the till open. Then somebody closes it, 20 short.
        using (var closing = factory.Services.CreateScope())
            await closing.ServiceProvider.GetRequiredService<AppDb>().TillSessions.Where(t => t.Id == till.Id).ExecuteUpdateAsync(s => s
                .SetProperty(t => t.ClosedAt, DateTimeOffset.UtcNow).SetProperty(t => t.ExpectedCash, 100m).SetProperty(t => t.CountedCash, 80m));
        await Accounting.PostAsync(db, TimeProvider.System);
        Assert.Equal(20m, (await db.Journals.Include(j => j.Lines).SingleAsync(j => j.SourceKey == $"till:{till.Id}")).Lines.Sum(l => l.Debit));
    }

    async Task<(HttpClient Cashier, HttpClient Manager, int Outlet, int Item)> Drawer(string outlet, decimal opening)
    {
        var cashier = await factory.As($"{outlet}.cashier");
        var manager = await factory.As($"{outlet}.manager");
        var id = (await cashier.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        var item = (await cashier.GetFromJsonAsync<List<OutletMenuItemDto>>($"/api/outlets/{id}/menu", Json))!.First(m => m.Available).Id;
        (await cashier.PostAsJsonAsync($"/api/outlets/{id}/till/open", new { openingFloat = opening }, Json)).EnsureSuccessStatusCode();
        return (cashier, manager, id, item);
    }

    async Task<TillDto> Till(HttpClient http, int outlet) => (await http.GetFromJsonAsync<TillState>($"/api/outlets/{outlet}/till", Json))!.Open!;

    [Fact]
    public async Task Cash_a_rider_collects_is_in_the_drawer_only_once_it_is_handed_in()
    {
        var (cashier, manager, outlet, item) = await Drawer("lakeside", 500);
        var zone = (await cashier.GetFromJsonAsync<List<ZoneDto>>($"/api/outlets/{outlet}/delivery-zones", Json))!.Single(z => z.Name == "Within 3 km").Id;
        async Task<(OrderDto Order, string Url)> Send()
        {
            var order = (await (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/orders", new { type = "Delivery", paymentMethod = "Cash", deliveryZoneId = zone,
                deliveryAddress = "Baidam Road 6", customerPhone = "9841000000", lines = new[] { new { menuItemId = item, quantity = 3 } } }, Json)).Content.ReadFromJsonAsync<OrderDto>(Json))!;
            var job = (await cashier.GetFromJsonAsync<List<DeliveryDto>>($"/api/outlets/{outlet}/deliveries", Json))!.Single(d => d.OrderId == order.Id);
            return (order, $"/api/outlets/{outlet}/deliveries/{job.Id}");
        }
        var rider = (await manager.GetFromJsonAsync<List<RiderDto>>($"/api/outlets/{outlet}/riders", Json))!.First().UserId;
        var (order, url) = await Send();
        Assert.Equal(500m, (await Till(cashier, outlet)).ExpectedCash);

        (await cashier.PostAsJsonAsync($"{url}/assign", new { riderId = rider }, Json)).EnsureSuccessStatusCode();
        for (var i = 0; i < 2; i++) await cashier.PostAsync($"/api/outlets/{outlet}/orders/{order.Id}/advance", null);
        (await cashier.PostAsync($"{url}/pickup", null)).EnsureSuccessStatusCode();
        (await cashier.PostAsJsonAsync($"{url}/delivered", new { cashCollected = order.Total - 10 }, Json)).EnsureSuccessStatusCode();
        Assert.Equal(500m, (await Till(cashier, outlet)).ExpectedCash);

        (await manager.PostAsync($"/api/outlets/{outlet}/riders/{rider}/cash-in", null)).EnsureSuccessStatusCode();
        var till = await Till(cashier, outlet);
        Assert.Equal((0m, order.Total - 10, 490m + order.Total), (till.CashSales, till.CashDelivery, till.ExpectedCash));

        // Nobody home: no cash came in, so giving "back" the price of it takes nothing out of the drawer either.
        var (lost, lostUrl) = await Send();
        (await manager.PostAsJsonAsync($"{lostUrl}/failed", new { reason = "Nobody home" }, Json)).EnsureSuccessStatusCode();
        (await manager.PostAsync($"/api/outlets/{outlet}/orders/{lost.Id}/cancel", null)).EnsureSuccessStatusCode();
        till = await Till(cashier, outlet);
        Assert.Equal((0m, 490m + order.Total), (till.CashRefunds, till.ExpectedCash));
    }

    [Fact]
    public async Task Cash_for_gift_cards_and_wallets_goes_into_the_drawer()
    {
        var (cashier, manager, outlet, _) = await Drawer("connaughtplace", 1000);
        var card = (await (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/gift-cards", new { amount = 500, paymentMethod = "Cash" }, Json)).Content.ReadFromJsonAsync<GiftCardDto>(Json))!;
        (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/gift-cards", new { amount = 700, paymentMethod = "Card" }, Json)).EnsureSuccessStatusCode();
        int member;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDb>();
            var c = new Customer { Name = "Asha", Phone = "9812300044", CountryCode = "IN", CreatedAt = DateTimeOffset.UtcNow };
            db.Customers.Add(c);
            await db.SaveChangesAsync();
            member = c.Id;
        }
        (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/wallet/{member}/top-up", new { amount = 300, paymentMethod = "Cash" }, Json)).EnsureSuccessStatusCode();
        var till = await Till(cashier, outlet);
        Assert.Equal((800m, 1800m), (till.CashPrepaid, till.ExpectedCash));

        (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/gift-cards/{card.Code}/void", new { reason = "Sold by mistake" }, Json)).EnsureSuccessStatusCode();
        till = await Till(cashier, outlet);
        Assert.Equal((300m, 1300m), (till.CashPrepaid, till.ExpectedCash));
    }
}
