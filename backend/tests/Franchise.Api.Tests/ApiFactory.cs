using System.Net.Http.Headers;
using System.Net.Http.Json;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Franchise.Api.Features;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Franchise.Api.Tests;

/// <summary>Runs the API against a throwaway PostgreSQL database, recreated for each test class.</summary>
public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public static string ConnectionString =>
        Environment.GetEnvironmentVariable("FRANCHISE_TEST_DB")
        ?? "Host=localhost;Port=5432;Database=franchise_test;Username=postgres;Password=postgres";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", ConnectionString);
        builder.UseSetting("Database:MigrateAndSeedOnStartup", "false");
        builder.UseSetting("Jwt:Key", "test-only-signing-key-0123456789-abcdefghij");
        builder.UseSetting("Auth:LoginsPerMinute", "10000");
    }

    public async Task InitializeAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();
        await Seed.RunAsync(db);
        await Seed.DemoUsersAsync(db, scope.ServiceProvider.GetRequiredService<IPasswordHasher<AppUser>>());
    }

    readonly Dictionary<string, string> tokens = [];

    /// <summary>A client signed in as one of the demo users, such as "owner" or "thamel.cashier".</summary>
    public async Task<HttpClient> As(string username, string password = Seed.DemoPassword)
    {
        var http = CreateClient();
        if (!tokens.TryGetValue(username, out var token))
        {
            var res = await http.PostAsJsonAsync("/api/auth/login", new { username, password });
            res.EnsureSuccessStatusCode();
            token = (await res.Content.ReadFromJsonAsync<LoginResponse>())!.Token;
            tokens[username] = token;
        }
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return http;
    }

    Task IAsyncLifetime.DisposeAsync() => Task.CompletedTask;
}
