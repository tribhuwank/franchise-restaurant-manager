using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Features;

namespace Franchise.Api.Tests;

[Collection("db")]
public class SettingsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public async Task Head_office_replaces_placeholders_and_the_app_uses_the_new_values()
    {
        var hq = await factory.As("hq");
        var manager = await factory.As("thamel.manager");
        var cashier = await factory.As("thamel.cashier");
        var anon = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync("/api/settings")).StatusCode);

        var page = (await hq.GetFromJsonAsync<SettingsPage>("/api/settings", Json))!;
        var wallet = page.Settings.Single(s => s.Key == "wallet.maxBalance");
        Assert.Equal("25000", wallet.Values.Single(v => v.Scope == "NP").Value);
        Assert.False(wallet.Values[0].Set);
        Assert.Equal("2", page.Settings.Single(s => s.Key == "wallet.cashbackPercent").Values.Single().Value); // old config key still counts until saved
        Assert.True(page.Placeholders > 20);
        Assert.True(page.MissingRequired >= 6); // company names, tax ids, food licences
        Assert.Equal(4, page.Outlets.Count);

        // Bad values are refused together and nothing is saved.
        var bad = await hq.PutAsJsonAsync("/api/settings", new { values = new object[] {
            new { key = "giftCard.maxValue", scope = "NP", value = "abc" },
            new { key = "tips.choices", scope = "IN", value = "10, x" },
            new { key = "complaints.urgentHours", scope = "", value = "2.5" },
            new { key = "nope", scope = "", value = "1" } } }, Json);
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.False((await hq.GetFromJsonAsync<SettingsPage>("/api/settings", Json))!.Settings.Single(s => s.Key == "giftCard.maxValue").Values[0].Set);

        var ok = await hq.PutAsJsonAsync("/api/settings", new { values = new object[] {
            new { key = "giftCard.maxValue", scope = "NP", value = "5000" },
            new { key = "tips.choices", scope = "NP", value = "100, 30,50" },
            new { key = "waitlist.baseMinutes", scope = "", value = "5" },
            new { key = "waitlist.perPartyMinutes", scope = "", value = "20" },
            new { key = "catering.minGuests", scope = "", value = "25" },
            new { key = "business.packagedFoodLicence", scope = "IN", value = "10020011000123" } } }, Json);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        page = (await ok.Content.ReadFromJsonAsync<SettingsPage>(Json))!;
        var gift = page.Settings.Single(s => s.Key == "giftCard.maxValue").Values.Single(v => v.Scope == "NP");
        Assert.True(gift.Set);
        Assert.Equal("Head office", gift.UpdatedBy);
        Assert.Equal("30,50,100", page.Settings.Single(s => s.Key == "tips.choices").Values.Single(v => v.Scope == "NP").Value);

        // The app follows: gift card limit, tip choices, wait quote, catering minimum.
        var outlet = (await manager.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        Assert.Equal(HttpStatusCode.BadRequest, (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/gift-cards", new { amount = 6000, paymentMethod = "Cash" }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/gift-cards", new { amount = 5000, paymentMethod = "Cash" }, Json)).StatusCode);
        Assert.Equal([30m, 50m, 100m], (await anon.GetFromJsonAsync<ShopOutlet>($"/api/shop/outlets/{outlet}", Json))!.TipChoices);
        var w1 = (await (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/waitlist", new { name = "Mina", partySize = 2 }, Json)).Content.ReadFromJsonAsync<WaitDto>(Json))!;
        var w2 = (await (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/waitlist", new { name = "Hari", partySize = 2 }, Json)).Content.ReadFromJsonAsync<WaitDto>(Json))!;
        Assert.Equal(20, w2.QuoteMinutes - w1.QuoteMinutes);
        Assert.Equal(25, (await anon.GetFromJsonAsync<ShopRules>("/api/shop/rules", Json))!.CateringMinGuests);

        // Empty puts a number back to its default.
        (await hq.PutAsJsonAsync("/api/settings", new { values = new object[] { new { key = "giftCard.maxValue", scope = "NP", value = "" } } }, Json)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Created, (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/gift-cards", new { amount = 6000, paymentMethod = "Cash" }, Json)).StatusCode);
    }
}
