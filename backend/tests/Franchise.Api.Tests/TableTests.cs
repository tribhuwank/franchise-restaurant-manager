using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Franchise.Api.Tests;

[Collection("db")]
public class TableTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    async Task<(HttpClient Http, int Outlet, Dictionary<string, OutletMenuItemDto> Menu)> Setup(string user)
    {
        var http = await factory.As(user);
        var outlet = (await http.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        var menu = (await http.GetFromJsonAsync<List<OutletMenuItemDto>>($"/api/outlets/{outlet}/menu", Json))!.ToDictionary(m => m.Name);
        return (http, outlet, menu);
    }

    static async Task<List<TableDto>> Tables(HttpClient http, int outlet) => (await http.GetFromJsonAsync<List<TableDto>>($"/api/outlets/{outlet}/tables", Json))!;

    static async Task<TabDto> Open(HttpClient http, int outlet, int tableId, int covers)
    {
        var res = await http.PostAsJsonAsync($"/api/outlets/{outlet}/tables/{tableId}/tabs", new { covers });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<TabDto>(Json))!;
    }

    static async Task<OrderDto> Round(HttpClient http, int outlet, int tabId, params (int Id, int Qty)[] lines)
    {
        var res = await http.PostAsJsonAsync($"/api/outlets/{outlet}/orders",
            new { type = "DineIn", paymentMethod = "Tab", tabId, lines = lines.Select(l => new { menuItemId = l.Id, quantity = l.Qty }) }, Json);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<OrderDto>(Json))!;
    }

    static Task<HttpResponseMessage> Bill(HttpClient http, int outlet, int tabId, object bills) =>
        http.PostAsJsonAsync($"/api/outlets/{outlet}/tabs/{tabId}/bills", new { bills }, Json);

    static async Task<SalesTotalsDto> Today(HttpClient manager, int outlet) =>
        (await manager.GetFromJsonAsync<SalesReportDto>($"/api/reports/sales?outletId={outlet}", Json))!.Totals;

    [Fact]
    public async Task Every_outlet_starts_with_eight_tables_and_managers_can_add_more()
    {
        var (manager, outlet, _) = await Setup("thamel.manager");
        var tables = await Tables(manager, outlet);
        Assert.Equal(8, tables.Count);
        Assert.Equal("T1", tables[0].Name);

        var res = await manager.PostAsJsonAsync($"/api/outlets/{outlet}/tables", new { name = "Rooftop 1", seats = 2, area = "Rooftop", sortOrder = 20 });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/tables", new { name = "T1", seats = 4 })).StatusCode);
        var cashier = await factory.As("thamel.cashier");
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/tables", new { name = "X", seats = 4 })).StatusCode);
    }

    [Fact]
    public async Task Rounds_go_to_the_kitchen_unpaid_and_one_bill_settles_the_table()
    {
        var (cashier, outlet, menu) = await Setup("lakeside.cashier");
        var manager = await factory.As("lakeside.manager");
        var before = await Today(manager, outlet);
        var table = (await Tables(cashier, outlet)).First(t => t.Name == "T2");
        var tab = await Open(cashier, outlet, table.Id, 3);
        Assert.Equal(HttpStatusCode.Conflict, (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/tables/{table.Id}/tabs", new { covers = 2 })).StatusCode);

        var pizza = menu["Margherita pizza"];
        var r1 = await Round(cashier, outlet, tab.Id, (pizza.Id, 2));
        Assert.Equal("TabRound", r1.Kind);
        Assert.Equal("New", r1.Status);
        Assert.Equal("T2", r1.TableName);
        Assert.Null(r1.Payment);
        await Round(cashier, outlet, tab.Id, (pizza.Id, 1));
        var kitchen = (await cashier.GetFromJsonAsync<List<OrderDto>>($"/api/outlets/{outlet}/orders?open=true", Json))!;
        Assert.Contains(kitchen, o => o.Id == r1.Id);

        // A round can't be invoiced on its own, and it isn't a sale until the bill is paid.
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/orders/{r1.Id}/invoice", new { })).StatusCode);
        Assert.Equal(before.Orders, (await Today(manager, outlet)).Orders);

        var open = (await Tables(cashier, outlet)).Single(t => t.Id == table.Id).Tab!;
        Assert.Equal(2, open.Rounds);
        Assert.Equal(pizza.Price * 3, open.Total); // Nepal prices include VAT

        var res = await Bill(cashier, outlet, tab.Id, new[] { new { paymentMethod = "Cash" } });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var done = (await res.Content.ReadFromJsonAsync<TabDto>(Json))!;
        Assert.Equal("Closed", done.Status);
        Assert.Empty(done.Remaining);
        var bill = Assert.Single(done.Bills);
        Assert.Equal("TabBill", bill.Kind);
        Assert.Equal("Served", bill.Status);
        Assert.Equal(pizza.Price * 3, bill.Total);
        Assert.Equal(3, Assert.Single(bill.Lines).Quantity);
        kitchen = (await cashier.GetFromJsonAsync<List<OrderDto>>($"/api/outlets/{outlet}/orders?open=true", Json))!;
        Assert.DoesNotContain(kitchen, o => o.Id == bill.Id);

        var after = await Today(manager, outlet);
        Assert.Equal(before.Orders + 1, after.Orders);
        Assert.Null((await Tables(cashier, outlet)).Single(t => t.Id == table.Id).Tab);
        // The table is free again, and the old tab takes no more rounds.
        await Open(cashier, outlet, table.Id, 2);
        Assert.Equal(HttpStatusCode.Conflict, (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/orders",
            new { type = "DineIn", paymentMethod = "Tab", tabId = tab.Id, lines = new[] { new { menuItemId = pizza.Id, quantity = 1 } } })).StatusCode);
    }

    [Fact]
    public async Task A_table_splits_its_bill_by_items_and_closes_when_the_wallet_bill_is_paid()
    {
        var (cashier, outlet, menu) = await Setup("thamel.cashier");
        var table = (await Tables(cashier, outlet)).First(t => t.Name == "T7");
        var tab = await Open(cashier, outlet, table.Id, 4);
        var (pizza, other) = (menu["Margherita pizza"], menu.Values.First(m => m.Name != "Margherita pizza"));
        await Round(cashier, outlet, tab.Id, (pizza.Id, 2), (other.Id, 1));

        // More than was ordered, and an item that wasn't ordered at all.
        Assert.Equal(HttpStatusCode.BadRequest, (await Bill(cashier, outlet, tab.Id, new[] { new { paymentMethod = "Cash", lines = new[] { new { menuItemId = pizza.Id, quantity = 3 } } } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Bill(cashier, outlet, tab.Id, new[] { new { paymentMethod = "Cash", lines = new[] { new { menuItemId = 999999, quantity = 1 } } } })).StatusCode);

        factory.Khalti.Next = CheckState.Pending;
        var res = await Bill(cashier, outlet, tab.Id, new object[]
        {
            new { paymentMethod = "Cash", lines = new[] { new { menuItemId = pizza.Id, quantity = 1 } } },
            new { paymentMethod = "Khalti" }, // everything else
        });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var split = (await res.Content.ReadFromJsonAsync<TabDto>(Json))!;
        Assert.Equal("Open", split.Status); // the Khalti bill isn't paid yet
        Assert.Empty(split.Remaining);
        Assert.Equal(2, split.Bills.Count);
        var cash = split.Bills.Single(b => b.PaymentMethod == "Cash");
        var wallet = split.Bills.Single(b => b.PaymentMethod == "Khalti");
        Assert.Equal(pizza.Price, cash.Total);
        Assert.Equal(pizza.Price + other.Price, wallet.Total);
        Assert.Equal("AwaitingPayment", wallet.Status);
        Assert.NotEqual(cash.Number, wallet.Number);

        // Nothing is left for another bill, and the table can't be closed while a bill is unpaid.
        Assert.Equal(HttpStatusCode.Conflict, (await Bill(cashier, outlet, tab.Id, new[] { new { paymentMethod = "Cash" } })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/tabs/{tab.Id}/close", new { force = true })).StatusCode);

        factory.Khalti.Next = CheckState.Paid;
        var paid = (await (await cashier.PostAsync($"/api/outlets/{outlet}/orders/{wallet.Id}/payment/check", null)).Content.ReadFromJsonAsync<OrderDto>(Json))!;
        factory.Khalti.Next = CheckState.Pending;
        Assert.Equal("Served", paid.Status);
        var closed = (await cashier.GetFromJsonAsync<TabDto>($"/api/outlets/{outlet}/tabs/{tab.Id}", Json))!;
        Assert.Equal("Closed", closed.Status);
        var kitchen = (await cashier.GetFromJsonAsync<List<OrderDto>>($"/api/outlets/{outlet}/orders?open=true", Json))!;
        Assert.DoesNotContain(kitchen, o => o.Id == wallet.Id);
    }

    [Fact]
    public async Task A_cancelled_wallet_bill_puts_its_items_back_on_the_table()
    {
        var (cashier, outlet, menu) = await Setup("thamel.cashier");
        var table = (await Tables(cashier, outlet)).First(t => t.Name == "T8");
        var tab = await Open(cashier, outlet, table.Id, 2);
        var pizza = menu["Margherita pizza"];
        await Round(cashier, outlet, tab.Id, (pizza.Id, 2));
        factory.Khalti.Next = CheckState.Pending;
        var billed = (await (await Bill(cashier, outlet, tab.Id, new[] { new { paymentMethod = "Khalti" } })).Content.ReadFromJsonAsync<TabDto>(Json))!;
        var wallet = Assert.Single(billed.Bills);

        Assert.Equal(HttpStatusCode.OK, (await cashier.PostAsync($"/api/outlets/{outlet}/orders/{wallet.Id}/cancel", null)).StatusCode);
        var back = (await cashier.GetFromJsonAsync<TabDto>($"/api/outlets/{outlet}/tabs/{tab.Id}", Json))!;
        Assert.Equal("Open", back.Status);
        Assert.Equal(2, Assert.Single(back.Remaining).Quantity);

        var res = await Bill(cashier, outlet, tab.Id, new[] { new { paymentMethod = "Card" } });
        Assert.Equal("Closed", (await res.Content.ReadFromJsonAsync<TabDto>(Json))!.Status);
    }

    [Fact]
    public async Task Guests_move_tables_and_only_a_manager_cancels_a_round_or_force_closes()
    {
        var (cashier, outlet, menu) = await Setup("koramangala.cashier");
        var manager = await factory.As("koramangala.manager");
        var tables = await Tables(cashier, outlet);
        var (t3, t4, t5) = (tables.Single(t => t.Name == "T3"), tables.Single(t => t.Name == "T4"), tables.Single(t => t.Name == "T5"));
        var tab = await Open(cashier, outlet, t3.Id, 2);
        var busy = await Open(cashier, outlet, t5.Id, 2);

        Assert.Equal(HttpStatusCode.Conflict, (await cashier.PutAsJsonAsync($"/api/outlets/{outlet}/tabs/{tab.Id}", new { tableId = t5.Id })).StatusCode);
        var moved = (await (await cashier.PutAsJsonAsync($"/api/outlets/{outlet}/tabs/{tab.Id}", new { tableId = t4.Id, covers = 3 })).Content.ReadFromJsonAsync<TabDto>(Json))!;
        Assert.Equal("T4", moved.TableName);
        Assert.Equal(3, moved.Covers);

        var item = menu.Values.First();
        var round = await Round(cashier, outlet, tab.Id, (item.Id, 1));
        Assert.Equal("T4", round.TableName);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.PostAsync($"/api/outlets/{outlet}/orders/{round.Id}/cancel", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/tabs/{tab.Id}/close", new { })).StatusCode);

        var cancelled = (await (await manager.PostAsync($"/api/outlets/{outlet}/orders/{round.Id}/cancel", null)).Content.ReadFromJsonAsync<OrderDto>(Json))!;
        Assert.Equal("Cancelled", cancelled.Status);
        Assert.Null(cancelled.Payment);

        // Nothing left on it now, so a cashier can close it; it was never billed, so it counts as cancelled.
        var closed = (await (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/tabs/{tab.Id}/close", new { })).Content.ReadFromJsonAsync<TabDto>(Json))!;
        Assert.Equal("Cancelled", closed.Status);

        await Round(cashier, outlet, busy.Id, (item.Id, 1));
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/tabs/{busy.Id}/close", new { force = true })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/tabs/{busy.Id}/close", new { force = true })).StatusCode);
    }

    [Fact]
    public async Task Tab_is_not_a_payment_method_for_a_counter_order()
    {
        var (cashier, outlet, menu) = await Setup("thamel.cashier");
        var lines = new[] { new { menuItemId = menu.Values.First().Id, quantity = 1 } };
        Assert.Equal(HttpStatusCode.BadRequest, (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/orders", new { type = "Takeaway", paymentMethod = "Tab", lines })).StatusCode);
        var tab = await Open(cashier, outlet, (await Tables(cashier, outlet)).First(t => t.Name == "T1").Id, 1);
        Assert.Equal(HttpStatusCode.BadRequest, (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/orders", new { type = "DineIn", paymentMethod = "Cash", tabId = tab.Id, lines })).StatusCode);
    }

    static Task<HttpResponseMessage> TakeOff(HttpClient http, int outlet, int order, int item, int quantity, string? reason = "Sent back, cold") =>
        http.PostAsJsonAsync($"/api/outlets/{outlet}/orders/{order}/remove-item", new { menuItemId = item, quantity, reason }, Json);

    [Fact]
    public async Task A_manager_takes_one_dish_off_a_table_after_the_kitchen_has_started()
    {
        var (cashier, outlet, menu) = await Setup("connaughtplace.cashier");
        var manager = await factory.As("connaughtplace.manager");
        var items = menu.Values.Where(m => m.Available).Take(2).ToList();
        var table = (await Tables(cashier, outlet)).First(t => t.Tab is null);
        var tab = await Open(cashier, outlet, table.Id, 2);
        var round = await Round(cashier, outlet, tab.Id, (items[0].Id, 2), (items[1].Id, 1));
        (await cashier.PostAsync($"/api/outlets/{outlet}/orders/{round.Id}/advance", null)).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.Forbidden, (await TakeOff(cashier, outlet, round.Id, items[0].Id, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await TakeOff(manager, outlet, round.Id, items[0].Id, 1, " ")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await TakeOff(manager, outlet, round.Id, items[0].Id, 3)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await TakeOff(manager, outlet, round.Id, items[0].Id, 0)).StatusCode);

        var after = (await (await TakeOff(manager, outlet, round.Id, items[0].Id, 1)).Content.ReadFromJsonAsync<TabDto>(Json))!;
        Assert.Equal([(items[0].Id, 1), (items[1].Id, 1)], after.Remaining.Select(l => (l.MenuItemId, l.Quantity)));
        var kept = Assert.Single(after.Rounds);
        Assert.Equal((items[0].Price + items[1].Price, "Preparing"), (kept.Subtotal, kept.Status));
        Assert.Equal(after.RemainingTotal, kept.Total);

        // Once a dish is on a bill, it comes off by refunding the bill.
        (await Bill(cashier, outlet, tab.Id, new[] { new { paymentMethod = "Cash", lines = new[] { new { menuItemId = items[0].Id, quantity = 1 } } } })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await TakeOff(manager, outlet, round.Id, items[0].Id, 1)).StatusCode);

        // Taking off the last thing still to pay leaves the table settled.
        after = (await (await TakeOff(manager, outlet, round.Id, items[1].Id, 1)).Content.ReadFromJsonAsync<TabDto>(Json))!;
        Assert.Equal("Closed", after.Status);
    }

    [Fact]
    public async Task Taking_a_dish_off_before_cooking_puts_its_ingredients_back()
    {
        var (cashier, outlet, menu) = await Setup("koramangala.cashier");
        var manager = await factory.As("koramangala.manager");
        var pizza = menu["Margherita pizza"];
        async Task<decimal> Stock() => (await manager.GetFromJsonAsync<List<StockDto>>($"/api/outlets/{outlet}/stock", Json))!.Sum(s => s.Quantity);
        var tab = await Open(cashier, outlet, (await Tables(cashier, outlet)).First(t => t.Tab is null).Id, 2);
        var before = await Stock();
        var round = await Round(cashier, outlet, tab.Id, (pizza.Id, 2));
        var used = before - await Stock();
        Assert.True(used > 0);

        (await TakeOff(manager, outlet, round.Id, pizza.Id, 1, "Changed their mind")).EnsureSuccessStatusCode();
        Assert.Equal(before - used / 2, await Stock());
        var empty = (await (await TakeOff(manager, outlet, round.Id, pizza.Id, 1, "Changed their mind")).Content.ReadFromJsonAsync<TabDto>(Json))!;
        Assert.Equal(before, await Stock());
        Assert.Equal("Cancelled", Assert.Single(empty.Rounds).Status);
        Assert.Equal("Open", empty.Status);
    }
}
