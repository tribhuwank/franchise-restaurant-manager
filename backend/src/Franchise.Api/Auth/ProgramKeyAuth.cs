using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Franchise.Api.Auth;

/// <summary>
/// Lets another program (a hotel system, an online shop, the billing part of someone else's software) use the modules without a person signing in.
/// It sends <c>Authorization: Bearer ngk_…</c>. Behind the key is an <see cref="AppUser"/> with a role and an outlet, so every
/// rule about who may do what, and the audit log, work the same as for a person.
/// </summary>
public sealed class ProgramKeyAuth(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory log, UrlEncoder encoder, AppDb db, TimeProvider clock)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, log, encoder)
{
    public const string SchemeName = "ProgramKey";
    public const string Prefix = "ngk_";

    /// <summary>What a key never reaches, whatever its role: accounts, other keys and the whole database in one file.</summary>
    static readonly string[] PeopleOnly = ["/api/auth", "/api/users", "/api/program-keys", "/api/export"];

    /// <summary>Which way of signing in a request uses. Everything that isn't a key is a person's token.</summary>
    public static string Pick(HttpContext http) =>
        http.Request.Headers.Authorization.ToString().StartsWith("Bearer " + Prefix, StringComparison.OrdinalIgnoreCase) ? SchemeName : JwtBearerDefaults.AuthenticationScheme;

    public static string NewKey() => Prefix + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

    /// <summary>The key is 256 random bits, so a plain hash is enough: there is nothing to guess.</summary>
    public static string Hash(string key) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)));

    public static bool Refused(HttpContext http) =>
        http.User.HasClaim(Claims.Program, "1") && PeopleOnly.Any(p => http.Request.Path.StartsWithSegments(p));

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var hash = Hash(Request.Headers.Authorization.ToString()["Bearer ".Length..].Trim());
        // The database is the current restaurant's, so a key only works at the restaurant that made it.
        if (await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.KeyHash == hash && u.Active) is not { } user) return AuthenticateResult.Fail("Unknown or switched-off key.");
        var now = clock.GetUtcNow();
        // Once every ten minutes is enough to see whether a key is still in use.
        if (user.KeyUsedAt is null || now - user.KeyUsedAt > TimeSpan.FromMinutes(10))
            await db.Users.Where(u => u.Id == user.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.KeyUsedAt, now));
        var claims = new List<Claim>
        {
            new("sub", user.Id.ToString()), new("unique_name", user.Username), new(Claims.DisplayName, user.DisplayName), new("role", user.Role), new(Claims.Program, "1"),
        };
        if (user.OutletId is int o) claims.Add(new(Claims.OutletId, o.ToString()));
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName, "unique_name", "role")), SchemeName));
    }
}
