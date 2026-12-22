using System.Security.Cryptography;
using System.Text;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Platform;

public record TwoStepState(bool On, DateTimeOffset? Since, int RecoveryCodesLeft);
public record TwoStepStart(string Password);
/// <param name="Uri">What the QR code for the authenticator app says.</param>
public record TwoStepKey(string Key, string Uri);
public record TwoStepConfirm(string Code);
public record TwoStepCodes(IReadOnlyList<string> RecoveryCodes, string Token, DateTimeOffset ExpiresAt, UserDto User);
public record TwoStepOff(string Password, string Code);

/// <summary>
/// Two-step sign-in: after the password, a 6-digit code from a free authenticator app. A stolen or guessed password is then not enough.
/// Each person switches it on for themselves. Eight recovery codes, shown once, get them in if the phone is lost.
/// </summary>
public static class TwoStep
{
    public const int RecoveryCount = 8;
    /// <summary>Marks the "now type your code" answer, so the apps can show the box for it.</summary>
    public const string NeedCode = "two-step-code";

    public static IResult AskForCode(string text) =>
        Results.Problem(text, statusCode: StatusCodes.Status401Unauthorized, extensions: new Dictionary<string, object?> { ["need"] = NeedCode });

    static string Hash(string recovery) => Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(recovery)));

    /// <summary>10 letters and digits (50 bits), without look-alikes, as "ABCDE-FGHJK".</summary>
    static string NewRecovery() => RandomNumberGenerator.GetString("ABCDEFGHJKLMNPQRSTUVWXYZ23456789", 10).Insert(5, "-");

    /// <summary>Checks a code from the app, or uses up a recovery code. The caller saves.</summary>
    public static bool Use(AppUser user, Secrets secrets, string? code, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(code) || secrets.Reveal(user.TwoStepKey) is not { } key) return false;
        if (Totp.Match(Convert.FromBase64String(key), code, now, user.TwoStepLast) is { } step)
        {
            user.TwoStepLast = step;
            return true;
        }
        var typed = new string(code.Where(char.IsAsciiLetterOrDigit).ToArray()).ToUpperInvariant();
        if (typed.Length != 10) return false;
        var hash = Hash(typed);
        var left = (user.RecoveryHashes ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (!left.Remove(hash)) return false;
        user.RecoveryHashes = string.Join(',', left);
        return true;
    }

    public static void Clear(AppUser user) => (user.TwoStepKey, user.TwoStepAt, user.TwoStepLast, user.RecoveryHashes) = (null, null, 0, null);

    static TwoStepState State(AppUser u) => new(u.TwoStepAt is not null, u.TwoStepAt, (u.RecoveryHashes ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Length);

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/auth/two-step").WithTags("Auth").RequireAuthorization().RequireRateLimiting(AuthEndpoints.LoginRateLimit);

        static bool Right(AppUser u, string? password, IPasswordHasher<AppUser> hasher) =>
            !string.IsNullOrEmpty(password) && hasher.VerifyHashedPassword(u, u.PasswordHash, password) != PasswordVerificationResult.Failed;
        static IResult Bad(string text) => Results.Problem(text, statusCode: StatusCodes.Status400BadRequest);

        g.MapGet("/", async (HttpContext http, AppDb db) => await db.Users.FindAsync(http.User.UserId()) is { } u ? Results.Ok(State(u)) : Results.Unauthorized());

        // Step 1: a new key for the authenticator app. Nothing changes at sign-in until a code from it has been typed back.
        g.MapPost("/start", async (TwoStepStart req, HttpContext http, AppDb db, IPasswordHasher<AppUser> hasher, Secrets secrets) =>
        {
            var u = (await db.Users.FindAsync(http.User.UserId()))!;
            if (!Right(u, req.Password, hasher)) return Bad("Your password is wrong.");
            if (u.TwoStepAt is not null) return Results.Conflict("Two-step sign-in is already on.");
            var key = Totp.NewSecret();
            u.TwoStepKey = secrets.Protect(Convert.ToBase64String(key));
            await db.SaveChangesAsync();
            var text = Totp.Base32(key);
            var issuer = Uri.EscapeDataString(Brand.Name);
            return Results.Ok(new TwoStepKey(text, $"otpauth://totp/{issuer}:{Uri.EscapeDataString(u.Username)}?secret={text}&issuer={issuer}"));
        });

        g.MapPost("/confirm", async (TwoStepConfirm req, HttpContext http, AppDb db, Secrets secrets, TokenIssuer tokens, TimeProvider clock) =>
        {
            var u = (await db.Users.FindAsync(http.User.UserId()))!;
            if (u.TwoStepAt is not null) return Results.Conflict("Two-step sign-in is already on.");
            if (secrets.Reveal(u.TwoStepKey) is not { } key) return Bad("Start again to get a new key.");
            if (Totp.Match(Convert.FromBase64String(key), req.Code, clock.GetUtcNow(), 0) is not { } step)
                return Bad("That code isn't right. Check the phone's time is set automatically, then type the newest code.");
            var codes = Enumerable.Range(0, RecoveryCount).Select(_ => NewRecovery()).ToList();
            (u.TwoStepAt, u.TwoStepLast, u.RecoveryHashes) = (clock.GetUtcNow(), step, string.Join(',', codes.Select(c => Hash(c.Replace("-", "")))));
            // Anyone already signed in with just the password is signed out.
            u.SecurityStamp = Guid.NewGuid();
            await db.SaveChangesAsync();
            var (token, expires) = tokens.Issue(u);
            return Results.Ok(new TwoStepCodes(codes, token, expires, AuthEndpoints.ToDto(u)));
        });

        g.MapPost("/off", async (TwoStepOff req, HttpContext http, AppDb db, IPasswordHasher<AppUser> hasher, Secrets secrets, TimeProvider clock) =>
        {
            var u = (await db.Users.FindAsync(http.User.UserId()))!;
            if (u.TwoStepAt is null) return Results.Ok(State(u));
            if (!Right(u, req.Password, hasher) || !Use(u, secrets, req.Code, clock.GetUtcNow())) return Bad("The password or the code is wrong.");
            Clear(u);
            await db.SaveChangesAsync();
            return Results.Ok(State(u));
        });
    }

    /// <summary>
    /// On the server, for an owner who lost both phone and recovery codes: <c>dotnet Franchise.Api.dll two-step-off &lt;username&gt;</c>.
    /// </summary>
    public static async Task<int> TurnOffAsync(IServiceProvider services, string[] args, TextWriter output)
    {
        if (args.Length != 1) { await output.WriteLineAsync("Usage: two-step-off <username>"); return 2; }
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var name = args[0].Trim().ToLowerInvariant();
        if (await db.Users.SingleOrDefaultAsync(u => u.Username == name) is not { } user) { await output.WriteLineAsync("No user with that name."); return 1; }
        Clear(user);
        await db.SaveChangesAsync();
        await output.WriteLineAsync($"Two-step sign-in is off for '{name}'. They sign in with their password and can switch it on again.");
        return 0;
    }
}
