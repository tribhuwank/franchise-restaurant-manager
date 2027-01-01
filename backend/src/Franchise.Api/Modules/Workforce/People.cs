using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Franchise.Api.Hosting;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Workforce;

public record StaffDto(int Id, string Name, string Role, decimal HourlyRate, string Currency, bool ClockedIn, DateTimeOffset? Since,
    decimal? MonthlySalary = null, bool InContributions = true, int? UserId = null,
    /// <summary>The first and last day they work here; empty means they were always here, and still are.</summary>
    DateOnly? JoinedOn = null, DateOnly? LeftOn = null);
public record CreateStaff(string Name, StaffRole Role, decimal HourlyRate, DateOnly? JoinedOn = null);
public record StaffDates(DateOnly? JoinedOn, DateOnly? LeftOn);

public static class People
{
    /// <summary>Why someone who has left can't clock in, or null.</summary>
    public static string? Gone(Staff s, Outlet o, DateTimeOffset now) =>
        s.LeftOn < Growth.Loyalty.Today(Countries.Get(o.CountryCode), now) ? $"{s.Name}'s last day was {s.LeftOn:d MMM yyyy}." : null;

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/outlets/{outletId:int}/staff").WithTags("Staff").ForOutlet(Roles.Manager);

        g.MapGet("/", async (int outletId, AppDb db) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var cur = Countries.Get(o.CountryCode).Currency;
            var rows = await db.Staff.Where(s => s.OutletId == outletId).OrderBy(s => s.Role).ThenBy(s => s.Name)
                .Select(s => new { s.Id, s.Name, s.Role, s.HourlyRate, s.MonthlySalary, s.InContributions, s.UserId, s.JoinedOn, s.LeftOn, Open = s.Shifts.Where(x => x.ClockOut == null).Select(x => (DateTimeOffset?)x.ClockIn).FirstOrDefault() })
                .ToListAsync();
            return Results.Ok(rows.Select(s => new StaffDto(s.Id, s.Name, s.Role.ToString(), s.HourlyRate, cur, s.Open != null, s.Open, s.MonthlySalary, s.InContributions, s.UserId, s.JoinedOn, s.LeftOn)));
        });

        g.MapPost("/", async (int outletId, CreateStaff req, AppDb db) =>
        {
            if (!await db.Outlets.AnyAsync(o => o.Id == outletId)) return Results.NotFound();
            if (string.IsNullOrWhiteSpace(req.Name) || req.HourlyRate < 0) return Results.BadRequest("Name and a non-negative rate are required.");
            var s = new Staff { OutletId = outletId, Name = req.Name.Trim(), Role = req.Role, HourlyRate = req.HourlyRate, JoinedOn = req.JoinedOn };
            db.Staff.Add(s);
            await db.SaveChangesAsync();
            return Results.Created($"/api/outlets/{outletId}/staff/{s.Id}", new { s.Id });
        });

        // When they started and when they stop. Kept apart from the other details, so an app that doesn't know the dates can't wipe them.
        g.MapPut("/{staffId:int}/dates", async (int outletId, int staffId, StaffDates req, AppDb db, HttpContext http) =>
        {
            var s = await db.Staff.SingleOrDefaultAsync(x => x.Id == staffId && x.OutletId == outletId);
            if (s is null) return Results.NotFound();
            if (req.LeftOn < req.JoinedOn) return Results.BadRequest("The last day can't be before the first day.");
            if (req.LeftOn is { } last && await db.RotaShifts.Where(x => x.StaffId == staffId && x.Date > last).OrderBy(x => x.Date).ToListAsync() is { Count: > 0 } after)
                return Results.Conflict($"{s.Name} is still on the rota after that day, from {after[0].Date:ddd d MMM}. Give {(after.Count == 1 ? "that shift" : $"those {after.Count} shifts")} to someone else first.");
            (s.JoinedOn, s.LeftOn) = (req.JoinedOn, req.LeftOn);
            await db.SaveChangesAsync();
            http.AuditNote($"{s.Name}: joined {req.JoinedOn?.ToString("yyyy-MM-dd") ?? "not set"}, left {req.LeftOn?.ToString("yyyy-MM-dd") ?? "not set"}");
            return Results.NoContent();
        });

        g.In(Part.Staff).MapPost("/{staffId:int}/clock-in", async (int outletId, int staffId, AppDb db, TimeProvider clock) =>
        {
            var s = await db.Staff.SingleOrDefaultAsync(x => x.Id == staffId && x.OutletId == outletId);
            if (s is null) return Results.NotFound();
            if (Gone(s, (await db.Outlets.FindAsync(outletId))!, clock.GetUtcNow()) is { } gone) return Results.Conflict(gone);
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
