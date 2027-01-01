using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Franchise.Api.Hosting;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Franchise.Api.Tests;

/// <summary>Several restaurants on one server: each has its own database, and nothing crosses over.</summary>
[Collection("db")]
public class RestaurantTests(ApiFactory api) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    const string Password = "Steamed dumplings 9";
    WebApplicationFactory<Program> many = null!;
    readonly StringWriter output = new();

    public async Task InitializeAsync()
    {
        many = api.WithWebHostBuilder(b =>
        {
            b.UseSetting("Restaurants:Enabled", "true");
            b.UseSetting("Restaurants:Payments:momo:Khalti:SecretKey", "momo-khalti");
        });
        if ((await Restaurants.AllSafe(many)).Any(r => r.Slug == "momo")) return;
        // Left over from an earlier run.
        var b = new NpgsqlConnectionStringBuilder(ApiFactory.ConnectionString);
        var db = b.Database;
        b.Database = "postgres";
        await using var con = new NpgsqlConnection(b.ConnectionString);
        await con.OpenAsync();
        foreach (var s in new[] { "momo", "dosa" })
            await new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{db}_{s}\" WITH (FORCE)", con).ExecuteNonQueryAsync();
        Assert.Equal(0, await Run("create-restaurant", "momo", "--name", "Momo House", "--site", "https://momo.test", "--country", "NP", "--outlet", "Patan", "--city", "Lalitpur", "--owner", "owner", "--owner-name", "Sita Rai"));
        Assert.Equal(0, await Run("create-restaurant", "dosa", "--name", "Dosa Point", "--site", "https://dosa.test", "--country", "IN", "--outlet", "Indiranagar", "--city", "Bengaluru", "--owner", "ravi", "--owner-name", "Ravi K"));
    }

    public Task DisposeAsync() => Task.CompletedTask;

    static class Restaurants
    {
        public static async Task<IReadOnlyList<Restaurant>> AllSafe(WebApplicationFactory<Program> f)
        {
            var list = f.Services.GetRequiredService<Franchise.Api.Hosting.Restaurants>();
            await list.EnsureTableAsync();
            return await list.AllAsync(fresh: true);
        }
    }

    Task<int> Run(params string[] args) => RestaurantSetup.RunAsync(many.Services, args, TextReader.Null, output, Password);

    HttpClient At(string site) => many.CreateClient(new() { BaseAddress = new Uri(site), AllowAutoRedirect = false });

    async Task<HttpClient> SignIn(string site, string user, string password)
    {
        var http = At(site);
        var res = await http.PostAsJsonAsync("/api/auth/login", new { username = user, password });
        Assert.True(res.IsSuccessStatusCode, $"{site}: {res.StatusCode}");
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await res.Content.ReadFromJsonAsync<LoginResponse>())!.Token);
        return http;
    }

    async Task<T> In<T>(string slug, Func<AppDb, IServiceProvider, Task<T>> work)
    {
        using var _ = CurrentRestaurant.Use((await Restaurants.AllSafe(many)).Single(r => r.Slug == slug));
        using var scope = many.Services.CreateScope();
        return await work(scope.ServiceProvider.GetRequiredService<AppDb>(), scope.ServiceProvider);
    }

    static async Task<string[]> Outlets(HttpClient http) => [.. (await http.GetFromJsonAsync<JsonElement>("/api/outlets")).EnumerateArray().Select(o => o.GetProperty("name").GetString()!)];

    [Fact]
    public async Task Each_address_shows_only_its_own_restaurant()
    {
        Assert.Equal(["Patan"], await Outlets(await SignIn("https://momo.test", "owner", Password)));
        Assert.Equal(["Indiranagar"], await Outlets(await SignIn("https://dosa.test", "ravi", Password)));
        Assert.Contains("Thamel", await Outlets(await SignIn("https://shop.test", "owner", Seed.DemoPassword)));
        // The same user name with the other restaurant's password doesn't work.
        Assert.Equal(HttpStatusCode.Unauthorized, (await At("https://momo.test").PostAsJsonAsync("/api/auth/login", new { username = "owner", password = Seed.DemoPassword })).StatusCode);
        Assert.Equal("Momo House", (await At("https://momo.test").GetFromJsonAsync<JsonElement>("/api/theme")).GetProperty("name").GetString());
        Assert.Equal("Nepali Grains", (await At("https://shop.test").GetFromJsonAsync<JsonElement>("/api/theme")).GetProperty("name").GetString());
    }

    [Fact]
    public async Task A_sign_in_works_only_at_the_restaurant_that_gave_it()
    {
        var momo = (await SignIn("https://momo.test", "owner", Password)).DefaultRequestHeaders.Authorization;
        var main = (await SignIn("https://shop.test", "owner", Seed.DemoPassword)).DefaultRequestHeaders.Authorization;
        // Make both owners' accounts identical, so only the restaurant in the token tells them apart.
        var stamp = await In("main", (db, _) => db.Users.Where(u => u.Username == "owner").Select(u => u.SecurityStamp).SingleAsync());
        var before = await In("momo", (db, _) => db.Users.Where(u => u.Username == "owner").Select(u => u.SecurityStamp).SingleAsync());
        await In("momo", (db, _) => db.Users.Where(u => u.Username == "owner").ExecuteUpdateAsync(s => s.SetProperty(u => u.SecurityStamp, stamp)));
        try
        {
            async Task<HttpStatusCode> Try(string site, AuthenticationHeaderValue? auth, string? code = null)
            {
                var http = At(site);
                http.DefaultRequestHeaders.Authorization = auth;
                if (code is not null) http.DefaultRequestHeaders.Add(RestaurantMiddleware.Header, code);
                return (await http.GetAsync("/api/outlets")).StatusCode;
            }
            Assert.Equal(HttpStatusCode.OK, await Try("https://shop.test", main));
            Assert.Equal(HttpStatusCode.Unauthorized, await Try("https://momo.test", main));
            Assert.Equal(HttpStatusCode.Unauthorized, await Try("https://shop.test", main, "momo"));
            Assert.Equal(HttpStatusCode.Unauthorized, await Try("https://shop.test", momo));
            Assert.Equal(HttpStatusCode.Unauthorized, await Try("https://dosa.test", momo));
        }
        finally { await In("momo", (db, _) => db.Users.Where(u => u.Username == "owner").ExecuteUpdateAsync(s => s.SetProperty(u => u.SecurityStamp, before))); }
    }

    /// <summary>
    /// Three restaurants whose records have the same numbers, asked for everything the API can show and sent random changes, all mixed together and several at once.
    /// </summary>
    [Fact]
    public async Task Thousands_of_random_requests_never_cross_between_restaurants()
    {
        var places = new List<(string Slug, string Word, string Country, int Outlet, HttpClient Http)>();
        foreach (var (slug, site, user, password) in new[] { ("main", "https://shop.test", "owner", Seed.DemoPassword), ("momo", "https://momo.test", "owner", Password), ("dosa", "https://dosa.test", "ravi", Password) })
        {
            var http = await SignIn(site, user, password);
            var (word, country, outlet) = await In(slug, async (db, _) =>
            {
                var o = await db.Outlets.OrderBy(o => o.Id).FirstAsync();
                var w = $"zq{slug}";
                await Isolation.MarkOutletAsync(db, o.Id, w);
                await Isolation.MarkHeadOfficeAsync(db, o.CountryCode, o.Id, w);
                await Accounting.PostAsync(db, TimeProvider.System);
                return (w, o.CountryCode, o.Id);
            });
            places.Add((slug, word, country, outlet, http));
        }

        var random = new Random(Isolation.Seed);
        var endpoints = many.Services.GetRequiredService<EndpointDataSource>();
        var problems = new ConcurrentBag<string>();
        var sawOwn = new ConcurrentDictionary<string, int>();
        async Task RunAsync(IEnumerable<(string Method, string Pattern)> routes, int rounds, params string[] slugs)
        {
            var plan = (from r in routes from _ in Enumerable.Range(0, rounds) from p in places where slugs.Contains(p.Slug)
                select (p, Request: Isolation.Request(r.Method, Isolation.Fill(r.Pattern, random, p.Outlet, p.Country), random, p.Outlet))).ToArray();
            random.Shuffle(plan);
            await Parallel.ForEachAsync(plan, new ParallelOptions { MaxDegreeOfParallelism = 8 }, async (x, ct) =>
            {
                var res = await x.p.Http.SendAsync(x.Request, ct);
                var text = await res.Content.ReadAsStringAsync(ct);
                foreach (var other in places.Where(o => o.Slug != x.p.Slug && text.Contains(o.Word))) problems.Add($"{x.p.Slug} saw {other.Slug}: {x.Request.Method} {x.Request.RequestUri}");
                if (text.Contains(x.p.Word)) sawOwn.AddOrUpdate(x.p.Slug, 1, (_, n) => n + 1);
            });
        }

        await RunAsync(Isolation.Routes(endpoints, "GET"), 6, "main", "momo", "dosa");
        Assert.True(problems.IsEmpty, $"seed {Isolation.Seed}\n" + string.Join("\n", problems.Distinct().Order().Take(40)));
        Assert.All(places, p => Assert.True(sawOwn.GetValueOrDefault(p.Slug) > 100, $"{p.Slug} saw its own records only {sawOwn.GetValueOrDefault(p.Slug)} times, so this proves little"));

        // Owners of two restaurants change whatever they can while the third is left alone: not one row of the third may differ.
        var dosa = await In("dosa", (db, _) => Isolation.FingerprintAsync(db));
        var momo = await In("momo", (db, _) => Isolation.FingerprintAsync(db));
        await RunAsync(Isolation.Routes(endpoints, "POST", "PUT", "PATCH", "DELETE"), 3, "main", "momo");
        Assert.True(problems.IsEmpty, $"seed {Isolation.Seed}\n" + string.Join("\n", problems.Distinct().Order().Take(40)));
        var after = await In("dosa", (db, _) => Isolation.FingerprintAsync(db));
        Assert.Equal([], after.Where(t => dosa[t.Key] != t.Value).Select(t => t.Key));
        Assert.True((await In("momo", (db, _) => Isolation.FingerprintAsync(db))).Count(t => momo[t.Key] != t.Value) > 10, "the random changes changed almost nothing, so this proves little");
    }

    [Fact]
    public async Task Unknown_and_paused_restaurants_are_refused()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await At("https://nobody.test").GetAsync("/api/theme")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await At("https://nobody.test").GetAsync("/health")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await At("https://x").GetAsync("/hosting/domain?domain=dosa.test")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await At("https://x").GetAsync("/hosting/domain?domain=nobody.test")).StatusCode);
        Assert.Equal(0, await Run("pause-restaurant", "dosa"));
        try { Assert.Equal(HttpStatusCode.Forbidden, (await At("https://dosa.test").GetAsync("/api/theme")).StatusCode); }
        finally { Assert.Equal(0, await Run("resume-restaurant", "dosa")); }
        Assert.Equal(HttpStatusCode.OK, (await At("https://dosa.test").GetAsync("/api/theme")).StatusCode);
    }

    [Fact]
    public async Task The_phone_app_picks_a_restaurant_by_its_code()
    {
        var http = At("https://api.test");
        http.DefaultRequestHeaders.Add(RestaurantMiddleware.Header, "momo");
        Assert.Equal("Momo House", (await http.GetFromJsonAsync<JsonElement>("/api/theme")).GetProperty("name").GetString());
        Assert.Equal("Dosa Point", (await At("https://api.test").GetFromJsonAsync<JsonElement>("/api/theme?restaurant=dosa")).GetProperty("name").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await At("https://api.test").GetAsync("/api/theme?restaurant=nope")).StatusCode);
    }

    [Fact]
    public async Task Settings_saved_at_one_restaurant_stay_there()
    {
        var (momo, dosa) = (await SignIn("https://momo.test", "owner", Password), await SignIn("https://dosa.test", "ravi", Password));
        var before = await dosa.GetStringAsync("/api/theme");
        Assert.Equal(HttpStatusCode.OK, (await momo.PutAsJsonAsync("/api/theme", new { primary = "#1d5fa8", accent = "#22a05e", mode = "dark" })).StatusCode);
        Assert.Contains("#1d5fa8", await momo.GetStringAsync("/api/theme"));
        Assert.Equal(before, await dosa.GetStringAsync("/api/theme"));
    }

    [Fact]
    public async Task Payments_never_fall_back_to_the_first_restaurants_merchant_account()
    {
        var momo = await In("momo", (_, sp) => Task.FromResult(sp.GetRequiredService<PaymentOptions>()));
        var dosa = await In("dosa", (_, sp) => Task.FromResult(sp.GetRequiredService<PaymentOptions>()));
        var main = await In("main", (_, sp) => Task.FromResult(sp.GetRequiredService<PaymentOptions>()));
        Assert.Equal(("EPAYTEST", "https://api.test"), (main.Esewa.ProductCode, main.PublicBaseUrl));
        Assert.Equal(("", "", "momo-khalti", "https://momo.test"), (momo.Esewa.ProductCode, momo.Esewa.SecretKey, momo.Khalti.SecretKey, momo.PublicBaseUrl));
        Assert.Equal(("", "", ""), (dosa.Khalti.SecretKey, dosa.Esewa.SecretKey, dosa.Razorpay.WebhookSecret));
        // The gateways themselves use those settings.
        Assert.False(await In("dosa", (_, sp) => Task.FromResult(sp.GetRequiredService<EsewaGateway>().IsConfigured)));
        Assert.True(await In("momo", (_, sp) => Task.FromResult(sp.GetRequiredService<KhaltiGateway>().IsConfigured)));
        Assert.False(await In("dosa", (_, sp) => Task.FromResult(sp.GetRequiredService<FonepayGateway>().IsConfigured)));
    }

    [Fact]
    public async Task Work_without_a_restaurant_stops_instead_of_guessing()
    {
        using var scope = many.Services.CreateScope();
        Assert.Throws<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<AppDb>());
        Assert.Throws<InvalidOperationException>(() => many.Services.GetRequiredService<Settings>().Int(SettingKeys.CateringMinGuests));
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Background_jobs_visit_every_restaurant_and_carry_on_after_a_failure()
    {
        var seen = new List<string>();
        await many.Services.GetRequiredService<Franchise.Api.Hosting.Restaurants>().ForEachAsync("Test", async () =>
        {
            using var scope = many.Services.CreateScope();
            seen.Add((await scope.ServiceProvider.GetRequiredService<AppDb>().Outlets.OrderBy(o => o.Id).FirstAsync()).Name);
            if (seen.Count == 1) throw new InvalidOperationException("broken");
        }, default);
        Assert.Equal(["Thamel", "Patan", "Indiranagar"], seen);
    }

    [Fact]
    public async Task Each_restaurant_has_only_the_parts_it_bought()
    {
        async Task<int> Off(string site, string user) => (await (await SignIn(site, user, Password)).GetFromJsonAsync<JsonElement>("/api/outlets"))[0].GetProperty("off").GetArrayLength();
        Assert.Equal(0, await Off("https://momo.test", "owner"));
        try
        {
            Assert.Equal(0, await Run("restaurant-parts", "momo", "Stock,Online"));
            await Restaurants.AllSafe(many);
            Assert.Equal(5, await Off("https://momo.test", "owner"));
            Assert.Equal(HttpStatusCode.Forbidden, (await (await SignIn("https://momo.test", "owner", Password)).GetAsync("/api/reports/payroll")).StatusCode);
            Assert.Equal(0, await Off("https://dosa.test", "ravi"));
            Assert.NotEqual(0, await Run("restaurant-parts", "momo", "Stok"));
            Assert.NotEqual(0, await Run("restaurant-parts", "nobody", "none"));
            Assert.NotEqual(0, await Run("restaurant-parts", "main", "none"));
            Assert.Equal(Part.Stock | Part.Online, (await Restaurants.AllSafe(many)).Single(r => r.Slug == "momo").Has);
        }
        finally { await Run("restaurant-parts", "momo", "all"); await Restaurants.AllSafe(many); }
    }

    [Fact]
    public async Task Uploaded_files_are_kept_apart()
    {
        var momo = await SignIn("https://momo.test", "owner", Password);
        using var form = new MultipartFormDataContent { { new ByteArrayContent([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0]), "file", "logo.png" } };
        var url = (await (await momo.PostAsync("/api/theme/logo", form)).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("logoUrl").GetString()!;
        Assert.Equal(HttpStatusCode.OK, (await At("https://momo.test").GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await At("https://dosa.test").GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await At("https://shop.test").GetAsync(url)).StatusCode);
    }

    [Theory]
    [InlineData("main", "https://new.test", "NP")]
    [InlineData("Bad Code", "https://new.test", "NP")]
    [InlineData("momo", "https://new.test", "NP")]
    [InlineData("new", "https://momo.test", "NP")]
    [InlineData("new", "https://shop.test", "NP")]
    [InlineData("new", "https://new.test/path", "NP")]
    [InlineData("new", "https://new.test", "XX")]
    [InlineData("new", "https://new.test", "NP", "Stok")]
    public async Task Bad_details_make_no_restaurant(string code, string site, string country, string parts = "all")
    {
        Assert.NotEqual(0, await Run("create-restaurant", code, "--name", "New", "--site", site, "--country", country, "--outlet", "A", "--city", "B", "--owner", "new.owner", "--owner-name", "N", "--parts", parts));
        Assert.Equal(3, (await Restaurants.AllSafe(many)).Count);
    }
}
