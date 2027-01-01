using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Franchise.Api.Hosting;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Workforce;

public record ClockAt(double? Latitude, double? Longitude, double? Accuracy);
public record MyClock(bool Linked, string? Name, string? Outlet, bool ClockedIn, DateTimeOffset? Since, int RadiusM, bool OutletOnMap,
    RotaShiftDto? Today, decimal WeekHours);
public record ClockDto(int Id, DateTimeOffset ClockIn, DateTimeOffset? ClockOut, decimal? Hours, string Source, bool Located, string? EditNote);
public record SaveClock(DateTimeOffset ClockIn, DateTimeOffset? ClockOut, string? Note);
public record UpdateStaff(string Name, StaffRole Role, decimal HourlyRate, decimal? MonthlySalary, bool InContributions, int? UserId);
public record PayrollTermsDto(PayrollTerms Terms, int ClockRadiusM, string Currency, bool Default);
public record SavePayrollTerms(PayrollTerms? Terms, int? ClockRadiusM);
public record NewPayRun(DateOnly Month);
public record PayLineDto(int Id, int StaffId, string Name, string Role, decimal HourlyRate, decimal? MonthlySalary, int DaysWorked,
    decimal RegularHours, decimal OvertimeHours, decimal RegularPay, decimal OvertimePay, decimal Bonus, decimal Advance, string? Note, decimal Gross,
    IReadOnlyList<ContributionAmount> Contributions, decimal EmployeeContributions, decimal EmployerContributions, decimal Net, int OpenClocks,
    DateTimeOffset? PaidAt, string? PaidMethod);
public record PayRunDto(int Id, int OutletId, string Outlet, DateOnly Month, string Status, string Currency, PayrollTerms Terms,
    DateTimeOffset CreatedAt, DateTimeOffset? FinalizedAt, IReadOnlyList<PayLineDto> Lines, decimal Gross, decimal Net, decimal EmployerContributions,
    decimal EmployerCost, int Unpaid, IReadOnlyList<string> Warnings);
public record PayRunSummary(int Id, DateOnly Month, string Status, string Currency, int People, decimal Net, decimal EmployerCost, int Unpaid);
public record EditPayLine(decimal Bonus, decimal Advance, string? Note);
public record MarkPayslipPaid(string Method);
public record PayslipDto(int Id, string Outlet, DateOnly Month, string Currency, PayLineDto Line);
public record PayrollRow(int OutletId, string Outlet, int? RunId, string Currency, string Status, int People, decimal Gross, decimal Net,
    decimal EmployerCost, decimal EmployerCostInr, int Unpaid);

/// <summary>
/// Clocking in on your own phone, managers fixing clock records, and monthly pay runs worked out from clock-ins.
/// </summary>
public static class PayrollEndpoints
{
    public const int DefaultRadiusM = 150;
    public static readonly string[] PayMethods = ["Cash", "Bank", "eSewa", "Khalti", "UPI", "Cheque"];

    public static int Radius(Outlet o) => o.ClockRadiusM ?? DefaultRadiusM;

    static TimeZoneInfo Tz(Outlet o) => TimeZoneInfo.FindSystemTimeZoneById(Countries.Get(o.CountryCode).TimeZone);

    static DateTimeOffset LocalStart(DateOnly d, TimeZoneInfo tz)
    {
        var t = d.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(t, tz.GetUtcOffset(t)).ToUniversalTime();
    }

    static decimal? Hours(Shift s) => s.ClockOut is { } o ? Math.Round((decimal)(o - s.ClockIn).TotalHours, 2) : null;

    static ClockDto ToDto(Shift s) => new(s.Id, s.ClockIn, s.ClockOut, Hours(s), s.Source, s.InLat is not null, s.EditNote);

    /// <summary>Null when the spot is close enough to clock in, otherwise why not.</summary>
    public static string? WhereProblem(Outlet o, ClockAt? at)
    {
        var radius = Radius(o);
        if (radius == 0 || !Geo.Valid(o.Latitude, o.Longitude)) return null;
        if (at is null || !Geo.Valid(at.Latitude, at.Longitude)) return "Turn on location so we can see you're at the outlet.";
        var metres = Geo.Km(o.Latitude!.Value, o.Longitude!.Value, at.Latitude!.Value, at.Longitude!.Value) * 1000;
        // Allow for the phone's own uncertainty, up to 100 m of it.
        var slack = Math.Clamp(at.Accuracy ?? 0, 0, 100);
        return metres <= radius + slack ? null : $"You seem to be {Math.Round(metres / 10) * 10:0} m from {o.Name}. Clock in at the outlet (within {radius} m).";
    }

    static PayLineDto ToDto(PayLine l) => new(l.Id, l.StaffId, l.Name, l.Role, l.HourlyRate, l.MonthlySalary, l.DaysWorked, l.RegularHours,
        l.OvertimeHours, l.RegularPay, l.OvertimePay, l.Bonus, l.Advance, l.Note, l.Gross,
        JsonSerializer.Deserialize<List<ContributionAmount>>(l.Contributions, new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? [],
        l.EmployeeContributions, l.EmployerContributions, l.Net, l.OpenClocks, l.PaidAt, l.PaidMethod);

    static PayRunDto ToDto(PayRun r, Outlet o)
    {
        var lines = r.Lines.OrderBy(l => l.Name).Select(ToDto).ToList();
        var warnings = new List<string>();
        foreach (var l in lines.Where(l => l.OpenClocks > 0))
            warnings.Add($"{l.Name} has {l.OpenClocks} clock-in{(l.OpenClocks == 1 ? "" : "s")} with no clock-out. Fix {(l.OpenClocks == 1 ? "it" : "them")} under People, Clocks.");
        foreach (var l in lines.Where(l => l.RegularPay < l.MonthlySalary))
            warnings.Add($"{l.Name} worked here for part of the month, so gets {l.RegularPay:N0} of the {l.MonthlySalary:N0} salary.");
        foreach (var l in lines.Where(l => l.Net < 0))
            warnings.Add($"{l.Name}'s advance is more than their pay.");
        return new(r.Id, r.OutletId, o.Name, r.Month, r.Status.ToString(), r.Currency, Payroll.Parse(r.Terms) ?? Payroll.Defaults(o.CountryCode),
            r.CreatedAt, r.FinalizedAt, lines, lines.Sum(l => l.Gross), lines.Sum(l => l.Net), lines.Sum(l => l.EmployerContributions),
            lines.Sum(l => l.Gross + l.EmployerContributions), r.Status == PayRunStatus.Final ? lines.Count(l => l.PaidAt == null) : lines.Count, warnings);
    }

    static void Fill(PayLine line, Staff s, PaySums p, int open)
    {
        line.Name = s.Name;
        line.Role = s.Role.ToString();
        line.HourlyRate = s.HourlyRate;
        line.MonthlySalary = s.MonthlySalary;
        line.DaysWorked = p.DaysWorked;
        line.RegularHours = p.RegularHours;
        line.OvertimeHours = p.OvertimeHours;
        line.RegularPay = p.RegularPay;
        line.OvertimePay = p.OvertimePay;
        line.Gross = p.Gross;
        line.Contributions = Payroll.ToJson(p.Contributions);
        line.EmployeeContributions = p.EmployeeContributions;
        line.EmployerContributions = p.EmployerContributions;
        line.Net = p.Net;
        line.OpenClocks = open;
    }

    /// <summary>Works a draft run out again from this month's clock-ins, keeping bonuses, advances and notes.</summary>
    static async Task RefreshAsync(AppDb db, PayRun run, Outlet o)
    {
        var tz = Tz(o);
        var terms = Payroll.Terms(o);
        run.Terms = Payroll.ToJson(terms);
        var (a, b) = (LocalStart(run.Month, tz), LocalStart(run.Month.AddMonths(1), tz));
        var staff = await db.Staff.Where(s => s.OutletId == o.Id).ToListAsync();
        var ids = staff.Select(s => s.Id).ToList();
        var clocks = await db.Shifts.Where(k => ids.Contains(k.StaffId) && k.ClockIn >= a && k.ClockIn < b).ToListAsync();
        foreach (var s in staff)
        {
            var mine = clocks.Where(k => k.StaffId == s.Id).ToList();
            var line = run.Lines.FirstOrDefault(l => l.StaffId == s.Id);
            // A salary is paid for the days of the month the person worked here.
            var share = Payroll.Share(s, run.Month);
            if (mine.Count == 0 && share == 0 && line is { Bonus: 0, Advance: 0 }) { run.Lines.Remove(line); db.Remove(line); continue; }
            if (mine.Count == 0 && (s.MonthlySalary is null || share == 0) && line is null) continue;
            if (line is null) run.Lines.Add(line = new PayLine { StaffId = s.Id, Name = s.Name, Role = s.Role.ToString() });
            var spans = mine.Where(k => k.ClockOut is not null).Select(k => new ClockSpan(k.ClockIn, k.ClockOut!.Value));
            Fill(line, s, Payroll.Compute(s, spans, tz, terms, line.Bonus, line.Advance, share), mine.Count(k => k.ClockOut is null));
        }
    }

    static async Task<(Staff? Staff, Outlet? Outlet)> MineAsync(AppDb db, ClaimsPrincipal user)
    {
        var id = user.UserId();
        var s = await db.Staff.FirstOrDefaultAsync(x => x.UserId == id);
        return s is null ? (null, null) : (s, await db.Outlets.FindAsync(s.OutletId));
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        // ---- Your own phone ----
        var me = app.In(Part.Staff).MapGroup("/api/me").WithTags("Clock").RequireAuthorization();

        me.MapGet("/clock", async (AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var (s, o) = await MineAsync(db, user);
            if (s is null || o is null) return Results.Ok(new MyClock(false, null, null, false, null, 0, false, null, 0));
            var open = await db.Shifts.Where(k => k.StaffId == s.Id && k.ClockOut == null).OrderByDescending(k => k.ClockIn).FirstOrDefaultAsync();
            var now = clock.GetUtcNow();
            var tz = Tz(o);
            var today = Loyalty.Today(Countries.Get(o.CountryCode), now);
            var rota = await db.RotaShifts.Where(x => x.StaffId == s.Id && x.Date == today && x.Published).OrderBy(x => x.Start).FirstOrDefaultAsync();
            var weekStart = Rota.WeekOf(today);
            var from = LocalStart(weekStart, tz);
            var week = await db.Shifts.Where(k => k.StaffId == s.Id && k.ClockIn >= from).ToListAsync();
            var hours = Math.Round(week.Sum(k => (decimal)((k.ClockOut ?? now) - k.ClockIn).TotalHours), 1);
            RotaShiftDto? todayDto = rota is null ? null : new(rota.Id, s.Id, s.Name, rota.Date, rota.Start, rota.End, rota.BreakMinutes,
                Rota.Hours(rota.Date, rota.Start, rota.End, rota.BreakMinutes), rota.Note, true, Rota.Attendance(rota, tz, week, now));
            return Results.Ok(new MyClock(true, s.Name, o.Name, open is not null, open?.ClockIn, Radius(o), Geo.Valid(o.Latitude, o.Longitude), todayDto, hours));
        });

        me.MapPost("/clock-in", async (ClockAt? at, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var (s, o) = await MineAsync(db, user);
            if (s is null || o is null) return Results.BadRequest("Your sign-in isn't linked to a staff record yet. Ask your manager.");
            if (WhereProblem(o, at) is { } problem) return Results.BadRequest(problem);
            if (People.Gone(s, o, clock.GetUtcNow()) is { } gone) return Results.Conflict(gone);
            if (await db.Shifts.AnyAsync(k => k.StaffId == s.Id && k.ClockOut == null)) return Results.Conflict("You're already clocked in.");
            db.Shifts.Add(new Shift { StaffId = s.Id, ClockIn = clock.GetUtcNow(), Source = "phone", InLat = at?.Latitude, InLng = at?.Longitude });
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        me.MapPost("/clock-out", async (ClockAt? at, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var (s, o) = await MineAsync(db, user);
            if (s is null || o is null) return Results.BadRequest("Your sign-in isn't linked to a staff record yet. Ask your manager.");
            var open = await db.Shifts.Where(k => k.StaffId == s.Id && k.ClockOut == null).OrderByDescending(k => k.ClockIn).FirstOrDefaultAsync();
            if (open is null) return Results.Conflict("You're not clocked in.");
            // Clocking out away from the outlet is allowed (a rider may finish on the road); the spot is kept for the manager.
            open.ClockOut = clock.GetUtcNow();
            open.OutLat = at?.Latitude;
            open.OutLng = at?.Longitude;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        me.MapGet("/payslips", async (AppDb db, ClaimsPrincipal user) =>
        {
            var (s, o) = await MineAsync(db, user);
            if (s is null || o is null) return Results.Ok(Array.Empty<PayslipDto>());
            var lines = await db.PayLines.Where(l => l.StaffId == s.Id)
                .Join(db.PayRuns.Where(r => r.Status == PayRunStatus.Final), l => l.PayRunId, r => r.Id, (l, r) => new { l, r })
                .OrderByDescending(x => x.r.Month).Take(24).ToListAsync();
            return Results.Ok(lines.Select(x => new PayslipDto(x.l.Id, o.Name, x.r.Month, x.r.Currency, ToDto(x.l))));
        });

        // ---- Managers: staff records and clock fixes ----
        var staff = app.MapGroup("/api/outlets/{outletId:int}/staff").WithTags("Staff").ForOutlet(Roles.Manager);

        staff.MapPut("/{staffId:int}", async (int outletId, int staffId, UpdateStaff req, AppDb db) =>
        {
            var s = await db.Staff.FirstOrDefaultAsync(x => x.Id == staffId && x.OutletId == outletId);
            if (s is null) return Results.NotFound();
            if (string.IsNullOrWhiteSpace(req.Name) || req.Name.Length > 80) return Results.BadRequest("A name is required.");
            if (req.HourlyRate < 0 || req.MonthlySalary is < 0) return Results.BadRequest("Pay can't be negative.");
            if (req.UserId is int uid)
            {
                if (!await db.Users.AnyAsync(u => u.Id == uid && u.OutletId == outletId)) return Results.BadRequest("That sign-in isn't at this outlet.");
                if (await db.Staff.AnyAsync(x => x.UserId == uid && x.Id != staffId)) return Results.Conflict("That sign-in is already linked to someone else.");
            }
            s.Name = req.Name.Trim();
            s.Role = req.Role;
            s.HourlyRate = req.HourlyRate;
            s.MonthlySalary = req.MonthlySalary is > 0 ? req.MonthlySalary : null;
            s.InContributions = req.InContributions;
            s.UserId = req.UserId;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        staff.In(Part.Staff).MapGet("/{staffId:int}/clocks", async (int outletId, int staffId, DateOnly? month, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null || !await db.Staff.AnyAsync(x => x.Id == staffId && x.OutletId == outletId)) return Results.NotFound();
            var tz = Tz(o);
            var today = Loyalty.Today(Countries.Get(o.CountryCode), clock.GetUtcNow());
            var m = month is { } x ? new DateOnly(x.Year, x.Month, 1) : new DateOnly(today.Year, today.Month, 1);
            var (a, b) = (LocalStart(m, tz), LocalStart(m.AddMonths(1), tz));
            var rows = await db.Shifts.Where(k => k.StaffId == staffId && ((k.ClockIn >= a && k.ClockIn < b) || k.ClockOut == null))
                .OrderByDescending(k => k.ClockIn).ToListAsync();
            return Results.Ok(rows.Select(ToDto));
        });

        static string? ClockProblem(SaveClock req, DateTimeOffset now)
        {
            if (string.IsNullOrWhiteSpace(req.Note) || req.Note.Trim().Length < 3) return "Say why you're changing it (for example \"forgot to clock out\").";
            if (req.Note.Length > 200) return "Keep the reason under 200 characters.";
            if (req.ClockIn > now.AddMinutes(5)) return "Clock-in can't be in the future.";
            if (req.ClockOut is { } o && (o <= req.ClockIn || o > now.AddMinutes(5))) return "Clock-out must be after clock-in and not in the future.";
            if (req.ClockOut is { } e && (e - req.ClockIn).TotalHours > 16) return "A shift can be at most 16 hours.";
            if (now - req.ClockIn > TimeSpan.FromDays(62)) return "Only the last two months can be changed.";
            return null;
        }

        staff.In(Part.Staff).MapPost("/{staffId:int}/clocks", async (int outletId, int staffId, SaveClock req, AppDb db, TimeProvider clock) =>
        {
            req = Utc(req);
            if (!await db.Staff.AnyAsync(x => x.Id == staffId && x.OutletId == outletId)) return Results.NotFound();
            var now = clock.GetUtcNow();
            if (ClockProblem(req, now) is { } p) return Results.BadRequest(p);
            if (req.ClockOut is null) return Results.BadRequest("A missed shift needs a clock-out time.");
            if (await Overlaps(db, staffId, null, req)) return Results.Conflict("That overlaps another clock record.");
            if (await InFinalRun(db, outletId, req.ClockIn)) return Results.Conflict("That month's pay is final. Add it to next month instead.");
            var k = new Shift { StaffId = staffId, ClockIn = req.ClockIn, ClockOut = req.ClockOut, Source = "fixed", EditNote = req.Note!.Trim(), EditedAt = now };
            db.Shifts.Add(k);
            await db.SaveChangesAsync();
            return Results.Ok(ToDto(k));
        });

        staff.In(Part.Staff).MapPut("/clocks/{id:int}", async (int outletId, int id, SaveClock req, AppDb db, TimeProvider clock) =>
        {
            req = Utc(req);
            var k = await db.Shifts.FirstOrDefaultAsync(x => x.Id == id && db.Staff.Any(s => s.Id == x.StaffId && s.OutletId == outletId));
            if (k is null) return Results.NotFound();
            var now = clock.GetUtcNow();
            if (ClockProblem(req, now) is { } p) return Results.BadRequest(p);
            if (await Overlaps(db, k.StaffId, id, req)) return Results.Conflict("That overlaps another clock record.");
            if (await InFinalRun(db, outletId, k.ClockIn) || await InFinalRun(db, outletId, req.ClockIn)) return Results.Conflict("That month's pay is final.");
            k.ClockIn = req.ClockIn;
            k.ClockOut = req.ClockOut;
            k.Source = "fixed";
            k.EditNote = req.Note!.Trim();
            k.EditedAt = now;
            await db.SaveChangesAsync();
            return Results.Ok(ToDto(k));
        });

        staff.In(Part.Staff).MapDelete("/clocks/{id:int}", async (int outletId, int id, AppDb db) =>
        {
            var k = await db.Shifts.FirstOrDefaultAsync(x => x.Id == id && db.Staff.Any(s => s.Id == x.StaffId && s.OutletId == outletId));
            if (k is null) return Results.NotFound();
            if (await InFinalRun(db, outletId, k.ClockIn)) return Results.Conflict("That month's pay is final.");
            db.Shifts.Remove(k);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        // ---- Managers: payroll ----
        var pay = app.In(Part.Staff).MapGroup("/api/outlets/{outletId:int}/payroll").WithTags("Payroll").ForOutlet(Roles.Manager);

        pay.MapGet("/terms", async (int outletId, AppDb db) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            return o is null ? Results.NotFound()
                : Results.Ok(new PayrollTermsDto(Payroll.Terms(o), Radius(o), Countries.Get(o.CountryCode).Currency, o.PayrollTerms is null));
        });

        pay.MapPut("/terms", async (int outletId, SavePayrollTerms req, AppDb db) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            if (req.ClockRadiusM is < 0 or > 2000) return Results.BadRequest("Clock-in distance must be 0 to 2000 m (0 turns the check off).");
            if (req.Terms is not null)
            {
                if (Payroll.Problem(req.Terms) is { } p) return Results.BadRequest(p);
                o.PayrollTerms = Payroll.ToJson(req.Terms with { Contributions = [.. req.Terms.Contributions.Select(c => c with { Name = c.Name.Trim() })] });
            }
            if (req.ClockRadiusM is not null) o.ClockRadiusM = req.ClockRadiusM;
            await db.SaveChangesAsync();
            return Results.Ok(new PayrollTermsDto(Payroll.Terms(o), Radius(o), Countries.Get(o.CountryCode).Currency, o.PayrollTerms is null));
        });

        pay.MapGet("/runs", async (int outletId, AppDb db) =>
        {
            var runs = await db.PayRuns.Include(r => r.Lines).Where(r => r.OutletId == outletId).OrderByDescending(r => r.Month).Take(24).ToListAsync();
            return Results.Ok(runs.Select(r => new PayRunSummary(r.Id, r.Month, r.Status.ToString(), r.Currency, r.Lines.Count, r.Lines.Sum(l => l.Net),
                r.Lines.Sum(l => l.Gross + l.EmployerContributions), r.Status == PayRunStatus.Final ? r.Lines.Count(l => l.PaidAt == null) : r.Lines.Count)));
        });

        // Starts a month's run, or works a draft out again from the latest clock-ins.
        pay.MapPost("/runs", async (int outletId, NewPayRun req, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var m = new DateOnly(req.Month.Year, req.Month.Month, 1);
            var today = Loyalty.Today(Countries.Get(o.CountryCode), clock.GetUtcNow());
            if (m > new DateOnly(today.Year, today.Month, 1)) return Results.BadRequest("That month hasn't started yet.");
            if (m < new DateOnly(today.Year, today.Month, 1).AddMonths(-24)) return Results.BadRequest("Pick a month in the last two years.");
            var run = await db.PayRuns.Include(r => r.Lines).FirstOrDefaultAsync(r => r.OutletId == outletId && r.Month == m);
            if (run?.Status == PayRunStatus.Final) return Results.Ok(ToDto(run, o));
            if (run is null)
            {
                run = new PayRun { OutletId = outletId, Month = m, Currency = Countries.Get(o.CountryCode).Currency, Terms = "", CreatedAt = clock.GetUtcNow() };
                db.PayRuns.Add(run);
            }
            await RefreshAsync(db, run, o);
            await db.SaveChangesAsync();
            return Results.Ok(ToDto(run, o));
        });

        pay.MapGet("/runs/{runId:int}", async (int outletId, int runId, AppDb db) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            var run = await db.PayRuns.Include(r => r.Lines).FirstOrDefaultAsync(r => r.Id == runId && r.OutletId == outletId);
            return run is null || o is null ? Results.NotFound() : Results.Ok(ToDto(run, o));
        });

        pay.MapPut("/runs/{runId:int}/lines/{lineId:int}", async (int outletId, int runId, int lineId, EditPayLine req, AppDb db) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            var run = await db.PayRuns.Include(r => r.Lines).FirstOrDefaultAsync(r => r.Id == runId && r.OutletId == outletId);
            var line = run?.Lines.FirstOrDefault(l => l.Id == lineId);
            if (o is null || run is null || line is null) return Results.NotFound();
            if (run.Status == PayRunStatus.Final) return Results.Conflict("This month's pay is final.");
            if (req.Bonus is < 0 or > 10_000_000 || req.Advance is < 0 or > 10_000_000) return Results.BadRequest("Bonus and advance must be 0 or more.");
            if (req.Note?.Length > 200) return Results.BadRequest("Keep the note under 200 characters.");
            line.Bonus = Math.Round(req.Bonus, 2);
            line.Advance = Math.Round(req.Advance, 2);
            line.Note = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim();
            await RefreshAsync(db, run, o);
            await db.SaveChangesAsync();
            return Results.Ok(ToDto(run, o));
        });

        pay.MapPost("/runs/{runId:int}/finalize", async (int outletId, int runId, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            var run = await db.PayRuns.Include(r => r.Lines).FirstOrDefaultAsync(r => r.Id == runId && r.OutletId == outletId);
            if (o is null || run is null) return Results.NotFound();
            if (run.Status == PayRunStatus.Final) return Results.Conflict("Already final.");
            var today = Loyalty.Today(Countries.Get(o.CountryCode), clock.GetUtcNow());
            if (run.Month.AddMonths(1) > today) return Results.BadRequest("You can make a month final once it has ended.");
            await RefreshAsync(db, run, o);
            var dto = ToDto(run, o);
            if (dto.Warnings.Count > 0) return Results.Conflict(string.Join(" ", dto.Warnings));
            if (run.Lines.Count == 0) return Results.BadRequest("Nobody worked this month.");
            run.Status = PayRunStatus.Final;
            run.FinalizedAt = clock.GetUtcNow();
            run.FinalizedBy = user.UserId();
            await db.SaveChangesAsync();
            return Results.Ok(ToDto(run, o));
        });

        pay.MapPost("/runs/{runId:int}/lines/{lineId:int}/paid", async (int outletId, int runId, int lineId, MarkPayslipPaid req, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            var run = await db.PayRuns.Include(r => r.Lines).FirstOrDefaultAsync(r => r.Id == runId && r.OutletId == outletId);
            var line = run?.Lines.FirstOrDefault(l => l.Id == lineId);
            if (o is null || run is null || line is null) return Results.NotFound();
            if (run.Status != PayRunStatus.Final) return Results.BadRequest("Make the month final before paying.");
            if (!PayMethods.Contains(req.Method)) return Results.BadRequest($"Method must be one of: {string.Join(", ", PayMethods)}.");
            if (line.PaidAt is not null) return Results.Conflict("Already paid.");
            line.PaidAt = clock.GetUtcNow();
            line.PaidMethod = req.Method;
            await db.SaveChangesAsync();
            return Results.Ok(ToDto(run, o));
        });

        pay.MapGet("/runs/{runId:int}/csv", async (int outletId, int runId, AppDb db) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            var run = await db.PayRuns.Include(r => r.Lines).FirstOrDefaultAsync(r => r.Id == runId && r.OutletId == outletId);
            if (o is null || run is null) return Results.NotFound();
            var dto = ToDto(run, o);
            var funds = dto.Lines.SelectMany(l => l.Contributions.Select(c => c.Name)).Distinct().ToList();
            var sb = new StringBuilder();
            sb.Append("Name,Role,Days,Regular hours,Overtime hours,Regular pay,Overtime pay,Bonus,Gross");
            foreach (var f in funds) sb.Append($",{Csv(f)} (staff),{Csv(f)} (employer)");
            sb.AppendLine(",Advance,Net pay,Paid,Method,Note");
            foreach (var l in dto.Lines)
            {
                sb.Append($"{Csv(l.Name)},{l.Role},{l.DaysWorked},{l.RegularHours},{l.OvertimeHours},{l.RegularPay},{l.OvertimePay},{l.Bonus},{l.Gross}");
                foreach (var f in funds)
                {
                    var c = l.Contributions.FirstOrDefault(x => x.Name == f);
                    sb.Append($",{c?.Employee ?? 0},{c?.Employer ?? 0}");
                }
                sb.AppendLine($",{l.Advance},{l.Net},{l.PaidAt?.ToString("yyyy-MM-dd") ?? ""},{l.PaidMethod},{Csv(l.Note ?? "")}");
            }
            return Results.File(Encoding.UTF8.GetBytes(sb.ToString()), "text/csv", $"payroll-{o.Name.ToLowerInvariant().Replace(' ', '-')}-{run.Month:yyyy-MM}.csv");
        });

        // ---- Head office: every outlet's payroll for a month ----
        app.In(Part.Staff).MapGet("/api/reports/payroll", async (DateOnly? month, AppDb db, TimeProvider clock) =>
        {
            var today = Countries.All.Values.Max(c => Loyalty.Today(c, clock.GetUtcNow()));
            var m = month is { } x ? new DateOnly(x.Year, x.Month, 1) : new DateOnly(today.Year, today.Month, 1).AddMonths(-1);
            var rows = new List<PayrollRow>();
            var runs = await db.PayRuns.Include(r => r.Lines).Where(r => r.Month == m).ToListAsync();
            foreach (var o in await db.Outlets.OrderBy(o => o.Id).ToListAsync())
            {
                var c = Countries.Get(o.CountryCode);
                var r = runs.FirstOrDefault(r => r.OutletId == o.Id);
                var cost = r?.Lines.Sum(l => l.Gross + l.EmployerContributions) ?? 0;
                rows.Add(new PayrollRow(o.Id, o.Name, r?.Id, c.Currency, r?.Status.ToString() ?? "Not started", r?.Lines.Count ?? 0,
                    r?.Lines.Sum(l => l.Gross) ?? 0, r?.Lines.Sum(l => l.Net) ?? 0, cost, Math.Round(cost * c.RateToInr, 2),
                    r is null ? 0 : r.Status == PayRunStatus.Final ? r.Lines.Count(l => l.PaidAt == null) : r.Lines.Count));
            }
            return Results.Ok(new { month = m, rows });
        }).WithTags("Reports").RequireAuthorization(Access.HeadOfficePolicy);
    }

    static SaveClock Utc(SaveClock r) => r with { ClockIn = r.ClockIn.ToUniversalTime(), ClockOut = r.ClockOut?.ToUniversalTime() };

    static string Csv(string s) => s.IndexOfAny([',', '"', '\n']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;

    static async Task<bool> Overlaps(AppDb db, int staffId, int? exceptId, SaveClock req)
    {
        var end = req.ClockOut ?? req.ClockIn.AddDays(2);
        return await db.Shifts.AnyAsync(k => k.StaffId == staffId && k.Id != (exceptId ?? 0)
            && k.ClockIn < end && (k.ClockOut == null || k.ClockOut > req.ClockIn));
    }

    static async Task<bool> InFinalRun(AppDb db, int outletId, DateTimeOffset at)
    {
        var o = await db.Outlets.FindAsync(outletId);
        if (o is null) return false;
        var local = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, Tz(o)).DateTime);
        var m = new DateOnly(local.Year, local.Month, 1);
        return await db.PayRuns.AnyAsync(r => r.OutletId == outletId && r.Month == m && r.Status == PayRunStatus.Final);
    }
}
