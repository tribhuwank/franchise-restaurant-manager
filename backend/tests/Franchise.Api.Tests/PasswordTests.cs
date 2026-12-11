using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Franchise.Api.Tests;

public class PasswordRuleTests
{
    [Theory]
    [InlineData("short1", "anita", false)]
    [InlineData("password123", "anita", false)]
    [InlineData("anita-2026!", "anita", false)]
    [InlineData("Momo and chiya 9", "anita", true)]
    public void New_passwords_must_be_long_and_not_obvious(string password, string username, bool ok) =>
        Assert.Equal(ok, Passwords.Problem(password, username) is null);

    [Fact]
    public void Reset_codes_are_eight_digits()
    {
        var codes = Enumerable.Range(0, 50).Select(_ => Passwords.NewResetCode()).ToList();
        Assert.All(codes, c => Assert.Matches("^[0-9]{8}$", c));
        Assert.True(codes.Distinct().Count() > 45);
    }
}

[Collection("db")]
public class PasswordTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    const string NewPassword = "Momo and chiya 9";

    async Task<LoginResponse> Login(string username, string password)
    {
        var res = await factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { username, password });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<LoginResponse>())!;
    }

    HttpClient With(string token)
    {
        var http = factory.CreateClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return http;
    }

    [Fact]
    public async Task Changing_your_password_signs_out_other_devices()
    {
        var first = await Login("thamel.cook", Seed.DemoPassword);
        var second = await Login("thamel.cook", Seed.DemoPassword);
        var http = With(first.Token);

        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsJsonAsync("/api/auth/password", new { currentPassword = "nope", newPassword = NewPassword })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsJsonAsync("/api/auth/password", new { currentPassword = Seed.DemoPassword, newPassword = "12345678" })).StatusCode);

        var res = await http.PostAsJsonAsync("/api/auth/password", new { currentPassword = Seed.DemoPassword, newPassword = NewPassword });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var fresh = (await res.Content.ReadFromJsonAsync<LoginResponse>())!;

        Assert.Equal(HttpStatusCode.Unauthorized, (await With(second.Token).GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await With(fresh.Token).GetAsync("/api/auth/me")).StatusCode);
        await Login("thamel.cook", NewPassword);
    }

    [Fact]
    public async Task A_password_set_by_a_manager_must_be_changed_before_anything_else()
    {
        var manager = await factory.As("lakeside.manager");
        var users = (await manager.GetFromJsonAsync<List<UserDto>>("/api/users"))!;
        var cashier = users.Single(u => u.Username == "lakeside.cashier");
        Assert.Equal(HttpStatusCode.NoContent, (await manager.PutAsJsonAsync($"/api/users/{cashier.Id}/password", new { password = "Temporary pass 1" })).StatusCode);

        var login = await Login("lakeside.cashier", "Temporary pass 1");
        Assert.True(login.User.MustChangePassword);
        var http = With(login.Token);
        var blocked = await http.GetAsync("/api/outlets");
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        Assert.Contains("Change your password first", await blocked.Content.ReadAsStringAsync());

        var changed = (await (await http.PostAsJsonAsync("/api/auth/password", new { currentPassword = "Temporary pass 1", newPassword = NewPassword }))
            .Content.ReadFromJsonAsync<LoginResponse>())!;
        Assert.False(changed.User.MustChangePassword);
        Assert.Equal(HttpStatusCode.OK, (await With(changed.Token).GetAsync("/api/outlets")).StatusCode);
    }

    [Fact]
    public async Task Forgotten_password_is_reset_with_a_one_time_code_from_the_manager()
    {
        var manager = await factory.As("koramangala.manager");
        var users = (await manager.GetFromJsonAsync<List<UserDto>>("/api/users"))!;
        var cook = users.Single(u => u.Username == "koramangala.cook");
        var self = users.Single(u => u.Username == "koramangala.manager");

        var cashier = await factory.As("koramangala.cashier");
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.PostAsync($"/api/users/{cook.Id}/reset-code", null)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsync($"/api/users/{self.Id}/reset-code", null)).StatusCode);

        var code = (await (await manager.PostAsync($"/api/users/{cook.Id}/reset-code", null)).Content.ReadFromJsonAsync<ResetCodeDto>())!;
        var anon = factory.CreateClient();
        var wrongCode = code.Code == "00000000" ? "11111111" : "00000000";
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync("/api/auth/reset", new { username = "koramangala.cook", code = wrongCode, newPassword = NewPassword })).StatusCode);

        var ok = await anon.PostAsJsonAsync("/api/auth/reset", new { username = "koramangala.cook", code = $"{code.Code[..4]} {code.Code[4..]}", newPassword = NewPassword });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.False((await ok.Content.ReadFromJsonAsync<LoginResponse>())!.User.MustChangePassword);
        await Login("koramangala.cook", NewPassword);

        // Used once only.
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync("/api/auth/reset", new { username = "koramangala.cook", code = code.Code, newPassword = "Another good one 2" })).StatusCode);
    }

    [Fact]
    public async Task Reset_code_stops_working_after_five_wrong_tries()
    {
        var hq = await factory.As("hq");
        var users = (await hq.GetFromJsonAsync<List<UserDto>>("/api/users"))!;
        var target = users.Single(u => u.Username == "connaughtplace.cashier");
        var code = (await (await hq.PostAsync($"/api/users/{target.Id}/reset-code", null)).Content.ReadFromJsonAsync<ResetCodeDto>())!;
        var anon = factory.CreateClient();
        var wrong = code.Code == "00000000" ? "11111111" : "00000000";
        for (var i = 0; i < Passwords.ResetCodeTries; i++)
            await anon.PostAsJsonAsync("/api/auth/reset", new { username = "connaughtplace.cashier", code = wrong, newPassword = NewPassword });
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync("/api/auth/reset", new { username = "connaughtplace.cashier", code = code.Code, newPassword = NewPassword })).StatusCode);
    }
}

[Collection("db")]
public class OwnerSetupTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task First_owner_is_created_once_from_the_command_line()
    {
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDb>();
            await db.Users.Where(u => u.Role == Roles.Owner).ExecuteDeleteAsync();
        }
        var output = new StringWriter();

        Assert.Equal(2, await OwnerSetup.RunAsync(factory.Services, ["ab"], TextReader.Null, output));
        Assert.Equal(1, await OwnerSetup.RunAsync(factory.Services, ["anita", "Anita Shrestha"], TextReader.Null, output, passwordFromEnv: "password123"));
        // Typed in twice, but the two don't match.
        Assert.Equal(1, await OwnerSetup.RunAsync(factory.Services, ["anita", "Anita Shrestha"], new StringReader("Himalaya sunrise 7\nHimalaya sunrise 8\n"), output));

        Assert.Equal(0, await OwnerSetup.RunAsync(factory.Services, ["Anita", "Anita Shrestha"], new StringReader("Himalaya sunrise 7\nHimalaya sunrise 7\n"), output));
        var res = await factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { username = "anita", password = "Himalaya sunrise 7" });
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal(Roles.Owner, (await res.Content.ReadFromJsonAsync<LoginResponse>())!.User.Role);

        Assert.Equal(1, await OwnerSetup.RunAsync(factory.Services, ["second", "Second Owner"], TextReader.Null, output, passwordFromEnv: "Another strong one 1"));
        Assert.Contains("already exists", output.ToString());
    }
}
