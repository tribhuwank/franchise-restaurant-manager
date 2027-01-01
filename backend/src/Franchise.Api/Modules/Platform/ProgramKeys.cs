using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Platform;

public record ProgramKeyDto(int Id, string Name, string Role, int? OutletId, bool Active, DateTimeOffset CreatedAt, DateTimeOffset? LastUsedAt, string Hint);
public record NewProgramKey(string Name, string Role, int? OutletId);
/// <param name="Key">Shown once. Only its hash is kept.</param>
public record ProgramKeyMade(string Key, ProgramKeyDto Program);

/// <summary>Keys for other software that uses these modules (<see cref="ProgramKeyAuth"/>). Head office gives them out and takes them back.</summary>
public static class ProgramKeys
{
    public static readonly string[] AllowedRoles = [Roles.Manager, Roles.Cashier, Roles.TableManager, Roles.FrontDesk, Roles.HeadOffice];

    static ProgramKeyDto ToDto(AppUser u) => new(u.Id, u.DisplayName, u.Role, u.OutletId, u.Active, u.CreatedAt, u.KeyUsedAt, u.KeyHint ?? "");

    public static void Map(IEndpointRouteBuilder app)
    {
        var keys = app.MapGroup("/api/program-keys").WithTags("Program keys").RequireAuthorization(Access.HeadOfficePolicy);

        keys.MapGet("/", async (AppDb db) =>
            (await db.Users.Where(u => u.KeyHash != null).OrderByDescending(u => u.Id).ToListAsync()).Select(ToDto));

        keys.MapPost("/", async (NewProgramKey req, HttpContext http, AppDb db, TimeProvider clock) =>
        {
            var name = (req.Name ?? "").Trim();
            if (name.Length is < 2 or > 60) return Results.BadRequest("Give the program a name of 2 to 60 letters, such as \"Hotel booking system\".");
            if (!AllowedRoles.Contains(req.Role)) return Results.BadRequest($"The role must be one of: {string.Join(", ", AllowedRoles)}.");
            var office = Roles.IsHeadOffice(req.Role);
            // A head office key reaches every outlet, so only the owner makes one.
            if (office && http.User.Role() != Roles.Owner) return Results.Forbid();
            if (office != req.OutletId is null) return Results.BadRequest(office ? "A head office key isn't for one outlet." : "Pick the outlet this key is for.");
            if (req.OutletId is int o && !await db.Outlets.AnyAsync(x => x.Id == o)) return Results.BadRequest("Unknown outlet.");

            var key = ProgramKeyAuth.NewKey();
            var user = new AppUser
            {
                // No password can match an empty hash, and ":" isn't allowed in a person's username.
                Username = $"program:{Guid.NewGuid():N}", DisplayName = name, PasswordHash = "", Role = req.Role, OutletId = req.OutletId,
                CreatedAt = clock.GetUtcNow(), KeyHash = ProgramKeyAuth.Hash(key), KeyHint = key[^4..],
            };
            db.Users.Add(user);
            await db.SaveChangesAsync();
            http.AuditNote($"{name}, {req.Role}");
            return Results.Created($"/api/program-keys/{user.Id}", new ProgramKeyMade(key, ToDto(user)));
        });

        // Taken back for good: the row stays, because orders and the audit log point at it.
        keys.MapDelete("/{id:int}", async (int id, HttpContext http, AppDb db) =>
        {
            if (await db.Users.SingleOrDefaultAsync(u => u.Id == id && u.KeyHash != null) is not { } user) return Results.NotFound();
            if (Roles.IsHeadOffice(user.Role) && http.User.Role() != Roles.Owner) return Results.Forbid();
            user.Active = false;
            await db.SaveChangesAsync();
            http.AuditNote(user.DisplayName);
            return Results.NoContent();
        });

        // Everything the server can be asked, for the other program's developer. Not for strangers, and of no use to the staff.
        app.MapOpenApi("/api/openapi.json").RequireAuthorization(p => p.RequireAssertion(c => c.User.HasClaim(Claims.Program, "1") || Roles.IsHeadOffice(c.User.Role())));
    }
}
