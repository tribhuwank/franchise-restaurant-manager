using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Features;
using Franchise.Api.Payments;

namespace Franchise.Api.Tests;

[Collection("db")]
public class GiftCardShopTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    async Task<int> Outlet(string name)
    {
        var all = (await factory.CreateClient().GetFromJsonAsync<List<ShopOutletSummary>>("/api/shop/outlets", Json))!;
        return all.Single(o => o.Name == name).Id;
    }

    async Task GatewayOn(string slug, int outlet) =>
        (await (await factory.As($"{slug}.manager")).PutAsJsonAsync($"/api/outlets/{outlet}/sms-gateway", new { enabled = true, url = "http://192.168.1.20:8080", user = "sms", password = "p" }, Json)).EnsureSuccessStatusCode();

    [Fact]
    public async Task A_customer_buys_a_card_online_and_it_is_issued_once_paid_without_counting_as_a_sale()
    {
        var outlet = await Outlet("Thamel");
        await GatewayOn("thamel", outlet);
        var anon = factory.CreateClient();
        var hq = await factory.As("hq");
        var salesBefore = await hq.GetStringAsync($"/api/reports/sales?outletId={outlet}&groupBy=Day");

        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync("/api/shop/gift-cards/buy",
            new { outletId = outlet, amount = 50, paymentMethod = "Khalti", buyerName = "Ram", buyerPhone = "9846033333" }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync("/api/shop/gift-cards/buy",
            new { outletId = outlet, amount = 1000, paymentMethod = "Cash", buyerName = "Ram", buyerPhone = "9846033333" }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync("/api/shop/gift-cards/buy",
            new { outletId = outlet, amount = 1000, paymentMethod = "Wallet", buyerName = "Ram", buyerPhone = "9846033333" }, Json)).StatusCode);

        factory.Khalti.Next = CheckState.Pending;
        var res = await anon.PostAsJsonAsync("/api/shop/gift-cards/buy", new { outletId = outlet, amount = 1500, paymentMethod = "Khalti", buyerName = "Ram",
            buyerPhone = "9846033333", recipientName = "Sita", recipientPhone = "9846044444", message = "Happy Tihar" }, Json);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var bought = (await res.Content.ReadFromJsonAsync<GiftCardBought>(Json))!;
        Assert.Equal("AwaitingPayment", bought.Status);
        Assert.StartsWith("https://pay.test/", bought.Payment!.CheckoutUrl);
        Assert.Null(bought.CardCode);

        factory.Khalti.Next = CheckState.Paid;
        bought = (await (await anon.PostAsync($"/api/shop/gift-cards/bought/{bought.Code}/check", null)).Content.ReadFromJsonAsync<GiftCardBought>(Json))!;
        Assert.Equal("Paid", bought.Status);
        Assert.NotNull(bought.CardCode);
        Assert.True(bought.Texted);
        Assert.Contains(bought.CardCode!, factory.Alerts.To("+9779846044444").Single().Text);
        Assert.Contains(bought.CardCode!, factory.Alerts.To("+9779846033333").Single().Text);
        Assert.DoesNotContain("9846044444", bought.RecipientPhone);
        // Checking again doesn't issue a second card.
        var again = (await (await anon.PostAsync($"/api/shop/gift-cards/bought/{bought.Code}/check", null)).Content.ReadFromJsonAsync<GiftCardBought>(Json))!;
        Assert.Equal(bought.CardCode, again.CardCode);

        var balance = (await anon.GetFromJsonAsync<GiftCardBalance>($"/api/shop/gift-cards/{bought.CardCode}", Json))!;
        Assert.Equal(1500, balance.Balance);
        // Not food: no sale, no kitchen order; in the books it's owed to the holder (2500).
        Assert.Equal(salesBefore, await hq.GetStringAsync($"/api/reports/sales?outletId={outlet}&groupBy=Day"));
        var cashier = await factory.As("thamel.cashier");
        var orders = await cashier.GetStringAsync($"/api/outlets/{outlet}/orders");
        Assert.DoesNotContain("GiftCardSale", orders);
        var journals = (await hq.GetFromJsonAsync<List<JournalDto>>($"/api/accounting/{outlet}/journals", Json))!;
        var sold = journals.Single(j => j.Source == "gift-card");
        Assert.Equal(1500, sold.Lines.Single(l => l.AccountCode == "2500").Credit);
        Assert.Equal(1500, sold.Lines.Single(l => l.AccountCode == "1030").Debit);
        Assert.DoesNotContain(journals, j => j.Source == "sale" && j.Lines.Any(l => l.AccountCode == "4000" && l.Credit == 1500));
        var cards = await hq.GetStringAsync("/api/gift-cards");
        Assert.Contains("Website", cards);

        // Till order numbers carry on after the hidden one without clashing.
        var item = (await cashier.GetFromJsonAsync<List<OutletMenuItemDto>>($"/api/outlets/{outlet}/menu", Json))!.First();
        (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/orders", new { type = "DineIn", paymentMethod = "Cash", lines = new[] { new { menuItemId = item.Id, quantity = 1 } } }, Json)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task A_signed_in_member_buys_a_card_from_their_wallet()
    {
        var outlet = await Outlet("Lakeside");
        var cashier = await factory.As("lakeside.cashier");
        var item = (await cashier.GetFromJsonAsync<List<OutletMenuItemDto>>($"/api/outlets/{outlet}/menu", Json))!.First();
        (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/orders",
            new { type = "DineIn", paymentMethod = "Cash", customerPhone = "9846055555", lines = new[] { new { menuItemId = item.Id, quantity = 1 } } }, Json)).EnsureSuccessStatusCode();
        var member = (await cashier.GetFromJsonAsync<CustomerDto>($"/api/outlets/{outlet}/customers/lookup?phone=9846055555", Json))!.Id;
        (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/wallet/{member}/top-up", new { amount = 2000, paymentMethod = "Cash" }, Json)).EnsureSuccessStatusCode();

        var anon = factory.CreateClient();
        var session = (await (await anon.PostAsJsonAsync("/api/shop/account/register", new { countryCode = "NP", phone = "9846055555", name = "Gita", password = "momo-lover-1" }, Json))
            .Content.ReadFromJsonAsync<CustomerSessionDto>(Json))!;
        var me = factory.CreateClient();
        me.DefaultRequestHeaders.Add(Customers.Header, session.Token);
        Assert.Equal(HttpStatusCode.BadRequest, (await me.PostAsJsonAsync("/api/shop/gift-cards/buy",
            new { outletId = outlet, amount = 5000, paymentMethod = "Wallet", buyerName = "Gita", buyerPhone = "9846055555" }, Json)).StatusCode);
        var bought = (await (await me.PostAsJsonAsync("/api/shop/gift-cards/buy",
            new { outletId = outlet, amount = 500, paymentMethod = "Wallet", buyerName = "Gita", buyerPhone = "9846055555" }, Json)).Content.ReadFromJsonAsync<GiftCardBought>(Json))!;
        Assert.Equal("Paid", bought.Status);
        Assert.NotNull(bought.CardCode);
        var w = (await me.GetFromJsonAsync<WalletDto>("/api/shop/account/wallet", Json))!;
        Assert.Equal(1500, w.Balance);
        Assert.Equal("Gift card bought online", w.Entries[0].Note);
        var hq = await factory.As("hq");
        var journals = (await hq.GetFromJsonAsync<List<JournalDto>>($"/api/accounting/{outlet}/journals", Json))!;
        var sold = journals.Single(j => j.Source == "gift-card");
        Assert.Equal(500, sold.Lines.Single(l => l.AccountCode == "2510").Debit);
        Assert.True((await hq.GetFromJsonAsync<BalanceSheet>($"/api/accounting/{outlet}/balance-sheet", Json))!.Balanced);
    }
}
