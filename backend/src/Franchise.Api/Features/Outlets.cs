using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Features;

public record OutletDto(int Id, string Name, string City, string CountryCode, string Currency, decimal DailyTarget, IReadOnlyList<string> PaymentMethods);

public static class Outlets
{
    public static OutletDto ToDto(Outlet o)
    {
        var c = Countries.Get(o.CountryCode);
        return new(o.Id, o.Name, o.City, o.CountryCode, c.Currency, o.DailyTarget, c.PaymentMethods);
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/outlets").WithTags("Outlets");
        g.MapGet("/", async (AppDb db) => (await db.Outlets.OrderBy(o => o.Id).ToListAsync()).Select(ToDto));
        g.MapGet("/{id:int}", async (int id, AppDb db) =>
            await db.Outlets.FindAsync(id) is { } o ? Results.Ok(ToDto(o)) : Results.NotFound());
    }
}
