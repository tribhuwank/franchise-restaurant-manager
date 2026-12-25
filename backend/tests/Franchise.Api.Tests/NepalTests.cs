using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Franchise.Api.Tests;

public class BikramSambatTests
{
    [Theory]
    [InlineData(2023, 4, 14, "2080-01-01")]
    [InlineData(2026, 7, 16, "2083-03-32")]
    [InlineData(2026, 7, 17, "2083-04-01")]
    [InlineData(2026, 12, 22, "2083-09-07")]
    [InlineData(2027, 4, 14, "2084-01-01")]
    [InlineData(2027, 7, 17, "2084-04-01")]
    public void Converts_both_ways(int y, int m, int d, string bs)
    {
        var day = new DateOnly(y, m, d);
        var got = BikramSambat.TryFrom(day)!.Value;
        Assert.Equal(bs, got.ToString());
        Assert.Equal(day, BikramSambat.ToGregorian(got));
    }

    [Fact]
    public void Every_day_in_the_table_is_one_after_the_last_and_outside_it_there_is_no_guess()
    {
        var day = new DateOnly(2023, 4, 14);
        Assert.Null(BikramSambat.TryFrom(day.AddDays(-1)));
        for (; BikramSambat.TryFrom(day) is { } bs; day = day.AddDays(1)) Assert.Equal(day, BikramSambat.ToGregorian(bs));
        Assert.Equal(new DateOnly(2030, 4, 14), day);
    }

    [Fact]
    public void Nepal_uses_its_own_midnight() =>
        // 18:30 UTC is 00:15 the next day in Kathmandu.
        Assert.Equal("7 Poush 2083", BikramSambat.Miti(Countries.Nepal, new DateTimeOffset(2026, 12, 21, 18, 30, 0, TimeSpan.Zero)));
}

public class TotpTests
{
    static readonly byte[] Key = Encoding.ASCII.GetBytes("12345678901234567890");

    [Theory] // RFC 6238, appendix B (last six digits)
    [InlineData(59, "287082")]
    [InlineData(1111111109, "081804")]
    [InlineData(20000000000, "353130")]
    public void Matches_the_standard(long at, string code) => Assert.Equal(code, Totp.CodeAt(Key, at / 30));

    [Fact]
    public void A_code_works_once_and_only_near_its_time()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        var step = Totp.StepOf(now);
        var code = Totp.CodeAt(Key, step);
        Assert.Equal(step, Totp.Match(Key, code, now, 0));
        Assert.Equal(step, Totp.Match(Key, code, now.AddSeconds(30), 0));
        Assert.Null(Totp.Match(Key, code, now, step));
        Assert.Null(Totp.Match(Key, code, now.AddMinutes(2), 0));
        Assert.Null(Totp.Match(Key, "", now, 0));
    }

    [Fact]
    public void Secrets_come_back_only_with_the_same_key_and_unchanged()
    {
        var a = new Secrets(new JwtOptions { Key = new string('a', 40) });
        var stored = a.Protect("hello");
        Assert.Equal("hello", a.Reveal(stored));
        Assert.DoesNotContain("hello", stored);
        Assert.Null(new Secrets(new JwtOptions { Key = new string('b', 40) }).Reveal(stored));
        var bytes = Convert.FromBase64String(stored);
        bytes[^1] ^= 1;
        Assert.Null(a.Reveal(Convert.ToBase64String(bytes)));
    }

    [Fact]
    public void Khata_age_counts_payments_against_the_oldest_bills()
    {
        var t = DateTimeOffset.UnixEpoch;
        (decimal, DateTimeOffset)[] newestFirst = [(300, t.AddDays(30)), (200, t.AddDays(20)), (500, t)];
        Assert.Equal(t, CreditAccounts.OldestUnpaid(1000, newestFirst));
        Assert.Equal(t.AddDays(20), CreditAccounts.OldestUnpaid(500, newestFirst));
        Assert.Equal(t.AddDays(30), CreditAccounts.OldestUnpaid(300, newestFirst));
        Assert.Null(CreditAccounts.OldestUnpaid(0, newestFirst));
    }

    [Theory]
    [InlineData("=HYPERLINK(1)", "'=HYPERLINK(1)")]
    [InlineData("Ram, Sita", "\"Ram, Sita\"")]
    [InlineData("-5", "'-5")]
    [InlineData("Himal Traders", "Himal Traders")]
    public void Csv_cells_cannot_run_as_formulas(string raw, string cell) => Assert.Equal(cell, TaxBooks.Cell(raw));
}

/// <summary>What restaurants in Nepal asked for: khata, their own QR, Nepali tax books, and safer sign-in.</summary>
[Collection("db")]
public class NepalTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

    async Task<(HttpClient Cashier, HttpClient Manager, int Outlet, int Item)> Till(string slug = "thamel")
    {
        var cashier = await factory.As($"{slug}.cashier");
        var outlet = (await cashier.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        var item = (await cashier.GetFromJsonAsync<List<OutletMenuItemDto>>($"/api/outlets/{outlet}/menu", Json))!.First(m => m.Name == "Margherita pizza");
        return (cashier, await factory.As($"{slug}.manager"), outlet, item.Id);
    }

    static async Task<T> Read<T>(HttpResponseMessage res)
    {
        Assert.True(res.IsSuccessStatusCode, $"{(int)res.StatusCode} {await res.Content.ReadAsStringAsync()}");
        return (await res.Content.ReadFromJsonAsync<T>(Json))!;
    }

    static Task<HttpResponseMessage> Order(HttpClient http, int outlet, int item, object pay)
    {
        var body = JsonSerializer.SerializeToNode(pay, Json)!.AsObject();
        body["type"] = "Takeaway";
        body["lines"] = JsonSerializer.SerializeToNode(new[] { new { menuItemId = item, quantity = 1 } }, Json);
        return http.PostAsJsonAsync($"/api/outlets/{outlet}/orders", body, Json);
    }

    async Task<T> InDb<T>(Func<AppDb, IServiceProvider, Task<T>> work)
    {
        using var scope = factory.Services.CreateScope();
        return await work(scope.ServiceProvider.GetRequiredService<AppDb>(), scope.ServiceProvider);
    }

    [Fact]
    public async Task Two_devices_opening_a_khata_for_the_same_number_open_one()
    {
        var manager = await factory.As("thamel.manager");
        for (var i = 0; i < 10; i++)
        {
            var phone = $"98410123{i:00}";
            var tries = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => manager.PostAsJsonAsync("/api/outlets/1/khata", new { name = "Everest Treks", phone, limit = 100 })));
            Assert.Equal([201, 400, 400, 400, 400, 400], tries.Select(r => (int)r.StatusCode).Order());
        }
    }

    [Fact]
    public async Task Khata_charges_up_to_the_limit_takes_payments_and_balances_the_books()
    {
        var (cashier, manager, outlet, item) = await Till();
        var url = $"/api/outlets/{outlet}/khata";
        // Only a manager gives credit.
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.PostAsJsonAsync(url, new { name = "Himal Office", phone = "9841000001", limit = 2000 })).StatusCode);
        var a = await Read<CreditStatement>(await manager.PostAsJsonAsync(url, new { name = "Himal Office", phone = "+977 9841000001", limit = 2000, opening = 500 }));
        Assert.Equal(("9841000001", 500m), (a.Account.Phone, a.Account.Balance));
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsJsonAsync(url, new { name = "Again", phone = "9841000001", limit = 100 })).StatusCode);
        var id = a.Account.Id;

        Assert.Equal(HttpStatusCode.BadRequest, (await Order(cashier, outlet, item, new { paymentMethod = "Credit" })).StatusCode);
        var bill = await Read<OrderDto>(await Order(cashier, outlet, item, new { paymentMethod = "Credit", creditAccountId = id }));
        Assert.Equal("New", bill.Status); // the kitchen gets it at once
        a = (await cashier.GetFromJsonAsync<CreditStatement>($"{url}/{id}", Json))!;
        Assert.Equal(500 + bill.Total, a.Account.Balance);
        Assert.Equal(bill.Number, a.Entries[0].OrderNumber);
        Assert.NotNull(a.Entries[0].Miti);

        // Over the limit: refused, nothing charged.
        (await manager.PutAsJsonAsync($"{url}/{id}", new { name = "Himal Office", phone = "9841000001", limit = a.Account.Balance + 1, active = true })).EnsureSuccessStatusCode();
        Assert.Contains("over the limit", await (await Order(cashier, outlet, item, new { paymentMethod = "Credit", creditAccountId = id })).Content.ReadAsStringAsync());

        // Another outlet can't use or see it.
        var (elsewhere, _, other, otherItem) = await Till("lakeside");
        Assert.Equal(HttpStatusCode.NotFound, (await elsewhere.GetAsync($"/api/outlets/{other}/khata/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Order(elsewhere, other, otherItem, new { paymentMethod = "Credit", creditAccountId = id })).StatusCode);

        // Cash paid in belongs in the drawer.
        (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/till/open", new { openingFloat = 100 })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await cashier.PostAsJsonAsync($"{url}/{id}/payments", new { amount = 99999, method = "Cash" })).StatusCode);
        a = await Read<CreditStatement>(await cashier.PostAsJsonAsync($"{url}/{id}/payments", new { amount = 400, method = "Cash" }));
        Assert.Equal(100 + bill.Total, a.Account.Balance);
        var till = (await cashier.GetFromJsonAsync<TillState>($"/api/outlets/{outlet}/till", Json))!.Open!;
        Assert.Equal((400m, 500m), (till.CashKhata, till.ExpectedCash));

        // A refund comes off the khata, and a manager can write off the rest.
        (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/orders/{bill.Id}/refunds", new { reason = "Cold" })).EnsureSuccessStatusCode();
        a = (await cashier.GetFromJsonAsync<CreditStatement>($"{url}/{id}", Json))!;
        Assert.Equal(100, a.Account.Balance);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.PostAsJsonAsync($"{url}/{id}/write-off", new { amount = 100, reason = "Moved" })).StatusCode);
        a = await Read<CreditStatement>(await manager.PostAsJsonAsync($"{url}/{id}/write-off", new { amount = 100, reason = "Moved away" }));
        Assert.Equal(0, a.Account.Balance);

        await InDb<object?>(async (db, sp) =>
        {
            await Accounting.PostAsync(db, sp.GetRequiredService<TimeProvider>());
            // The ledger for the khata account ends where the khatas do: at nothing owed.
            var lines = await (from l in db.JournalLines join j in db.Journals on l.JournalId equals j.Id join x in db.Accounts on l.AccountId equals x.Id
                where j.OutletId == outlet && x.Code == "1050" select l.Debit - l.Credit).ToListAsync();
            Assert.True(lines.Count >= 4);
            Assert.Equal(0, lines.Sum());
            // Lines can't be rubbed out.
            var e = await Assert.ThrowsAsync<PostgresException>(() => db.CreditEntries.ExecuteDeleteAsync());
            Assert.Contains("cannot be changed", e.MessageText);
            return null;
        });
    }

    [Fact]
    public async Task Own_qr_needs_a_transaction_number_that_was_never_used()
    {
        var (cashier, manager, outlet, item) = await Till("lakeside");
        await manager.DeleteAsync($"/api/outlets/{outlet}/pay-qr"); // another test may have added one
        Assert.Contains("hasn't added", await (await Order(cashier, outlet, item, new { paymentMethod = "QR", paymentReference = "FP123456" })).Content.ReadAsStringAsync());
        MultipartFormDataContent File(byte[] b) => new() { { new ByteArrayContent(b), "file", "qr.png" }, { new StringContent("Nepali Grains Pokhara"), "name" } };
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.PostAsync($"/api/outlets/{outlet}/pay-qr", File(Png))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsync($"/api/outlets/{outlet}/pay-qr", File("<svg/>"u8.ToArray()))).StatusCode);
        var qr = await Read<PayQrDto>(await manager.PostAsync($"/api/outlets/{outlet}/pay-qr", File(Png)));
        Assert.Equal(Png, await cashier.GetByteArrayAsync(qr.Url));

        Assert.Equal(HttpStatusCode.BadRequest, (await Order(cashier, outlet, item, new { paymentMethod = "QR" })).StatusCode);
        var paid = await Read<OrderDto>(await Order(cashier, outlet, item, new { paymentMethod = "QR", paymentReference = " fp123456 " }));
        Assert.Equal(("New", "FP123456"), (paid.Status, paid.Payment!.TransactionId));
        // The same screenshot shown again.
        Assert.Contains($"already paid for bill #{paid.Number}", await (await Order(cashier, outlet, item, new { paymentMethod = "QR", paymentReference = "FP123456" })).Content.ReadAsStringAsync());
        // An online customer can't claim to have paid this way, or put it on someone's khata.
        foreach (var method in new[] { "QR", "Credit" })
            Assert.False((await factory.CreateClient().PostAsJsonAsync($"/api/shop/outlets/{outlet}/orders",
                new { type = "Takeaway", paymentMethod = method, name = "X", phone = "9841000009", lines = new[] { new { menuItemId = item, quantity = 1 } } }, Json)).IsSuccessStatusCode);
    }

    [Fact]
    public async Task Tables_can_pay_part_by_qr_and_part_on_a_khata()
    {
        var (cashier, manager, outlet, item) = await Till("lakeside");
        await manager.PostAsync($"/api/outlets/{outlet}/pay-qr", new MultipartFormDataContent { { new ByteArrayContent(Png), "file", "qr.png" } });
        var khata = await Read<CreditStatement>(await manager.PostAsJsonAsync($"/api/outlets/{outlet}/khata", new { name = "Trek Agency", phone = "9856000002", limit = 5000 }));
        var table = (await cashier.GetFromJsonAsync<List<TableDto>>($"/api/outlets/{outlet}/tables", Json))!.First(t => t.Tab is null);
        var tab = await Read<TabDto>(await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/tables/{table.Id}/tabs", new { covers = 2 }));
        (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/orders", new { type = "DineIn", paymentMethod = "Tab", tabId = tab.Id, lines = new[] { new { menuItemId = item, quantity = 2 } } }, Json)).EnsureSuccessStatusCode();
        var one = new[] { new { menuItemId = item, quantity = 1 } };
        var billed = await Read<TabDto>(await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/tabs/{tab.Id}/bills", new { bills = new object[] {
            new { paymentMethod = "QR", paymentReference = "NP778899", lines = one }, new { paymentMethod = "Credit", creditAccountId = khata.Account.Id } } }, Json));
        Assert.Equal("Closed", billed.Status);
        Assert.Equal(billed.Bills.Single(b => b.PaymentMethod == "Credit").Total,
            (await cashier.GetFromJsonAsync<CreditStatement>($"/api/outlets/{outlet}/khata/{khata.Account.Id}", Json))!.Account.Balance);
    }

    async Task SetPan(int outlet) => await InDb(async (db, _) =>
        await db.Outlets.Where(o => o.Id == outlet).ExecuteUpdateAsync(s => s.SetProperty(o => o.TaxRegistration, "600000001").SetProperty(o => o.LegalName, "Thamel Foods Pvt Ltd")));

    [Fact]
    public async Task Invoices_carry_miti_qr_and_name_stay_locked_and_fill_the_books()
    {
        var (cashier, manager, outlet, item) = await Till();
        await SetPan(outlet);
        var order = await Read<OrderDto>(await Order(cashier, outlet, item, new { paymentMethod = "Cash" }));
        var second = await Read<OrderDto>(await Order(cashier, outlet, item, new { paymentMethod = "Cash" }));
        string Url(int id, string rest = "") => $"/api/outlets/{outlet}/orders/{id}/invoice{rest}";
        var buyer = new { buyerName = "=Ram, Traders", buyerAddress = "Kathmandu", buyerTaxId = "301234567" };
        var inv = await Read<InvoiceDto>(await cashier.PostAsJsonAsync(Url(order.Id), buyer, Json));
        Assert.Contains("Seller PAN: 600000001", inv.Qr);
        Assert.Contains($"Bill no: {inv.Number}", inv.Qr);
        Assert.Contains("Buyer PAN: 301234567", inv.Qr);
        Assert.Contains($"Miti", inv.Text);
        Assert.Contains("Issued by", inv.Text);
        Assert.Equal("Cash", inv.PaymentMethod);
        var inv2 = await Read<InvoiceDto>(await cashier.PostAsJsonAsync(Url(second.Id), new { }, Json));
        (await cashier.PostAsync(Url(order.Id, "/print"), null)).EnsureSuccessStatusCode();
        (await manager.PostAsJsonAsync(Url(second.Id, "/cancel"), new { reason = "Wrong items" })).EnsureSuccessStatusCode();
        (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/orders/{order.Id}/refunds", new { amount = 100, reason = "Late" })).EnsureSuccessStatusCode();

        // Not even straight in the database.
        await InDb<object?>(async (db, _) =>
        {
            foreach (var sql in new[]
            {
                $"""UPDATE selling."Invoices" SET "Total" = 1 WHERE "Id" = {inv.Id}""", $"""DELETE FROM selling."Invoices" WHERE "Id" = {inv.Id}""",
                $"""UPDATE selling."Invoices" SET "PrintCount" = 1 WHERE "Id" = {inv.Id}""", $"""UPDATE selling."Invoices" SET "Status" = 'Issued' WHERE "Id" = {inv2.Id}""",
                $"""UPDATE selling."OrderLines" SET "UnitPrice" = 1 WHERE "OrderId" = {order.Id}""", $"""DELETE FROM selling."OrderLines" WHERE "OrderId" = {order.Id}""",
                $"""UPDATE selling."Orders" SET "Total" = 1 WHERE "Id" = {order.Id}""", $"""UPDATE selling."Refunds" SET "Amount" = 1 WHERE "OrderId" = {order.Id}""",
            })
            {
                var e = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(sql));
                Assert.Contains("cannot be", e.MessageText);
            }
            return null;
        });

        var books = $"/api/outlets/{outlet}/tax-books";
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync($"{books}/sales")).StatusCode);
        var sales = (await manager.GetFromJsonAsync<TaxBook>($"{books}/sales", Json))!;
        Assert.Contains(sales.Rows, r => r.Number == inv.Number && !r.Cancelled);
        Assert.Contains(sales.Rows, r => r.Number == inv2.Number && r.Cancelled);
        Assert.Equal(sales.Total, sales.Taxable + sales.Tax);
        Assert.True(sales.SalesWithoutInvoice >= 1);
        var cancelled = (await manager.GetFromJsonAsync<TaxBook>($"{books}/cancelled", Json))!;
        Assert.Equal(inv2.Total, cancelled.Rows.Single(r => r.Number == inv2.Number).Total);
        var back = (await manager.GetFromJsonAsync<TaxBook>($"{books}/returns", Json))!.Rows.Single(r => r.AgainstNumber == inv.Number);
        Assert.Equal((100m, 11.50m, 88.50m), (back.Total, back.Tax, back.Taxable));
        var csv = await manager.GetStringAsync($"{books}/sales/csv");
        Assert.Contains("\"'=Ram, Traders\"", csv);
        var all = await manager.GetStringAsync($"{books}/all-bills/csv");
        Assert.Contains("Is_Bill_Active", all);
        Assert.Equal(all.Split('\n')[0].Split(',').Length, all.Split('\n').Single(l => l.Contains(inv2.Number)).Split(',').Length);
    }

    sealed class FakeTaxOffice : HttpMessageHandler, IHttpClientFactory
    {
        public List<(string Path, JsonElement Body)> Got { get; } = [];
        public string Answer { get; set; } = "200";
        public HttpClient CreateClient(string name) => new(this, false) { BaseAddress = new Uri("https://cbms.test/") };
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Got.Add((request.RequestUri!.AbsolutePath, JsonSerializer.Deserialize<JsonElement>(await request.Content!.ReadAsStringAsync(ct))));
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Answer) };
        }
    }

    [Fact]
    public async Task Bills_go_to_the_tax_department_only_when_switched_on()
    {
        var (cashier, manager, outlet, item) = await Till("lakeside");
        await SetPan(outlet);
        var office = new FakeTaxOffice();
        Task<int> Send() => InDb((db, sp) => Cbms.SendDueAsync(db, office, sp.GetRequiredService<Secrets>(), sp.GetRequiredService<TimeProvider>()));
        async Task<InvoiceDto> Bill()
        {
            var o = await Read<OrderDto>(await Order(cashier, outlet, item, new { paymentMethod = "Cash" }));
            return await Read<InvoiceDto>(await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/orders/{o.Id}/invoice", new { }, Json));
        }
        await Bill();
        Assert.Equal(0, await Send());

        var url = $"/api/outlets/{outlet}/cbms";
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PutAsJsonAsync(url, new { on = true, user = "shop" })).StatusCode);
        var saved = await manager.PutAsJsonAsync(url, new { on = true, user = "shop", password = "s3cret-pass" });
        Assert.DoesNotContain("s3cret-pass", await saved.Content.ReadAsStringAsync());
        Assert.NotEqual("s3cret-pass", await InDb((db, _) => db.Outlets.Where(o => o.Id == outlet).Select(o => o.CbmsPassword).SingleAsync()));

        // Refused at first: the bill waits, with the reason shown.
        office.Answer = "100";
        var inv = await Bill();
        Assert.Equal(0, await Send());
        Assert.Contains("user name or password", (await manager.GetFromJsonAsync<CbmsStateDto>(url, Json))!.LastError);
        Assert.Equal(0, await Send()); // not hammered: the next try is minutes away
        Assert.Single(office.Got);

        // Right password: sent once. Bills from before it was switched on stay out.
        office.Answer = "200";
        (await manager.PutAsJsonAsync(url, new { on = true, user = "shop", password = "right" })).EnsureSuccessStatusCode();
        Assert.Equal(1, await Send());
        Assert.Equal(0, await Send());
        var (path, body) = office.Got[^1];
        Assert.Equal("/api/bill", path);
        Assert.Equal(inv.Number, body.GetProperty("invoice_number").GetString());
        Assert.Equal("right", body.GetProperty("password").GetString());
        Assert.Matches(@"^20\d\d\.0\d\d$", body.GetProperty("fiscal_year").GetString());
        Assert.Matches(@"^20\d\d\.\d\d\.\d\d$", body.GetProperty("invoice_date").GetString());
        Assert.Equal(inv.Total, body.GetProperty("taxable_sales_vat").GetDecimal() + body.GetProperty("vat").GetDecimal());
        Assert.False(body.TryGetProperty("credit_note_number", out _));

        // A refund follows as a return against that bill.
        (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/orders/{inv.OrderId}/refunds", new { amount = 100, reason = "Spilt" })).EnsureSuccessStatusCode();
        Assert.Equal(1, await Send());
        (path, body) = office.Got[^1];
        Assert.Equal(("/api/billreturn", inv.Number, 100m), (path, body.GetProperty("ref_invoice_number").GetString(), body.GetProperty("total_sales").GetDecimal()));
        Assert.Equal("Sent", (await manager.GetFromJsonAsync<TaxBook>($"/api/outlets/{outlet}/tax-books/returns", Json))!.Rows.Single(r => r.AgainstNumber == inv.Number).Sync);

        // Cancelling it returns only the rest, and the new invoice is for the rest.
        var bill = $"/api/outlets/{outlet}/orders/{inv.OrderId}";
        (await manager.PostAsJsonAsync($"{bill}/invoice/cancel", new { reason = "Wrong buyer" })).EnsureSuccessStatusCode();
        Assert.Equal(1, await Send());
        (path, body) = office.Got[^1];
        Assert.Equal(("/api/billreturn", $"{inv.Number}-R", inv.Total - 100), (path, body.GetProperty("credit_note_number").GetString(), body.GetProperty("total_sales").GetDecimal()));
        Assert.Equal(inv.Total - 100, body.GetProperty("taxable_sales_vat").GetDecimal() + body.GetProperty("vat").GetDecimal());
        await Read<InvoiceDto>(await cashier.PostAsJsonAsync($"{bill}/invoice", new { }, Json));
        Assert.Equal(1, await Send());
        Assert.Equal(inv.Total - 100, office.Got[^1].Body.GetProperty("total_sales").GetDecimal());

        // Nothing is left to return once it has all been refunded.
        (await manager.PostAsJsonAsync($"{bill}/refunds", new { reason = "All of it" })).EnsureSuccessStatusCode();
        (await manager.PostAsJsonAsync($"{bill}/invoice/cancel", new { reason = "Wrong buyer" })).EnsureSuccessStatusCode();
        Assert.Equal(1, await Send()); // the refund only
        Assert.Equal(inv.Total - 100, office.Got[^1].Body.GetProperty("total_sales").GetDecimal());
    }

    static byte[] FromBase32(string s)
    {
        var bits = string.Concat(s.Select(c => Convert.ToString("ABCDEFGHIJKLMNOPQRSTUVWXYZ234567".IndexOf(c), 2).PadLeft(5, '0')));
        return Enumerable.Range(0, bits.Length / 8).Select(i => Convert.ToByte(bits.Substring(i * 8, 8), 2)).ToArray();
    }

    [Fact]
    public async Task Two_step_sign_in_asks_for_a_code_and_failed_tries_are_logged()
    {
        const string name = "patan.manager", password = "Kathmandu-Rain-77";
        var hq = await factory.As("owner");
        var outlet = (await hq.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))![0].Id;
        var user = await Read<UserDto>(await hq.PostAsJsonAsync("/api/users", new { username = name, displayName = "Patan Manager", password = "Temporary-Pass-1", role = "Manager", outletId = outlet }));
        var anon = factory.CreateClient();
        Task<HttpResponseMessage> SignIn(string? code = null, string pw = password) => anon.PostAsJsonAsync("/api/auth/login", new { username = name, password = pw, code });
        var me = factory.CreateClient();
        void Use(string token) => me.DefaultRequestHeaders.Authorization = new("Bearer", token);
        Use((await Read<LoginResponse>(await SignIn(pw: "Temporary-Pass-1"))).Token);
        Use((await Read<LoginResponse>(await me.PostAsJsonAsync("/api/auth/password", new { currentPassword = "Temporary-Pass-1", newPassword = password }))).Token);

        Assert.Equal(HttpStatusCode.BadRequest, (await me.PostAsJsonAsync("/api/auth/two-step/start", new { password = "nope" })).StatusCode);
        var key = await Read<TwoStepKey>(await me.PostAsJsonAsync("/api/auth/two-step/start", new { password }));
        Assert.StartsWith("otpauth://totp/", key.Uri);
        // Not on until a code comes back.
        (await SignIn()).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await me.PostAsJsonAsync("/api/auth/two-step/confirm", new { code = "000000x" })).StatusCode);
        var secret = FromBase32(key.Key);
        long Now() => Totp.StepOf(DateTimeOffset.UtcNow);
        var used = Totp.CodeAt(secret, Now() - 1);
        var on = await Read<TwoStepCodes>(await me.PostAsJsonAsync("/api/auth/two-step/confirm", new { code = used }));
        Assert.Equal(8, on.RecoveryCodes.Distinct().Count());
        // Sessions from before are over; this one goes on.
        Assert.Equal(HttpStatusCode.Unauthorized, (await me.GetAsync("/api/auth/me")).StatusCode);
        Use(on.Token);
        Assert.True((await me.GetFromJsonAsync<UserDto>("/api/auth/me", Json))!.TwoStep);

        var ask = await SignIn();
        Assert.Equal(HttpStatusCode.Unauthorized, ask.StatusCode);
        Assert.Contains("two-step-code", await ask.Content.ReadAsStringAsync());
        // A wrong password doesn't reveal that a code would be next.
        Assert.DoesNotContain("two-step-code", await (await SignIn(pw: "wrong")).Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignIn(used)).StatusCode); // used already
        (await SignIn(Totp.CodeAt(secret, Now() + 1))).EnsureSuccessStatusCode();
        (await SignIn(on.RecoveryCodes[0].ToLowerInvariant())).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignIn(on.RecoveryCodes[0])).StatusCode);

        // A reset code replaces the password, not the second step.
        var reset = await Read<ResetCodeDto>(await hq.PostAsync($"/api/users/{user.Id}/reset-code", null));
        var after = await anon.PostAsJsonAsync("/api/auth/reset", new { username = name, code = reset.Code, newPassword = "Another-Rain-88" });
        Assert.Equal(HttpStatusCode.Unauthorized, after.StatusCode);
        Assert.DoesNotContain("token\"", await after.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignIn(pw: "Another-Rain-88")).StatusCode);

        // Lost phone: the owner turns it off.
        var cashier = await factory.As("thamel.cashier");
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.PostAsync($"/api/users/{user.Id}/two-step-off", null)).StatusCode);
        (await hq.PostAsync($"/api/users/{user.Id}/two-step-off", null)).EnsureSuccessStatusCode();
        (await SignIn(pw: "Another-Rain-88")).EnsureSuccessStatusCode();

        // Unknown names are logged without what was typed: it might be a password.
        await anon.PostAsJsonAsync("/api/auth/login", new { username = "my-secret-pass", password = "x" });
        var log = (await hq.GetFromJsonAsync<AuditPage>("/api/audit?action=Sign-in failed", Json))!.Entries;
        Assert.Contains(log, e => e.User == "Patan Manager" && e.Note == "wrong password");
        Assert.Contains(log, e => e.User == "Patan Manager" && e.Note == "wrong two-step code");
        Assert.Contains(log, e => e.Note == "no user with that name");
        Assert.DoesNotContain(log, e => JsonSerializer.Serialize(e).Contains("my-secret-pass"));
    }

    [Fact]
    public async Task Owner_downloads_everything_without_secrets()
    {
        await Till();
        Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.As("hq")).PostAsync("/api/export", null)).StatusCode);
        var res = await (await factory.As("owner")).PostAsync("/api/export", null);
        res.EnsureSuccessStatusCode();
        using var zip = new ZipArchive(new MemoryStream(await res.Content.ReadAsByteArrayAsync()));
        string Text(string name) { using var r = new StreamReader(zip.GetEntry(name)!.Open()); return r.ReadToEnd(); }
        var menu = JsonSerializer.Deserialize<JsonElement>(Text("menu/MenuItems.json"));
        Assert.Contains(menu.EnumerateArray(), m => m.GetProperty("name").GetString() == "Margherita pizza");
        Assert.NotNull(zip.GetEntry("selling/Orders.json"));
        Assert.Contains("thamel.cashier", Text("platform/Users.json"));
        foreach (var entry in zip.Entries.Where(e => e.Name.EndsWith(".json")))
        {
            using var r = new StreamReader(entry.Open());
            var first = JsonSerializer.Deserialize<JsonElement>(await r.ReadToEndAsync()).EnumerateArray().FirstOrDefault();
            if (first.ValueKind != JsonValueKind.Object) continue;
            foreach (var p in first.EnumerateObject()) Assert.DoesNotMatch("(?i)(password$|hash|token$|stamp$|secret|twoStepKey|kitchenKey)", p.Name);
        }
    }

    [Fact]
    public async Task Customer_can_be_shown_and_removed_once_nothing_is_owed()
    {
        var (cashier, manager, outlet, item) = await Till();
        const string phone = "9841777123";
        (await Order(cashier, outlet, item, new { paymentMethod = "Cash", customerPhone = phone, customerName = "Bimala Rai" })).EnsureSuccessStatusCode();
        var k = await Read<CreditStatement>(await manager.PostAsJsonAsync($"/api/outlets/{outlet}/khata", new { name = "Bimala Rai", phone, limit = 1000, opening = 50 }));
        var hq = await factory.As("hq");
        var who = new { country = "NP", phone };
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PostAsJsonAsync("/api/privacy/customers/export", who)).StatusCode);
        var file = await (await hq.PostAsJsonAsync("/api/privacy/customers/export", who)).Content.ReadAsStringAsync();
        Assert.Contains("Bimala Rai", file);
        Assert.Contains("Margherita pizza", file);

        Assert.Equal(HttpStatusCode.Conflict, (await hq.PostAsJsonAsync("/api/privacy/customers/erase", who)).StatusCode);
        (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/khata/{k.Account.Id}/payments", new { amount = 50, method = "Cash" })).EnsureSuccessStatusCode();
        (await hq.PostAsJsonAsync("/api/privacy/customers/erase", who)).EnsureSuccessStatusCode();
        file = await (await hq.PostAsJsonAsync("/api/privacy/customers/export", who)).Content.ReadAsStringAsync();
        Assert.DoesNotContain("Bimala", file);
        await InDb<object?>(async (db, _) =>
        {
            Assert.False(await db.Customers.AnyAsync(c => c.Phone == phone || c.Name == "Bimala Rai"));
            Assert.False(await db.CreditAccounts.AnyAsync(c => c.Phone == phone || c.Name == "Bimala Rai"));
            return null;
        });
    }
}
