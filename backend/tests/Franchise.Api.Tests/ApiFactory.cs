using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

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
        builder.UseSetting("Inventory:ReorderMinutes", "0");
        builder.UseSetting("Bookings:SweepMinutes", "0");
        builder.UseSetting("Accounting:PostMinutes", "0");
        builder.UseSetting("Campaigns:SweepSeconds", "0");
        builder.UseSetting("Wallet:CashbackPercent", "2");
        builder.UseSetting("Jwt:Key", "test-only-signing-key-0123456789-abcdefghij");
        builder.UseSetting("Auth:LoginsPerMinute", "10000");
        builder.UseSetting("Shop:RequestsPerMinute", "10000");
        builder.UseSetting("Shop:PublicUrl", "https://shop.test");
        builder.UseSetting("Delivery:DispatchSeconds", "0");
        builder.UseSetting("Alerts:Inline", "true");
        builder.UseSetting("Storage:LocalPath", Path.Combine(Path.GetTempPath(), "frm-test-uploads"));
        builder.UseSetting("Payments:PublicBaseUrl", "https://api.test");
        builder.UseSetting("Payments:Esewa:ProductCode", "EPAYTEST");
        builder.UseSetting("Payments:Esewa:SecretKey", "8gBm/:&EnhH.1/q(");
        builder.UseSetting("Payments:WatchSeconds", "0");
        builder.UseSetting("Refunds:RemindMinutes", "0");
        builder.UseSetting("Privacy:CleanHours", "0");
        builder.UseSetting("Cbms:SendSeconds", "0");
        builder.UseSetting("NepalBilling:RetrySeconds", "0");
        builder.UseSetting("Payments:Razorpay:WebhookSecret", ApiFactory.WebhookSecret);
        builder.UseSetting("Payments:Esewa:FormUrl", "https://rc-epay.esewa.com.np/api/epay/main/v2/form");
        // Khalti and UPI are stood in for by fakes the tests control; eSewa and Fonepay run for real (no network needed).
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<ILoggerProvider>(Crashes);
            foreach (var d in services.Where(d => d.ServiceType == typeof(IPaymentGateway)).ToList()) services.Remove(d);
            services.AddTransient<IPaymentGateway>(sp => sp.GetRequiredService<EsewaGateway>());
            services.AddTransient<IPaymentGateway>(sp => sp.GetRequiredService<FonepayGateway>());
            services.AddSingleton<IPaymentGateway>(Khalti);
            services.AddSingleton<IPaymentGateway>(Upi);
            services.AddSingleton<IPushSender>(Alerts);
            services.AddSingleton<IWebPushSender>(Alerts);
            services.AddSingleton<ISmsSender>(Alerts);
        });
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

    public const string WebhookSecret = "test-webhook-secret";
    public FakeGateway Khalti { get; } = new("Khalti");
    public FakeGateway Upi { get; } = new("UPI") { Configured = false };
    public FakeAlerts Alerts { get; } = new();
    public CrashLog Crashes { get; } = new();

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

    /// <summary>A new customer on the website, who enters the code texted to their number when one is sent.</summary>
    public async Task<CustomerSessionDto> RegisterCustomer(string countryCode, string phone, string name, string password)
    {
        var http = CreateClient();
        var asked = await http.PostAsJsonAsync("/api/shop/account/code", new { countryCode, phone });
        asked.EnsureSuccessStatusCode();
        var code = (await asked.Content.ReadFromJsonAsync<PhoneCodeDto>())!.Needed
            ? System.Text.RegularExpressions.Regex.Match(Alerts.To((countryCode == "NP" ? "+977" : "+91") + phone).Last().Text, @"\b\d{6}\b").Value : null;
        if (code is not null)
            return (await (await http.PostAsJsonAsync("/api/shop/account/sign-in", new { countryCode, phone, code, name })).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<SignInDto>())!.Session!;
        var res = await http.PostAsJsonAsync("/api/shop/account/register", new { countryCode, phone, name, password });
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<CustomerSessionDto>())!;
    }

    Task IAsyncLifetime.DisposeAsync() => Task.CompletedTask;
}

/// <summary>Keeps the errors behind the server's 500 answers, so a test that only fails now and then can say what went wrong.</summary>
public sealed class CrashLog : ILoggerProvider, ILogger
{
    public ConcurrentQueue<string> All { get; } = new();
    public ILogger CreateLogger(string category) => category.EndsWith("ExceptionHandlerMiddleware") ? this : NullLogger.Instance;
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel level) => level >= LogLevel.Error;
    public void Log<TState>(LogLevel level, EventId id, TState state, Exception? e, Func<TState, Exception?, string> text) { if (e is not null) All.Enqueue(e.ToString()); }
    public void Dispose() { }
}

/// <summary>A payment provider the test decides the answers of.</summary>
public class FakeGateway(string method) : IPaymentGateway
{
    public string Method => method;
    public bool Configured { get; set; } = true;
    public bool IsConfigured => Configured;
    public CheckState Next { get; set; } = CheckState.Pending;
    public int Checks { get; private set; }

    public Task<StartResult> StartAsync(Payment payment, Outlet outlet, Order order, CancellationToken ct = default) =>
        Task.FromResult(new StartResult($"fake-{payment.PublicId}", $"https://pay.test/{payment.PublicId}", null));

    public Task<CheckResult> CheckAsync(Payment payment, CancellationToken ct = default)
    {
        Checks++;
        return Task.FromResult(new CheckResult(Next, Next == CheckState.Paid ? "TX-1" : null, Next == CheckState.Failed ? "Declined" : null));
    }

    public bool CanRefund => Configured;
    public RefundState NextRefund { get; set; } = RefundState.Processed;
    public List<(decimal Amount, bool Full)> Refunds { get; } = [];

    public Task<RefundResult> RefundAsync(Payment payment, decimal amount, bool full, CancellationToken ct = default)
    {
        Refunds.Add((amount, full));
        return Task.FromResult(new RefundResult(NextRefund, $"rfnd_{Refunds.Count}", NextRefund == RefundState.Failed ? "Refund declined" : null));
    }
}
