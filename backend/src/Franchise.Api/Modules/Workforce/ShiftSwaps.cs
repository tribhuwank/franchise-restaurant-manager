using System.Security.Claims;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Workforce;

public record OfferShift(int RotaShiftId, string? Note);
public record ApproveSwap(int? StaffId);
public record SwapDto(int Id, int RotaShiftId, DateOnly Date, TimeOnly Start, TimeOnly End, decimal Hours, string Role, int FromStaffId, string From,
    int? TakenByStaffId, string? TakenBy, string Status, string? Note, DateTimeOffset CreatedAt, DateTimeOffset? DecidedAt, bool Mine, bool CanTake);
public record MyShiftDto(int Id, DateOnly Date, TimeOnly Start, TimeOnly End, decimal Hours, int? SwapId, string? SwapStatus);
public record MySwaps(int? StaffId, string? Name, IReadOnlyList<MyShiftDto> Shifts, IReadOnlyList<SwapDto> Open, IReadOnlyList<SwapDto> Mine);
public record OutletSwaps(IReadOnlyList<SwapDto> Waiting, IReadOnlyList<SwapDto> Open, IReadOnlyList<SwapDto> Recent);
public record SwapDecision(IReadOnlyList<string> Warnings);

/// <summary>
/// Shift swaps: a staff member offers one of their published shifts, a colleague at the same outlet takes it, and the manager approves,
/// which moves the shift on the rota. Nothing changes on the rota until the manager says yes. Past shifts can't be swapped.
/// </summary>
public static class ShiftSwaps
{
    static IResult Problem(string message) => Results.ValidationProblem(new Dictionary<string, string[]> { ["swap"] = [message] });

    static DateOnly Today(Outlet o, DateTimeOffset now) => EquipmentCare.Today(o, now);

    /// <summary>The first shift of this person that overlaps the given one, if any.</summary>
    public static async Task<RotaShift?> ClashAsync(AppDb db, int staffId, RotaShift shift)
    {
        var (s, e) = Rota.Span(shift.Date, shift.Start, shift.End);
        var near = await db.RotaShifts.Where(x => x.StaffId == staffId && x.Id != shift.Id && x.Date >= shift.Date.AddDays(-1) && x.Date <= shift.Date.AddDays(1)).ToListAsync();
        return near.FirstOrDefault(x => { var (a, b) = Rota.Span(x.Date, x.Start, x.End); return a < e && s < b; });
    }

    static async Task<List<SwapDto>> DtosAsync(AppDb db, List<ShiftSwap> swaps, int? myStaffId, StaffRole? myRole)
    {
        var shiftIds = swaps.Select(s => s.RotaShiftId).ToList();
        var shifts = await db.RotaShifts.Where(r => shiftIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id);
        var staffIds = swaps.SelectMany(s => new[] { s.FromStaffId, s.TakenByStaffId ?? 0 }).Distinct().ToList();
        var staff = await db.Staff.Where(s => staffIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id);
        return swaps.Where(s => shifts.ContainsKey(s.RotaShiftId)).Select(s =>
        {
            var r = shifts[s.RotaShiftId];
            var from = staff.GetValueOrDefault(s.FromStaffId);
            var canTake = s.Status == SwapStatus.Open && myStaffId is int me && me != s.FromStaffId && (from is null || myRole == from.Role);
            return new SwapDto(s.Id, r.Id, r.Date, r.Start, r.End, Rota.Hours(r.Date, r.Start, r.End, r.BreakMinutes), from?.Role.ToString() ?? "", s.FromStaffId,
                from?.Name ?? "?", s.TakenByStaffId, s.TakenByStaffId is int t ? staff.GetValueOrDefault(t)?.Name : null, s.Status.ToString(), s.Note, s.CreatedAt,
                s.DecidedAt, myStaffId is int mine && (s.FromStaffId == mine || s.TakenByStaffId == mine), canTake);
        }).OrderBy(s => s.Date).ThenBy(s => s.Start).ToList();
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var me = app.MapGroup("/api/me/swaps").WithTags("Shift swaps").RequireAuthorization();

        me.MapGet("/", async (AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var staff = await db.Staff.FirstOrDefaultAsync(s => s.UserId == user.UserId());
            if (staff is null) return Results.Ok(new MySwaps(null, null, [], [], []));
            var o = (await db.Outlets.FindAsync(staff.OutletId))!;
            var today = Today(o, clock.GetUtcNow());
            var shifts = await db.RotaShifts.Where(r => r.StaffId == staff.Id && r.Published && r.Date >= today && r.Date <= today.AddDays(21))
                .OrderBy(r => r.Date).ThenBy(r => r.Start).ToListAsync();
            var live = await db.ShiftSwaps.Where(s => s.OutletId == staff.OutletId && (s.Status == SwapStatus.Open || s.Status == SwapStatus.Taken)).ToListAsync();
            var mine = await db.ShiftSwaps.Where(s => s.FromStaffId == staff.Id || s.TakenByStaffId == staff.Id).OrderByDescending(s => s.CreatedAt).Take(20).ToListAsync();
            var liveDtos = await DtosAsync(db, live, staff.Id, staff.Role);
            var myShifts = shifts.Select(r =>
            {
                var sw = live.FirstOrDefault(s => s.RotaShiftId == r.Id);
                return new MyShiftDto(r.Id, r.Date, r.Start, r.End, Rota.Hours(r.Date, r.Start, r.End, r.BreakMinutes), sw?.Id, sw?.Status.ToString());
            }).ToList();
            return Results.Ok(new MySwaps(staff.Id, staff.Name, myShifts, liveDtos.Where(s => s.CanTake && s.Date >= today).ToList(),
                await DtosAsync(db, mine, staff.Id, staff.Role)));
        });

        me.MapPost("/", async (OfferShift req, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var staff = await db.Staff.FirstOrDefaultAsync(s => s.UserId == user.UserId());
            if (staff is null) return Problem("Your sign-in isn't linked to a staff record. Ask your manager.");
            var shift = await db.RotaShifts.SingleOrDefaultAsync(r => r.Id == req.RotaShiftId && r.StaffId == staff.Id);
            if (shift is null || !shift.Published) return Results.NotFound();
            var o = (await db.Outlets.FindAsync(staff.OutletId))!;
            var now = clock.GetUtcNow();
            if (shift.Date < Today(o, now)) return Problem("That shift is in the past.");
            if (await db.ShiftSwaps.AnyAsync(s => s.RotaShiftId == shift.Id && (s.Status == SwapStatus.Open || s.Status == SwapStatus.Taken)))
                return Results.Conflict(new { message = "This shift is already offered." });
            var note = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim()[..Math.Min(200, req.Note.Trim().Length)];
            var swap = new ShiftSwap { OutletId = staff.OutletId, RotaShiftId = shift.Id, FromStaffId = staff.Id, Status = SwapStatus.Open, Note = note, CreatedAt = now };
            db.ShiftSwaps.Add(swap);
            await db.SaveChangesAsync();
            return Results.Created($"/api/me/swaps/{swap.Id}", new { swap.Id });
        });

        me.MapPost("/{id:int}/take", async (int id, AppDb db, ClaimsPrincipal user, TimeProvider clock, Platform.AlertSender alerts) =>
        {
            var staff = await db.Staff.FirstOrDefaultAsync(s => s.UserId == user.UserId());
            var swap = await db.ShiftSwaps.FindAsync(id);
            if (staff is null || swap is null || swap.OutletId != staff.OutletId) return Results.NotFound();
            if (swap.FromStaffId == staff.Id) return Problem("You can't take your own shift.");
            if (swap.Status != SwapStatus.Open) return Results.Conflict(new { message = "Someone has already taken this shift." });
            var from = await db.Staff.FindAsync(swap.FromStaffId);
            if (from is not null && from.Role != staff.Role) return Problem($"This shift needs a {from.Role.ToString().ToLowerInvariant()}.");
            var shift = (await db.RotaShifts.FindAsync(swap.RotaShiftId))!;
            if (await ClashAsync(db, staff.Id, shift) is { } c) return Results.Conflict(new { message = $"You're already working {c.Date:ddd d MMM} {c.Start:HH\\:mm}-{c.End:HH\\:mm}." });
            swap.Status = SwapStatus.Taken;
            swap.TakenByStaffId = staff.Id;
            await db.SaveChangesAsync();
            await alerts.ManagersAsync(swap.OutletId, "Shift swap to approve", $"{staff.Name} will take {from?.Name}'s shift on {shift.Date:ddd d MMM} {shift.Start:HH\\:mm}.", "/rota");
            return Results.NoContent();
        });

        me.MapPost("/{id:int}/withdraw", async (int id, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var staff = await db.Staff.FirstOrDefaultAsync(s => s.UserId == user.UserId());
            var swap = await db.ShiftSwaps.FindAsync(id);
            if (staff is null || swap is null) return Results.NotFound();
            if (swap.Status is not (SwapStatus.Open or SwapStatus.Taken)) return Results.Conflict(new { message = "This swap is already decided." });
            if (swap.FromStaffId == staff.Id) { swap.Status = SwapStatus.Withdrawn; swap.DecidedAt = clock.GetUtcNow(); }
            else if (swap.TakenByStaffId == staff.Id) { swap.Status = SwapStatus.Open; swap.TakenByStaffId = null; }
            else return Results.NotFound();
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        var m = app.MapGroup("/api/outlets/{outletId:int}/swaps").WithTags("Shift swaps").ForOutlet(Roles.Manager);

        m.MapGet("/", async (int outletId, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var since = clock.GetUtcNow().AddDays(-14);
            var swaps = await db.ShiftSwaps.Where(s => s.OutletId == outletId && (s.Status == SwapStatus.Open || s.Status == SwapStatus.Taken || s.DecidedAt >= since)).ToListAsync();
            var dtos = await DtosAsync(db, swaps, null, null);
            return Results.Ok(new OutletSwaps(dtos.Where(s => s.Status == "Taken").ToList(), dtos.Where(s => s.Status == "Open").ToList(),
                dtos.Where(s => s.Status is "Approved" or "Declined" or "Withdrawn").OrderByDescending(s => s.DecidedAt).ToList()));
        });

        // Approve a taken swap, or give an open one to someone the manager picks.
        m.MapPost("/{id:int}/approve", async (int outletId, int id, ApproveSwap? req, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var swap = await db.ShiftSwaps.SingleOrDefaultAsync(s => s.Id == id && s.OutletId == outletId);
            if (swap is null) return Results.NotFound();
            if (swap.Status is not (SwapStatus.Open or SwapStatus.Taken)) return Results.Conflict(new { message = "This swap is already decided." });
            var to = req?.StaffId ?? swap.TakenByStaffId;
            if (to is null) return Problem("Nobody has taken this shift yet. Pick someone to give it to.");
            var taker = await db.Staff.SingleOrDefaultAsync(s => s.Id == to && s.OutletId == outletId);
            if (taker is null) return Problem("That person doesn't work at this outlet.");
            if (taker.Id == swap.FromStaffId) return Problem("Pick someone else.");
            var shift = (await db.RotaShifts.FindAsync(swap.RotaShiftId))!;
            if (await ClashAsync(db, taker.Id, shift) is { } c) return Results.Conflict(new { message = $"{taker.Name} already works {c.Date:ddd d MMM} {c.Start:HH\\:mm}-{c.End:HH\\:mm}." });
            shift.StaffId = taker.Id;
            shift.UpdatedAt = clock.GetUtcNow();
            swap.TakenByStaffId = taker.Id;
            swap.Status = SwapStatus.Approved;
            swap.DecidedAt = clock.GetUtcNow();
            swap.DecidedByUserId = user.UserId();
            await db.SaveChangesAsync();
            var week = Rota.WeekOf(shift.Date);
            var weekShifts = await db.RotaShifts.Where(r => r.StaffId == taker.Id && r.Date >= week && r.Date <= week.AddDays(6)).ToListAsync();
            return Results.Ok(new SwapDecision(Rota.Warnings(taker.Name, weekShifts)));
        });

        m.MapPost("/{id:int}/decline", async (int outletId, int id, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var swap = await db.ShiftSwaps.SingleOrDefaultAsync(s => s.Id == id && s.OutletId == outletId);
            if (swap is null) return Results.NotFound();
            if (swap.Status is not (SwapStatus.Open or SwapStatus.Taken)) return Results.Conflict(new { message = "This swap is already decided." });
            swap.Status = SwapStatus.Declined;
            swap.DecidedAt = clock.GetUtcNow();
            swap.DecidedByUserId = user.UserId();
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
    }
}
