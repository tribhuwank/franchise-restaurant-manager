using System.Net;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using NepalBilling;
using NepalBilling.Api;
using NepalBilling.Data;
using NepalBilling.Rules;

var builder = WebApplication.CreateBuilder(args);
if (args.Length > 0) builder.Logging.ClearProviders(); // commands talk to the person at the keyboard
builder.Services.AddSingleton<Companies>().AddSingleton<Secrets>().AddSingleton(TimeProvider.System);
builder.Services.AddScoped<Caller>();
// Whoever is signed in decides which company's database is used; there's no other way to choose one.
builder.Services.AddScoped(sp => sp.GetRequiredService<Companies>().Open(sp.GetRequiredService<Caller>().Company ?? throw new InvalidOperationException("Nobody is signed in.")));
builder.Services.AddSingleton<CbmsSender>().AddHostedService(sp => sp.GetRequiredService<CbmsSender>());
builder.Services.AddHttpClient(Cbms.Client, c => { c.BaseAddress = new Uri(builder.Configuration["Cbms:BaseUrl"] is { Length: > 0 } office ? office : "https://cbapi.ird.gov.np/"); c.Timeout = TimeSpan.FromSeconds(20); });
builder.Services.AddAuthentication(KeyOrSession.Name).AddScheme<AuthenticationSchemeOptions, KeyOrSession>(KeyOrSession.Name, null);
builder.Services.AddAuthorization();
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi(o => o.AddDocumentTransformer((doc, _, _) => { doc.Info.Title = "Nepal Billing"; doc.Info.Version = App.Version; return Task.CompletedTask; }));
builder.Services.ConfigureHttpJsonOptions(o => { o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()); });
builder.Services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = true); // so a request that can't be read gets an answer in words
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 1_000_000);
// Caddy, on the same private network, is the only way in and says who the visitor is.
builder.Services.Configure<ForwardedHeadersOptions>(o => { o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto; o.ForwardLimit = 1; o.KnownIPNetworks.Clear(); o.KnownProxies.Clear(); });
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    var perMinute = builder.Configuration.GetValue("Billing:SignInsPerMinute", 10);
    o.AddPolicy(SignIn.RateLimit, http => RateLimitPartition.GetFixedWindowLimiter(http.Connection.RemoteIpAddress ?? IPAddress.None, _ => new() { PermitLimit = perMinute, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();
_ = app.Services.GetRequiredService<Secrets>(); // refuse to start without a key
Bills.VerifyUrl = app.Configuration["Cbms:VerifyUrl"];

if (args is ["create-company", ..]) { Environment.ExitCode = await Setup.CreateCompanyAsync(app.Services, args[1..], Console.In, Console.Out); return; }
if (args is ["list-companies"]) { foreach (var c in await app.Services.GetRequiredService<Companies>().AllAsync()) Console.WriteLine(c); return; }
if (args.Length > 0 && !args[0].StartsWith('-')) { Console.WriteLine("Commands: create-company, list-companies"); Environment.ExitCode = 2; return; }

app.UseForwardedHeaders();
app.UseExceptionHandler(e => e.Run(async http =>
{
    var error = http.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>()?.Error;
    var (message, status) = error switch { BadHttpRequestException b => ("The request isn't valid.", b.StatusCode), _ => ("Something went wrong here. Nothing was saved.", 500) };
    await Results.Problem(message, statusCode: status).ExecuteAsync(http);
}));
app.Use((http, next) =>
{
    var h = http.Response.Headers;
    h.XContentTypeOptions = "nosniff";
    h.XFrameOptions = "DENY";
    h["Referrer-Policy"] = "no-referrer";
    h.ContentSecurityPolicy = "default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self'; connect-src 'self'; form-action 'self'; base-uri 'none'; frame-ancestors 'none'";
    if (http.Request.Path.StartsWithSegments("/api")) h.CacheControl = "no-store";
    return next(http);
});
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
// Every change anyone asks for is written down, refused ones too.
app.Use(async (http, next) =>
{
    await next(http);
    var me = http.RequestServices.GetRequiredService<Caller>();
    if (HttpMethods.IsGet(http.Request.Method) || me.Company is null || http.Request.Path.StartsWithSegments("/api/session")) return;
    await using var db = http.RequestServices.GetRequiredService<Companies>().Open(me.Company);
    db.Log.Add(Audit.Entry(http, http.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow(), me.Name, $"{http.Request.Method} {http.Request.Path} ({http.Response.StatusCode})"));
    await db.SaveChangesAsync();
});

app.MapGet("/health", async (Companies companies) =>
{
    using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(5));
    var ok = true;
    try { await companies.AllAsync(limit.Token); } catch (Exception e) when (e is Npgsql.NpgsqlException or OperationCanceledException or TimeoutException) { ok = false; }
    return Results.Json(new { status = ok ? "ok" : "no database", version = App.Version }, statusCode: ok ? 200 : 503);
}).ExcludeFromDescription();
app.MapOpenApi("/api/openapi.json"); // the description other programs are written from; it holds no data
SignIn.Map(app);
Bills.Map(app);
Books.Map(app);
PurchaseBook.Map(app);
Admin.Map(app);

await app.Services.GetRequiredService<Companies>().MigrateAllAsync();
app.Run();

namespace NepalBilling
{
    public static class App
    {
        public static readonly string Version = typeof(App).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
        public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    }

    public static class Setup
    {
        /// <summary>create-company code "Legal name" PAN "Address" admin-user-name. The admin's password comes from ADMIN_PASSWORD or is typed in, never from the command line.</summary>
        public static async Task<int> CreateCompanyAsync(IServiceProvider sp, string[] a, TextReader input, TextWriter output)
        {
            if (a.Length != 5) { await output.WriteLineAsync("Usage: create-company <code> \"<Legal name>\" <PAN> \"<Address>\" <admin user name>"); return 2; }
            var companies = sp.GetRequiredService<Companies>();
            var (code, name, pan, address, user) = (a[0].ToLowerInvariant(), a[1].Trim(), a[2], a[3].Trim(), a[4].ToLowerInvariant());
            var problem = !Companies.IsCode(code) ? "A company code is 2 to 24 small letters and digits and starts with a letter."
                : name.Length is 0 or > 120 || address.Length > 200 ? "Give the company's name (up to 120 characters) and address (up to 200)." : !Nepal.IsPan(pan) ? "A PAN is 9 digits."
                : !Admin.Username().IsMatch(user) ? "A user name is 3 to 40 letters, digits, dots, dashes or underscores."
                : await companies.ExistsAsync(code) ? "That company code is taken." : null;
            if (problem is not null) { await output.WriteLineAsync(problem); return 1; }
            var password = Environment.GetEnvironmentVariable("ADMIN_PASSWORD");
            if (string.IsNullOrEmpty(password)) { await output.WriteAsync($"Password for {user}: "); password = await input.ReadLineAsync(); }
            if (Passwords.Problem(password, user) is { } weak) { await output.WriteLineAsync(weak); return 1; }
            await companies.CreateAsync(code);
            await using var db = companies.Open(code);
            db.Companies.Add(new Company { Code = code, LegalName = name, Pan = pan, Address = address.Length == 0 ? null : address });
            db.Users.Add(new User { Username = user, Name = user, Role = Role.Admin, PasswordHash = Passwords.Hash(password!) });
            await db.SaveChangesAsync();
            await output.WriteLineAsync($"{name} is ready. Sign in with company \"{code}\" and user \"{user}\", then add a branch.");
            return 0;
        }
    }
}

public partial class Program;
