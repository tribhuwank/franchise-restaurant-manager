using System.Security.Claims;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Workforce;

public record SaveEquipment(string Name, string Kind, string? Make, string? Model, string? SerialNumber, DateOnly? InstalledOn, DateOnly? WarrantyUntil,
    int? ServiceEveryDays, DateOnly? LastServicedOn, string? ServiceContact, string? Notes, bool Retired = false);
public record ReportProblem(string Description, bool Urgent);
public record FixJob(string? Note, string? Vendor, decimal? Cost, string? PaidWith);
public record LogService(DateOnly? Date, string? Note, string? Vendor, decimal? Cost, string? PaidWith);
public record EquipmentDto(int Id, int OutletId, string Name, string Kind, string? Make, string? Model, string? SerialNumber, DateOnly? InstalledOn,
    DateOnly? WarrantyUntil, bool InWarranty, int? ServiceEveryDays, DateOnly? LastServicedOn, DateOnly? NextServiceDue, int? DaysToService, string? ServiceContact,
    string Status, string? Notes, int? OpenJobId);
public record EquipmentJobDto(int Id, int EquipmentId, string Equipment, int OutletId, string Outlet, string Kind, string Description, bool Urgent, string Status,
    DateTimeOffset ReportedAt, string? ReportedBy, DateTimeOffset? FixedAt, string? FixedBy, string? FixNote, string? Vendor, decimal? Cost, string? PaidWith,
    string Currency, int HoursDown);
public record OutletEquipment(IReadOnlyList<EquipmentDto> Items, IReadOnlyList<EquipmentJobDto> Open, IReadOnlyList<EquipmentJobDto> Recent, int Broken,
    int ServiceDue, decimal SpendThisMonth, string Currency);
public record QrReport(string Description, bool Urgent, string? Name);
public record QrEquipment(string Name, string Kind, string Outlet, string Status, string? OpenProblem, DateTimeOffset? ReportedAt, DateOnly? NextServiceDue);
public record EquipmentQr(int Id, string Token);
public record EquipmentOutletRow(int OutletId, string Outlet, int Items, int Broken, int ServiceDue, int OpenJobs, decimal SpendThisMonth, string Currency);
public record EquipmentOverview(IReadOnlyList<EquipmentOutletRow> Outlets, IReadOnlyList<EquipmentJobDto> Open, IReadOnlyList<EquipmentDto> Due,
    decimal SpendThisMonthInr, int Broken);

/// <summary>
/// Equipment maintenance: each outlet's machines with warranty and service schedule, breakdowns any staff member can report
/// from the phone, and repairs and services logged with their cost (booked to 6300 Repairs and maintenance).
/// </summary>
public static class EquipmentCare
{
    public const int DueWithinDays = 7;
    public static readonly string[] Kinds = ["Fridge", "Freezer", "Oven", "Fryer", "Gas range", "Grill", "Dishwasher", "Coffee machine", "Air conditioner",
        "Exhaust hood", "Generator", "Water filter", "Till and printer", "Other"];
    static readonly string[] PaidWithValues = ["Cash", "Bank", "Owed"];

    static IResult Problem(string message) => Results.ValidationProblem(new Dictionary<string, string[]> { ["equipment"] = [message] });
    static string? Clean(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim()[..Math.Min(max, s.Trim().Length)];
    static bool CanManage(ClaimsPrincipal user) => user.Role() is Roles.Manager || Roles.IsHeadOffice(user.Role());

    public static DateOnly Today(Outlet o, DateTimeOffset now) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(Countries.Get(o.CountryCode).TimeZone)).DateTime);

    public static DateOnly? NextService(Equipment e) =>
        e.ServiceEveryDays is int d && e.Status != EquipmentStatus.Retired ? (e.LastServicedOn ?? e.InstalledOn)?.AddDays(d) : null;

    /// <summary>Starting list for a new outlet. Service intervals are placeholders: use the makers' manuals.</summary>
    public static IEnumerable<(string Name, string Kind, int? Days)> Starter() =>
    [
        ("Walk-in chiller", "Fridge", 90), ("Upright freezer", "Freezer", 90), ("Gas range", "Gas range", 180), ("Deep fryer", "Fryer", 90),
        ("Combi oven", "Oven", 180), ("Dishwasher", "Dishwasher", 90), ("Exhaust hood", "Exhaust hood", 90), ("Water filter", "Water filter", 90),
        ("Till and receipt printer", "Till and printer", null),
    ];

    static EquipmentDto Dto(Equipment e, DateOnly today, int? openJob)
    {
        var next = NextService(e);
        return new(e.Id, e.OutletId, e.Name, e.Kind, e.Make, e.Model, e.SerialNumber, e.InstalledOn, e.WarrantyUntil, e.WarrantyUntil >= today, e.ServiceEveryDays,
            e.LastServicedOn, next, next is DateOnly n ? n.DayNumber - today.DayNumber : null, e.ServiceContact, e.Status.ToString(), e.Notes, openJob);
    }

    static async Task<List<EquipmentJobDto>> JobsAsync(AppDb db, IQueryable<EquipmentJob> q, DateTimeOffset now)
    {
        var jobs = await q.ToListAsync();
        var eIds = jobs.Select(j => j.EquipmentId).Distinct().ToList();
        var names = await db.Equipment.Where(e => eIds.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => e.Name);
        var uIds = jobs.SelectMany(j => new[] { j.ReportedByUserId ?? 0, j.FixedByUserId ?? 0 }).Distinct().ToList();
        var users = await db.Users.Where(u => uIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName);
        var outlets = await db.Outlets.ToDictionaryAsync(o => o.Id, o => o.Name);
        return jobs.Select(j => new EquipmentJobDto(j.Id, j.EquipmentId, names.GetValueOrDefault(j.EquipmentId, "?"), j.OutletId, outlets.GetValueOrDefault(j.OutletId, "?"),
            j.Kind.ToString(), j.Description, j.Urgent, j.Status.ToString(), j.ReportedAt, j.ReportedByUserId is int r ? users.GetValueOrDefault(r) : null, j.FixedAt,
            j.FixedByUserId is int f ? users.GetValueOrDefault(f) : null, j.FixNote, j.Vendor, j.Cost, j.PaidWith, j.Currency,
            j.Kind == EquipmentJobKind.Breakdown ? (int)((j.FixedAt ?? now) - j.ReportedAt).TotalHours : 0)).ToList();
    }

    static DateTimeOffset MonthStart(Outlet o, DateTimeOffset now)
    {
        var tz = TimeZoneInfo.FindSystemTimeZoneById(Countries.Get(o.CountryCode).TimeZone);
        var local = TimeZoneInfo.ConvertTime(now, tz);
        var first = new DateTime(local.Year, local.Month, 1);
        return new DateTimeOffset(first, tz.GetUtcOffset(first)).ToUniversalTime();
    }

    static async Task<decimal> SpendAsync(AppDb db, Outlet o, DateTimeOffset now)
    {
        var from = MonthStart(o, now);
        return await db.EquipmentJobs.Where(j => j.OutletId == o.Id && j.Status == EquipmentJobStatus.Fixed && j.FixedAt >= from).SumAsync(j => j.Cost ?? 0);
    }

    static string? CheckCost(decimal? cost, string? paidWith) =>
        cost is < 0 ? "The cost can't be negative."
        : cost > 0 && !PaidWithValues.Contains(paidWith) ? "Say how it was paid: cash, bank or not paid yet."
        : null;

    static string? Validate(SaveEquipment r) =>
        string.IsNullOrWhiteSpace(r.Name) ? "Give it a name."
        : !Kinds.Contains(r.Kind) ? "Choose what kind of equipment it is."
        : r.ServiceEveryDays is < 1 or > 1095 ? "Service every 1 to 1095 days, or leave it empty."
        : null;

    static void Apply(Equipment e, SaveEquipment r)
    {
        e.Name = Clean(r.Name, 80)!; e.Kind = r.Kind; e.Make = Clean(r.Make, 60); e.Model = Clean(r.Model, 60); e.SerialNumber = Clean(r.SerialNumber, 60);
        e.InstalledOn = r.InstalledOn; e.WarrantyUntil = r.WarrantyUntil; e.ServiceEveryDays = r.ServiceEveryDays; e.LastServicedOn = r.LastServicedOn;
        e.ServiceContact = Clean(r.ServiceContact, 120); e.Notes = Clean(r.Notes, 500);
        if (r.Retired) e.Status = EquipmentStatus.Retired;
        else if (e.Status == EquipmentStatus.Retired) e.Status = EquipmentStatus.Working;
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/outlets/{outletId:int}/equipment").WithTags("Equipment").ForOutlet(Roles.Manager, Roles.Cook, Roles.Cashier);

        g.MapGet("/", async (int outletId, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var now = clock.GetUtcNow();
            var today = Today(o, now);
            var items = await db.Equipment.Where(e => e.OutletId == outletId).OrderBy(e => e.Status == EquipmentStatus.Retired).ThenBy(e => e.Name).ToListAsync();
            var open = await JobsAsync(db, db.EquipmentJobs.Where(j => j.OutletId == outletId && j.Status == EquipmentJobStatus.Open).OrderByDescending(j => j.Urgent).ThenBy(j => j.ReportedAt), now);
            var recent = await JobsAsync(db, db.EquipmentJobs.Where(j => j.OutletId == outletId && j.Status == EquipmentJobStatus.Fixed).OrderByDescending(j => j.FixedAt).Take(10), now);
            var dtos = items.Select(e => Dto(e, today, open.FirstOrDefault(j => j.EquipmentId == e.Id)?.Id)).ToList();
            return Results.Ok(new OutletEquipment(dtos, open, recent, dtos.Count(e => e.Status == "Broken"), dtos.Count(e => e.DaysToService <= DueWithinDays),
                await SpendAsync(db, o, now), Countries.Get(o.CountryCode).Currency));
        });

        g.MapPost("/", async (int outletId, SaveEquipment req, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            if (!CanManage(user)) return Results.Forbid();
            if (Validate(req) is { } p) return Problem(p);
            var e = new Equipment { OutletId = outletId, Name = "", Kind = "", CreatedAt = clock.GetUtcNow() };
            Apply(e, req);
            db.Equipment.Add(e);
            await db.SaveChangesAsync();
            return Results.Created($"/api/outlets/{outletId}/equipment/{e.Id}", new { e.Id });
        });

        g.MapPost("/starter", async (int outletId, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            if (!CanManage(user)) return Results.Forbid();
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            if (await db.Equipment.AnyAsync(e => e.OutletId == outletId)) return Results.Conflict(new { message = "This outlet already has equipment listed." });
            var now = clock.GetUtcNow();
            var today = Today(o, now);
            db.Equipment.AddRange(Starter().Select(s => new Equipment { OutletId = outletId, Name = s.Name, Kind = s.Kind, ServiceEveryDays = s.Days, InstalledOn = today, CreatedAt = now }));
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        g.MapPut("/{id:int}", async (int outletId, int id, SaveEquipment req, AppDb db, ClaimsPrincipal user) =>
        {
            if (!CanManage(user)) return Results.Forbid();
            var e = await db.Equipment.SingleOrDefaultAsync(x => x.Id == id && x.OutletId == outletId);
            if (e is null) return Results.NotFound();
            if (Validate(req) is { } p) return Problem(p);
            Apply(e, req);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        g.MapPost("/{id:int}/report", async (int outletId, int id, ReportProblem req, AppDb db, ClaimsPrincipal user, TimeProvider clock, Platform.AlertSender alerts) =>
        {
            var e = await db.Equipment.SingleOrDefaultAsync(x => x.Id == id && x.OutletId == outletId);
            if (e is null || e.Status == EquipmentStatus.Retired) return Results.NotFound();
            var text = Clean(req.Description, 500);
            if (text is null) return Problem("Say what is wrong.");
            if (await db.EquipmentJobs.AnyAsync(j => j.EquipmentId == id && j.Kind == EquipmentJobKind.Breakdown && j.Status == EquipmentJobStatus.Open))
                return Results.Conflict(new { message = "A problem with this is already reported and not fixed yet." });
            var o = (await db.Outlets.FindAsync(outletId))!;
            var job = new EquipmentJob { EquipmentId = id, OutletId = outletId, Kind = EquipmentJobKind.Breakdown, Description = text, Urgent = req.Urgent,
                Status = EquipmentJobStatus.Open, ReportedAt = clock.GetUtcNow(), ReportedByUserId = user.UserId(), Currency = Countries.Get(o.CountryCode).Currency };
            db.EquipmentJobs.Add(job);
            e.Status = EquipmentStatus.Broken;
            await db.SaveChangesAsync();
            if (req.Urgent) await alerts.ManagersAsync(outletId, $"Urgent: {e.Name} broken", text, "/rota");
            return Results.Created($"/api/outlets/{outletId}/equipment/jobs/{job.Id}", new { job.Id });
        });

        // A QR sticker for the machine. Making a new one stops the old sticker working.
        g.MapPost("/{id:int}/qr", async (int outletId, int id, bool? renew, AppDb db, ClaimsPrincipal user) =>
        {
            if (!CanManage(user)) return Results.Forbid();
            var e = await db.Equipment.SingleOrDefaultAsync(x => x.Id == id && x.OutletId == outletId);
            if (e is null) return Results.NotFound();
            if (e.QrToken is null || renew == true) { e.QrToken = Selling.TableQr.NewToken(); await db.SaveChangesAsync(); }
            return Results.Ok(new EquipmentQr(e.Id, e.QrToken));
        });

        g.MapPost("/qr-all", async (int outletId, AppDb db, ClaimsPrincipal user) =>
        {
            if (!CanManage(user)) return Results.Forbid();
            var items = await db.Equipment.Where(x => x.OutletId == outletId && x.Status != EquipmentStatus.Retired).OrderBy(x => x.Name).ToListAsync();
            foreach (var e in items.Where(x => x.QrToken is null)) e.QrToken = Selling.TableQr.NewToken();
            await db.SaveChangesAsync();
            return Results.Ok(items.Select(e => new EquipmentQr(e.Id, e.QrToken!)).ToList());
        });

        // Scanning the sticker: anyone standing at the machine can see its state and report it broken, without signing in.
        var qr = app.MapGroup("/api/shop/equipment/{token}").WithTags("Equipment").AllowAnonymous().RequireRateLimiting(Selling.Shop.RateLimit);

        qr.MapGet("/", async (string token, AppDb db, TimeProvider clock) =>
        {
            var e = await db.Equipment.SingleOrDefaultAsync(x => x.QrToken == token && x.Status != EquipmentStatus.Retired);
            if (e is null) return Results.NotFound();
            var o = (await db.Outlets.FindAsync(e.OutletId))!;
            var open = await db.EquipmentJobs.Where(j => j.EquipmentId == e.Id && j.Kind == EquipmentJobKind.Breakdown && j.Status == EquipmentJobStatus.Open).FirstOrDefaultAsync();
            return Results.Ok(new QrEquipment(e.Name, e.Kind, o.Name, e.Status.ToString(), open?.Description, open?.ReportedAt, NextService(e)));
        });

        qr.MapPost("/report", async (string token, QrReport req, AppDb db, TimeProvider clock, Platform.AlertSender alerts) =>
        {
            var e = await db.Equipment.SingleOrDefaultAsync(x => x.QrToken == token && x.Status != EquipmentStatus.Retired);
            if (e is null) return Results.NotFound();
            var text = Clean(req.Description, 400);
            if (text is null) return Problem("Say what is wrong.");
            if (await db.EquipmentJobs.AnyAsync(j => j.EquipmentId == e.Id && j.Kind == EquipmentJobKind.Breakdown && j.Status == EquipmentJobStatus.Open))
                return Results.Conflict(new { message = "A problem with this is already reported and not fixed yet." });
            var who = Clean(req.Name, 60);
            var o = (await db.Outlets.FindAsync(e.OutletId))!;
            var job = new EquipmentJob { EquipmentId = e.Id, OutletId = e.OutletId, Kind = EquipmentJobKind.Breakdown, Description = who is null ? $"{text} (QR)" : $"{text} (QR, {who})",
                Urgent = req.Urgent, Status = EquipmentJobStatus.Open, ReportedAt = clock.GetUtcNow(), Currency = Countries.Get(o.CountryCode).Currency };
            db.EquipmentJobs.Add(job);
            e.Status = EquipmentStatus.Broken;
            await db.SaveChangesAsync();
            await alerts.ManagersAsync(e.OutletId, $"{(req.Urgent ? "Urgent: " : "")}{e.Name} reported broken", job.Description, "/rota");
            return Results.Ok(new { job.Id });
        });

        g.MapPost("/jobs/{jobId:int}/fix", async (int outletId, int jobId, FixJob req, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            if (!CanManage(user)) return Results.Forbid();
            var job = await db.EquipmentJobs.SingleOrDefaultAsync(j => j.Id == jobId && j.OutletId == outletId);
            if (job is null) return Results.NotFound();
            if (job.Status == EquipmentJobStatus.Fixed) return Results.Conflict(new { message = "Already fixed." });
            if (CheckCost(req.Cost, req.PaidWith) is { } p) return Problem(p);
            job.Status = EquipmentJobStatus.Fixed; job.FixedAt = clock.GetUtcNow(); job.FixedByUserId = user.UserId();
            job.FixNote = Clean(req.Note, 500); job.Vendor = Clean(req.Vendor, 80); job.Cost = req.Cost > 0 ? req.Cost : null; job.PaidWith = req.Cost > 0 ? req.PaidWith : null;
            var e = (await db.Equipment.FindAsync(job.EquipmentId))!;
            if (e.Status == EquipmentStatus.Broken) e.Status = EquipmentStatus.Working;
            await db.SaveChangesAsync();
            await Accounting.PostAsync(db, clock);
            return Results.NoContent();
        });

        g.MapPost("/{id:int}/service", async (int outletId, int id, LogService req, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            if (!CanManage(user)) return Results.Forbid();
            var e = await db.Equipment.SingleOrDefaultAsync(x => x.Id == id && x.OutletId == outletId);
            if (e is null) return Results.NotFound();
            if (CheckCost(req.Cost, req.PaidWith) is { } p) return Problem(p);
            var o = (await db.Outlets.FindAsync(outletId))!;
            var now = clock.GetUtcNow();
            var today = Today(o, now);
            var date = req.Date ?? today;
            if (date > today) return Problem("The service date can't be in the future.");
            var tz = TimeZoneInfo.FindSystemTimeZoneById(Countries.Get(o.CountryCode).TimeZone);
            var at = date == today ? now : new DateTimeOffset(date.ToDateTime(new TimeOnly(12, 0)), tz.GetUtcOffset(date.ToDateTime(new TimeOnly(12, 0)))).ToUniversalTime();
            db.EquipmentJobs.Add(new EquipmentJob
            {
                EquipmentId = id, OutletId = outletId, Kind = EquipmentJobKind.Service, Description = "Routine service", Status = EquipmentJobStatus.Fixed,
                ReportedAt = at, ReportedByUserId = user.UserId(), FixedAt = at, FixedByUserId = user.UserId(), FixNote = Clean(req.Note, 500), Vendor = Clean(req.Vendor, 80),
                Cost = req.Cost > 0 ? req.Cost : null, PaidWith = req.Cost > 0 ? req.PaidWith : null, Currency = Countries.Get(o.CountryCode).Currency,
            });
            if (e.LastServicedOn is null || date > e.LastServicedOn) e.LastServicedOn = date;
            await db.SaveChangesAsync();
            await Accounting.PostAsync(db, clock);
            return Results.NoContent();
        });

        app.MapGet("/api/equipment", async (AppDb db, TimeProvider clock) =>
        {
            var now = clock.GetUtcNow();
            var outlets = await db.Outlets.OrderBy(o => o.Id).ToListAsync();
            var items = await db.Equipment.Where(e => e.Status != EquipmentStatus.Retired).ToListAsync();
            var open = await JobsAsync(db, db.EquipmentJobs.Where(j => j.Status == EquipmentJobStatus.Open).OrderByDescending(j => j.Urgent).ThenBy(j => j.ReportedAt), now);
            var rows = new List<EquipmentOutletRow>();
            var due = new List<EquipmentDto>();
            decimal inr = 0;
            foreach (var o in outlets)
            {
                var today = Today(o, now);
                var mine = items.Where(e => e.OutletId == o.Id).Select(e => Dto(e, today, open.FirstOrDefault(j => j.EquipmentId == e.Id)?.Id)).ToList();
                var spend = await SpendAsync(db, o, now);
                inr += Billing.ToInr(Countries.Get(o.CountryCode), spend);
                due.AddRange(mine.Where(e => e.DaysToService <= DueWithinDays));
                rows.Add(new(o.Id, o.Name, mine.Count, mine.Count(e => e.Status == "Broken"), mine.Count(e => e.DaysToService <= DueWithinDays),
                    open.Count(j => j.OutletId == o.Id), spend, Countries.Get(o.CountryCode).Currency));
            }
            return Results.Ok(new EquipmentOverview(rows, open, due.OrderBy(e => e.DaysToService).ToList(), inr, rows.Sum(r => r.Broken)));
        }).WithTags("Equipment").RequireAuthorization(Access.HeadOfficePolicy);
    }
}
