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
            // Most bills get a tax invoice, some of them only after part or all of the money has been given back.
            var pieces = Pieces(order.Total);
            var invoiceAfter = random.Next(4) > 0 ? random.Next(pieces.Count + 1) : -1;
            for (var n = 0; n <= pieces.Count; n++)
            {
                if (n == invoiceAfter) invoices[(await Read<InvoiceDto>(await t.Cashier.PostAsJsonAsync($"/api/outlets/{t.Outlet}/orders/{order.Id}/invoice", new { buyerName = "A", buyerAddress = "B" }, Json))).Number] = order;
                if (n < pieces.Count) await Read<RefundDto>(await t.Manager.PostAsJsonAsync($"/api/outlets/{t.Outlet}/orders/{order.Id}/refunds", new { amount = pieces[n], reason = "Random" }, Json));
            }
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
    public async Task A_refund_made_before_the_tax_invoice_gets_its_credit_note_with_the_invoice()
    {
        var t = await At("thamel");
        (await (await factory.As("hq")).PutAsJsonAsync($"/api/outlets/{t.Outlet}/details", new { legalName = "Sample Foods Pvt Ltd", taxRegistration = "123456789" })).EnsureSuccessStatusCode();
        var order = await Read<OrderDto>(await t.Cashier.PostAsJsonAsync($"/api/outlets/{t.Outlet}/orders", new { type = "Takeaway", paymentMethod = "Cash", lines = SomeFood(t) }, Json));
        await t.Cashier.PostAsync($"/api/outlets/{t.Outlet}/orders/{order.Id}/advance", null);
        var url = $"/api/outlets/{t.Outlet}/orders/{order.Id}";
        Task<InvoiceDto> Invoice() => Do<InvoiceDto>(t.Cashier.PostAsJsonAsync($"{url}/invoice", new { buyerName = "A", buyerAddress = "B" }, Json));
        async Task<List<RefundDto>> Refunds() => [.. (await t.Manager.GetFromJsonAsync<RefundSummaryDto>($"{url}/refunds", Json))!.Refunds];
        async Task<List<TaxBookRow>> Notes(params string[] numbers) =>
            [.. (await t.Manager.GetFromJsonAsync<TaxBook>($"/api/outlets/{t.Outlet}/tax-books/returns", Json))!.Rows.Where(r => numbers.Contains(r.AgainstNumber))];

        var first = await Do<RefundDto>(t.Manager.PostAsJsonAsync($"{url}/refunds", new { amount = 33.33m, reason = "Cold" }, Json));
        Assert.Null(first.CreditNoteNumber);
        // The money went back 70 days ago, in an earlier tax month than the invoice.
        await InDb(db => db.Refunds.Where(r => r.Id == first.Id).ExecuteUpdateAsync(s => s.SetProperty(r => r.CreatedAt, r => r.CreatedAt.AddDays(-70)).SetProperty(r => r.ProcessedAt, r => r.CreatedAt.AddDays(-70))));

        var invoice = await Invoice();
        Assert.Equal(order.Total, invoice.Total);
        var note = Assert.Single(await Refunds());
        Assert.Equal((invoice.Number, 33.33m), (note.CreditNoteFor, note.CreditNoteTotal!.Value));
        Assert.Contains("CREDIT NOTE", note.Text);
        Assert.Contains(DateTime.UtcNow.AddHours(5.75).ToString("dd MMM yyyy", System.Globalization.CultureInfo.InvariantCulture), note.Text);
        Assert.Equal((note.CreditNoteNumber, 33.33m), (Assert.Single(await Notes(invoice.Number)) is var row ? row.Number : null, row.Total)); // in this month's book

        await Invoice(); // asking again changes nothing
        Assert.Single(await Notes(invoice.Number));

        // A new invoice for the same bill leaves out what was credited, and the rest still comes out to the paisa.
        await Do<InvoiceDto>(t.Manager.PostAsJsonAsync($"{url}/invoice/cancel", new { reason = "Wrong buyer" }));
        var second = await Invoice();
        Assert.Equal(order.Total - 33.33m, second.Total);
        Assert.Empty(await Notes(second.Number));
        await Do<RefundDto>(t.Manager.PostAsJsonAsync($"{url}/refunds", new { reason = "All of it" }, Json));
        var all = await Notes(invoice.Number, second.Number);
        Assert.Equal((2, order.Total, order.Tax), (all.Count, all.Sum(n => n.Total), all.Sum(n => n.Tax)));
    }

    static async Task<T> Do<T>(Task<HttpResponseMessage> sent) => await Read<T>(await sent);

    [Fact]
    public async Task Refunds_and_invoices_at_the_same_moment_give_every_refund_one_credit_note()
    {
        var t = await At("thamel");
        (await (await factory.As("hq")).PutAsJsonAsync($"/api/outlets/{t.Outlet}/details", new { legalName = "Sample Foods Pvt Ltd", taxRegistration = "123456789" })).EnsureSuccessStatusCode();
        for (var i = 0; i < 15; i++)
        {
            var order = await Read<OrderDto>(await t.Cashier.PostAsJsonAsync($"/api/outlets/{t.Outlet}/orders", new { type = "Takeaway", paymentMethod = "Cash", lines = SomeFood(t) }, Json));
            await t.Cashier.PostAsync($"/api/outlets/{t.Outlet}/orders/{order.Id}/advance", null);
            var refunds = Pieces(order.Total).Select(amount => t.Manager.PostAsJsonAsync($"/api/outlets/{t.Outlet}/orders/{order.Id}/refunds", new { amount, reason = "Random" }, Json)).ToList();
            var invoice = await Do<InvoiceDto>(t.Cashier.PostAsJsonAsync($"/api/outlets/{t.Outlet}/orders/{order.Id}/invoice", new { buyerName = "A", buyerAddress = "B" }, Json));
            foreach (var r in refunds) await Do<RefundDto>(r);
            var notes = await InDb(db => db.Refunds.Where(r => r.OrderId == order.Id).ToListAsync());
            Assert.All(notes, r => Assert.True(r.CreditNoteFor == invoice.Number, $"seed {Isolation.Seed}: refund of {r.Amount} has no credit note"));
            Assert.Equal((order.Total, order.Tax), (notes.Sum(r => r.CreditNoteTotal), notes.Sum(r => r.CreditNoteTax)));
            Assert.Equal(notes.Count, notes.Select(r => r.CreditNoteNumber).Distinct().Count());
        }
    }

    sealed record Booked(decimal Total, decimal Tax);

    /// <summary>What the three tax books say together about these invoices: sales, less credit notes, less cancellations.</summary>
    static async Task<Booked> InTheBooks(Till t, IReadOnlyCollection<string> numbers)
    {
        async Task<Booked> Sum(string book)
        {
            var rows = (await t.Manager.GetFromJsonAsync<TaxBook>($"/api/outlets/{t.Outlet}/tax-books/{book}", Json))!.Rows.Where(r => numbers.Contains(book == "returns" ? r.AgainstNumber! : r.Number)).ToList();
            Assert.All(rows, r => Assert.Equal(r.Total, r.Taxable + r.Tax));
            return new(rows.Sum(r => r.Total), rows.Sum(r => r.Tax));
        }
        var (sales, returns, cancelled) = (await Sum("sales"), await Sum("returns"), await Sum("cancelled"));
        return new(sales.Total - returns.Total - cancelled.Total, sales.Tax - returns.Tax - cancelled.Tax);
    }

    [Theory]
    [InlineData("thamel", "123456789")]
    [InlineData("koramangala", "29ABCDE1234F1Z5")]
    public async Task However_a_bill_is_refunded_cancelled_and_invoiced_again_the_tax_books_show_what_was_kept(string slug, string taxId)
    {
        await OddPrices();
        var t = await At(slug);
        (await (await factory.As("hq")).PutAsJsonAsync($"/api/outlets/{t.Outlet}/details", new { legalName = "Sample Foods Pvt Ltd", taxRegistration = taxId })).EnsureSuccessStatusCode();
        for (var i = 0; i < 20; i++)
        {
            var order = await Read<OrderDto>(await t.Cashier.PostAsJsonAsync($"/api/outlets/{t.Outlet}/orders", new { type = "Takeaway", paymentMethod = "Cash", lines = SomeFood(t) }, Json));
            await t.Cashier.PostAsync($"/api/outlets/{t.Outlet}/orders/{order.Id}/advance", null);
            var url = $"/api/outlets/{t.Outlet}/orders/{order.Id}";
            var numbers = new List<string>();
            var (kept, live) = (order.Total, false);
            var did = "";
            async Task Invoice()
            {
                var res = await t.Cashier.PostAsJsonAsync($"{url}/invoice", new { buyerName = "A", buyerAddress = "B", full = random.Next(2) == 0 }, Json);
                if (res.StatusCode == HttpStatusCode.Conflict) { Assert.True(kept == 0 && numbers.Count > 0); return; } // nothing left to invoice
                numbers.Add((await Read<InvoiceDto>(res)).Number);
                live = true;
            }
            foreach (var amount in Pieces(order.Total))
            {
                for (var step = random.Next(3); step > 0; step--)
                {
                    if (!live) await Invoice();
                    else { await Do<InvoiceDto>(t.Manager.PostAsJsonAsync($"{url}/invoice/cancel", new { reason = "Wrong buyer" })); live = false; }
                    did += live ? " invoice" : " cancel";
                    await Check();
                }
                await Do<RefundDto>(t.Manager.PostAsJsonAsync($"{url}/refunds", new { amount, reason = "Random" }, Json));
                kept -= amount;
                did += $" refund {amount}";
                await Check();
            }
            if (!live && random.Next(2) == 0) { await Invoice(); await Check(); }

            async Task Check()
            {
                var books = await InTheBooks(t, numbers);
                var why = $"seed {Isolation.Seed}: a bill of {order.Total} with {order.Tax} tax,{did}: the books say {books}, kept {kept}";
                if (!live) Assert.True(books == new Booked(0, 0), why); // no invoice stands, so nothing is declared
                else
                {
                    Assert.True(books.Total == kept, why);
                    var fair = kept * order.Tax / order.Total;
                    Assert.True(Math.Abs(books.Tax - fair) <= 0.01m && (kept > 0 || books.Tax == 0), why);
                }
            }
        }
    }

    [Theory]
    [InlineData("thamel", "123456789", true)]
    [InlineData("thamel", "123456789", false)]
    [InlineData("koramangala", "29ABCDE1234F1Z5", true)]
    public async Task An_invoice_made_again_shows_what_was_refunded_before_and_adds_up(string slug, string taxId, bool full)
    {
        var t = await At(slug);
        (await (await factory.As("hq")).PutAsJsonAsync($"/api/outlets/{t.Outlet}/details", new { legalName = "Sample Foods Pvt Ltd", taxRegistration = taxId })).EnsureSuccessStatusCode();
        var order = await Read<OrderDto>(await t.Cashier.PostAsJsonAsync($"/api/outlets/{t.Outlet}/orders", new { type = "Takeaway", paymentMethod = "Cash", lines = SomeFood(t) }, Json));
        await t.Cashier.PostAsync($"/api/outlets/{t.Outlet}/orders/{order.Id}/advance", null);
        var url = $"/api/outlets/{t.Outlet}/orders/{order.Id}";
        Task<InvoiceDto> Invoice() => Do<InvoiceDto>(t.Cashier.PostAsJsonAsync($"{url}/invoice", new { buyerName = full ? "A" : null, buyerAddress = full ? "B" : null, full }, Json));
        void AddsUp(InvoiceDto i) => Assert.Equal(i.PricesIncludeTax ? i.Total : i.Taxable, i.Lines.Sum(l => l.Amount) - i.Discount - i.RefundedBefore);

        var first = await Invoice();
        Assert.Equal(0, first.RefundedBefore);
        AddsUp(first);
        await Do<RefundDto>(t.Manager.PostAsJsonAsync($"{url}/refunds", new { amount = 30, reason = "Cold" }, Json));
        var cancelled = await Do<InvoiceDto>(t.Manager.PostAsJsonAsync($"{url}/invoice/cancel", new { reason = "Wrong buyer" }));
        Assert.Equal((order.Total, order.Total - 30), (cancelled.Total, cancelled.CancelledTotal)); // the invoice itself never changes
        Assert.Contains("Amount cancelled", cancelled.Text);
        AddsUp(cancelled);

        var second = await Invoice();
        Assert.Equal((order.Total - 30, second.Total), (second.Total, second.Taxable + second.Taxes.Sum(x => x.Amount)));
        AddsUp(second);
        Assert.Contains("Less refunded before", second.Text);
        Assert.All(second.Text.Split('\n').Concat(cancelled.Text.Split('\n')), l => Assert.True(l.TrimEnd('\r').Length <= Receipts.Width, $"Too wide: '{l}'"));

        // The amount cancelled is a tax record too.
        var e = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => InDb(db => db.Database.ExecuteSqlAsync($"""UPDATE selling."Invoices" SET "CancelledTotal" = 1 WHERE "Id" = {first.Id}""")));
        Assert.Contains("cannot be", e.MessageText);
        e = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => InDb(db => db.Database.ExecuteSqlAsync($"""UPDATE selling."Invoices" SET "CancelledTax" = 1 WHERE "Id" = {second.Id}""")));
        Assert.Contains("cannot be", e.MessageText); // nor can it be set on an invoice that stands
    }

    [Fact]
    public async Task An_invoice_cancelled_before_this_was_kept_is_made_again_for_the_whole_bill_and_the_books_still_agree()
    {
        var t = await At("thamel");
        (await (await factory.As("hq")).PutAsJsonAsync($"/api/outlets/{t.Outlet}/details", new { legalName = "Sample Foods Pvt Ltd", taxRegistration = "123456789" })).EnsureSuccessStatusCode();
        var order = await Read<OrderDto>(await t.Cashier.PostAsJsonAsync($"/api/outlets/{t.Outlet}/orders", new { type = "Takeaway", paymentMethod = "Cash", lines = SomeFood(t) }, Json));
        await t.Cashier.PostAsync($"/api/outlets/{t.Outlet}/orders/{order.Id}/advance", null);
        var url = $"/api/outlets/{t.Outlet}/orders/{order.Id}";
        var first = await Do<InvoiceDto>(t.Cashier.PostAsJsonAsync($"{url}/invoice", new { }, Json));
        await Do<RefundDto>(t.Manager.PostAsJsonAsync($"{url}/refunds", new { amount = 30, reason = "Cold" }, Json));
        // As the app cancelled it then: the whole invoice, and no amount written down.
        await InDb(db => db.Invoices.Where(i => i.Id == first.Id).ExecuteUpdateAsync(s => s.SetProperty(i => i.Status, InvoiceStatus.Cancelled).SetProperty(i => i.CancelReason, "Old").SetProperty(i => i.CancelledAt, DateTimeOffset.UtcNow)));
        var second = await Do<InvoiceDto>(t.Cashier.PostAsJsonAsync($"{url}/invoice", new { }, Json));
        Assert.Equal(order.Total, second.Total);
        Assert.Equal(order.Total - 30, (await InTheBooks(t, [first.Number, second.Number])).Total);
        await Do<RefundDto>(t.Manager.PostAsJsonAsync($"{url}/refunds", new { reason = "The rest" }, Json));
        Assert.Equal(new Booked(0, 0), await InTheBooks(t, [first.Number, second.Number]));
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
                zoneId = shop.Zones[0].Id, address = "Lakeside Road 6, Pokhara", latitude = shop.Latitude, longitude = shop.Longitude, lines = new[] { new { menuItemId = shop.Menu.MaxBy(m => m.Price)!.Id, quantity = 2 } } }, Json));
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
