using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Franchise.Api.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Franchise.Api.Tests;

public class GiftCardRuleTests
{
    [Fact]
    public void Codes_are_grouped_and_typed_codes_are_tidied()
    {
        var code = GiftCards.NewCode();
        Assert.Matches("^NG[0-9A-Z]{2}-[0-9A-Z]{4}-[0-9A-Z]{4}-[0-9A-Z]{4}$", code);
        Assert.Equal(code, GiftCards.Normalize(code.Replace("-", " ").ToLowerInvariant()));
        Assert.Null(GiftCards.Normalize("NG12-3"));
        Assert.Null(GiftCards.Normalize("XX7K-3QXP-9MDA-2WRT"));
        Assert.NotEqual(GiftCards.NewCode(), GiftCards.NewCode());
    }

    [Fact]
    public void Campaign_text_fills_in_the_members_name_and_points()
    {
        var c = new Customer { CountryCode = "NP", Phone = "9800000000", Name = "Asha Gurung", Points = 150 };
        Assert.Equal("Hi Asha, you have 200 points", Campaigns.Fill("Hi {name}, you have {points} points", c, 50));
        Assert.StartsWith("Hi there", Campaigns.Fill("Hi {name}", new Customer { CountryCode = "NP", Phone = "1" }, 0));
    }
}

[Collection("db")]
public class GiftCardTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    async Task<(HttpClient Cashier, HttpClient Manager, int Outlet, OutletMenuItemDto Item)> Till(string slug)
    {
        var cashier = await factory.As($"{slug}.cashier");
        var outlet = (await cashier.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        var item = (await cashier.GetFromJsonAsync<List<OutletMenuItemDto>>($"/api/outlets/{outlet}/menu", Json))!.First(m => m.Name == "Margherita pizza");
        return (cashier, await factory.As($"{slug}.manager"), outlet, item);
    }

    static Task<HttpResponseMessage> Pay(HttpClient http, int outlet, int item, string? code, int quantity = 1) =>
        http.PostAsJsonAsync($"/api/outlets/{outlet}/orders", new { type = "DineIn", paymentMethod = "GiftCard", giftCardCode = code, lines = new[] { new { menuItemId = item, quantity } } }, Json);

    async Task GatewayOn(HttpClient manager, int outlet) =>
        (await manager.PutAsJsonAsync($"/api/outlets/{outlet}/sms-gateway", new { enabled = true, url = "http://192.168.1.20:8080", user = "sms", password = "p" }, Json)).EnsureSuccessStatusCode();

    [Fact]
    public async Task A_card_is_sold_texted_spent_refunded_back_and_kept_in_its_country()
    {
        var (cashier, manager, outlet, item) = await Till("thamel");
        await GatewayOn(manager, outlet);

        Assert.Equal(HttpStatusCode.BadRequest, (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/gift-cards", new { amount = 50, paymentMethod = "Cash" }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/gift-cards", new { amount = 1000, paymentMethod = "UPI" }, Json)).StatusCode);
        var res = await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/gift-cards",
            new { amount = 2000, paymentMethod = "Cash", buyerName = "Ram", recipientName = "Sita", recipientPhone = "9846012345", message = "Happy Dashain" }, Json);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var card = (await res.Content.ReadFromJsonAsync<GiftCardDto>(Json))!;
        Assert.Equal(2000, card.Balance);
        Assert.True(card.Texted);
        Assert.Contains(card.Code, factory.Alerts.To("+9779846012345").Single().Text);
        Assert.Contains("Not exchangeable for cash", card.Slip);
        Assert.DoesNotContain("9846012345", card.RecipientPhone);

        // Paying with it: the whole bill comes off the card.
        var order = (await (await Pay(cashier, outlet, item.Id, card.Code.Replace("-", "").ToLowerInvariant(), 2)).Content.ReadFromJsonAsync<OrderDto>(Json))!;
        Assert.Equal("GiftCard", order.PaymentMethod);
        Assert.Equal("New", order.Status);
        var after = (await cashier.GetFromJsonAsync<GiftCardDto>($"/api/outlets/{outlet}/gift-cards/{card.Code}", Json))!;
        Assert.Equal(2000 - order.Total, after.Balance);
        Assert.Equal(["Issued", "Spent"], after.Entries.Select(e => e.Kind).ToArray());

        // Not enough left, wrong code, no code.
        var tooBig = await Pay(cashier, outlet, item.Id, card.Code, 10);
        Assert.Equal(HttpStatusCode.BadRequest, tooBig.StatusCode);
        Assert.Contains("left", await tooBig.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, (await Pay(cashier, outlet, item.Id, "NG22-2222-2222-2222")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Pay(cashier, outlet, item.Id, null)).StatusCode);

        // A refund goes back on the card.
        var refund = await manager.PostAsJsonAsync($"/api/outlets/{outlet}/orders/{order.Id}/refunds", new { amount = 100, reason = "Cold" }, Json);
        Assert.Equal(HttpStatusCode.OK, refund.StatusCode);
        Assert.Contains("gift card", (await refund.Content.ReadFromJsonAsync<RefundDto>(Json))!.Instruction);
        after = (await cashier.GetFromJsonAsync<GiftCardDto>($"/api/outlets/{outlet}/gift-cards/{card.Code}", Json))!;
        Assert.Equal(2000 - order.Total + 100, after.Balance);

        // A Nepal card doesn't work in India; anyone can check the balance with just the code.
        var (inCashier, _, inOutlet, inItem) = await Till("koramangala");
        Assert.Equal(HttpStatusCode.NotFound, (await inCashier.GetAsync($"/api/outlets/{inOutlet}/gift-cards/{card.Code}")).StatusCode);
        Assert.Contains("Nepal", await (await Pay(inCashier, inOutlet, inItem.Id, card.Code)).Content.ReadAsStringAsync());
        var anon = factory.CreateClient();
        var bal = (await anon.GetFromJsonAsync<GiftCardBalance>($"/api/shop/gift-cards/{card.Code}", Json))!;
        Assert.Equal(after.Balance, bal.Balance);
        Assert.True(bal.Usable);

        // The books: sold card is owed to the holder, spending it is a sale paid from that.
        var hq = await factory.As("hq");
        var journals = (await hq.GetFromJsonAsync<List<JournalDto>>($"/api/accounting/{outlet}/journals", Json))!;
        var sold = journals.Single(j => j.Source == "gift-card");
        Assert.Equal(2000, sold.Lines.Single(l => l.AccountCode == "2500").Credit);
        Assert.Equal(2000, sold.Lines.Single(l => l.AccountCode == "1000").Debit);
        Assert.Equal(order.Total, journals.Single(j => j.SourceKey == $"sale:{order.Id}").Lines.Single(l => l.AccountCode == "2500").Debit);
        Assert.True((await hq.GetFromJsonAsync<BalanceSheet>($"/api/accounting/{outlet}/balance-sheet", Json))!.Balanced);
    }

    [Fact]
    public async Task Only_a_manager_can_cancel_an_unused_card()
    {
        var (cashier, manager, outlet, item) = await Till("lakeside");
        var card = (await (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/gift-cards", new { amount = 500, paymentMethod = "Card" }, Json)).Content.ReadFromJsonAsync<GiftCardDto>(Json))!;
        Assert.False(card.Texted);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/gift-cards/{card.Code}/void", new { reason = "Mistake" }, Json)).StatusCode);
        var v = await manager.PostAsJsonAsync($"/api/outlets/{outlet}/gift-cards/{card.Code}/void", new { reason = "Rang up twice" }, Json);
        Assert.Equal(HttpStatusCode.OK, v.StatusCode);
        Assert.Equal("Void", (await v.Content.ReadFromJsonAsync<GiftCardDto>(Json))!.Status);
        Assert.Contains("cancelled", await (await Pay(cashier, outlet, item.Id, card.Code)).Content.ReadAsStringAsync());

        var used = (await (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/gift-cards", new { amount = 3000, paymentMethod = "Cash" }, Json)).Content.ReadFromJsonAsync<GiftCardDto>(Json))!;
        (await Pay(cashier, outlet, item.Id, used.Code)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/gift-cards/{used.Code}/void", new { reason = "x" }, Json)).StatusCode);

        var hq = await factory.As("hq");
        var list = (await hq.GetFromJsonAsync<JsonElement>("/api/gift-cards?country=NP", Json));
        Assert.True(list.GetProperty("cards").GetArrayLength() >= 2);
        var journals = (await hq.GetFromJsonAsync<List<JournalDto>>($"/api/accounting/{outlet}/journals", Json))!;
        var cancelled = journals.Single(j => j.Source == "gift-card-void");
        Assert.Equal(500, cancelled.Lines.Single(l => l.AccountCode == "2500").Debit);
        Assert.Equal(500, cancelled.Lines.Single(l => l.AccountCode == "1020").Credit);
    }

    [Fact]
    public async Task Campaigns_text_only_opted_in_members_add_bonus_points_and_honour_stop()
    {
        var (cashier, manager, outlet, item) = await Till("connaughtplace");
        await GatewayOn(manager, outlet);
        async Task<CustomerDto> Member(string phone, string name)
        {
            (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/orders", new { type = "DineIn", paymentMethod = "Cash", customerPhone = phone, customerName = name,
                lines = new[] { new { menuItemId = item.Id, quantity = 1 } } }, Json)).EnsureSuccessStatusCode();
            return (await cashier.GetFromJsonAsync<CustomerDto>($"/api/outlets/{outlet}/customers/lookup?phone={phone}", Json))!;
        }
        var yes = await Member("9811100001", "Priya Shah");
        var no = await Member("9811100002", "Rahul");
        Assert.False(yes.MarketingOptIn);
        var opted = await cashier.PutAsJsonAsync($"/api/outlets/{outlet}/customers/{yes.Id}/marketing", new { optIn = true }, Json);
        Assert.True((await opted.Content.ReadFromJsonAsync<CustomerDto>(Json))!.MarketingOptIn);

        var hq = await factory.As("hq");
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync("/api/campaigns")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await hq.PostAsJsonAsync("/api/campaigns", new { name = "x", text = new string('a', 400) }, Json)).StatusCode);
        var created = await hq.PostAsJsonAsync("/api/campaigns", new { name = "Winter thali", text = "Hi {name}, thali is 20% off this week. You have {points} points.", outletId = outlet, bonusPoints = 50 }, Json);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var camp = (await created.Content.ReadFromJsonAsync<CampaignDto>(Json))!;
        Assert.Equal("IN", camp.CountryCode);

        var preview = (await hq.GetFromJsonAsync<CampaignPreview>($"/api/campaigns/{camp.Id}/preview", Json))!;
        Assert.True(preview.Members >= 2);
        Assert.Equal(1, preview.OptedIn);
        Assert.Equal(1, preview.Reachable);
        Assert.StartsWith("Hi Priya", preview.Sample);

        var sent = (await (await hq.PostAsync($"/api/campaigns/{camp.Id}/send", null)).Content.ReadFromJsonAsync<CampaignDto>(Json))!;
        Assert.Equal("Sent", sent.Status);
        Assert.Equal(1, sent.Recipients);
        var text = factory.Alerts.To("+919811100001").Single().Text;
        Assert.Contains("Hi Priya", text);
        Assert.Contains("https://shop.test/stop/", text);
        Assert.Empty(factory.Alerts.To("+919811100002"));
        Assert.Equal(yes.Points + 50, (await cashier.GetFromJsonAsync<CustomerDto>($"/api/outlets/{outlet}/customers/lookup?phone=9811100001", Json))!.Points);
        Assert.Equal(HttpStatusCode.Conflict, (await hq.PostAsync($"/api/campaigns/{camp.Id}/send", null)).StatusCode);

        // Stop link turns offers off; the next campaign skips them.
        var token = text[(text.IndexOf("/stop/") + 6)..].Trim();
        var anon = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await anon.PostAsync($"/api/shop/stop/{token}", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await anon.PostAsync("/api/shop/stop/nottherighttoken", null)).StatusCode);
        var next = (await (await hq.PostAsJsonAsync("/api/campaigns", new { name = "Second", text = "Hello {name}", countryCode = "IN" }, Json)).Content.ReadFromJsonAsync<CampaignDto>(Json))!;
        Assert.Equal(0, (await hq.GetFromJsonAsync<CampaignPreview>($"/api/campaigns/{next.Id}/preview", Json))!.OptedIn);
        Assert.Equal(HttpStatusCode.NoContent, (await hq.DeleteAsync($"/api/campaigns/{next.Id}")).StatusCode);
    }
}
