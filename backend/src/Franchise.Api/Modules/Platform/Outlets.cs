using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Franchise.Api.Hosting;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Platform;

public record OutletDto(int Id, string Name, string City, string CountryCode, string Currency, decimal DailyTarget, IReadOnlyList<string> PaymentMethods,
    /// <summary>It has rooms for guests, so the apps show the hotel screens.</summary>
    bool Hotel = false,
    /// <summary>A hotel without a restaurant: the apps hide the restaurant screens.</summary>
    bool HotelOnly = false)
{
    /// <summary>Parts this restaurant doesn't have (<see cref="Part"/>), so the apps hide them.</summary>
    public IReadOnlyList<string> Off { get; init; } = Parts.Off;
}

public static class Outlets
{
    public static OutletDto ToDto(Outlet o)
    {
        var c = Countries.Get(o.CountryCode);
        return new(o.Id, o.Name, o.City, o.CountryCode, c.Currency, o.DailyTarget, c.PaymentMethods, o.Hotel && Parts.Has(Part.Hotel), o.HotelOnly && Parts.Has(Part.Hotel));
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/outlets").WithTags("Outlets").RequireAuthorization();
        // Outlet staff see only their own outlet; head office sees all.
        g.MapGet("/", async (HttpContext http, AppDb db) =>
        {
            var q = db.Outlets.AsQueryable();
            if (!Roles.IsHeadOffice(http.User.Role())) q = q.Where(o => o.Id == http.User.OutletId());
            return (await q.OrderBy(o => o.Id).ToListAsync()).Select(ToDto);
        });
        g.MapGet("/{id:int}", async (int id, HttpContext http, AppDb db) =>
            !http.User.CanUseOutlet(id, Roles.OutletStaff) ? Results.Forbid()
            : await db.Outlets.FindAsync(id) is { } o ? Results.Ok(ToDto(o)) : Results.NotFound());
    }
}
