using Franchise.Api.Modules;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Hosting;
using Franchise.Api.Domain;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

// Once, for browser notifications: dotnet Franchise.Api.dll vapid-keys, then put the keys in Alerts:WebPush.
if (args is ["vapid-keys", ..])
{
    var (pub, priv) = VapidWebPushSender.NewKeys();
    Console.WriteLine($"Alerts__WebPush__PublicKey={pub}\nAlerts__WebPush__PrivateKey={priv}");
    return;
}

var builder = WebApplication.CreateBuilder(args);
// Commands talk to the person at the keyboard: no database log lines in between. Errors are still shown.
if (args.Length > 0 && RestaurantSetup.Commands.Contains(args[0])) builder.Logging.ClearProviders();

// Each module adds its own services (alerts, payments, background jobs). See Modules/Modules.cs.
builder.AddModules();
builder.Services.AddSingleton<Restaurants>();
// Each restaurant has its own database. See Hosting/Restaurants.cs.
builder.Services.AddDbContext<AppDb>((sp, o) => o.UseNpgsql(sp.GetRequiredService<Restaurants>().ConnectionString(sp.GetRequiredService<Restaurants>().Current))
    .AddInterceptors(sp.GetRequiredService<AlertInterceptor>()));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSignalR().AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.AddSaneInput();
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
// A person's token, or a key given to another program.
builder.Services.AddAuthentication("PersonOrProgram")
    .AddPolicyScheme("PersonOrProgram", null, o => o.ForwardDefaultSelector = ProgramKeyAuth.Pick)
    .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, ProgramKeyAuth>(ProgramKeyAuth.SchemeName, null)
    .AddJwtBearer(o =>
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
            // One key signs every restaurant's tokens, so a token only works at the restaurant that gave it.
            var restaurant = ctx.HttpContext.RequestServices.GetRequiredService<Restaurants>().Current;
            if ((ctx.Principal?.FindFirst(Claims.Restaurant)?.Value ?? Restaurants.MainSlug) != restaurant.Slug)
            {
                ctx.Fail("Signed in at another restaurant.");
                return;
            }
            // A changed password also ends every session that signed in with the old one.
            var stamp = Guid.TryParse(ctx.Principal?.FindFirst(Claims.SecurityStamp)?.Value, out var g) ? g : Guid.Empty;
            if (!int.TryParse(ctx.Principal?.FindFirst("sub")?.Value, out var id) || !await db.Users.AnyAsync(u => u.Id == id && u.Active && u.SecurityStamp == stamp))
                ctx.Fail("Account is disabled or its password has changed.");
        },
    };
});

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
    // Temperature sensors. By address, not by the key they send: a stranger can make up a new key for every try. Room for 10 sensors in one outlet.
    o.AddPolicy(Franchise.Api.Modules.Workforce.FoodSafety.RateLimit, http => RateLimitPartition.GetFixedWindowLimiter(
        "iot:" + (http.Connection.RemoteIpAddress?.ToString() ?? "unknown"),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 120, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();

app.UseExceptionHandler();
// First find which restaurant the request is for. Then requests for a module that runs in another service go there before anything else happens: that service checks sign-in, limits and audit.
app.Use(RestaurantMiddleware.InvokeAsync);
app.Use((http, next) => http.RequestServices.GetRequiredService<ModuleForwarder>().InvokeAsync(http, next));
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
// Parts of the app this restaurant doesn't have. See Hosting/Parts.cs.
app.Use(Parts.Middleware);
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
app.Use((http, next) => ProgramKeyAuth.Refused(http)
    ? Results.Problem("A program's key can't be used here. Sign in as a person.", statusCode: StatusCodes.Status403Forbidden).ExecuteAsync(http) : next(http));
app.Use(SaneInput.CheckQueryAsync);
app.UseRateLimiter();
if (app.Environment.IsDevelopment()) app.MapOpenApi();

// Answers 503 when the database can't be reached, so Docker, the update script and the watchman notice.
app.MapGet("/health", async (ModuleHosting hosting, Restaurants list) =>
{
    using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(5));
    var ok = await list.DatabaseAnswersAsync(limit.Token);
    return Results.Json(new { status = ok ? "ok" : "no database", modules = hosting.Hosted.Order() }, statusCode: ok ? 200 : 503);
});
// Caddy asks this before it gets a certificate for an address, so strangers can't make it request certificates for theirs.
app.MapGet("/hosting/domain", async (string domain, Restaurants list) =>
    list.ByHost(await list.AllAsync(), domain) is { Active: true } ? Results.Ok() : Results.NotFound()).ExcludeFromDescription();
app.MapModules();

var restaurants = app.Services.GetRequiredService<Restaurants>();
if (app.Configuration.GetValue<bool>("Database:MigrateAndSeedOnStartup"))
{
    using (CurrentRestaurant.Use(restaurants.Main))
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        await db.Database.MigrateAsync();
        await Seed.RunAsync(db);
        if (app.Configuration.GetValue<bool>("Database:SeedDemoUsers"))
            await Seed.DemoUsersAsync(db, scope.ServiceProvider.GetRequiredService<IPasswordHasher<AppUser>>());
    }
    if (restaurants.Enabled)
    {
        await restaurants.EnsureTableAsync();
        foreach (var r in (await restaurants.AllAsync(fresh: true)).Where(r => !r.IsMain))
        {
            using var _ = CurrentRestaurant.Use(r);
            using var scope = app.Services.CreateScope();
            // One restaurant's broken database must not keep the others closed.
            try { await scope.ServiceProvider.GetRequiredService<AppDb>().Database.MigrateAsync(); }
            catch (Exception e) { app.Logger.LogError(e, "Database update failed for {Restaurant}", r.Slug); }
        }
    }
}

// First run in production: dotnet Franchise.Api.dll create-owner <username> "<Display name>"
if (args is ["create-owner", ..])
{
    using var _ = CurrentRestaurant.Use(restaurants.Main);
    Environment.ExitCode = await OwnerSetup.RunAsync(app.Services, args[1..], Console.In, Console.Out);
    return;
}
// An owner locked out of two-step sign-in: dotnet Franchise.Api.dll two-step-off <username>
if (args is ["two-step-off", ..])
{
    using var _ = CurrentRestaurant.Use(restaurants.Main);
    Environment.ExitCode = await Franchise.Api.Modules.Platform.TwoStep.TurnOffAsync(app.Services, args[1..], Console.Out);
    return;
}
if (args.Length > 0 && RestaurantSetup.Commands.Contains(args[0]))
{
    Environment.ExitCode = await RestaurantSetup.RunAsync(app.Services, args, Console.In, Console.Out);
    return;
}

app.Run();

public partial class Program;
