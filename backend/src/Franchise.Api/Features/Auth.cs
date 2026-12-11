using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Features;

public record LoginRequest(string Username, string Password);
public record UserDto(int Id, string Username, string DisplayName, string Role, int? OutletId, bool Active);
public record LoginResponse(string Token, DateTimeOffset ExpiresAt, UserDto User);
public record CreateUser(string Username, string DisplayName, string Password, string Role, int? OutletId);
public record SetActive(bool Active);
public record SetPassword(string Password);

public static class AuthEndpoints
{
    public const string LoginRateLimit = "login";
    public const int MinPasswordLength = 8;

    public static UserDto ToDto(AppUser u) => new(u.Id, u.Username, u.DisplayName, u.Role, u.OutletId, u.Active);

    public static void Map(IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/auth").WithTags("Auth");

        auth.MapPost("/login", async (LoginRequest req, AppDb db, IPasswordHasher<AppUser> hasher, TokenIssuer tokens) =>
        {
            var name = (req.Username ?? "").Trim().ToLowerInvariant();
            var user = await db.Users.SingleOrDefaultAsync(u => u.Username == name);
            // Same answer for an unknown name, a wrong password or a disabled account.
            if (user is null || !user.Active || string.IsNullOrEmpty(req.Password)
                || hasher.VerifyHashedPassword(user, user.PasswordHash, req.Password) == PasswordVerificationResult.Failed)
                return Results.Problem("Wrong username or password.", statusCode: StatusCodes.Status401Unauthorized);
            var (token, expires) = tokens.Issue(user);
            return Results.Ok(new LoginResponse(token, expires, ToDto(user)));
        }).AllowAnonymous().RequireRateLimiting(LoginRateLimit);

        auth.MapGet("/me", async (HttpContext http, AppDb db) =>
            await db.Users.FindAsync(http.User.UserId()) is { } u ? Results.Ok(ToDto(u)) : Results.Unauthorized())
            .RequireAuthorization();

        var users = app.MapGroup("/api/users").WithTags("Users").RequireAuthorization(p => p.RequireRole([.. Roles.HeadOfficeRoles, Roles.Manager]));

        users.MapGet("/", async (HttpContext http, AppDb db) =>
        {
            var q = db.Users.AsQueryable();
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
            if ((req.Password ?? "").Length < MinPasswordLength) errors.Add($"Password must be at least {MinPasswordLength} characters.");
            if (!Roles.All.Contains(req.Role)) errors.Add($"Role must be one of: {string.Join(", ", Roles.All)}.");
            if (Roles.OutletRoles.Contains(req.Role) && req.OutletId is null) errors.Add("Outlet staff need an outlet.");
            if (Roles.HeadOfficeRoles.Contains(req.Role) && req.OutletId is not null) errors.Add("Head office users don't belong to an outlet.");
            if (errors.Count > 0) return Results.ValidationProblem(new Dictionary<string, string[]> { ["user"] = [.. errors] });

            if (!CanManage(http, req.Role, req.OutletId)) return Results.Forbid();
            if (req.OutletId is int o && !await db.Outlets.AnyAsync(x => x.Id == o)) return Results.BadRequest("Unknown outlet.");
            if (await db.Users.AnyAsync(u => u.Username == username)) return Results.Conflict("That username is taken.");

            var user = new AppUser { Username = username, DisplayName = req.DisplayName.Trim(), PasswordHash = "", Role = req.Role,
                OutletId = req.OutletId, CreatedAt = clock.GetUtcNow() };
            user.PasswordHash = hasher.HashPassword(user, req.Password!);
            db.Users.Add(user);
            await db.SaveChangesAsync();
            return Results.Created($"/api/users/{user.Id}", ToDto(user));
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
            if ((req.Password ?? "").Length < MinPasswordLength) return Results.BadRequest($"Password must be at least {MinPasswordLength} characters.");
            user.PasswordHash = hasher.HashPassword(user, req.Password!);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
    }

    /// <summary>
    /// The owner manages everyone. Head office manages outlet staff and other head office users, but not the owner.
    /// A manager manages cashiers and cooks at their own outlet.
    /// </summary>
    static bool CanManage(HttpContext http, string targetRole, int? targetOutlet) => http.User.Role() switch
    {
        Roles.Owner => true,
        Roles.HeadOffice => targetRole != Roles.Owner,
        Roles.Manager => targetRole is Roles.Cashier or Roles.Cook && targetOutlet == http.User.OutletId(),
        _ => false,
    };
}
