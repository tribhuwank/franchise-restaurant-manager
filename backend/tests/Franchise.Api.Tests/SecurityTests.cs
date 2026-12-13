using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Franchise.Api.Tests;

[Collection("db")]
public class SecurityTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task Ten_wrong_passwords_lock_a_staff_account_until_a_reset_code()
    {
        var anon = factory.CreateClient();
        Task<HttpResponseMessage> Login(string pw) => anon.PostAsJsonAsync("/api/auth/login", new { username = "lakeside.rider", password = pw }, Json);
        for (var i = 0; i < 9; i++) Assert.Equal(HttpStatusCode.Unauthorized, (await Login("wrong-" + i)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Login("ChangeMe123!")).StatusCode); // a success clears the count
        for (var i = 0; i < 10; i++) Assert.Equal(HttpStatusCode.Unauthorized, (await Login("wrong-" + i)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Login("ChangeMe123!")).StatusCode);

        // The manager gives a reset code; using it unlocks the account.
        var manager = await factory.As("lakeside.manager");
        var users = (await manager.GetFromJsonAsync<List<JsonElement>>("/api/users", Json))!;
        var rider = users.Single(u => u.GetProperty("username").GetString() == "lakeside.rider").GetProperty("id").GetInt32();
        var code = (await (await manager.PostAsync($"/api/users/{rider}/reset-code", null)).Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("code").GetString();
        (await anon.PostAsJsonAsync("/api/auth/reset", new { username = "lakeside.rider", code, newPassword = "Rider on the road 7" }, Json)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.OK, (await Login("Rider on the road 7")).StatusCode);

        // Unknown names get the same answer.
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsJsonAsync("/api/auth/login", new { username = "nobody.here", password = "x" }, Json)).StatusCode);
    }

    [Fact]
    public async Task Customer_accounts_lock_after_ten_wrong_passwords()
    {
        var anon = factory.CreateClient();
        (await anon.PostAsJsonAsync("/api/shop/account/register", new { countryCode = "NP", phone = "9841299900", name = "Hari", password = "dal-bhat-power" }, Json)).EnsureSuccessStatusCode();
        for (var i = 0; i < 10; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsJsonAsync("/api/shop/account/login", new { countryCode = "NP", phone = "9841299900", password = "nope-" + i }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await anon.PostAsJsonAsync("/api/shop/account/login", new { countryCode = "NP", phone = "9841299900", password = "dal-bhat-power" }, Json)).StatusCode);
    }

    [Fact]
    public async Task Api_answers_carry_safety_headers()
    {
        var res = await factory.CreateClient().GetAsync("/api/shop/outlets");
        Assert.Equal("nosniff", res.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", res.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("no-referrer", res.Headers.GetValues("Referrer-Policy").Single());
    }
}
