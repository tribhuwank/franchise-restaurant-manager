using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Franchise.Api.Domain;
using Microsoft.IdentityModel.Tokens;

namespace Franchise.Api.Auth;

public sealed class JwtOptions
{
    public string Issuer { get; set; } = "franchise-api";
    public string Audience { get; set; } = "franchise-apps";
    /// <summary>At least 32 characters. Set it from a secret store outside Development.</summary>
    public string Key { get; set; } = "";
    /// <summary>Long enough to cover a shift.</summary>
    public int Hours { get; set; } = 12;

    public SymmetricSecurityKey SigningKey()
    {
        if (Encoding.UTF8.GetByteCount(Key) < 32) throw new InvalidOperationException("Jwt:Key must be set to at least 32 characters.");
        return new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Key));
    }
}

public sealed class TokenIssuer(JwtOptions options, TimeProvider clock)
{
    public (string Token, DateTimeOffset Expires) Issue(AppUser user)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.UniqueName, user.Username),
            new(Claims.DisplayName, user.DisplayName),
            new("role", user.Role),
            new(Claims.SecurityStamp, user.SecurityStamp.ToString()),
        };
        if (user.MustChangePassword) claims.Add(new(Claims.MustChangePassword, "1"));
        if (Hosting.CurrentRestaurant.Value is { IsMain: false } r) claims.Add(new(Claims.Restaurant, r.Slug));
        if (user.OutletId is int o) claims.Add(new(Claims.OutletId, o.ToString()));
        var now = clock.GetUtcNow();
        var expires = now.AddHours(options.Hours);
        var token = new JwtSecurityToken(options.Issuer, options.Audience, claims, now.UtcDateTime, expires.UtcDateTime,
            new SigningCredentials(options.SigningKey(), SecurityAlgorithms.HmacSha256));
        return (new JwtSecurityTokenHandler().WriteToken(token), expires);
    }
}
