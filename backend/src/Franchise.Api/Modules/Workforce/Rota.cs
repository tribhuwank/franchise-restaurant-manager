using System.Security.Claims;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Workforce;

public record ShiftRequest(int StaffId, DateOnly Date, TimeOnly Start, TimeOnly End, int BreakMinutes = 0, string? Note = null);
public record CopyWeek(DateOnly FromWeek, DateOnly ToWeek);
public record PublishWeek(DateOnly Week);

public enum AttendanceStatus { Upcoming, OnShift, OnTime, Late, NotIn, NoShow }
public record AttendanceDto(AttendanceStatus Status, DateTimeOffset? ClockIn, DateTimeOffset? ClockOut, int? LateMinutes, decimal? WorkedHours);
public record RotaShiftDto(int Id, int StaffId, string StaffName, DateOnly Date, TimeOnly Start, TimeOnly End, int BreakMinutes, decimal Hours,
    string? Note, bool Published, AttendanceDto Attendance);
public record RotaStaffDto(int Id, string Name, string Role, decimal Hours, decimal? Cost, IReadOnlyList<string> Warnings);
public record RotaDto(DateOnly WeekStart, DateOnly WeekEnd, string Currency, IReadOnlyList<RotaShiftDto> Shifts, IReadOnlyList<RotaStaffDto> Staff,
    decimal Hours, decimal? LabourCost,
    /// <summary>Last week's sales before tax, to judge the labour cost against. Managers only.</summary>
    decimal? LastWeekSales, decimal? LabourShare, int Unpublished, IReadOnlyList<string> Warnings);

/// <summary>
/// The weekly rota. Times are the outlet's local time. Warnings follow the usual limits in Nepal and India
/// (8 hours a day and 48 a week before overtime) plus a 10-hour rest between shifts; they don't block saving.
/// </summary>
public static class Rota
{
    public const int MaxShiftHours = 14;
    public const int LateAfterMinutes = 10;
    public const decimal DayHours = 8, WeekHours = 48, MinRestHours = 10;

    public static DateOnly WeekOf(DateOnly d) => SalesReport.PeriodStart(d, SalesGroup.Week);

    public static (DateTime Start, DateTime End) Span(DateOnly date, TimeOnly start, TimeOnly end)
    {
        var s = date.ToDateTime(start);
        var e = date.ToDateTime(end);
        if (e <= s) e = e.AddDays(1);
        return (s, e);
    }

    public static decimal Hours(DateOnly date, TimeOnly start, TimeOnly end, int breakMinutes)
    {
        var (s, e) = Span(date, start, end);
        return Math.Round((decimal)((e - s).TotalMinutes - breakMinutes) / 60m, 2);
    }

    /// <summary>Planned against clock-ins: late, not in yet, no-show, or worked.</summary>
    public static AttendanceDto Attendance(RotaShift x, TimeZoneInfo tz, IEnumerable<Shift> clocks, DateTimeOffset now)
    {
        var (ls, le) = Span(x.Date, x.Start, x.End);
        var start = new DateTimeOffset(ls, tz.GetUtcOffset(ls));
        var end = new DateTimeOffset(le, tz.GetUtcOffset(le));
        // A clock-in up to 2 hours early, or any time before the shift ends, belongs to this shift.
        var c = clocks.Where(k => k.ClockIn >= start.AddHours(-2) && k.ClockIn < end).OrderBy(k => k.ClockIn).FirstOrDefault();
        if (c is null)
        {
            if (now < start) return new(AttendanceStatus.Upcoming, null, null, null, null);
            return new(now < end ? AttendanceStatus.NotIn : AttendanceStatus.NoShow, null, null, null, null);
        }
        var late = (int)Math.Floor((c.ClockIn - start).TotalMinutes);
        var worked = c.ClockOut is { } o ? Math.Round((decimal)(o - c.ClockIn).TotalHours, 2) : (decimal?)null;
        var status = c.ClockOut is null && now < end.AddHours(4) ? AttendanceStatus.OnShift
            : late > LateAfterMinutes ? AttendanceStatus.Late : AttendanceStatus.OnTime;
        if (status == AttendanceStatus.OnShift && late > LateAfterMinutes) status = AttendanceStatus.Late;
        return new(status, c.ClockIn, c.ClockOut, late > LateAfterMinutes ? late : null, worked);
    }

    /// <summary>Warnings for one person's week, in plain words.</summary>
    public static List<string> Warnings(string name, IReadOnlyList<RotaShift> shifts)
    {
        var w = new List<string>();
        foreach (var day in shifts.GroupBy(s => s.Date))
        {
            var h = day.Sum(s => Hours(s.Date, s.Start, s.End, s.BreakMinutes));
            if (h > DayHours) w.Add($"{name} works {h:0.#} hours on {day.Key:ddd d MMM}, over {DayHours}.");
        }
        var week = shifts.Sum(s => Hours(s.Date, s.Start, s.End, s.BreakMinutes));
        if (week > WeekHours) w.Add($"{name} works {week:0.#} hours this week, over {WeekHours}.");
        var ordered = shifts.Select(s => Span(s.Date, s.Start, s.End)).OrderBy(s => s.Start).ToList();
        for (var i = 1; i < ordered.Count; i++)
        {
            var rest = (decimal)(ordered[i].Start - ordered[i - 1].End).TotalHours;
            if (rest < MinRestHours) w.Add($"{name} has only {rest:0.#} hours off before {ordered[i].Start:ddd HH:mm}.");
        }
        return w;
    }

    static async Task<IResult?> Check(AppDb db, int outletId, ShiftRequest req, int? exceptId)
    {
        var person = await db.Staff.SingleOrDefaultAsync(x => x.Id == req.StaffId && x.OutletId == outletId);
        if (person is null) return Results.BadRequest("That person doesn't work at this outlet.");
        if (!person.WorksOn(req.Date)) return Results.BadRequest($"{person.Name} doesn't work here on {req.Date:ddd d MMM}.");
        if (req.BreakMinutes is < 0 or > 180) return Results.BadRequest("Break must be 0 to 180 minutes.");
        var (s, e) = Span(req.Date, req.Start, req.End);
        if ((e - s).TotalHours > MaxShiftHours) return Results.BadRequest($"A shift can be at most {MaxShiftHours} hours.");
        if ((e - s).TotalMinutes <= req.BreakMinutes) return Results.BadRequest("The break is longer than the shift.");
        if (req.Note?.Length > 120) return Results.BadRequest("Keep the note under 120 characters.");
        var near = await db.RotaShifts.Where(x => x.StaffId == req.StaffId && x.Id != (exceptId ?? 0)
            && x.Date >= req.Date.AddDays(-1) && x.Date <= req.Date.AddDays(1)).ToListAsync();
        var clash = near.FirstOrDefault(x => { var (a, b) = Span(x.Date, x.Start, x.End); return a < e && s < b; });
        return clash is null ? null
            : Results.Conflict($"Already on the rota {clash.Date:ddd d MMM} {clash.Start:HH\\:mm}-{clash.End:HH\\:mm}.");
    }

    public static async Task<RotaDto> BuildAsync(AppDb db, Outlet outlet, DateOnly week, bool manager, DateTimeOffset now)
    {
        var c = Countries.Get(outlet.CountryCode);
        var tz = TimeZoneInfo.FindSystemTimeZoneById(c.TimeZone);
        var end = week.AddDays(6);
        var staff = await db.Staff.Where(s => s.OutletId == outlet.Id).OrderBy(s => s.Role).ThenBy(s => s.Name).ToListAsync();
        var shifts = await db.RotaShifts.Where(x => x.OutletId == outlet.Id && x.Date >= week && x.Date <= end && (manager || x.Published))
            .OrderBy(x => x.Date).ThenBy(x => x.Start).ToListAsync();
        staff = staff.Where(s => s.WorksBetween(week, end) || shifts.Any(x => x.StaffId == s.Id)).ToList();
        var ids = staff.Select(s => s.Id).ToList();
        var from = new DateTimeOffset(week.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddDays(-1);
        var clocks = await db.Shifts.Where(k => ids.Contains(k.StaffId) && k.ClockIn >= from && k.ClockIn < from.AddDays(10)).ToListAsync();

        var names = staff.ToDictionary(s => s.Id, s => s.Name);
        var shiftDtos = shifts.Select(x => new RotaShiftDto(x.Id, x.StaffId, names.GetValueOrDefault(x.StaffId, "?"), x.Date, x.Start, x.End, x.BreakMinutes,
            Hours(x.Date, x.Start, x.End, x.BreakMinutes), x.Note, x.Published, Attendance(x, tz, clocks.Where(k => k.StaffId == x.StaffId), now))).ToList();

        var staffDtos = staff.Select(s =>
        {
            var mine = shifts.Where(x => x.StaffId == s.Id).ToList();
            var hours = mine.Sum(x => Hours(x.Date, x.Start, x.End, x.BreakMinutes));
            return new RotaStaffDto(s.Id, s.Name, s.Role.ToString(), hours, manager ? Math.Round(hours * s.HourlyRate, 2) : null,
                manager ? Warnings(s.Name, mine) : []);
        }).ToList();

        decimal? cost = null, lastWeek = null, share = null;
        if (manager)
        {
            cost = staffDtos.Sum(s => s.Cost ?? 0);
            // Sales before tax over the 7 days before this week, on the outlet's calendar.
            DateTimeOffset Utc(DateOnly d) { var t = d.ToDateTime(TimeOnly.MinValue); return new DateTimeOffset(t, tz.GetUtcOffset(t)).ToUniversalTime(); }
            var (a, b) = (Utc(week.AddDays(-7)), Utc(week));
            lastWeek = await db.Orders.Where(o => o.OutletId == outlet.Id && o.CreatedAt >= a && o.CreatedAt < b
                && o.Status != OrderStatus.Cancelled && o.Status != OrderStatus.AwaitingPayment && o.Kind != OrderKind.TabRound).SumAsync(o => (decimal?)o.Subtotal) ?? 0;
            share = lastWeek > 0 ? Math.Round(cost.Value / lastWeek.Value, 4) : null;
        }
        return new RotaDto(week, end, c.Currency, shiftDtos, staffDtos, shiftDtos.Sum(x => x.Hours), cost, lastWeek, share,
            shifts.Count(x => !x.Published), staffDtos.SelectMany(s => s.Warnings).ToList());
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/outlets/{outletId:int}/rota").WithTags("Rota");

        // Everyone at the outlet sees the published rota; managers also see drafts, costs and warnings.
        g.MapGet("/", async (int outletId, DateOnly? week, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var outlet = await db.Outlets.FindAsync(outletId);
            if (outlet is null) return Results.NotFound();
            var now = clock.GetUtcNow();
            var tz = TimeZoneInfo.FindSystemTimeZoneById(Countries.Get(outlet.CountryCode).TimeZone);
            var w = WeekOf(week ?? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, tz).DateTime));
            return Results.Ok(await BuildAsync(db, outlet, w, user.CanUseOutlet(outletId, Roles.Manager), now));
        }).ForOutlet(Roles.OutletStaff);

        var m = g.MapGroup("").ForOutlet(Roles.Manager);

        m.MapPost("/shifts", async (int outletId, ShiftRequest req, AppDb db, TimeProvider clock) =>
        {
            if (await Check(db, outletId, req, null) is { } bad) return bad;
            var x = new RotaShift { OutletId = outletId, StaffId = req.StaffId, Date = req.Date, Start = req.Start, End = req.End,
                BreakMinutes = req.BreakMinutes, Note = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim(), UpdatedAt = clock.GetUtcNow() };
            db.RotaShifts.Add(x);
            await db.SaveChangesAsync();
            return Results.Created($"/api/outlets/{outletId}/rota/shifts/{x.Id}", new { x.Id });
        });

        m.MapPut("/shifts/{id:int}", async (int outletId, int id, ShiftRequest req, AppDb db, TimeProvider clock) =>
        {
            var x = await db.RotaShifts.SingleOrDefaultAsync(s => s.Id == id && s.OutletId == outletId);
            if (x is null) return Results.NotFound();
            if (await Check(db, outletId, req, id) is { } bad) return bad;
            (x.StaffId, x.Date, x.Start, x.End, x.BreakMinutes) = (req.StaffId, req.Date, req.Start, req.End, req.BreakMinutes);
            x.Note = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim();
            x.UpdatedAt = clock.GetUtcNow();
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        m.MapDelete("/shifts/{id:int}", async (int outletId, int id, AppDb db) =>
            await db.RotaShifts.Where(s => s.Id == id && s.OutletId == outletId).ExecuteDeleteAsync() == 0 ? Results.NotFound() : Results.NoContent());

        // Copies a week's shifts to another week as drafts, skipping any that would clash with shifts already there.
        m.MapPost("/copy", async (int outletId, CopyWeek req, AppDb db, TimeProvider clock) =>
        {
            var (from, to) = (WeekOf(req.FromWeek), WeekOf(req.ToWeek));
            if (from == to) return Results.BadRequest("Pick two different weeks.");
            var source = await db.RotaShifts.Where(x => x.OutletId == outletId && x.Date >= from && x.Date <= from.AddDays(6)).ToListAsync();
            var shift = to.DayNumber - from.DayNumber;
            int copied = 0, skipped = 0;
            foreach (var x in source)
            {
                var req2 = new ShiftRequest(x.StaffId, x.Date.AddDays(shift), x.Start, x.End, x.BreakMinutes, x.Note);
                if (await Check(db, outletId, req2, null) is not null) { skipped++; continue; }
                db.RotaShifts.Add(new RotaShift { OutletId = outletId, StaffId = x.StaffId, Date = req2.Date, Start = x.Start, End = x.End,
                    BreakMinutes = x.BreakMinutes, Note = x.Note, UpdatedAt = clock.GetUtcNow() });
                await db.SaveChangesAsync();
                copied++;
            }
            return Results.Ok(new { copied, skipped });
        });

        m.MapPost("/publish", async (int outletId, PublishWeek req, AppDb db) =>
        {
            var w = WeekOf(req.Week);
            var n = await db.RotaShifts.Where(x => x.OutletId == outletId && x.Date >= w && x.Date <= w.AddDays(6) && !x.Published)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Published, true));
            return Results.Ok(new { published = n });
        });
    }
}
