using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Franchise.Api.Features;
using Franchise.Api.Payments;
using Franchise.Api.Realtime;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

// Once, for browser notifications: dotnet Franchise.Api.dll vapid-keys, then put the keys in Alerts:WebPush.
if (args is ["vapid-keys", ..])
{
    var (pub, priv) = Franchise.Api.Alerts.VapidWebPushSender.NewKeys();
    Console.WriteLine($"Alerts__WebPush__PublicKey={pub}\nAlerts__WebPush__PrivateKey={priv}");
    return;
}

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<Franchise.Api.Alerts.AlertQueue>();
builder.Services.AddSingleton<Franchise.Api.Alerts.AlertInterceptor>();
builder.Services.AddDbContext<AppDb>((sp, o) => o.UseNpgsql(builder.Configuration.GetConnectionString("Default"))
    .AddInterceptors(sp.GetRequiredService<Franchise.Api.Alerts.AlertInterceptor>()));
// Alerts with free tools only: Expo push (staff phones), Web Push (customer browsers), SMS Gateway for Android (texts).
builder.Services.AddHttpClient<Franchise.Api.Alerts.IPushSender, Franchise.Api.Alerts.ExpoPushSender>(c => c.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddHttpClient<Franchise.Api.Alerts.IWebPushSender, Franchise.Api.Alerts.VapidWebPushSender>(c => c.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddHttpClient<Franchise.Api.Alerts.ISmsSender, Franchise.Api.Alerts.SmsGatewaySender>(c => c.Timeout = TimeSpan.FromSeconds(20));
builder.Services.AddScoped<Franchise.Api.Alerts.AlertSender>();
builder.Services.AddHostedService<Franchise.Api.Alerts.AlertWorker>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSignalR().AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins(builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? [])
    .AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

// Sign-in: username and password give a signed token that carries the user's role and outlet.
var jwt = builder.Configuration.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();
if (!builder.Environment.IsDevelopment() && jwt.Key.Contains("development-only", StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException("Jwt:Key is still the development key. Set a long random one (see deploy/DEPLOY.md).");
builder.Services.AddSingleton(jwt);
builder.Services.AddSingleton<TokenIssuer>();
builder.Services.AddSingleton<IPasswordHasher<AppUser>, PasswordHasher<AppUser>>();
builder.Services.AddSingleton<IPasswordHasher<CustomerAccount>, PasswordHasher<CustomerAccount>>();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.MapInboundClaims = false;
    o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidIssuer = jwt.Issuer,
        ValidAudience = jwt.Audience,
        IssuerSigningKey = jwt.SigningKey(),
        RoleClaimType = "role",
        NameClaimType = "unique_name",
        ClockSkew = TimeSpan.FromMinutes(1),
    };
    o.Events = new JwtBearerEvents
    {
        // Browsers and SignalR clients can't set headers on WebSocket connections, so the hub reads the token from the query string.
        OnMessageReceived = ctx =>
        {
            if (ctx.HttpContext.Request.Path.StartsWithSegments("/hubs") && ctx.Request.Query["access_token"] is { Count: > 0 } t)
                ctx.Token = t;
            return Task.CompletedTask;
        },
        // A disabled account stops working at once, not when its token runs out.
        OnTokenValidated = async ctx =>
        {
            var db = ctx.HttpContext.RequestServices.GetRequiredService<AppDb>();
            // A changed password also ends every session that signed in with the old one.
            var stamp = Guid.TryParse(ctx.Principal?.FindFirst(Claims.SecurityStamp)?.Value, out var g) ? g : Guid.Empty;
            if (!int.TryParse(ctx.Principal?.FindFirst("sub")?.Value, out var id) || !await db.Users.AnyAsync(u => u.Id == id && u.Active && u.SecurityStamp == stamp))
                ctx.Fail("Account is disabled or its password has changed.");
        },
    };
});
// Payments: wallets and UPI. Each gateway stays switched off until its keys are set.
var paymentOptions = builder.Configuration.GetSection("Payments").Get<PaymentOptions>() ?? new PaymentOptions();
builder.Services.AddSingleton(paymentOptions);
builder.Services.AddHttpClient<EsewaGateway>(c => c.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddHttpClient<KhaltiGateway>(c => c.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddHttpClient<RazorpayUpiGateway>(c => c.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddSingleton<FonepayGateway>();
builder.Services.AddTransient<IPaymentGateway>(sp => sp.GetRequiredService<EsewaGateway>());
builder.Services.AddTransient<IPaymentGateway>(sp => sp.GetRequiredService<KhaltiGateway>());
builder.Services.AddTransient<IPaymentGateway>(sp => sp.GetRequiredService<RazorpayUpiGateway>());
builder.Services.AddTransient<IPaymentGateway>(sp => sp.GetRequiredService<FonepayGateway>());
builder.Services.AddSingleton<Settings>();
builder.Services.AddScoped<PaymentService>();
builder.Services.AddScoped<RefundService>();
builder.Services.AddSingleton<PaymentWatcher>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<PaymentWatcher>());
builder.Services.AddHostedService<DispatchSweeper>();
builder.Services.AddHostedService<ReorderSweeper>();
builder.Services.AddHostedService<BookingSweeper>();
builder.Services.AddHostedService<AccountingSweeper>();
builder.Services.AddHostedService<CampaignSweeper>();

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Access.HeadOfficePolicy, p => p.RequireRole(Roles.HeadOfficeRoles));
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy(AuthEndpoints.LoginRateLimit, http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = builder.Configuration.GetValue("Auth:LoginsPerMinute", 10), Window = TimeSpan.FromMinutes(1) }));
    // The customer website: placing orders and checking payments, per address.
    o.AddPolicy(Shop.RateLimit, http => RateLimitPartition.GetFixedWindowLimiter(
        "shop:" + (http.Connection.RemoteIpAddress?.ToString() ?? "unknown"),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = builder.Configuration.GetValue("Shop:RequestsPerMinute", 20), Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();

app.UseExceptionHandler();
// The API only returns JSON and files: tell browsers not to guess types, frame it or leak addresses.
app.Use((http, next) =>
{
    var h = http.Response.Headers;
    h.XContentTypeOptions = "nosniff";
    h.XFrameOptions = "DENY";
    h["Referrer-Policy"] = "no-referrer";
    return next(http);
});
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
// Until a user replaces a password someone else set, only sign-in and password endpoints work.
app.Use(async (http, next) =>
{
    if (http.User.HasClaim(Claims.MustChangePassword, "1") && !http.Request.Path.StartsWithSegments("/api/auth"))
    {
        await Results.Problem("Change your password first.", statusCode: StatusCodes.Status403Forbidden).ExecuteAsync(http);
        return;
    }
    await next(http);
});
app.Use(Audit.Middleware);
app.UseRateLimiter();
if (app.Environment.IsDevelopment()) app.MapOpenApi();

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
AuthEndpoints.Map(app);
Outlets.Map(app);
Menu.Map(app);
Orders.Map(app);
Inventory.Map(app);
People.Map(app);
Reports.Map(app);
SalesReport.Map(app);
Rota.Map(app);
Receipts.Map(app);
PaymentEndpoints.Map(app);
Invoices.Map(app);
Refunds.Map(app);
Tables.Map(app);
Loyalty.Map(app);
Royalties.Map(app);
Audit.Map(app);
Delivery.Map(app);
Suppliers.Map(app);
OwnDelivery.Map(app);
Shop.Map(app);
Dispatcher.Map(app);
Customers.Map(app);
RiderPay.Map(app);
ArMenu.Map(app);
AlertEndpoints.Map(app);
KitchenLink.Map(app);
PayrollEndpoints.Map(app);
Costing.Map(app);
Insights.Map(app);
Ops.Map(app);
Accounting.Map(app);
GiftCards.Map(app);
Campaigns.Map(app);
Wallets.Map(app);
CentralKitchen.Map(app);
FranchiseSales.Map(app);
Training.Map(app);
EquipmentCare.Map(app);
Catering.Map(app);
ReadyToCook.Map(app);
Complaints.Map(app);
SettingsEndpoints.Map(app);
TableQr.Map(app);
Bookings.Map(app);
Refunds.MapWebhooks(app);
app.MapHub<KitchenHub>("/hubs/kitchen");

if (app.Configuration.GetValue<bool>("Database:MigrateAndSeedOnStartup"))
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDb>();
    await db.Database.MigrateAsync();
    await Seed.RunAsync(db);
    if (app.Configuration.GetValue<bool>("Database:SeedDemoUsers"))
        await Seed.DemoUsersAsync(db, scope.ServiceProvider.GetRequiredService<IPasswordHasher<AppUser>>());
}

// First run in production: dotnet Franchise.Api.dll create-owner <username> "<Display name>"
if (args is ["create-owner", ..])
{
    Environment.ExitCode = await OwnerSetup.RunAsync(app.Services, args[1..], Console.In, Console.Out);
    return;
}

app.Run();

public partial class Program;
