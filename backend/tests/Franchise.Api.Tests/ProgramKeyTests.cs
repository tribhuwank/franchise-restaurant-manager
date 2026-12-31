using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Franchise.Api.Tests;

/// <summary>Other software using the modules with a key instead of a person signing in.</summary>
[Collection("db")]
public class ProgramKeyTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    HttpClient With(string key)
    {
        var http = factory.CreateClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key);
        return http;
    }

    async Task<(int Thamel, int Delhi)> OutletIds()
    {
        var all = (await (await factory.As("owner")).GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!;
        return (all.First(o => o.Name == "Thamel").Id, all.First(o => o.Name == "Connaught Place").Id);
    }

    async Task<ProgramKeyMade> Make(string name, string role, int? outletId)
    {
        var res = await (await factory.As("owner")).PostAsJsonAsync("/api/program-keys", new NewProgramKey(name, role, outletId));
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<ProgramKeyMade>(Json))!;
    }

    [Fact]
    public async Task A_program_sells_at_its_own_outlet_and_a_repeat_makes_no_second_order()
    {
        var (thamel, delhi) = await OutletIds();
        var made = await Make("Online shop", "Cashier", thamel);
        var shop = With(made.Key);
        var dish = (await shop.GetFromJsonAsync<List<OutletMenuItemDto>>($"/api/outlets/{thamel}/menu", Json))!.First(m => m.Available);
        var order = new { type = "Takeaway", paymentMethod = "Cash", clientOrderId = Guid.NewGuid(), lines = new[] { new { menuItemId = dish.Id, quantity = 2 } } };
        var first = await (await shop.PostAsJsonAsync($"/api/outlets/{thamel}/orders", order)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<OrderDto>(Json);
        var again = await (await shop.PostAsJsonAsync($"/api/outlets/{thamel}/orders", order)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<OrderDto>(Json);
        Assert.Equal(first!.Id, again!.Id);
        Assert.Equal(HttpStatusCode.Forbidden, (await shop.GetAsync($"/api/outlets/{delhi}/menu")).StatusCode);
        // A cashier's key can't do a manager's work.
        Assert.Equal(HttpStatusCode.Forbidden, (await shop.PutAsJsonAsync($"/api/outlets/{thamel}/billing-link", new { on = false })).StatusCode);

        // The owner sees in the audit log which program did it.
        var log = (await (await factory.As("owner")).GetFromJsonAsync<AuditPage>("/api/audit?action=Order placed", Json))!;
        Assert.Contains(log.Entries, e => e.User == "Online shop" && e.OutletId == thamel);
        var listed = (await (await factory.As("owner")).GetFromJsonAsync<List<ProgramKeyDto>>("/api/program-keys", Json))!.Single(k => k.Id == made.Program.Id);
        Assert.NotNull(listed.LastUsedAt);
        Assert.Equal(made.Key[^4..], listed.Hint);
    }

    [Fact]
    public async Task A_key_stops_working_when_taken_back_and_a_made_up_one_never_works()
    {
        var made = await Make("Old till", "Manager", (await OutletIds()).Thamel);
        Assert.Equal(HttpStatusCode.OK, (await With(made.Key).GetAsync("/api/outlets")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await (await factory.As("owner")).DeleteAsync($"/api/program-keys/{made.Program.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await With(made.Key).GetAsync("/api/outlets")).StatusCode);
        foreach (var wrong in new[] { "ngk_", "ngk_" + new string('0', 64), made.Key + "0", "ngk_\"'" })
            Assert.Equal(HttpStatusCode.Unauthorized, (await With(wrong).GetAsync("/api/outlets")).StatusCode);
    }

    [Fact]
    public async Task A_key_never_reaches_accounts_other_keys_or_the_whole_database()
    {
        var office = With((await Make("Group reports", "HeadOffice", null)).Key);
        Assert.Equal(HttpStatusCode.OK, (await office.GetAsync("/api/reports/today")).StatusCode);
        foreach (var path in new[] { "/api/users", "/api/program-keys", "/api/auth/me", "/API/USERS/" })
            Assert.Equal(HttpStatusCode.Forbidden, (await office.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await office.PostAsJsonAsync("/api/program-keys", new NewProgramKey("Another", "HeadOffice", null))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await office.PostAsJsonAsync("/api/users", new { username = "sneaky", displayName = "S", password = "long-enough-9", role = "HeadOffice" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await office.PostAsJsonAsync("/api/export", new { password = "x" })).StatusCode);
    }

    [Fact]
    public async Task Only_head_office_gives_out_keys_and_only_the_owner_one_for_every_outlet()
    {
        var (thamel, _) = await OutletIds();
        Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.As("thamel.manager")).PostAsJsonAsync("/api/program-keys", new NewProgramKey("Mine", "Cashier", thamel))).StatusCode);
        var owner = await factory.As("owner");
        foreach (var bad in new[] { new NewProgramKey("", "Cashier", thamel), new("Till", "Owner", null), new("Till", "Rider", thamel), new("Till", "Cashier", null), new("Till", "HeadOffice", thamel), new("Till", "Cashier", 999_999) })
            Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync("/api/program-keys", bad)).StatusCode);
    }

    [Fact]
    public async Task A_program_is_not_a_person_and_its_key_is_not_kept()
    {
        var made = await Make("Hotel system", "Cashier", (await OutletIds()).Thamel);
        using var scope = factory.Services.CreateScope();
        var row = await scope.ServiceProvider.GetRequiredService<AppDb>().Users.AsNoTracking().SingleAsync(u => u.Id == made.Program.Id);
        Assert.DoesNotContain(made.Key, JsonSerializer.Serialize(row));

        var owner = await factory.As("owner");
        Assert.DoesNotContain((await owner.GetFromJsonAsync<List<UserDto>>("/api/users", Json))!, u => u.Id == row.Id);
        // Nobody can give it a password and sign in as it.
        Assert.Equal(HttpStatusCode.NotFound, (await owner.PutAsJsonAsync($"/api/users/{row.Id}/password", new { password = "a-Long-one-42" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.PostAsync($"/api/users/{row.Id}/reset-code", null)).StatusCode);
        foreach (var password in new[] { "", made.Key })
            Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { username = row.Username, password })).StatusCode);
    }

    [Fact]
    public async Task The_list_of_everything_a_program_can_call_needs_a_key()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync("/api/openapi.json")).StatusCode);
        var doc = await With((await Make("Developer", "Cashier", (await OutletIds()).Thamel)).Key).GetFromJsonAsync<JsonElement>("/api/openapi.json");
        Assert.True(doc.GetProperty("paths").TryGetProperty("/api/outlets/{outletId}/orders", out _));
    }
}
