using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Franchise.Api.Features;

namespace Franchise.Api.Tests;

[Collection("db")]
public class WalletTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    record QrList(bool QrOrdering, List<TableQrDto> Tables);

    async Task<(HttpClient Cashier, HttpClient Manager, int Outlet, OutletMenuItemDto Item)> Till(string slug)
    {
        var cashier = await factory.As($"{slug}.cashier");
        var outlet = (await cashier.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        var item = (await cashier.GetFromJsonAsync<List<OutletMenuItemDto>>($"/api/outlets/{outlet}/menu", Json))!.First(m => m.Name == "Margherita pizza");
        return (cashier, await factory.As($"{slug}.manager"), outlet, item);
    }

    async Task GatewayOn(HttpClient manager, int outlet) =>
        (await manager.PutAsJsonAsync($"/api/outlets/{outlet}/sms-gateway", new { enabled = true, url = "http://192.168.1.20:8080", user = "sms", password = "p" }, Json)).EnsureSuccessStatusCode();

    /// <summary>Makes the number a loyalty member with a small cash bill and returns the member's id.</summary>
    static async Task<int> Member(HttpClient cashier, int outlet, int item, string phone)
    {
        (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/orders",
            new { type = "DineIn", paymentMethod = "Cash", customerPhone = phone, customerName = "Asha", lines = new[] { new { menuItemId = item, quantity = 1 } } }, Json)).EnsureSuccessStatusCode();
        return (await cashier.GetFromJsonAsync<CustomerDto>($"/api/outlets/{outlet}/customers/lookup?phone={phone}", Json))!.Id;
    }

    static Task<HttpResponseMessage> Pay(HttpClient http, int outlet, int item, string phone, string? code, int quantity = 1) =>
        http.PostAsJsonAsync($"/api/outlets/{outlet}/orders",
            new { type = "DineIn", paymentMethod = "Wallet", customerPhone = phone, walletCode = code, lines = new[] { new { menuItemId = item, quantity } } }, Json);

    string LastCode(string to) => Regex.Match(factory.Alerts.To(to).Last().Text, @"\b\d{6}\b").Value;

    [Fact]
    public async Task Topped_up_at_the_till_spent_with_a_texted_code_and_refunded_back_in()
    {
        var (cashier, manager, outlet, item) = await Till("thamel");
        var id = await Member(cashier, outlet, item.Id, "9846011111");
        var url = $"/api/outlets/{outlet}/wallet/{id}";

        // Top-ups: a minimum, the country's own methods and a cap.
        Assert.Equal(HttpStatusCode.BadRequest, (await cashier.PostAsJsonAsync($"{url}/top-up", new { amount = 50, paymentMethod = "Cash" }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await cashier.PostAsJsonAsync($"{url}/top-up", new { amount = 500, paymentMethod = "UPI" }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await cashier.PostAsJsonAsync($"{url}/top-up", new { amount = 30000, paymentMethod = "Cash" }, Json)).StatusCode);
        var w = (await (await cashier.PostAsJsonAsync($"{url}/top-up", new { amount = 3000, paymentMethod = "Khalti" }, Json)).Content.ReadFromJsonAsync<WalletDto>(Json))!;
        Assert.Equal(3000, w.Balance);
        Assert.False(w.Texted); // no SMS phone yet

        // Without the outlet's SMS phone there's no way to confirm it's the member, so no code and no wallet payment.
        Assert.Equal(HttpStatusCode.Conflict, (await cashier.PostAsync($"{url}/code", null)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Pay(cashier, outlet, item.Id, "9846011111", null)).StatusCode);

        await GatewayOn(manager, outlet);
        var sent = (await (await cashier.PostAsync($"{url}/code", null)).Content.ReadFromJsonAsync<WalletCodeSent>(Json))!;
        Assert.EndsWith("111", sent.Phone);
        Assert.DoesNotContain("98460", sent.Phone);
        var code = LastCode("+9779846011111");
        Assert.Equal(6, code.Length);

        // A wrong code is refused and counted; the right one pays the whole bill, once.
        var wrong = code == "000000" ? "000001" : "000000";
        Assert.Contains("wrong", await (await Pay(cashier, outlet, item.Id, "9846011111", wrong)).Content.ReadAsStringAsync());
        var res = await Pay(cashier, outlet, item.Id, "9846011111", code, 2);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var order = (await res.Content.ReadFromJsonAsync<OrderDto>(Json))!;
        Assert.Equal("Wallet", order.PaymentMethod);
        Assert.Equal("New", order.Status);
        Assert.Equal(id, order.CustomerId);
        Assert.Equal(HttpStatusCode.BadRequest, (await Pay(cashier, outlet, item.Id, "9846011111", code)).StatusCode); // used up

        // 2% cashback (test setting) goes back in.
        var cashback = Math.Round(order.Total * 0.02m, 2);
        w = (await cashier.GetFromJsonAsync<WalletDto>(url, Json))!;
        Assert.Equal(3000 - order.Total + cashback, w.Balance);
        Assert.Equal(["Cashback", "Spent", "TopUp"], w.Entries.Select(e => e.Kind).ToArray());
        Assert.Equal(order.Number, w.Entries[1].OrderNumber);

        // More than the wallet holds.
        await cashier.PostAsync($"{url}/code", null);
        Assert.Contains("less than the bill", await (await Pay(cashier, outlet, item.Id, "9846011111", LastCode("+9779846011111"), 20)).Content.ReadAsStringAsync());

        // A refund on a wallet bill goes back into the wallet.
        var refund = (await (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/orders/{order.Id}/refunds", new { amount = 100, reason = "Cold pizza" }, Json))
            .Content.ReadFromJsonAsync<RefundDto>(Json))!;
        Assert.Equal("Wallet", refund.Method);
        Assert.Contains("wallet", refund.Instruction);
        var afterRefund = (await cashier.GetFromJsonAsync<WalletDto>(url, Json))!;
        Assert.Equal(w.Balance + 100, afterRefund.Balance);

        // A cash bill can be refunded into the wallet instead, if the member wants; not a stranger's.
        var cash = (await (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/orders",
            new { type = "DineIn", paymentMethod = "Cash", customerPhone = "9846011111", lines = new[] { new { menuItemId = item.Id, quantity = 1 } } }, Json)).Content.ReadFromJsonAsync<OrderDto>(Json))!;
        var toWallet = (await (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/orders/{cash.Id}/refunds", new { reason = "Wrong dish", toWallet = true }, Json))
            .Content.ReadFromJsonAsync<RefundDto>(Json))!;
        Assert.Equal("Wallet", toWallet.Method);
        Assert.Equal(afterRefund.Balance + cash.Total, (await cashier.GetFromJsonAsync<WalletDto>(url, Json))!.Balance);
        var stranger = (await (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/orders",
            new { type = "DineIn", paymentMethod = "Cash", lines = new[] { new { menuItemId = item.Id, quantity = 1 } } }, Json)).Content.ReadFromJsonAsync<OrderDto>(Json))!;
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/orders/{stranger.Id}/refunds", new { reason = "x", toWallet = true }, Json)).StatusCode);

        // The books: top-up owed to the member, spending is a sale paid from 2510, cashback a cost, and it all balances.
        var hq = await factory.As("hq");
        var journals = (await hq.GetFromJsonAsync<List<JournalDto>>($"/api/accounting/{outlet}/journals", Json))!;
        var top = journals.Single(j => j.Source == "wallet-top-up");
        Assert.Equal(3000, top.Lines.Single(l => l.AccountCode == "1030").Debit);
        Assert.Equal(3000, top.Lines.Single(l => l.AccountCode == "2510").Credit);
        Assert.Equal(order.Total, journals.Single(j => j.SourceKey == $"sale:{order.Id}").Lines.Single(l => l.AccountCode == "2510").Debit);
        Assert.Equal(cashback, journals.Single(j => j.Source == "wallet-cashback").Lines.Single(l => l.AccountCode == "6120").Debit);
        Assert.True((await hq.GetFromJsonAsync<BalanceSheet>($"/api/accounting/{outlet}/balance-sheet", Json))!.Balanced);

        // Head office sees every wallet; an Indian till can't see a Nepal wallet.
        var list = await hq.GetFromJsonAsync<JsonElement>("/api/wallets?q=011111", Json);
        Assert.Equal(id, list.GetProperty("wallets")[0].GetProperty("id").GetInt32());
        Assert.Equal("NPR", list.GetProperty("summary")[0].GetProperty("currency").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync("/api/wallets")).StatusCode);
        var (inCashier, _, inOutlet, _) = await Till("koramangala");
        Assert.Equal(HttpStatusCode.NotFound, (await inCashier.GetAsync($"/api/outlets/{inOutlet}/wallet/{id}")).StatusCode);
    }

    [Fact]
    public async Task A_signed_in_customer_pays_online_and_a_table_guest_pays_with_a_code()
    {
        var (cashier, manager, outlet, item) = await Till("lakeside");
        await GatewayOn(manager, outlet);
        var id = await Member(cashier, outlet, item.Id, "9846022222");
        (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/wallet/{id}/top-up", new { amount = 5000, paymentMethod = "Cash" }, Json)).EnsureSuccessStatusCode();
        Assert.Contains("5,000.00", factory.Alerts.To("+9779846022222").Last().Text);

        // Online: only a signed-in account with the same number.
        var anon = factory.CreateClient();
        var all = (await anon.GetFromJsonAsync<List<ShopOutletSummary>>("/api/shop/outlets", Json))!;
        var shop = (await anon.GetFromJsonAsync<ShopOutlet>($"/api/shop/outlets/{outlet}", Json))!;
        object Body(string phone) => new { type = "Pickup", name = "Asha", phone, paymentMethod = "Wallet", lines = new[] { new { menuItemId = shop.Menu[0].Id, quantity = 1 } } };
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync($"/api/shop/outlets/{outlet}/orders", Body("9846022222"), Json)).StatusCode);
        var session = (await (await anon.PostAsJsonAsync("/api/shop/account/register", new { countryCode = "NP", phone = "9846022222", name = "Asha", password = "momo-lover-1" }, Json))
            .Content.ReadFromJsonAsync<CustomerSessionDto>(Json))!;
        var me = factory.CreateClient();
        me.DefaultRequestHeaders.Add(Customers.Header, session.Token);
        Assert.Equal(HttpStatusCode.BadRequest, (await me.PostAsJsonAsync($"/api/shop/outlets/{outlet}/orders", Body("9846099999"), Json)).StatusCode);
        var placed = await me.PostAsJsonAsync($"/api/shop/outlets/{outlet}/orders", Body("9846022222"), Json);
        Assert.Equal(HttpStatusCode.Created, placed.StatusCode);
        var track = (await placed.Content.ReadFromJsonAsync<Track>(Json))!;
        Assert.Equal("Wallet", track.PaymentMethod);
        var mine = (await me.GetFromJsonAsync<WalletDto>("/api/shop/account/wallet", Json))!;
        Assert.Equal("Spent", mine.Entries[1].Kind);
        Assert.True(mine.Balance < 5000);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/shop/account/wallet")).StatusCode);

        // At the table: the guest asks for a code on their phone and pays the whole bill from the wallet.
        var codes = (await manager.GetFromJsonAsync<QrList>($"/api/outlets/{outlet}/table-qr", Json))!;
        var t = codes.Tables[0];
        var token = t.Url.Split('/').Last();
        (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/tables/{t.TableId}/tabs", new { covers = 2 })).EnsureSuccessStatusCode();
        (await anon.PostAsJsonAsync($"/api/shop/table/{token}/order", new { lines = new[] { new { menuItemId = shop.Menu[0].Id, quantity = 2 } } })).EnsureSuccessStatusCode();
        var page = (await anon.GetFromJsonAsync<QrTable>($"/api/shop/table/{token}", Json))!;
        Assert.Contains("Wallet", page.PayMethods);
        var before = factory.Alerts.To("+9779846099999").Count();
        (await anon.PostAsJsonAsync($"/api/shop/table/{token}/wallet-code", new { phone = "9846099999" })).EnsureSuccessStatusCode(); // no wallet: same answer, no text
        Assert.Equal(before, factory.Alerts.To("+9779846099999").Count());
        (await anon.PostAsJsonAsync($"/api/shop/table/{token}/wallet-code", new { phone = "9846022222" })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync($"/api/shop/table/{token}/pay", new { method = "Wallet", phone = "9846022222", code = "12" })).StatusCode);
        page = (await (await anon.PostAsJsonAsync($"/api/shop/table/{token}/pay", new { method = "Wallet", phone = "9846022222", code = LastCode("+9779846022222") }))
            .Content.ReadFromJsonAsync<QrTable>(Json))!;
        Assert.Equal("Served", page.Bills.Single().Status);
        var after = (await cashier.GetFromJsonAsync<WalletDto>($"/api/outlets/{outlet}/wallet/{id}", Json))!;
        Assert.Equal(mine.Balance - page.Bills.Single().Total + Math.Round(page.Bills.Single().Total * 0.02m, 2), after.Balance);
    }
}
