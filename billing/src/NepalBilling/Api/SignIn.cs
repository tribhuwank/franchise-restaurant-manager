using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NepalBilling.Data;

namespace NepalBilling.Api;

/// <summary>Who is asking, and in which company's database. Filled in by <see cref="KeyOrSession"/>.</summary>
public sealed class Caller
{
    public string? Company { get; set; }
    public string Name { get; set; } = "";
    public string Role { get; set; } = "";
    public int? UserId { get; set; }
    /// <summary>The only branch this key may bill for, or null.</summary>
    public int? BranchId { get; set; }
    public bool MustChange { get; set; }
}

/// <summary>
/// Signs in other programs by key ("Authorization: Bearer nb_company_...") and people by a cookie. The cookie is HttpOnly and SameSite=Strict,
/// so another website can neither read it nor use it.
/// </summary>
public sealed class KeyOrSession(IOptionsMonitor<AuthenticationSchemeOptions> o, ILoggerFactory log, UrlEncoder enc, Companies companies, TimeProvider clock)
    : AuthenticationHandler<AuthenticationSchemeOptions>(o, log, enc)
{
    public const string Name = "billing", Cookie = "nb_session";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var caller = Context.RequestServices.GetRequiredService<Caller>();
        var now = clock.GetUtcNow();
        var header = Request.Headers.Authorization.ToString();
        if (header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            var key = header[7..].Trim();
            if (key.Split('_') is not ["nb", var code, _] || !await companies.ExistsAsync(code)) return AuthenticateResult.Fail("Unknown key.");
            await using var db = companies.Open(code);
            var hash = Secrets.Hash(key);
            var k = await db.Keys.AsNoTracking().SingleOrDefaultAsync(x => x.Hash == hash && x.RevokedAt == null);
            if (k is null) return AuthenticateResult.Fail("Unknown key.");
            if (k.LastUsedAt is null || now - k.LastUsedAt > TimeSpan.FromMinutes(5)) await db.Keys.Where(x => x.Id == k.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.LastUsedAt, now));
            (caller.Company, caller.Name, caller.Role, caller.BranchId) = (code, k.Name, Role.Software, k.BranchId);
            return Ok(caller);
        }
        if (Request.Cookies[Cookie]?.Split('.') is [var company, var token] && await companies.ExistsAsync(company))
        {
            await using var db = companies.Open(company);
            var hash = Secrets.Hash(token);
            var u = await (from s in db.Sessions join x in db.Users on s.UserId equals x.Id where s.Hash == hash && s.Expires > now && x.Active select x).AsNoTracking().SingleOrDefaultAsync();
            if (u is null) return AuthenticateResult.NoResult();
            (caller.Company, caller.Name, caller.Role, caller.UserId, caller.MustChange) = (company, u.Name, u.Role, u.Id, u.MustChange);
            return Ok(caller);
        }
        return AuthenticateResult.NoResult();
    }

    static AuthenticateResult Ok(Caller c) =>
        AuthenticateResult.Success(new(new ClaimsPrincipal(new ClaimsIdentity([new(ClaimTypes.Name, c.Name), new(ClaimTypes.Role, c.Role)], KeyOrSession.Name)), KeyOrSession.Name));
}

public static class Passwords
{
    public const int MaxFailed = 10;
    public static readonly TimeSpan LockFor = TimeSpan.FromMinutes(15);
    static readonly PasswordHasher<object> Hasher = new();
    static readonly object Who = new();
    /// <summary>Checked when the name is unknown, so a wrong name takes as long as a wrong password.</summary>
    public static readonly string Dummy = Hash(Guid.NewGuid().ToString());
    static readonly HashSet<string> Common = new(StringComparer.OrdinalIgnoreCase) { "password123", "1234567890", "qwertyuiop", "0123456789", "changeme123", "admin12345", "nepal12345", "kathmandu1" };

    public static string Hash(string password) => Hasher.HashPassword(Who, password);
    public static bool Matches(string hash, string password) => Hasher.VerifyHashedPassword(Who, hash, password) != PasswordVerificationResult.Failed;
    public static string? Problem(string? p, string username) =>
        p is null || p.Length < 10 ? "Use a password of at least 10 characters."
        : p.Length > 128 ? "Use a password of at most 128 characters."
        : Common.Contains(p) || p.Distinct().Count() < 4 || p.Contains(username, StringComparison.OrdinalIgnoreCase) ? "That password is too easy to guess." : null;
}

public record SignInRequest(string Company, string Username, string Password);
public record ChangePassword(string Current, string New);
public record CallerDto(string Name, string Role, bool MustChange);

public static class SignIn
{
    public const string RateLimit = "sign-in";
    static readonly TimeSpan Life = TimeSpan.FromHours(12);

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/session").WithTags("Sign-in").ExcludeFromDescription();

        g.MapPost("/", async (SignInRequest req, Companies companies, HttpContext http, TimeProvider clock) =>
        {
            var wrong = Results.Problem("The company, user name or password is wrong.", statusCode: 401);
            var (code, name, now) = (req.Company?.Trim().ToLowerInvariant(), req.Username?.Trim().ToLowerInvariant() ?? "", clock.GetUtcNow());
            if (!await companies.ExistsAsync(code)) { Passwords.Matches(Passwords.Dummy, req.Password ?? ""); return wrong; }
            await using var db = companies.Open(code!);
            var u = await db.Users.SingleOrDefaultAsync(x => x.Username == name);
            var ok = Passwords.Matches(u?.PasswordHash ?? Passwords.Dummy, req.Password ?? "");
            if (u is null) return wrong;
            if (u.LockedUntil > now) return Results.Problem("Too many wrong tries. Try again in 15 minutes.", statusCode: 429);
            if (!ok || !u.Active)
            {
                if (++u.Failed >= Passwords.MaxFailed) (u.Failed, u.LockedUntil) = (0, now + Passwords.LockFor);
                db.Log.Add(Audit.Entry(http, now, u.Name, "Sign-in failed"));
                await db.SaveChangesAsync();
                return wrong;
            }
            (u.Failed, u.LockedUntil) = (0, null);
            await db.Sessions.Where(s => s.Expires < now).ExecuteDeleteAsync();
            var token = Secrets.NewToken();
            db.Sessions.Add(new Session { Hash = Secrets.Hash(token), UserId = u.Id, Expires = now + Life });
            db.Log.Add(Audit.Entry(http, now, u.Name, "Signed in"));
            await db.SaveChangesAsync();
            http.Response.Cookies.Append(KeyOrSession.Cookie, $"{code}.{token}", new CookieOptions { HttpOnly = true, Secure = http.Request.IsHttps, SameSite = SameSiteMode.Strict, Expires = now + Life, Path = "/" });
            return Results.Ok(new CallerDto(u.Name, u.Role, u.MustChange));
        }).RequireRateLimiting(RateLimit);

        g.MapGet("/", (Caller me) => new CallerDto(me.Name, me.Role, me.MustChange)).RequireAuthorization();

        g.MapDelete("/", async (HttpContext http, Companies companies) =>
        {
            if (http.Request.Cookies[KeyOrSession.Cookie]?.Split('.') is [var code, var token] && await companies.ExistsAsync(code))
            {
                await using var db = companies.Open(code);
                var hash = Secrets.Hash(token);
                await db.Sessions.Where(s => s.Hash == hash).ExecuteDeleteAsync();
            }
            http.Response.Cookies.Delete(KeyOrSession.Cookie);
            return Results.NoContent();
        });

        g.MapPut("/password", async (ChangePassword req, Caller me, BillingDb db, HttpContext http, TimeProvider clock) =>
        {
            if (me.UserId is not int id) return Results.Forbid();
            var u = await db.Users.SingleAsync(x => x.Id == id);
            if (u.LockedUntil > clock.GetUtcNow()) return Results.Problem("Too many wrong tries. Try again in 15 minutes.", statusCode: 429);
            if (!Passwords.Matches(u.PasswordHash, req.Current ?? ""))
            {
                if (++u.Failed >= Passwords.MaxFailed) (u.Failed, u.LockedUntil) = (0, clock.GetUtcNow() + Passwords.LockFor);
                await db.SaveChangesAsync();
                return Results.Problem("Your current password is wrong.", statusCode: 400);
            }
            if (req.New == req.Current) return Results.Problem("Choose a new password.", statusCode: 400);
            if (Passwords.Problem(req.New, u.Username) is { } why) return Results.Problem(why, statusCode: 400);
            (u.PasswordHash, u.MustChange, u.Failed) = (Passwords.Hash(req.New), false, 0);
            // Every other browser signed in as this person is signed out.
            var mine = Secrets.Hash(http.Request.Cookies[KeyOrSession.Cookie]!.Split('.')[1]);
            await db.Sessions.Where(s => s.UserId == id && s.Hash != mine).ExecuteDeleteAsync();
            db.Log.Add(Audit.Entry(http, clock.GetUtcNow(), u.Name, "Changed their password"));
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).RequireAuthorization().RequireRateLimiting(RateLimit);
    }

    /// <summary>Signed in, in one of these roles, and past the first change of password.</summary>
    public static RouteHandlerBuilder For(this RouteHandlerBuilder b, params string[] roles) => b.RequireAuthorization().AddEndpointFilter(async (ctx, next) =>
    {
        var me = ctx.HttpContext.RequestServices.GetRequiredService<Caller>();
        if (me.MustChange) return Results.Problem("Change your password first.", statusCode: 403);
        if (!roles.Contains(me.Role)) return Results.Problem("Your sign-in can't do this.", statusCode: 403);
        try { return await next(ctx); }
        catch (BillProblem p) { return Results.Problem(p.Message, statusCode: p.Status); }
    });
}

public static class Audit
{
    public static LogEntry Entry(HttpContext http, DateTimeOffset at, string who, string what) =>
        new() { At = at, Who = who, What = what.Length > 500 ? what[..500] : what, Address = http.Connection.RemoteIpAddress?.ToString() };
}
