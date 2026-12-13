using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Domain;
using Franchise.Api.Features;
using Franchise.Api.Payments;

namespace Franchise.Api.Tests;

public class LoyaltyRuleTests
{
    [Theory]
    [InlineData("NP", "9841234567", "9841234567")]
    [InlineData("NP", "+977 984-123-4567", "9841234567")]
    [InlineData("NP", "9741234567", "9741234567")]
    [InlineData("NP", "9641234567", null)]
    [InlineData("IN", "+91 98765 43210", "9876543210")]
    [InlineData("IN", "09876543210", "9876543210")]
    [InlineData("IN", "5876543210", null)]
    [InlineData("IN", "98765", null)]
    public void Phone_numbers_are_checked_per_country(string country, string raw, string? expected) =>
        Assert.Equal(expected, Loyalty.NormalizePhone(country, raw));

    [Fact]
    public void Offers_respect_minimum_bill_and_cap()
    {
        var pct = new Discount { Name = "10%", Kind = DiscountKind.Percent, Value = 10, MaxAmount = 50 };
        Assert.Equal(30m, Loyalty.Apply(pct, 300).Amount);
        Assert.Equal(50m, Loyalty.Apply(pct, 900).Amount);
        var off = new Discount { Name = "100 off", Kind = DiscountKind.Amount, Value = 100, MinSpend = 1000 };
        Assert.NotNull(Loyalty.Apply(off, 999).Error);
        Assert.Equal(100m, Loyalty.Apply(off, 1000).Amount);
        Assert.Equal(12, new LoyaltyRules(100, 1, 100).PointsFor(1299));
    }
}

[Collection("db")]
public class LoyaltyApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    async Task<(HttpClient Http, int Outlet, Dictionary<string, OutletMenuItemDto> Menu, List<DiscountDto> Offers)> Setup(string user)
    {
        var http = await factory.As(user);
        var outlet = (await http.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        var menu = (await http.GetFromJsonAsync<List<OutletMenuItemDto>>($"/api/outlets/{outlet}/menu", Json))!.ToDictionary(m => m.Name);
        var offers = (await http.GetFromJsonAsync<List<DiscountDto>>($"/api/outlets/{outlet}/discounts", Json))!;
        return (http, outlet, menu, offers);
    }

    static Task<HttpResponseMessage> Place(HttpClient http, int outlet, int itemId, int qty, string pay, object? extra = null)
    {
        var body = new Dictionary<string, object?> { ["type"] = "DineIn", ["paymentMethod"] = pay, ["lines"] = new[] { new { menuItemId = itemId, quantity = qty } } };
        if (extra is not null) foreach (var p in extra.GetType().GetProperties()) body[p.Name] = p.GetValue(extra);
        return http.PostAsJsonAsync($"/api/outlets/{outlet}/orders", body, Json);
    }

    static async Task<OrderDto> Ok(Task<HttpResponseMessage> call)
    {
        var res = await call;
        Assert.True(res.IsSuccessStatusCode, await res.Content.ReadAsStringAsync());
        return (await res.Content.ReadFromJsonAsync<OrderDto>(Json))!;
    }

    [Fact]
    public async Task Tills_see_todays_offers_for_their_country_and_a_percent_off_comes_off_before_vat()
    {
        var (http, outlet, menu, offers) = await Setup("thamel.cashier");
        Assert.Contains(offers, o => o.Name == "Rs 100 off over Rs 1,000");
        Assert.DoesNotContain(offers, o => o.CountryCode == "IN");
        var lunch = offers.Single(o => o.Name == "Weekday lunch 10%");
        var pizza = menu["Margherita pizza"];

        var order = await Ok(Place(http, outlet, pizza.Id, 2, "Cash", new { discountId = lunch.Id }));
        var off = Math.Round(pizza.Price * 2 * 0.1m, 2);
        Assert.Equal(off, order.Discount);
        Assert.Equal(pizza.Price * 2 - off, order.Total); // Nepal prices include VAT
        Assert.Equal(Billing.Calculate(Countries.Nepal, order.Total).Tax, order.Tax);
        var receipt = (await http.GetFromJsonAsync<ReceiptDto>($"/api/outlets/{outlet}/orders/{order.Id}/receipt", Json))!;
        Assert.Contains("Discount (Weekday lunch 10%)", receipt.Text);

        // The staff meal offer needs a manager.
        var staff = offers.Single(o => o.ManagerOnly);
        Assert.Equal(HttpStatusCode.BadRequest, (await Place(http, outlet, pizza.Id, 1, "Cash", new { discountId = staff.Id })).StatusCode);
        var manager = await factory.As("thamel.manager");
        Assert.Equal(pizza.Price / 2, (await Ok(Place(manager, outlet, pizza.Id, 1, "Cash", new { discountId = staff.Id }))).Discount);
    }

    [Fact]
    public async Task India_amount_off_needs_the_minimum_bill_and_gst_is_charged_on_the_discounted_price()
    {
        var (http, outlet, menu, offers) = await Setup("koramangala.cashier");
        var fifty = offers.Single(o => o.Name == "₹50 off over ₹500");
        var item = menu.Values.Where(m => m.Available).OrderBy(m => m.Price).First();
        Assert.Equal(HttpStatusCode.BadRequest, (await Place(http, outlet, item.Id, 1, "Cash", new { discountId = fifty.Id })).StatusCode);
        var qty = (int)Math.Ceiling(500 / item.Price);
        var order = await Ok(Place(http, outlet, item.Id, qty, "Cash", new { discountId = fifty.Id }));
        Assert.Equal(50m, order.Discount);
        Assert.Equal(item.Price * qty - 50, order.Subtotal);
        Assert.Equal(Math.Round(order.Subtotal * 0.05m, 2), order.Tax);
    }

    [Fact]
    public async Task Head_office_sets_the_loyalty_rules_per_country_on_the_settings_page()
    {
        var hq = await factory.As("hq");
        (await hq.PutAsJsonAsync("/api/settings", new { values = new object[] {
            new { key = "loyalty.earnPer", scope = "IN", value = "50" },
            new { key = "loyalty.pointValue", scope = "IN", value = "0.5" },
            new { key = "loyalty.minRedeem", scope = "IN", value = "20" } } }, Json)).EnsureSuccessStatusCode();

        var (http, outlet, menu, _) = await Setup("koramangala.cashier");
        var item = menu.Values.Where(m => m.Available).OrderBy(m => m.Price).First();
        var qty = (int)Math.Ceiling(1_200 / item.Price);
        var first = await Ok(Place(http, outlet, item.Id, qty, "Cash", new { customerPhone = "9876543210" }));
        Assert.Equal((int)Math.Floor(first.Total / 50), first.PointsEarned);
        var member = (await http.GetFromJsonAsync<CustomerDto>($"/api/outlets/{outlet}/customers/lookup?phone=9876543210", Json))!;
        Assert.Equal((50m, 0.5m, 20), (member.EarnPer, member.PointValue, member.MinRedeem));
        Assert.Equal(member.Points * 0.5m, member.PointsValue);

        Assert.Equal(HttpStatusCode.BadRequest, (await Place(http, outlet, item.Id, 1, "Cash", new { customerPhone = "9876543210", redeemPoints = 19 })).StatusCode);
        var second = await Ok(Place(http, outlet, item.Id, 1, "Cash", new { customerPhone = "9876543210", redeemPoints = 20 }));
        Assert.Equal(10m, second.Discount);

        // Nepal keeps its own (default) rules.
        var np = (await hq.GetFromJsonAsync<SettingsPage>("/api/settings", Json))!.Settings.Single(s => s.Key == "loyalty.earnPer");
        Assert.Equal("100", np.Values.Single(v => v.Scope == "NP").Value);
    }

    [Fact]
    public async Task Members_earn_points_on_paid_bills_and_spend_them_later()
    {
        var (http, outlet, menu, _) = await Setup("lakeside.cashier");
        var pizza = menu["Margherita pizza"];
        const string phone = "9801112233";
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync($"/api/outlets/{outlet}/customers/lookup?phone={phone}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Place(http, outlet, pizza.Id, 1, "Cash", new { customerPhone = "12345" })).StatusCode);

        var qty = (int)Math.Ceiling(12_000 / pizza.Price);
        var first = await Ok(Place(http, outlet, pizza.Id, qty, "Cash", new { customerPhone = "+977 980-111-2233", customerName = "Asha" }));
        Assert.Equal(new LoyaltyRules(100, 1, 100).PointsFor(first.Total), first.PointsEarned);
        var member = (await http.GetFromJsonAsync<CustomerDto>($"/api/outlets/{outlet}/customers/lookup?phone={phone}", Json))!;
        Assert.Equal("Asha", member.Name);
        Assert.Equal(first.PointsEarned, member.Points);
        Assert.Equal(1, member.Visits);
        Assert.True(member.CanRedeem);

        Assert.Equal(HttpStatusCode.BadRequest, (await Place(http, outlet, pizza.Id, 1, "Cash", new { customerPhone = phone, redeemPoints = 50 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Place(http, outlet, pizza.Id, 1, "Cash", new { redeemPoints = 100 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Place(http, outlet, pizza.Id, 1, "Cash", new { customerPhone = phone, redeemPoints = member.Points + 100 })).StatusCode);

        var second = await Ok(Place(http, outlet, pizza.Id, 1, "Cash", new { customerPhone = phone, redeemPoints = 100 }));
        Assert.Equal(100m, second.Discount);
        Assert.Equal("100 points", second.DiscountLabel);
        Assert.Equal(pizza.Price - 100, second.Total);
        var after = (await http.GetFromJsonAsync<CustomerDto>($"/api/outlets/{outlet}/customers/lookup?phone={phone}", Json))!;
        Assert.Equal(member.Points - 100 + new LoyaltyRules(100, 1, 100).PointsFor(second.Total), after.Points);
        Assert.Equal(2, after.Visits);

        var history = (await http.GetFromJsonAsync<List<LoyaltyEntryDto>>($"/api/outlets/{outlet}/customers/{after.Id}/history", Json))!;
        Assert.Contains(history, e => e.Points == -100 && e.OrderId == second.Id);
    }

    [Fact]
    public async Task Points_come_back_when_a_wallet_bill_is_cancelled_and_go_when_money_is_refunded()
    {
        var (http, outlet, menu, _) = await Setup("thamel.cashier");
        var manager = await factory.As("thamel.manager");
        var pizza = menu["Margherita pizza"];
        const string phone = "9812223344";
        var qty = (int)Math.Ceiling(20_000 / pizza.Price);
        var big = await Ok(Place(http, outlet, pizza.Id, qty, "Cash", new { customerPhone = phone }));
        CustomerDto Member() => http.GetFromJsonAsync<CustomerDto>($"/api/outlets/{outlet}/customers/lookup?phone={phone}", Json).Result!;
        var start = Member().Points;
        Assert.Equal(big.PointsEarned, start);

        factory.Khalti.Next = CheckState.Pending;
        var wallet = await Ok(Place(http, outlet, pizza.Id, 1, "Khalti", new { customerPhone = phone, redeemPoints = 100 }));
        Assert.Equal("AwaitingPayment", wallet.Status);
        Assert.Equal(start - 100, Member().Points);
        Assert.Equal(HttpStatusCode.OK, (await http.PostAsync($"/api/outlets/{outlet}/orders/{wallet.Id}/cancel", null)).StatusCode);
        Assert.Equal(start, Member().Points);

        // Half the big bill refunded: half its points go.
        var half = Math.Round(big.Total / 2, 2);
        Assert.Equal(HttpStatusCode.OK, (await manager.PostAsJsonAsync($"/api/outlets/{outlet}/orders/{big.Id}/refunds", new { amount = half, reason = "Cold food" })).StatusCode);
        Assert.Equal(start - (int)Math.Round(start * half / big.Total, MidpointRounding.AwayFromZero), Member().Points);
    }

    [Fact]
    public async Task A_full_nepal_invoice_shows_the_discount_before_vat()
    {
        var (http, outlet, menu, offers) = await Setup("thamel.cashier");
        var hq = await factory.As("hq");
        (await hq.PutAsJsonAsync($"/api/outlets/{outlet}/details", new { legalName = "Sample Foods Pvt Ltd", address = "Main Road", taxRegistration = "600000000" })).EnsureSuccessStatusCode();
        var pizza = menu["Margherita pizza"];
        var order = await Ok(Place(http, outlet, pizza.Id, 3, "Cash", new { discountId = offers.Single(o => o.Name == "Weekday lunch 10%").Id }));
        var res = await http.PostAsJsonAsync($"/api/outlets/{outlet}/orders/{order.Id}/invoice", new { full = true, buyerName = "Everest Treks", buyerAddress = "Thamel", buyerTaxId = "600000001" }, Json);
        Assert.True(res.StatusCode == HttpStatusCode.Created, await res.Content.ReadAsStringAsync());
        var inv = (await res.Content.ReadFromJsonAsync<InvoiceDto>(Json))!;
        Assert.Equal(InvoiceKind.TaxInvoice, inv.Kind);
        Assert.True(inv.Discount > 0);
        Assert.Equal(inv.Taxable, inv.Lines.Sum(l => l.Amount) - inv.Discount);
        Assert.Equal(order.Total, inv.Total);
        Assert.Contains("Less discount (Weekday lunch 10%)", inv.Text);
    }

    [Fact]
    public async Task Head_office_manages_offers_and_tills_cannot()
    {
        var hq = await factory.As("hq");
        var bad = await hq.PostAsJsonAsync("/api/discounts", new { name = "Flat 20", kind = "Amount", value = 20 }, Json);
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode); // amount off needs a country
        var res = await hq.PostAsJsonAsync("/api/discounts", new { name = "Dashain 15%", kind = "Percent", value = 15, countryCode = "NP", validFrom = "2020-01-01", validTo = "2020-01-31" }, Json);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var (http, outlet, _, offers) = await Setup("thamel.cashier");
        Assert.DoesNotContain(offers, o => o.Name == "Dashain 15%"); // expired
        Assert.Equal(HttpStatusCode.Forbidden, (await http.PostAsJsonAsync("/api/discounts", new { name = "Mine", kind = "Percent", value = 90 }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await hq.GetAsync("/api/customers?country=NP")).StatusCode);
    }
}
