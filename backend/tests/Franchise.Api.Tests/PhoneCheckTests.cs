using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Franchise.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Franchise.Api.Tests;

/// <summary>The code texted at sign-up, and what an account can't do until its number is checked. Each test uses its own outlet or number.</summary>
[Collection("db")]
public class PhoneCheckTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    const string Password = "momo-lover-1";
    readonly HttpClient anon = factory.CreateClient();

    // Every test starts without an SMS phone and with no codes sent, whatever ran before it.
    public async Task InitializeAsync()
    {
        factory.Alerts.SmsFails = false;
        await Db(async db =>
        {
            await db.PhoneCodes.ExecuteDeleteAsync();
            await db.Outlets.ExecuteUpdateAsync(s => s.SetProperty(o => o.SmsAlerts, false).SetProperty(o => o.SmsGatewayUrl, (string?)null));
        });
    }
    public Task DisposeAsync() => Task.CompletedTask;

    async Task Db(Func<AppDb, Task> work)
    {
        using var scope = factory.Services.CreateScope();
        await work(scope.ServiceProvider.GetRequiredService<AppDb>());
    }
    Task SmsOn(string country = "NP") => Db(db => db.Outlets.Where(o => o.CountryCode == country)
        .ExecuteUpdateAsync(s => s.SetProperty(o => o.SmsAlerts, true).SetProperty(o => o.SmsGatewayUrl, "http://192.168.1.20:8080")));
    /// <summary>As if the codes already sent went out this much earlier.</summary>
    Task Age(string phone, TimeSpan by) => Db(db => db.PhoneCodes.Where(c => c.Phone == phone)
        .ExecuteUpdateAsync(s => s.SetProperty(c => c.SentAt, c => c.SentAt - by).SetProperty(c => c.ExpiresAt, c => c.ExpiresAt - by)));

    Task<HttpResponseMessage> Ask(string phone, HttpClient? http = null) => (http ?? anon).PostAsJsonAsync("/api/shop/account/code", new { countryCode = "NP", phone }, Json);
    async Task<bool> Needed(string phone) => (await (await Ask(phone)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<PhoneCodeDto>(Json))!.Needed;
    Task<HttpResponseMessage> Register(string phone, string? code, string password = Password) =>
        anon.PostAsJsonAsync("/api/shop/account/register", new { countryCode = "NP", phone, name = "Asha Rai", password, code }, Json);
    static async Task<CustomerSessionDto> Session(HttpResponseMessage res) => (await res.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<CustomerSessionDto>(Json))!;
    HttpClient As(CustomerSessionDto s)
    {
        var http = factory.CreateClient();
        http.DefaultRequestHeaders.Add(Customers.Header, s.Token);
        return http;
    }
    string LastCode(string phone) => Regex.Match(factory.Alerts.To("+977" + phone).Last().Text, @"\b\d{6}\b").Value;
    static string Wrong(string code) => code == "000000" ? "000001" : "000000";

    /// <summary>A member with money in the wallet; returns the outlet and a body for an online order paid from it.</summary>
    async Task<(int Outlet, object Order)> Wallet(string phone)
    {
        var cashier = await factory.As("thamel.cashier");
        var outlet = (await cashier.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        var item = (await cashier.GetFromJsonAsync<List<OutletMenuItemDto>>($"/api/outlets/{outlet}/menu", Json))!.First(m => m.Name == "Margherita pizza");
        (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/orders", new { type = "DineIn", paymentMethod = "Cash", customerPhone = phone, customerName = "Asha", lines = new[] { new { menuItemId = item.Id, quantity = 1 } } }, Json)).EnsureSuccessStatusCode();
        var id = (await cashier.GetFromJsonAsync<CustomerDto>($"/api/outlets/{outlet}/customers/lookup?phone={phone}", Json))!.Id;
        (await cashier.PostAsJsonAsync($"/api/outlets/{outlet}/wallet/{id}/top-up", new { amount = 5000, paymentMethod = "Cash" }, Json)).EnsureSuccessStatusCode();
        return (outlet, new { type = "Pickup", name = "Asha", phone, paymentMethod = "Wallet", lines = new[] { new { menuItemId = item.Id, quantity = 1 } } });
    }

    [Fact]
    public async Task Signing_up_needs_the_code_texted_to_the_number()
    {
        await SmsOn();
        Assert.Equal(HttpStatusCode.BadRequest, (await Register("9841500001", null)).StatusCode);
        Assert.True(await Needed("98415 00001"));
        var code = LastCode("9841500001");
        Assert.Equal(6, code.Length);
        Assert.Equal(HttpStatusCode.BadRequest, (await Register("9841500001", Wrong(code))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Register("9841500002", code)).StatusCode); // someone else's number
        Assert.True((await Session(await Register("9841500001", code))).Account.PhoneVerified);
    }

    [Fact]
    public async Task A_weak_password_does_not_use_up_the_code()
    {
        await SmsOn();
        await Ask("9841500003");
        var code = LastCode("9841500003");
        Assert.Equal(HttpStatusCode.BadRequest, (await Register("9841500003", code, "short")).StatusCode);
        (await Register("9841500003", code)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Five_wrong_guesses_end_a_code()
    {
        await SmsOn();
        await Ask("9841500004");
        var code = LastCode("9841500004");
        // At the same moment, so a race can't buy more guesses either.
        await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => Register("9841500004", Wrong(code))));
        await Db(async db => Assert.Equal(5, (await db.PhoneCodes.SingleAsync(c => c.Phone == "9841500004")).Tries));
        Assert.Equal(HttpStatusCode.BadRequest, (await Register("9841500004", code)).StatusCode);
    }

    [Fact]
    public async Task A_code_runs_out_and_a_new_one_replaces_it()
    {
        await SmsOn();
        await Ask("9841500005");
        var first = LastCode("9841500005");
        await Age("9841500005", TimeSpan.FromMinutes(11));
        Assert.Equal(HttpStatusCode.BadRequest, (await Register("9841500005", first)).StatusCode);
        await Ask("9841500005");
        await Age("9841500005", TimeSpan.FromMinutes(2));
        var second = LastCode("9841500005");
        await Ask("9841500005");
        var third = LastCode("9841500005");
        if (second != third) Assert.Equal(HttpStatusCode.BadRequest, (await Register("9841500005", second)).StatusCode);
        (await Register("9841500005", third)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task One_number_gets_one_text_a_minute_and_five_a_day()
    {
        await SmsOn();
        // Even when asked for at the same moment.
        var many = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Ask("9841500006")));
        // The page that asks again (a reload, a second tap) is told a code is on its way and how long to wait for another.
        foreach (var r in many)
        {
            var d = (await r.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<PhoneCodeDto>(Json))!;
            Assert.True(d.Needed);
            Assert.InRange(d.ResendSeconds, 50, 60);
        }
        Assert.Single(factory.Alerts.To("+9779841500006"));
        for (var i = 0; i < 4; i++)
        {
            await Age("9841500006", TimeSpan.FromMinutes(2));
            Assert.True(await Needed("9841500006"));
        }
        await Age("9841500006", TimeSpan.FromMinutes(2));
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Ask("9841500006")).StatusCode);
        Assert.Equal(5, factory.Alerts.To("+9779841500006").Count);
        await Age("9841500006", TimeSpan.FromDays(1));
        Assert.True(await Needed("9841500006"));
    }

    [Fact]
    public async Task Once_the_day_s_texts_are_used_up_sign_up_goes_on_without_one()
    {
        await SmsOn();
        await Db(async db =>
        {
            for (var i = 0; i < PhoneCheck.TextsPerDay; i++)
                db.PhoneCodes.Add(new() { CountryCode = "NP", Phone = $"98{i:D8}", CodeHash = "x", SentAt = DateTimeOffset.UtcNow.AddHours(-1), ExpiresAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
        });
        Assert.False(await Needed("9841500007"));
        Assert.Empty(factory.Alerts.To("+9779841500007"));
        Assert.False((await Session(await Register("9841500007", null))).Account.PhoneVerified);
    }

    [Fact]
    public async Task Without_a_working_sms_phone_people_still_sign_up_but_unchecked()
    {
        Assert.False(await Needed("9841500008"));
        Assert.False((await Session(await Register("9841500008", null))).Account.PhoneVerified);

        await SmsOn();
        factory.Alerts.SmsFails = true;
        Assert.False(await Needed("9841500009"));
        Assert.False((await Session(await Register("9841500009", null))).Account.PhoneVerified);
        // One number's failure doesn't open sign-up for the others.
        Assert.Equal(HttpStatusCode.BadRequest, (await Register("9841500010", null)).StatusCode);
    }

    [Fact]
    public async Task A_stranger_who_signs_up_with_a_member_s_number_never_reaches_the_wallet()
    {
        var (outlet, order) = await Wallet("9841500011");
        var stranger = As(await Session(await Register("9841500011", null))); // no SMS phone: let in, unchecked
        var seen = await stranger.GetAsync("/api/shop/account/wallet");
        Assert.Equal(HttpStatusCode.Forbidden, seen.StatusCode);
        Assert.DoesNotContain("5000", await seen.Content.ReadAsStringAsync());
        var refused = await stranger.PostAsJsonAsync($"/api/shop/outlets/{outlet}/orders", order, Json);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("Confirm your mobile number", await refused.Content.ReadAsStringAsync());
        var gift = await stranger.PostAsJsonAsync("/api/shop/gift-cards/buy", new { outletId = outlet, amount = 1000, paymentMethod = "Wallet", buyerName = "Asha", buyerPhone = "9841500011" }, Json);
        Assert.Contains("Confirm your mobile number", await gift.Content.ReadAsStringAsync());
        // Deleting the account doesn't say whether there's money on the number.
        (await stranger.PostAsJsonAsync("/api/shop/account/delete", new { password = Password }, Json)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task An_account_from_before_confirms_its_number_and_gets_its_wallet_back()
    {
        var (outlet, order) = await Wallet("9841500012");
        var me = As(await Session(await Register("9841500012", null)));
        await SmsOn();
        Assert.False((await me.GetFromJsonAsync<AccountDto>("/api/shop/account", Json))!.PhoneVerified);
        (await Ask("9841500012", me)).EnsureSuccessStatusCode();
        var code = LastCode("9841500012");
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsJsonAsync("/api/shop/account/verify", new { code }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await me.PostAsJsonAsync("/api/shop/account/verify", new { code = Wrong(code) }, Json)).StatusCode);
        var a = (await (await me.PostAsJsonAsync("/api/shop/account/verify", new { code }, Json)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<AccountDto>(Json))!;
        Assert.True(a.PhoneVerified);
        Assert.Equal(5000, (await me.GetFromJsonAsync<WalletDto>("/api/shop/account/wallet", Json))!.Balance);
        Assert.Equal(HttpStatusCode.Created, (await me.PostAsJsonAsync($"/api/shop/outlets/{outlet}/orders", order, Json)).StatusCode);
    }

    [Fact]
    public async Task The_number_s_owner_takes_it_back_from_an_unchecked_account_and_starts_clean()
    {
        var stranger = As(await Session(await Register("9841500013", null, "strangers-pass")));
        (await stranger.PostAsJsonAsync("/api/shop/account/addresses", new { label = "Home", address = "Stranger's house, Baneshwor" }, Json)).EnsureSuccessStatusCode();
        // Without a text nobody can prove anything, so the account stays.
        Assert.Equal(HttpStatusCode.Conflict, (await Register("9841500013", null)).StatusCode);
        await SmsOn();
        await Ask("9841500013");
        var owner = await Session(await Register("9841500013", LastCode("9841500013")));
        Assert.True(owner.Account.PhoneVerified);
        Assert.Empty(owner.Account.Addresses);
        Assert.Equal(HttpStatusCode.Unauthorized, (await stranger.GetAsync("/api/shop/account")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsJsonAsync("/api/shop/account/login", new { countryCode = "NP", phone = "9841500013", password = "strangers-pass" }, Json)).StatusCode);

        // A checked account can't be taken over, and nobody can have it texted.
        await Age("9841500013", TimeSpan.FromMinutes(2));
        var texts = factory.Alerts.To("+9779841500013").Count;
        Assert.Equal(HttpStatusCode.Conflict, (await Ask("9841500013")).StatusCode);
        Assert.Equal(texts, factory.Alerts.To("+9779841500013").Count);
        Assert.Equal(HttpStatusCode.Conflict, (await Register("9841500013", "123456")).StatusCode);
    }

    [Fact]
    public async Task Staff_never_see_the_code_and_erasing_a_customer_forgets_it()
    {
        await SmsOn();
        await Ask("9841500014");
        var code = LastCode("9841500014");
        await Db(async db =>
        {
            Assert.DoesNotContain(code, (await db.AlertLogs.SingleAsync(a => a.To == "+9779841500014")).Text);
            Assert.NotEqual(code, (await db.PhoneCodes.SingleAsync(c => c.Phone == "9841500014")).CodeHash);
        });
        (await (await factory.As("hq")).PostAsJsonAsync("/api/privacy/customers/erase", new { country = "NP", phone = "9841500014" })).EnsureSuccessStatusCode();
        await Db(async db => Assert.False(await db.PhoneCodes.AnyAsync(c => c.Phone == "9841500014")));
    }

    [Fact]
    public async Task Signing_up_twice_at_the_same_moment_makes_one_account()
    {
        for (var i = 0; i < 8; i++)
        {
            var phone = $"984150010{i}";
            var both = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Register(phone, null)));
            Assert.Equal([200, 409, 409, 409], both.Select(r => (int)r.StatusCode).Order());
        }
    }

    [Fact]
    public async Task A_guest_orders_without_an_account_or_a_code()
    {
        await SmsOn();
        var (outlet, _) = await Wallet("9841500015");
        var shop = (await anon.GetFromJsonAsync<ShopOutlet>($"/api/shop/outlets/{outlet}", Json))!;
        Assert.Equal(HttpStatusCode.Created, (await anon.PostAsJsonAsync($"/api/shop/outlets/{outlet}/orders",
            new { type = "Pickup", name = "Guest", phone = "9841500016", paymentMethod = "Cash", lines = new[] { new { menuItemId = shop.Menu[0].Id, quantity = 1 } } }, Json)).StatusCode);
    }
}
