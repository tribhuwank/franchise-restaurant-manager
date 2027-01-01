using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NepalBilling.Api;
using NepalBilling.Data;
using Npgsql;

namespace NepalBilling.Tests;

[CollectionDefinition("billing")]
public class BillingCollection : ICollectionFixture<BillingFactory>;

/// <summary>Runs the billing program against throwaway databases, with a stand-in for the tax department.</summary>
public class BillingFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string Password = "a-long-test-password";
    public static readonly string Root = Environment.GetEnvironmentVariable("BILLING_TEST_DB") ?? "Host=localhost;Port=5432;Database=billing_test;Username=postgres;Password=postgres";
    public FakeTaxOffice TaxOffice { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder b)
    {
        b.UseEnvironment("Testing");
        b.UseSetting("ConnectionStrings:Default", Root);
        b.UseSetting("Billing:SecretKey", "test-only-billing-key-0123456789-abcdef");
        b.UseSetting("Billing:SignInsPerMinute", "10000");
        b.UseSetting("Cbms:SendSeconds", "0");
        b.ConfigureTestServices(s => s.AddHttpClient(Cbms.Client).ConfigurePrimaryHttpMessageHandler(() => TaxOffice));
    }

    public async Task InitializeAsync()
    {
        var db = new NpgsqlConnectionStringBuilder(Root) { Database = "postgres" };
        var name = new NpgsqlConnectionStringBuilder(Root).Database;
        await using var con = new NpgsqlConnection(db.ConnectionString);
        await con.OpenAsync();
        var old = new List<string>();
        await using (var cmd = new NpgsqlCommand("SELECT datname FROM pg_database WHERE datname = $1 OR starts_with(datname, $1 || '_c_')", con) { Parameters = { new() { Value = name } } })
        await using (var r = await cmd.ExecuteReaderAsync()) while (await r.ReadAsync()) old.Add(r.GetString(0));
        foreach (var d in old) await new NpgsqlCommand($"DROP DATABASE \"{d}\" WITH (FORCE)", con).ExecuteNonQueryAsync();
        await new NpgsqlCommand($"CREATE DATABASE \"{name}\"", con).ExecuteNonQueryAsync();
    }
    Task IAsyncLifetime.DisposeAsync() => Task.CompletedTask;

    /// <summary>A new company with an admin, the branch KTM and a key.</summary>
    public async Task<(HttpClient Admin, HttpClient Till)> Company(string code, string pan = "301234567")
    {
        Environment.SetEnvironmentVariable("ADMIN_PASSWORD", Password);
        var said = new StringWriter();
        Assert.True(await Setup.CreateCompanyAsync(Services, [code, "Himal Foods Pvt Ltd", pan, "Thamel, Kathmandu", "asha"], TextReader.Null, said) == 0, said.ToString());
        var admin = await SignIn(code, "asha");
        await Ok(admin.PostAsJsonAsync("/api/admin/branches", new { code = "ktm", name = "Thamel" }));
        return (admin, await Key(admin));
    }

    public async Task<HttpClient> Key(HttpClient admin, string? branch = null)
    {
        var key = (await (await Ok(admin.PostAsJsonAsync("/api/admin/keys", new { name = "Till app", branch }))).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("key").GetString();
        var http = CreateClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key);
        return http;
    }

    public async Task<HttpClient> SignIn(string company, string username, string password = Password)
    {
        var http = CreateClient();
        await Ok(http.PostAsJsonAsync("/api/session", new { company, username, password }));
        return http;
    }

    public async Task<T> InDb<T>(string company, Func<BillingDb, Task<T>> work)
    {
        await using var db = Services.GetRequiredService<Companies>().Open(company);
        return await work(db);
    }

    public Task<int> Send(string company, TimeProvider? clock = null) => InDb(company, db => Cbms.SendDueAsync(db, Services.GetRequiredService<IHttpClientFactory>().CreateClient(Cbms.Client), Services.GetRequiredService<Secrets>(), clock ?? TimeProvider.System));

    public static async Task<HttpResponseMessage> Ok(Task<HttpResponseMessage> sent)
    {
        var res = await sent;
        Assert.True(res.IsSuccessStatusCode, $"{(int)res.StatusCode} {await res.Content.ReadAsStringAsync()}");
        return res;
    }
    public static async Task<T> Read<T>(Task<HttpResponseMessage> sent) => (await (await Ok(sent)).Content.ReadFromJsonAsync<T>(App.Json))!;
    public static async Task Refused(int status, string says, Task<HttpResponseMessage> sent)
    {
        var res = await sent;
        var body = await res.Content.ReadAsStringAsync();
        Assert.True((int)res.StatusCode == status && body.Contains(says), $"Expected {status} \"{says}\", got {(int)res.StatusCode} {body}");
    }
}

public sealed class FakeTaxOffice : HttpMessageHandler
{
    public ConcurrentQueue<(string Path, JsonElement Body)> Got { get; } = new();
    public Func<string, HttpResponseMessage> Answer { get; set; } = _ => new(HttpStatusCode.OK) { Content = new StringContent("200") };
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
    {
        Got.Enqueue((r.RequestUri!.AbsolutePath, JsonDocument.Parse(await r.Content!.ReadAsStringAsync(ct)).RootElement));
        return Answer(r.RequestUri.AbsolutePath);
    }
    protected override void Dispose(bool disposing) { }
}
