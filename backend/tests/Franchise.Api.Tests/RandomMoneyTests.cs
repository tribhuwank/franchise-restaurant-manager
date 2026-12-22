using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Franchise.Api.Tests;

/// <summary>
/// Random bills, refunds and khatas through the real API and database, checked against what a careful cashier would work out.
/// The rules on their own are tested with far more cases in Franchise.Money.Tests.
/// </summary>
[Collection("db")]
public class RandomMoneyTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    readonly Random random = new(Isolation.Seed);

    sealed record Till(HttpClient Cashier, HttpClient Manager, int Outlet, List<OutletMenuItemDto> Menu);

    async Task<Till> At(string slug)
    {
        var cashier = await factory.As($"{slug}.cashier");
        var outlet = (await cashier.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        return new Till(cashier, await factory.As($"{slug}.manager"), outlet, (await cashier.GetFromJsonAsync<List<OutletMenuItemDto>>($"/api/outlets/{outlet}/menu", Json))!);
    }

    /// <summary>Prices with odd paisa, so tax has something to round.</summary>
    async Task OddPrices() => await InDb(async db =>
    {
        foreach (var p in await db.MenuPrices.ToListAsync()) p.Price = random.Next(1_000, 90_000) / 100m;
        return await db.SaveChangesAsync();
    });

    async Task<T> InDb<T>(Func<AppDb, Task<T>> f)
    {
        using var scope = factory.Services.CreateScope();
        return await f(scope.ServiceProvider.GetRequiredService<AppDb>());
    }

    static async Task<T> Read<T>(HttpResponseMessage res)
    {
        Assert.True(res.IsSuccessStatusCode, $"seed {Isolation.Seed}: {res.RequestMessage?.RequestUri} gave {(int)res.StatusCode} {await res.Content.ReadAsStringAsync()}");
        return (await res.Content.ReadFromJsonAsync<T>(Json))!;
    }

    object[] SomeFood(Till t, int most = 4) =>
        [.. t.Menu.OrderBy(_ => random.Next()).Take(random.Next(1, most + 1)).Select(m => new { menuItemId = m.Id, quantity = random.Next(1, 4) })];

    /// <summary>Cuts an amount into one to five random pieces.</summary>
    List<decimal> Pieces(decimal amount)
    {
        var paisa = (int)(amount * 100);
        var cuts = Enumerable.Range(0, random.Next(0, 5)).Select(_ => random.Next(1, paisa)).Append(0).Append(paisa).Distinct().Order().ToList();
        return [.. cuts.Zip(cuts.Skip(1), (a, b) => (b - a) / 100m)];
    }

    async Task<decimal> OutputTax(int outlet) => await InDb(async db =>
    {
        await Accounting.PostAsync(db, TimeProvider.System);
        return await (from l in db.JournalLines join j in db.Journals on l.JournalId equals j.Id join a in db.Accounts on l.AccountId equals a.Id
            where j.OutletId == outlet && a.Code == "2100" select l.Credit - l.Debit).SumAsync();
    });

    [Theory]
    [InlineData("thamel", "123456789")]
    [InlineData("koramangala", "29ABCDE1234F1Z5")]
    public async Task Refunding_bills_in_pieces_leaves_no_tax_behind_in_the_tax_books_or_the_accounts(string slug, string taxId)
    {
        await OddPrices();
        var t = await At(slug);
        (await (await factory.As("hq")).PutAsJsonAsync($"/api/outlets/{t.Outlet}/details", new { legalName = "Sample Foods Pvt Ltd", taxRegistration = taxId })).EnsureSuccessStatusCode();
        var taxBefore = await OutputTax(t.Outlet);
        var invoices = new Dictionary<string, OrderDto>();
        for (var i = 0; i < 40; i++)
        {
            var order = await Read<OrderDto>(await t.Cashier.PostAsJsonAsync($"/api/outlets/{t.Outlet}/orders", new { type = "Takeaway", paymentMethod = "Cash", lines = SomeFood(t) }, Json));
            Assert.Equal(order.Total, order.Subtotal + order.Tax);
            await t.Cashier.PostAsync($"/api/outlets/{t.Outlet}/orders/{order.Id}/advance", null); // cooking, so a full refund doesn't cancel it
            var invoiced = random.Next(4) > 0;
            if (invoiced) invoices[(await Read<InvoiceDto>(await t.Cashier.PostAsJsonAsync($"/api/outlets/{t.Outlet}/orders/{order.Id}/invoice", new { buyerName = "A", buyerAddress = "B" }, Json))).Number] = order;
            foreach (var amount in Pieces(order.Total))
                await Read<RefundDto>(await t.Manager.PostAsJsonAsync($"/api/outlets/{t.Outlet}/orders/{order.Id}/refunds", new { amount, reason = "Random" }, Json));
        }
        var book = (await t.Manager.GetFromJsonAsync<TaxBook>($"/api/outlets/{t.Outlet}/tax-books/returns", Json))!;
        foreach (var (number, order) in invoices)
        {
            var notes = book.Rows.Where(r => r.AgainstNumber == number).ToList();
            Assert.True((order.Total, order.Tax) == (notes.Sum(n => n.Total), notes.Sum(n => n.Tax)),
                $"seed {Isolation.Seed}: invoice {number} was {order.Total} with {order.Tax} tax, its credit notes add up to {notes.Sum(n => n.Total)} with {notes.Sum(n => n.Tax)}");
        }
        Assert.Equal(taxBefore, await OutputTax(t.Outlet));
    }

    [Fact]
    public async Task A_refunded_tip_takes_no_vat_back()
    {
        var anon = factory.CreateClient();
        var t = await At("lakeside");
        (await (await factory.As("hq")).PutAsJsonAsync($"/api/outlets/{t.Outlet}/details", new { legalName = "Sample Foods Pvt Ltd", taxRegistration = "123456789" })).EnsureSuccessStatusCode();
        var shop = (await anon.GetFromJsonAsync<ShopOutlet>($"/api/shop/outlets/{t.Outlet}", Json))!;
        async Task<OrderDto> Place(string phone)
        {
            var track = await Read<Track>(await anon.PostAsJsonAsync($"/api/shop/outlets/{t.Outlet}/orders", new { type = "Delivery", name = "Asha", phone, paymentMethod = "Cash", tip = 100,
                zoneId = shop.Zones[0].Id, address = "Lakeside Road 6, Pokhara", lines = new[] { new { menuItemId = shop.Menu.MaxBy(m => m.Price)!.Id, quantity = 2 } } }, Json));
            var order = (await t.Cashier.GetFromJsonAsync<List<OrderDto>>($"/api/outlets/{t.Outlet}/orders", Json))!.Single(o => o.Number == track.Number);
            await t.Cashier.PostAsync($"/api/outlets/{t.Outlet}/orders/{order.Id}/advance", null);
            return order;
        }
        Task<HttpResponseMessage> Refund(OrderDto o, decimal amount) => t.Manager.PostAsJsonAsync($"/api/outlets/{t.Outlet}/orders/{o.Id}/refunds", new { amount, reason = "Late" }, Json);

        var taxBefore = await OutputTax(t.Outlet);
        var order = await Place("9846000021");
        await Read<InvoiceDto>(await t.Cashier.PostAsJsonAsync($"/api/outlets/{t.Outlet}/orders/{order.Id}/invoice", new { buyerName = "A", buyerAddress = "B" }, Json));
        // Paid total + 100 tip. Give back half the bill, then the rest with the tip, then nothing is left.
        var half = Math.Round(order.Total / 2, 2);
        await Read<RefundDto>(await Refund(order, half));
        var last = await Read<RefundDto>(await Refund(order, order.Total - half + 60));
        Assert.Contains("Tip, not on invoice", last.Text);
        var tip = await Read<RefundDto>(await Refund(order, 40));
        Assert.Null(tip.CreditNoteNumber); // nothing is left on the invoice to credit
        var book = (await t.Manager.GetFromJsonAsync<TaxBook>($"/api/outlets/{t.Outlet}/tax-books/returns", Json))!;
        Assert.Equal((order.Total, order.Tax), (book.Total, book.Tax));

        // The same without an invoice, where only the accounts know the tax.
        var plain = await Place("9846000022");
        await Read<RefundDto>(await Refund(plain, plain.Total + 100));
        Assert.Equal(taxBefore, await OutputTax(t.Outlet));
    }

    [Fact]
    public async Task Points_worth_a_fraction_of_a_paisa_still_leave_a_bill_in_whole_paisa()
    {
        await OddPrices();
        var t = await At("thamel");
        var hq = await factory.As("hq");
        Task<HttpResponseMessage> Set(string worth, string fewest) => hq.PutAsJsonAsync("/api/settings", new { values = new object[] {
            new { key = "loyalty.pointValue", scope = "NP", value = worth }, new { key = "loyalty.minRedeem", scope = "NP", value = fewest } } }, Json);
        await InDb(async db =>
        {
            db.Customers.Add(new Customer { CountryCode = "NP", Phone = "9841222333", Points = 100_000, CreatedAt = DateTimeOffset.UtcNow });
            return await db.SaveChangesAsync();
        });
        try
        {
            for (var i = 0; i < 25; i++)
            {
                (await Set($"0.{random.Next(100, 10_000):D4}", "1")).EnsureSuccessStatusCode();
                var placed = await Read<OrderDto>(await t.Cashier.PostAsJsonAsync($"/api/outlets/{t.Outlet}/orders",
                    new { type = "Takeaway", paymentMethod = "Cash", lines = SomeFood(t), customerPhone = "9841222333", redeemPoints = random.Next(1, 10) }, Json));
                var saved = await InDb(db => db.Orders.Where(o => o.Id == placed.Id).Select(o => new { o.Subtotal, o.Tax, o.Total, Paid = o.Payments.Sum(p => p.Amount) }).SingleAsync());
                Assert.True(saved.Total == saved.Subtotal + saved.Tax && saved.Paid == saved.Total, $"seed {Isolation.Seed}: {saved}");
                Assert.Equal((saved.Subtotal, saved.Tax, saved.Total), (placed.Subtotal, placed.Tax, placed.Total)); // the customer was told what was saved
            }
        }
        finally { (await Set("", "")).EnsureSuccessStatusCode(); }
    }

    [Fact]
    public async Task Random_khata_use_always_leaves_the_balance_a_careful_cashier_would_have()
    {
        await OddPrices();
        var t = await At("thamel");
        var url = $"/api/outlets/{t.Outlet}/khata";
        for (var person = 0; person < 4; person++)
        {
            var (owed, limit) = (random.Next(0, 200_000) / 100m, (decimal)random.Next(1_000, 6_000));
            var phone = $"98{random.Next(10_000_000, 99_999_999)}";
            var id = (await Read<CreditStatement>(await t.Manager.PostAsJsonAsync(url, new { name = $"Person {person}", phone, limit, opening = owed }))).Account.Id;
            var entries = owed > 0 ? 1 : 0;
            var bills = new List<(int Order, decimal Left)>();
            for (var step = 0; step < 30; step++)
            {
                var amount = random.Next(1, 150_000) / 100m;
                HttpResponseMessage res;
                bool allowed;
                var change = 0m;
                switch (random.Next(6))
                {
                    case 0 or 1:
                        res = await t.Cashier.PostAsJsonAsync($"/api/outlets/{t.Outlet}/orders", new { type = "Takeaway", paymentMethod = "Credit", creditAccountId = id, lines = SomeFood(t, 2) }, Json);
                        if (res.IsSuccessStatusCode)
                        {
                            var bill = await Read<OrderDto>(res);
                            change = bill.Total;
                            bills.Add((bill.Id, bill.Total));
                            allowed = owed + change <= limit;
                        }
                        else allowed = !(await res.Content.ReadAsStringAsync()).Contains("over the limit"); // any other refusal is wrong
                        break;
                    case 2:
                        (res, allowed, change) = (await t.Cashier.PostAsJsonAsync($"{url}/{id}/payments", new { amount, method = "Cash" }), amount <= owed, -amount);
                        break;
                    case 3:
                        (res, allowed, change) = (await t.Manager.PostAsJsonAsync($"{url}/{id}/write-off", new { amount, reason = "Random" }), amount <= owed, -amount);
                        break;
                    case 4 when bills.Count > 0:
                        var at = random.Next(bills.Count);
                        var (order, left) = bills[at];
                        amount = Math.Min(amount, left + 1);
                        (res, allowed, change) = (await t.Manager.PostAsJsonAsync($"/api/outlets/{t.Outlet}/orders/{order}/refunds", new { amount, reason = "Random" }), amount <= left, -amount);
                        if (allowed) bills[at] = (order, left - amount);
                        if (allowed && left == amount) bills.RemoveAt(at);
                        break;
                    default:
                        limit = random.Next(1_000, 6_000);
                        (res, allowed) = (await t.Manager.PutAsJsonAsync($"{url}/{id}", new { name = $"Person {person}", phone, limit, active = true }), true);
                        break;
                }
                Assert.True(allowed == res.IsSuccessStatusCode, $"seed {Isolation.Seed} step {step}: owed {owed}, limit {limit}, {res.RequestMessage!.RequestUri} gave {(int)res.StatusCode} {await res.Content.ReadAsStringAsync()}");
                if (allowed && change != 0) (owed, entries) = (owed + change, entries + 1);
                var now = (await t.Cashier.GetFromJsonAsync<CreditStatement>($"{url}/{id}", Json))!;
                Assert.True(owed == now.Account.Balance && entries == now.Entries.Count, $"seed {Isolation.Seed} step {step}: should owe {owed} after {entries} entries, khata says {now.Account.Balance} after {now.Entries.Count}");
                Assert.Equal(owed, now.Entries.Sum(e => e.Amount));
            }
            // Every line's running balance follows from the one before it.
            var running = 0m;
            foreach (var e in await InDb(db => db.CreditEntries.Where(e => e.AccountId == id).OrderBy(e => e.Id).ToListAsync())) Assert.Equal(running += e.Amount, e.BalanceAfter);
        }
    }

    [Fact]
    public async Task Payments_taken_on_one_khata_at_the_same_moment_are_never_lost_or_counted_twice()
    {
        var t = await At("thamel");
        var url = $"/api/outlets/{t.Outlet}/khata";
        var id = (await Read<CreditStatement>(await t.Manager.PostAsJsonAsync(url, new { name = "Busy", phone = "9841777666", limit = 100, opening = 1000 }))).Account.Id;
        var results = await Task.WhenAll(Enumerable.Range(0, 30).Select(_ => t.Cashier.PostAsJsonAsync($"{url}/{id}/payments", new { amount = 70, method = "Cash" })));
        var taken = results.Count(r => r.IsSuccessStatusCode);
        Assert.InRange(taken, 1, 14); // 14 x 70 is the most that fits in 1000
        Assert.All(results, r => Assert.True(r.IsSuccessStatusCode || r.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.BadRequest, $"{r.StatusCode}"));
        var now = (await t.Cashier.GetFromJsonAsync<CreditStatement>($"{url}/{id}", Json))!;
        Assert.Equal(1000 - 70 * taken, now.Account.Balance);
        Assert.Equal(now.Account.Balance, now.Entries.Sum(e => e.Amount));
    }

    [Fact]
    public async Task Randomly_split_tables_collect_the_whole_bill()
    {
        await OddPrices();
        var t = await At("lakeside");
        var table = (await t.Cashier.GetFromJsonAsync<List<TableDto>>($"/api/outlets/{t.Outlet}/tables", Json))![0];
        for (var i = 0; i < 20; i++)
        {
            var tab = await Read<TabDto>(await t.Cashier.PostAsJsonAsync($"/api/outlets/{t.Outlet}/tables/{table.Id}/tabs", new { covers = 3 }));
            for (var r = random.Next(1, 4); r > 0; r--)
                await Read<OrderDto>(await t.Cashier.PostAsJsonAsync($"/api/outlets/{t.Outlet}/orders", new { type = "DineIn", paymentMethod = "Tab", tabId = tab.Id, lines = SomeFood(t) }, Json));
            tab = (await t.Cashier.GetFromJsonAsync<TabDto>($"/api/outlets/{t.Outlet}/tabs/{tab.Id}", Json))!;
            var whole = tab.RemainingTotal;
            // Hand every single item to one of up to four guests.
            var guests = tab.Remaining.SelectMany(l => Enumerable.Repeat(l.MenuItemId, l.Quantity)).GroupBy(_ => random.Next(4))
                .Select(g => new { paymentMethod = "Cash", lines = g.GroupBy(x => x).Select(x => new { menuItemId = x.Key, quantity = x.Count() }).ToList() }).ToList();
            var done = await Read<TabDto>(await t.Cashier.PostAsJsonAsync($"/api/outlets/{t.Outlet}/tabs/{tab.Id}/bills", new { bills = guests }, Json));
            Assert.Equal(("Closed", guests.Count), (done.Status, done.Bills.Count));
            Assert.True(whole == done.Bills.Sum(b => b.Total), $"seed {Isolation.Seed}: the table owed {whole}, the bills came to {done.Bills.Sum(b => b.Total)}");
        }
    }

    [Fact]
    public async Task Posting_to_the_accounts_from_many_places_at_once_posts_every_sale_once()
    {
        var t = await At("thamel");
        var placed = new System.Collections.Concurrent.ConcurrentBag<int>();
        var food = new[] { new { menuItemId = t.Menu[0].Id, quantity = 1 } };
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(async () =>
        {
            for (var i = 0; i < 12; i++)
            {
                placed.Add((await Read<OrderDto>(await t.Cashier.PostAsJsonAsync($"/api/outlets/{t.Outlet}/orders", new { type = "Takeaway", paymentMethod = "Cash", lines = food }, Json))).Id);
                await InDb(db => Accounting.PostAsync(db, TimeProvider.System));
            }
        })));
        // Without waiting for the next sweep: whoever placed the sale finds it in the books.
        var keys = placed.Select(id => $"sale:{id}").ToList();
        Assert.Equal(keys.Count, await InDb(db => db.Journals.CountAsync(j => keys.Contains(j.SourceKey!))));
    }
}
