using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Franchise.Api.Hosting;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Workforce;

public record StaffDto(int Id, string Name, string Role, decimal HourlyRate, string Currency, bool ClockedIn, DateTimeOffset? Since,
    decimal? MonthlySalary = null, bool InContributions = true, int? UserId = null);
public record CreateStaff(string Name, StaffRole Role, decimal HourlyRate);

public static class People
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/outlets/{outletId:int}/staff").WithTags("Staff").ForOutlet(Roles.Manager);

        g.MapGet("/", async (int outletId, AppDb db) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var cur = Countries.Get(o.CountryCode).Currency;
            var rows = await db.Staff.Where(s => s.OutletId == outletId).OrderBy(s => s.Role).ThenBy(s => s.Name)
                .Select(s => new { s.Id, s.Name, s.Role, s.HourlyRate, s.MonthlySalary, s.InContributions, s.UserId, Open = s.Shifts.Where(x => x.ClockOut == null).Select(x => (DateTimeOffset?)x.ClockIn).FirstOrDefault() })
                .ToListAsync();
            return Results.Ok(rows.Select(s => new StaffDto(s.Id, s.Name, s.Role.ToString(), s.HourlyRate, cur, s.Open != null, s.Open, s.MonthlySalary, s.InContributions, s.UserId)));
        });

        g.MapPost("/", async (int outletId, CreateStaff req, AppDb db) =>
        {
            if (!await db.Outlets.AnyAsync(o => o.Id == outletId)) return Results.NotFound();
            if (string.IsNullOrWhiteSpace(req.Name) || req.HourlyRate < 0) return Results.BadRequest("Name and a non-negative rate are required.");
            var s = new Staff { OutletId = outletId, Name = req.Name.Trim(), Role = req.Role, HourlyRate = req.HourlyRate };
            db.Staff.Add(s);
            await db.SaveChangesAsync();
            return Results.Created($"/api/outlets/{outletId}/staff/{s.Id}", new { s.Id });
        });

        g.In(Part.Staff).MapPost("/{staffId:int}/clock-in", async (int outletId, int staffId, AppDb db, TimeProvider clock) =>
        {
            if (!await db.Staff.AnyAsync(s => s.Id == staffId && s.OutletId == outletId)) return Results.NotFound();
            if (await db.Shifts.AnyAsync(x => x.StaffId == staffId && x.ClockOut == null)) return Results.Conflict("Already clocked in.");
            db.Shifts.Add(new Shift { StaffId = staffId, ClockIn = clock.GetUtcNow() });
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        g.In(Part.Staff).MapPost("/{staffId:int}/clock-out", async (int outletId, int staffId, AppDb db, TimeProvider clock) =>
        {
            var shift = await db.Shifts.SingleOrDefaultAsync(x => x.StaffId == staffId && x.ClockOut == null
                && db.Staff.Any(s => s.Id == staffId && s.OutletId == outletId));
            if (shift is null) return Results.Conflict("Not clocked in.");
            shift.ClockOut = clock.GetUtcNow();
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
    }
}
