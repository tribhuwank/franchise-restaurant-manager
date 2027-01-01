using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Franchise.Api.Tests;

public class AccountingRuleTests
{
    [Fact]
    public void Fiscal_years_start_in_april_in_india_and_on_shrawan_1_in_nepal()
    {
        Assert.Equal(new DateOnly(2026, 4, 1), Accounting.FiscalYearStart(Countries.India, new DateOnly(2026, 12, 13)));
        Assert.Equal(new DateOnly(2026, 4, 1), Accounting.FiscalYearStart(Countries.India, new DateOnly(2027, 3, 31)));
        Assert.Equal(new DateOnly(2026, 7, 17), Accounting.FiscalYearStart(Countries.Nepal, new DateOnly(2026, 12, 13)));
        Assert.Equal("1000", Accounting.MoneyAccount("Cash"));
        Assert.Equal("1030", Accounting.MoneyAccount("Khalti"));
        Assert.Equal("1020", Accounting.MoneyAccount("Card"));
    }
}

[Collection("db")]
public class AccountingTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    async Task<T> InDb<T>(Func<AppDb, Task<T>> f)
    {
        using var scope = factory.Services.CreateScope();
        return await f(scope.ServiceProvider.GetRequiredService<AppDb>());
    }

    async Task<(HttpClient Cashier, int Outlet, int Item)> Till(string slug)
    {
        var cashier = await factory.As($"{slug}.cashier");
        var outlet = (await cashier.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        var item = (await cashier.GetFromJsonAsync<List<OutletMenuItemDto>>($"/api/outlets/{outlet}/menu", Json))!.First(m => m.Name == "Margherita pizza");
        return (cashier, outlet, item.Id);
    }

    static async Task<OrderDto> Place(HttpClient http, int outlet, int item, string pay, int quantity = 1, string? channel = null)
    {
        var res = await http.PostAsJsonAsync($"/api/outlets/{outlet}/orders", new
        {
            type = channel is null ? "DineIn" : "Takeaway", paymentMethod = pay, channel, channelOrderId = channel is null ? null : $"X-{Guid.NewGuid():N}"[..12],
            lines = new[] { new { menuItemId = item, quantity } },
        }, Json);
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<OrderDto>(Json))!;
    }

    static async Task<List<JournalDto>> Journals(HttpClient http, object book, string? source = null) =>
        (await http.GetFromJsonAsync<List<JournalDto>>($"/api/accounting/{book}/journals{(source is null ? "" : $"?source={source}")}", Json))!;

    static JournalDto For(List<JournalDto> list, string key) => list.Single(j => j.SourceKey == key);
    static decimal Dr(JournalDto j, string code) => j.Lines.Where(l => l.AccountCode == code).Sum(l => l.Debit);
    static decimal Cr(JournalDto j, string code) => j.Lines.Where(l => l.AccountCode == code).Sum(l => l.Credit);

    static void AssertBalanced(JournalDto j) => Assert.Equal(j.Lines.Sum(l => l.Debit), j.Lines.Sum(l => l.Credit));

    [Fact]
    public async Task Sales_refunds_and_cancellations_post_balanced_journals_in_the_outlets_own_book()
    {
        var (cashier, outlet, item) = await Till("thamel");
        var manager = await factory.As("thamel.manager");
        var cash = await Place(cashier, outlet, item, "Cash", quantity: 2);
        var card = await Place(cashier, outlet, item, "Card");
        var cancelled = await Place(cashier, outlet, item, "Cash");

        var list = await Journals(manager, outlet);
        var sale = For(list, $"sale:{cash.Id}");
        AssertBalanced(sale);
        Assert.Equal("NPR", sale.Currency);
        Assert.Equal(cash.Total, Dr(sale, "1000"));
        Assert.Equal(cash.Tax, Cr(sale, "2100"));
        Assert.Equal(cash.Total - cash.Tax, Cr(sale, "4000"));
        Assert.True(cash.Tax > 0); // Nepal prices include 13% VAT
        Assert.Equal(card.Total, Dr(For(list, $"sale:{card.Id}"), "1020"));

        // A partial refund comes off sales and output tax and out of the till.
        var refund = await manager.PostAsJsonAsync($"/api/outlets/{outlet}/orders/{cash.Id}/refunds", new { amount = 100, reason = "Cold food" }, Json);
        Assert.Equal(HttpStatusCode.OK, refund.StatusCode);
        // Cancelling a paid order refunds it in full: the books end up as if it never happened.
        Assert.Equal(HttpStatusCode.OK, (await manager.PostAsync($"/api/outlets/{outlet}/orders/{cancelled.Id}/cancel", null)).StatusCode);

        list = await Journals(manager, outlet);
        var r = list.Single(j => j.Source == "refund");
        AssertBalanced(r);
        Assert.Equal(100, Cr(r, "1000"));
        Assert.Equal(100, Dr(r, "4100") + Dr(r, "2100"));
        Assert.True(Dr(r, "2100") > 0);

        var voided = For(list, $"void:{cancelled.Id}");
        AssertBalanced(voided);
        var both = new[] { For(list, $"sale:{cancelled.Id}"), voided }.SelectMany(j => j.Lines).GroupBy(l => l.AccountCode).Select(g => g.Sum(l => l.Debit - l.Credit));
        Assert.All(both, net => Assert.Equal(0, net));
        Assert.Single(list, j => j.Source == "refund"); // the cancellation's own refund isn't posted twice

        // Posting again changes nothing.
        var hq = await factory.As("hq");
        var count = await InDb(db => db.Journals.CountAsync());
        var again = await hq.PostAsync("/api/accounting/post", null);
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(count, await InDb(db => db.Journals.CountAsync()));

        // Reports: trial balance and balance sheet balance, cash book matches the till, VAT matches the journals.
        var tb = (await manager.GetFromJsonAsync<TrialBalance>($"/api/accounting/{outlet}/trial-balance", Json))!;
        Assert.Equal(tb.Debit, tb.Credit);
        var bs = (await manager.GetFromJsonAsync<BalanceSheet>($"/api/accounting/{outlet}/balance-sheet", Json))!;
        Assert.True(bs.Balanced);
        var cashBook = (await manager.GetFromJsonAsync<Ledger>($"/api/accounting/{outlet}/ledger", Json))!;
        Assert.Equal("1000", cashBook.Code);
        Assert.Equal(cash.Total - 100, cashBook.Closing);
        var pnl = (await manager.GetFromJsonAsync<ProfitAndLoss>($"/api/accounting/{outlet}/pnl", Json))!;
        Assert.Equal(cash.Subtotal + card.Subtotal - Dr(r, "4100"), pnl.TotalIncome);
        var tax = (await manager.GetFromJsonAsync<TaxReport>($"/api/accounting/{outlet}/tax", Json))!;
        Assert.Equal("VAT", tax.TaxName);
        Assert.Equal(cash.Tax + card.Tax - Dr(r, "2100"), tax.OutputTax);
    }

    [Fact]
    public async Task Delivery_app_orders_book_commission_and_leave_gst_to_the_platform()
    {
        var (cashier, outlet, item) = await Till("koramangala");
        var manager = await factory.As("koramangala.manager");
        var zomato = await Place(cashier, outlet, item, "Zomato", channel: "Zomato");
        Assert.True(zomato.Commission > 0);

        var j = For(await Journals(manager, outlet), $"sale:{zomato.Id}");
        AssertBalanced(j);
        Assert.Equal("INR", j.Currency);
        Assert.Equal(zomato.Commission, Dr(j, "5100"));
        Assert.Equal(zomato.Subtotal, Cr(j, "4000"));
        Assert.Equal(0, Cr(j, "2100")); // Zomato pays this GST under section 9(5)
        Assert.True(Dr(j, "1040") > 0);
    }

    [Fact]
    public async Task Purchases_payroll_royalties_and_rider_pay_post_once_and_royalties_reach_head_office()
    {
        var (_, outlet, _) = await Till("lakeside");
        var month = new DateOnly(2026, 11, 1);
        var at = new DateTimeOffset(2026, 12, 2, 6, 0, 0, TimeSpan.Zero);
        var (po, line, statement) = await InDb(async db =>
        {
            var ingredient = await db.Ingredients.OrderBy(i => i.Id).FirstAsync();
            var p = new PurchaseOrder { OutletId = outlet, IngredientId = ingredient.Id, Quantity = 12, ReceivedQuantity = 10, UnitPrice = 55.5m, Status = PurchaseOrderStatus.Received, OrderedAt = at, ReceivedAt = at };
            db.PurchaseOrders.Add(p);
            var staff = await db.Staff.Where(s => s.OutletId == outlet).OrderBy(s => s.Id).FirstAsync();
            var l = new PayLine { StaffId = staff.Id, Name = "Asha", Role = "Cook", Gross = 30000, EmployeeContributions = 3300, EmployerContributions = 6000, Advance = 1000, Net = 25700, PaidAt = at, PaidMethod = "Bank" };
            db.PayRuns.Add(new PayRun { OutletId = outlet, Month = month, Status = PayRunStatus.Final, Currency = "NPR", Terms = "{}", CreatedAt = at, Lines = [l] });
            var s = new RoyaltyStatement { OutletId = outlet, Month = month, Currency = "NPR", Royalty = 16000, Marketing = 3200, Fee = 8000, Tax = 1040, Total = 28240,
                Status = StatementStatus.Paid, CreatedAt = at, IssuedAt = at, PaidAt = at, PaymentReference = "TT-77" };
            db.RoyaltyStatements.Add(s);
            var rider = await db.Users.OrderBy(u => u.Id).FirstAsync();
            db.RiderPayouts.Add(new RiderPayout { OutletId = outlet, RiderId = rider.Id, RiderName = "Ram", Deliveries = 4, Pay = 400, Tips = 50, Total = 450, Currency = "NPR", Method = "Cash", PaidAt = at, PaidById = rider.Id });
            await db.SaveChangesAsync();
            return (p, l, s);
        });

        var hq = await factory.As("hq");
        var list = await Journals(hq, outlet);
        var purchase = For(list, $"purchase:{po.Id}");
        // Two of the twelve never came, so they aren't a cost or owed to the supplier.
        Assert.Equal(555m, Dr(purchase, "5000"));
        Assert.Equal(555m, Cr(purchase, "2000"));

        var payroll = list.Single(j => j.Source == "payroll");
        AssertBalanced(payroll);
        Assert.Equal(new DateOnly(2026, 11, 30), payroll.Date);
        Assert.Equal(30000, Dr(payroll, "6000"));
        Assert.Equal(6000, Dr(payroll, "6010"));
        Assert.Equal(25700, Cr(payroll, "2200"));
        Assert.Equal(9300, Cr(payroll, "2210"));
        Assert.Equal(1000, Cr(payroll, "1200"));
        var salary = For(list, $"salary:{line.Id}");
        Assert.Equal(25700, Dr(salary, "2200"));
        Assert.Equal(25700, Cr(salary, "1010"));

        var royalty = For(list, $"royalty:{statement.Id}");
        AssertBalanced(royalty);
        Assert.Equal(28240, Cr(royalty, "2400"));
        Assert.Equal(1040, Dr(royalty, "1100"));
        Assert.Equal(28240, Dr(For(list, $"royalty-paid:{statement.Id}"), "2400"));
        var rider = list.Single(j => j.Source == "rider-pay");
        Assert.Equal(400, Dr(rider, "6020"));
        Assert.Equal(50, Dr(rider, "2300"));
        Assert.Equal(450, Cr(rider, "1000"));

        // Head office's book is in rupees: NPR 28,240 at 1.6 = INR 17,650.
        var hqList = await Journals(hq, "hq");
        var income = For(hqList, $"royalty-hq:{statement.Id}");
        AssertBalanced(income);
        Assert.Equal("INR", income.Currency);
        Assert.Equal(17650m, Dr(income, "1300"));
        Assert.Equal(10000m, Cr(income, "4500"));
        Assert.Equal(17650m, Cr(For(hqList, $"royalty-paid-hq:{statement.Id}"), "1300"));
        var hqBs = (await hq.GetFromJsonAsync<BalanceSheet>("/api/accounting/hq/balance-sheet", Json))!;
        Assert.True(hqBs.Balanced);

        // Nothing is posted twice, and the consolidated view nets royalties out.
        Assert.Equal(0, (await (await hq.PostAsync("/api/accounting/post", null)).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("posted").GetInt32());
        var all = (await hq.GetFromJsonAsync<Consolidated>("/api/accounting/consolidated?from=2026-11-01&to=2026-12-31", Json))!;
        Assert.Equal(5, all.Books.Count);
        Assert.True(all.IntercompanyInr >= 17650m - 650m);
        Assert.Equal(all.Books.Sum(b => b.ProfitInr), all.ProfitInr);
    }

    [Fact]
    public async Task Manual_journals_must_balance_and_are_put_right_by_reversing()
    {
        var hq = await factory.As("hq");
        var book = (await hq.GetFromJsonAsync<List<BookInfo>>("/api/accounting/books", Json))!.Single(b => b.Name == "Connaught Place");
        var today = book.Today;

        var unbalanced = await hq.PostAsJsonAsync($"/api/accounting/{book.Book}/journals", new ManualJournal(today, "Rent",
            [new("6200", 50000, 0), new("1010", 0, 40000)]), Json);
        Assert.Equal(HttpStatusCode.BadRequest, unbalanced.StatusCode);
        var unknown = await hq.PostAsJsonAsync($"/api/accounting/{book.Book}/journals", new ManualJournal(today, "Rent",
            [new("6200", 50000, 0), new("9999", 0, 50000)]), Json);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);

        var res = await hq.PostAsJsonAsync($"/api/accounting/{book.Book}/journals", new ManualJournal(today, "December rent",
            [new("6200", 50000, 0, "Landlord"), new("1010", 0, 50000)]), Json);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var rent = (await res.Content.ReadFromJsonAsync<JournalDto>(Json))!;
        Assert.Equal("manual", rent.Source);
        var pnl = (await hq.GetFromJsonAsync<ProfitAndLoss>($"/api/accounting/{book.Book}/pnl", Json))!;
        Assert.Contains(pnl.Expenses, l => l.Code == "6200" && l.Amount == 50000);

        var rev = await hq.PostAsync($"/api/accounting/{book.Book}/journals/{rent.Id}/reverse", null);
        Assert.Equal(HttpStatusCode.OK, rev.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await hq.PostAsync($"/api/accounting/{book.Book}/journals/{rent.Id}/reverse", null)).StatusCode);
        pnl = (await hq.GetFromJsonAsync<ProfitAndLoss>($"/api/accounting/{book.Book}/pnl", Json))!;
        Assert.DoesNotContain(pnl.Expenses, l => l.Code == "6200");

        // Automatic journals can't be reversed by hand.
        var (cashier, outlet, item) = await Till("connaughtplace");
        var order = await Place(cashier, outlet, item, "Card");
        var sale = For(await Journals(hq, outlet), $"sale:{order.Id}");
        Assert.Equal(order.Total, Dr(sale, "1020"));
        Assert.Equal(HttpStatusCode.BadRequest, (await hq.PostAsync($"/api/accounting/{outlet}/journals/{sale.Id}/reverse", null)).StatusCode);

        // System accounts can be renamed but not switched off; new accounts can be added.
        var accounts = (await hq.GetFromJsonAsync<List<LedgerAccountDto>>("/api/accounting/accounts", Json))!;
        var cash = accounts.Single(a => a.Code == "1000");
        Assert.Equal(HttpStatusCode.BadRequest, (await hq.PutAsJsonAsync($"/api/accounting/accounts/{cash.Id}", new SaveAccount("1000", "Cash", AccountType.Asset, false), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await hq.PutAsJsonAsync($"/api/accounting/accounts/{cash.Id}", new SaveAccount("1000", "Cash drawer", AccountType.Asset), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await hq.PostAsJsonAsync("/api/accounting/accounts", new SaveAccount("6220", "Internet", AccountType.Expense), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await hq.PostAsJsonAsync("/api/accounting/accounts", new SaveAccount("6220", "Internet", AccountType.Expense), Json)).StatusCode);
    }

    [Fact]
    public async Task Managers_see_only_their_own_book_and_exports_work()
    {
        var manager = await factory.As("koramangala.manager");
        var own = (await manager.GetFromJsonAsync<List<BookInfo>>("/api/accounting/books", Json))!;
        var book = Assert.Single(own);
        Assert.Equal("Koramangala", book.Name);
        Assert.Equal(new DateOnly(book.Today.Month >= 4 ? book.Today.Year : book.Today.Year - 1, 4, 1), book.FiscalYearStart);

        var other = await InDb(db => db.Outlets.Where(o => o.Name == "Thamel").Select(o => o.Id).SingleAsync());
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync($"/api/accounting/{other}/pnl")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync("/api/accounting/hq/pnl")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync("/api/accounting/consolidated")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PostAsJsonAsync("/api/accounting/accounts", new SaveAccount("6230", "X", AccountType.Expense), Json)).StatusCode);
        var cashier = await factory.As("koramangala.cashier");
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync($"/api/accounting/{book.Book}/pnl")).StatusCode);

        var (till, outlet, item) = await Till("koramangala");
        await Place(till, outlet, item, "Cash");
        var csv = await manager.GetStringAsync($"/api/accounting/{book.Book}/export.csv");
        Assert.StartsWith("ID,Entry Type,Posting Date", csv);
        Assert.Contains("4000 - Food sales", csv);
        var xml = await manager.GetStringAsync($"/api/accounting/{book.Book}/export-tally.xml");
        Assert.Contains("<VOUCHERTYPENAME>Journal</VOUCHERTYPENAME>", xml);
        Assert.Contains("<LEDGERNAME>1000 - ", xml);
    }
}
