using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Platform;

/// <param name="Code">With two-step sign-in: the 6-digit code from the authenticator app, or a recovery code.</param>
public record LoginRequest(string Username, string Password, string? Code = null);
public record UserDto(int Id, string Username, string DisplayName, string Role, int? OutletId, bool Active, bool MustChangePassword, string? Phone = null, bool TwoStep = false);
public record LoginResponse(string Token, DateTimeOffset ExpiresAt, UserDto User);
public record CreateUser(string Username, string DisplayName, string Password, string Role, int? OutletId, string? Phone = null);
public record SetPhone(string? Phone);
public record SetActive(bool Active);
public record SetRole(string Role);
public record SetPassword(string Password);
public record ChangePassword(string CurrentPassword, string NewPassword);
public record ResetWithCode(string Username, string Code, string NewPassword);
public record ResetCodeDto(string Code, DateTimeOffset ExpiresAt);

public static class AuthEndpoints
{
    public const string LoginRateLimit = "login";
    public const int MinPasswordLength = Passwords.MinLength;

    /// <summary>Digits only (a leading + kept), 10 to 15 of them, or nothing.</summary>
    static string? CleanPhone(string? p)
    {
        if (string.IsNullOrWhiteSpace(p)) return null;
        var t = p.Trim();
        var digits = new string(t.Where(char.IsAsciiDigit).ToArray());
        return digits.Length is >= 10 and <= 15 ? (t.StartsWith('+') ? "+" : "") + digits : null;
    }

    public static UserDto ToDto(AppUser u) => new(u.Id, u.Username, u.DisplayName, u.Role, u.OutletId, u.Active, u.MustChangePassword, u.Phone, u.TwoStepAt is not null);

    public static void Map(IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/auth").WithTags("Auth");

        auth.MapPost("/login", async (LoginRequest req, AppDb db, IPasswordHasher<AppUser> hasher, TokenIssuer tokens, TimeProvider clock, Secrets secrets, HttpContext http) =>
        {
            var name = (req.Username ?? "").Trim().ToLowerInvariant();
            var user = await db.Users.SingleOrDefaultAsync(u => u.Username == name);
            var now = clock.GetUtcNow();
            var wrong = Results.Problem("Wrong username or password.", statusCode: StatusCodes.Status401Unauthorized);
            if (user is null)
            {
                // Same answer, and about the same time, for an unknown name.
                hasher.VerifyHashedPassword(new AppUser { Username = "", DisplayName = "", Role = "", PasswordHash = "" }, Passwords.DummyHash, req.Password ?? "");
                await Audit.SignInFailedAsync(http, null, "no user with that name");
                return wrong;
            }
            async Task FailAsync(string why)
            {
                int failed = user.FailedLogins; DateTimeOffset? until = user.LockedUntil;
                Passwords.Failed(ref failed, ref until, now);
                (user.FailedLogins, user.LockedUntil) = (failed, until);
                await db.SaveChangesAsync();
                await Audit.SignInFailedAsync(http, user, until > now ? $"{why}, locked for 15 minutes" : why);
            }
            if (user.LockedUntil > now)
                return Results.Problem("Too many wrong passwords. Try again in 15 minutes, or ask your manager for a reset code.", statusCode: StatusCodes.Status429TooManyRequests);
            if (!user.Active || string.IsNullOrEmpty(req.Password) || hasher.VerifyHashedPassword(user, user.PasswordHash, req.Password) == PasswordVerificationResult.Failed)
            {
                await FailAsync(user.Active ? "wrong password" : "account is disabled");
                return wrong;
            }
            // The password is right. With two-step sign-in on, that alone isn't enough; wrong codes count towards the same lock.
            if (user.TwoStepAt is not null)
            {
                if (string.IsNullOrWhiteSpace(req.Code)) return TwoStep.AskForCode("Enter the 6-digit code from your authenticator app.");
                if (!TwoStep.Use(user, secrets, req.Code, now))
                {
                    await FailAsync("wrong two-step code");
                    return TwoStep.AskForCode("That code is wrong or was used already. Wait for the next one, or use a recovery code.");
                }
                await db.SaveChangesAsync();
            }
            if (user.FailedLogins > 0 || user.LockedUntil is not null) { user.FailedLogins = 0; user.LockedUntil = null; await db.SaveChangesAsync(); }
            var (token, expires) = tokens.Issue(user);
            return Results.Ok(new LoginResponse(token, expires, ToDto(user)));
        }).AllowAnonymous().RequireRateLimiting(LoginRateLimit);

        // Signed-in users change their own password. Every other device signed in as them is signed out.
        auth.MapPost("/password", async (ChangePassword req, HttpContext http, AppDb db, IPasswordHasher<AppUser> hasher, TokenIssuer tokens) =>
        {
            var user = await db.Users.FindAsync(http.User.UserId());
            if (user is null) return Results.Unauthorized();
            if (string.IsNullOrEmpty(req.CurrentPassword) || hasher.VerifyHashedPassword(user, user.PasswordHash, req.CurrentPassword) == PasswordVerificationResult.Failed)
                return Results.Problem("Your current password is wrong.", statusCode: StatusCodes.Status400BadRequest);
            if (req.NewPassword == req.CurrentPassword) return Results.Problem("Pick a password you haven't just used.", statusCode: StatusCodes.Status400BadRequest);
            if (Passwords.Problem(req.NewPassword, user.Username) is { } problem) return Results.Problem(problem, statusCode: StatusCodes.Status400BadRequest);
            SetNewPassword(user, req.NewPassword, hasher, mustChange: false);
            await db.SaveChangesAsync();
            var (token, expires) = tokens.Issue(user);
            return Results.Ok(new LoginResponse(token, expires, ToDto(user)));
        }).RequireAuthorization().RequireRateLimiting(LoginRateLimit);

        // Forgot password: a manager or head office reads out a one-time code, and the user picks a new password with it.
        auth.MapPost("/reset", async (ResetWithCode req, AppDb db, IPasswordHasher<AppUser> hasher, TokenIssuer tokens, TimeProvider clock) =>
        {
            var name = (req.Username ?? "").Trim().ToLowerInvariant();
            var user = await db.Users.SingleOrDefaultAsync(u => u.Username == name);
            var wrong = Results.Problem("That code is wrong or has expired. Ask your manager for a new one.", statusCode: StatusCodes.Status400BadRequest);
            if (user is null || !user.Active || user.ResetCodeHash is null || user.ResetCodeExpires < clock.GetUtcNow()) return wrong;
            var code = new string((req.Code ?? "").Where(char.IsAsciiDigit).ToArray());
            if (hasher.VerifyHashedPassword(user, user.ResetCodeHash, code) == PasswordVerificationResult.Failed)
            {
                // A few tries only, then the code is gone.
                if (++user.ResetAttempts >= Passwords.ResetCodeTries) { user.ResetCodeHash = null; user.ResetCodeExpires = null; }
                await db.SaveChangesAsync();
                return wrong;
            }
            if (Passwords.Problem(req.NewPassword, user.Username) is { } problem) return Results.Problem(problem, statusCode: StatusCodes.Status400BadRequest);
            SetNewPassword(user, req.NewPassword, hasher, mustChange: false);
            await db.SaveChangesAsync();
            // A reset code replaces the password, not the second step.
            if (user.TwoStepAt is not null) return TwoStep.AskForCode("Your new password is saved. Now sign in with it and the code from your authenticator app.");
            var (token, expires) = tokens.Issue(user);
            return Results.Ok(new LoginResponse(token, expires, ToDto(user)));
        }).AllowAnonymous().RequireRateLimiting(LoginRateLimit);

        auth.MapGet("/me", async (HttpContext http, AppDb db) =>
            await db.Users.FindAsync(http.User.UserId()) is { } u ? Results.Ok(ToDto(u)) : Results.Unauthorized())
            .RequireAuthorization();

        var users = app.MapGroup("/api/users").WithTags("Users").RequireAuthorization(p => p.RequireRole([.. Roles.HeadOfficeRoles, Roles.Manager]));
        // Other programs' keys are rows here too, but not people: they have their own page, and no password or reset code may open one.
        users.AddEndpointFilter(async (ctx, next) =>
            int.TryParse(ctx.HttpContext.GetRouteValue("id")?.ToString(), out var id)
            && await ctx.HttpContext.RequestServices.GetRequiredService<AppDb>().Users.AnyAsync(u => u.Id == id && u.KeyHash != null) ? Results.NotFound() : await next(ctx));

        users.MapGet("/", async (HttpContext http, AppDb db) =>
        {
            var q = db.Users.Where(u => u.KeyHash == null);
            if (!Roles.IsHeadOffice(http.User.Role())) q = q.Where(u => u.OutletId == http.User.OutletId());
            return (await q.OrderBy(u => u.OutletId).ThenBy(u => u.Role).ThenBy(u => u.Username).ToListAsync()).Select(ToDto);
        });

        users.MapPost("/", async (CreateUser req, HttpContext http, AppDb db, IPasswordHasher<AppUser> hasher, TimeProvider clock) =>
        {
            var errors = new List<string>();
            var username = (req.Username ?? "").Trim().ToLowerInvariant();
            if (username.Length is < 3 or > 64 || !username.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-' or '@'))
                errors.Add("Username must be 3 to 64 letters, digits, dots, dashes, underscores or @.");
            if (string.IsNullOrWhiteSpace(req.DisplayName)) errors.Add("A display name is required.");
            if (Passwords.Problem(req.Password, username) is { } weak) errors.Add(weak);
            if (!Roles.All.Contains(req.Role)) errors.Add($"Role must be one of: {string.Join(", ", Roles.All)}.");
            if (Roles.OutletStaff.Contains(req.Role) && req.OutletId is null) errors.Add("Outlet staff need an outlet.");
            if (Roles.HeadOfficeRoles.Contains(req.Role) && req.OutletId is not null) errors.Add("Head office users don't belong to an outlet.");
            if (errors.Count > 0) return Results.ValidationProblem(new Dictionary<string, string[]> { ["user"] = [.. errors] });

            if (!CanManage(http, req.Role, req.OutletId)) return Results.Forbid();
            if (req.OutletId is int o && !await db.Outlets.AnyAsync(x => x.Id == o)) return Results.BadRequest("Unknown outlet.");
            if (await db.Users.AnyAsync(u => u.Username == username)) return Results.Conflict("That username is taken.");

            var user = new AppUser { Username = username, DisplayName = req.DisplayName.Trim(), PasswordHash = "", Role = req.Role,
                OutletId = req.OutletId, CreatedAt = clock.GetUtcNow(), Phone = CleanPhone(req.Phone) };
            user.PasswordHash = hasher.HashPassword(user, req.Password!);
            user.MustChangePassword = true; // the person who made the account knows it
            db.Users.Add(user);
            await db.SaveChangesAsync();
            return Results.Created($"/api/users/{user.Id}", ToDto(user));
        });

        users.MapPut("/{id:int}/phone", async (int id, SetPhone req, HttpContext http, AppDb db) =>
        {
            var user = await db.Users.FindAsync(id);
            if (user is null) return Results.NotFound();
            if (!CanManage(http, user.Role, user.OutletId) && user.Id != http.User.UserId()) return Results.Forbid();
            if (!string.IsNullOrWhiteSpace(req.Phone) && CleanPhone(req.Phone) is null) return Results.BadRequest("Enter a mobile number with 10 to 15 digits.");
            user.Phone = CleanPhone(req.Phone);
            await db.SaveChangesAsync();
            return Results.Ok(ToDto(user));
        });

        // Someone moves to another job at the outlet, for example from cashier to table manager. They keep their username and password.
        users.MapPut("/{id:int}/role", async (int id, SetRole req, HttpContext http, AppDb db) =>
        {
            var user = await db.Users.FindAsync(id);
            if (user is null) return Results.NotFound();
            if (user.Id == http.User.UserId()) return Results.BadRequest("You can't change your own role.");
            if (!Roles.OutletStaff.Contains(req.Role) || !Roles.OutletStaff.Contains(user.Role)) return Results.BadRequest($"The role must be one of: {string.Join(", ", Roles.OutletStaff)}.");
            // Both the job they have and the one they get must be this person's to give.
            if (!CanManage(http, user.Role, user.OutletId) || !CanManage(http, req.Role, user.OutletId)) return Results.Forbid();
            if (user.Role == req.Role) return Results.Ok(ToDto(user));
            // Riders' deliveries, cash and pay are listed by role, so nothing may be left open.
            if (user.Role == Roles.Rider && await db.DeliveryJobs.AnyAsync(j => j.RiderId == id
                && (j.Status == DeliveryStatus.Assigned || j.Status == DeliveryStatus.OnTheWay || (j.CashCollected > 0 && j.CashHandedInAt == null) || (j.FinishedAt != null && j.RiderPay + j.Tip > 0 && j.PayoutId == null))))
                return Results.Conflict("This rider still has a delivery, cash to hand in or pay to collect. Settle that first.");
            http.AuditNote($"{user.Username}: {user.Role} to {req.Role}");
            user.Role = req.Role;
            user.SecurityStamp = Guid.NewGuid(); // open sessions still carry the old role
            await db.SaveChangesAsync();
            return Results.Ok(ToDto(user));
        });

        users.MapPut("/{id:int}/active", async (int id, SetActive req, HttpContext http, AppDb db) =>
        {
            var user = await db.Users.FindAsync(id);
            if (user is null) return Results.NotFound();
            if (!CanManage(http, user.Role, user.OutletId)) return Results.Forbid();
            if (user.Id == http.User.UserId()) return Results.BadRequest("You can't disable your own account.");
            user.Active = req.Active;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        users.MapPut("/{id:int}/password", async (int id, SetPassword req, HttpContext http, AppDb db, IPasswordHasher<AppUser> hasher) =>
        {
            var user = await db.Users.FindAsync(id);
            if (user is null) return Results.NotFound();
            if (!CanManage(http, user.Role, user.OutletId)) return Results.Forbid();
            if (Passwords.Problem(req.Password, user.Username) is { } problem) return Results.BadRequest(problem);
            // Someone else chose it, so the user must replace it at their next sign-in. Their open sessions end now.
            SetNewPassword(user, req.Password, hasher, mustChange: user.Id != http.User.UserId());
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        // For someone who lost their phone and recovery codes. Check it's really them first: this and a reset code together let anyone in.
        users.MapPost("/{id:int}/two-step-off", async (int id, HttpContext http, AppDb db) =>
        {
            var user = await db.Users.FindAsync(id);
            if (user is null) return Results.NotFound();
            if (user.Id == http.User.UserId()) return Results.BadRequest("Turn it off from your own account, with a code.");
            if (!CanManage(http, user.Role, user.OutletId)) return Results.Forbid();
            TwoStep.Clear(user);
            await db.SaveChangesAsync();
            http.AuditNote($"for {user.Username}");
            return Results.Ok(ToDto(user));
        });

        users.MapPost("/{id:int}/reset-code", async (int id, HttpContext http, AppDb db, IPasswordHasher<AppUser> hasher, TimeProvider clock) =>
        {
            var user = await db.Users.FindAsync(id);
            if (user is null) return Results.NotFound();
            if (user.Id == http.User.UserId()) return Results.BadRequest("Change your own password from your account instead.");
            if (!CanManage(http, user.Role, user.OutletId)) return Results.Forbid();
            if (!user.Active) return Results.BadRequest("This account is disabled. Turn it back on first.");
            var code = Passwords.NewResetCode();
            user.ResetCodeHash = hasher.HashPassword(user, code);
            user.ResetCodeExpires = clock.GetUtcNow() + Passwords.ResetCodeLife;
            user.ResetAttempts = 0;
            await db.SaveChangesAsync();
            return Results.Ok(new ResetCodeDto(code, user.ResetCodeExpires.Value));
        });
    }

    static void SetNewPassword(AppUser user, string password, IPasswordHasher<AppUser> hasher, bool mustChange)
    {
        user.PasswordHash = hasher.HashPassword(user, password);
        user.MustChangePassword = mustChange;
        user.SecurityStamp = Guid.NewGuid();
        user.ResetCodeHash = null;
        user.ResetCodeExpires = null;
        user.ResetAttempts = 0;
        user.FailedLogins = 0;
        user.LockedUntil = null;
    }

    /// <summary>
    /// The owner manages everyone. Head office manages outlet staff and other head office users, but not the owner.
    /// A manager manages cashiers, cooks, table managers, riders and the front desk at their own outlet.
    /// </summary>
    static bool CanManage(HttpContext http, string targetRole, int? targetOutlet) => http.User.Role() switch
    {
        Roles.Owner => true,
        Roles.HeadOffice => targetRole != Roles.Owner,
        Roles.Manager => targetRole is Roles.Cashier or Roles.Cook or Roles.TableManager or Roles.Rider or Roles.FrontDesk && targetOutlet == http.User.OutletId(),
        _ => false,
    };
}
