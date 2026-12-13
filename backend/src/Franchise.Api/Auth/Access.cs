using System.Security.Claims;

namespace Franchise.Api.Auth;

public static class Access
{
    public const string HeadOfficePolicy = "HeadOffice";

    public static string? Role(this ClaimsPrincipal user) => user.FindFirstValue("role");
    public static int? OutletId(this ClaimsPrincipal user) =>
        int.TryParse(user.FindFirstValue(Claims.OutletId), out var id) ? id : null;
    public static int UserId(this ClaimsPrincipal user) => int.Parse(user.FindFirstValue("sub")!);
    /// <summary>The signed-in staff member, or null for a customer on the website.</summary>
    public static int? UserIdOrNull(this ClaimsPrincipal user) => int.TryParse(user.FindFirstValue("sub"), out var id) ? id : null;

    /// <summary>True when the user may act on this outlet in one of the given outlet roles. Head office may act on every outlet.</summary>
    public static bool CanUseOutlet(this ClaimsPrincipal user, int outletId, params string[] outletRoles)
    {
        var role = user.Role();
        if (Roles.IsHeadOffice(role)) return true;
        return role is not null && outletRoles.Contains(role) && user.OutletId() == outletId;
    }

    /// <summary>
    /// Signed-in users only, and only for the outlet in the route's {outletId}, in one of the given roles.
    /// Head office roles pass for every outlet.
    /// </summary>
    public static TBuilder ForOutlet<TBuilder>(this TBuilder builder, params string[] outletRoles) where TBuilder : IEndpointConventionBuilder
    {
        builder.RequireAuthorization();
        builder.AddEndpointFilter(async (ctx, next) =>
        {
            var raw = ctx.HttpContext.GetRouteValue("outletId")?.ToString();
            if (!int.TryParse(raw, out var outletId)) return Results.BadRequest("Missing outlet.");
            return ctx.HttpContext.User.CanUseOutlet(outletId, outletRoles) ? await next(ctx) : Results.Forbid();
        });
        return builder;
    }
}
