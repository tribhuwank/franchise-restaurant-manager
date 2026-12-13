using System.Security.Claims;
using System.Text.Json;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Workforce;

public record OpsItem(string Text, bool Photo = false, bool Critical = false, bool? Ok = null, string? Note = null, string? PhotoFile = null, string? By = null,
    DateTimeOffset? At = null);
public record OpsItemDto(int Index, string Text, bool Photo, bool Critical, bool? Ok, string? Note, string? PhotoUrl, string? By, DateTimeOffset? At);
public record OpsTemplateDto(int Id, string Name, string Kind, string? CountryCode, bool Active, int SortOrder, IReadOnlyList<OpsItem> Items);
public record SaveOpsTemplate(string Name, OpsKind Kind, string? CountryCode, bool Active, int SortOrder, List<OpsItem> Items);
public record OpsRunDto(int Id, int OutletId, int TemplateId, string Name, string Kind, DateOnly Date, DateTimeOffset StartedAt, string StartedBy,
    DateTimeOffset? CompletedAt, string? CompletedBy, decimal? Score, int CriticalFails, int Answered, int Total, IReadOnlyList<OpsItemDto> Items);
public record OpsRunSummary(int Id, int TemplateId, string Name, string Kind, DateOnly Date, DateTimeOffset? CompletedAt, decimal? Score, int CriticalFails, int Answered, int Total);
public record OpsActionDto(int Id, int RunId, string Text, string? Note, bool Critical, DateOnly Due, bool Overdue, string Status, DateTimeOffset CreatedAt,
    DateTimeOffset? DoneAt, string? DoneNote, string? DonePhotoUrl);
public record OpsDaily(OpsTemplateDto Template, OpsRunSummary? Run);
public record OutletOps(DateOnly Date, IReadOnlyList<OpsDaily> Daily, IReadOnlyList<OpsRunSummary> Audits, OpsRunSummary? Onboarding, IReadOnlyList<OpsActionDto> Actions,
    IReadOnlyList<OpsTemplateDto> AuditTemplates, IReadOnlyList<OpsTemplateDto> OnboardingTemplates);
public record OpsOverviewRow(int OutletId, string Outlet, int DailyDone, int DailyTotal, IReadOnlyList<string> DailyMissing, OpsRunSummary? LastAudit,
    int OpenActions, int Overdue, OpsRunSummary? Onboarding);
public record StartRun(int TemplateId);
public record AnswerItem(bool? Ok, string? Note);
public record DoneAction(string? Note);

/// <summary>
/// Franchise operations: opening and closing checklists the outlet ticks off each day (with photos where proof matters),
/// hygiene and brand audits by head office with a score, actions for anything that failed, and the steps to open a new outlet.
/// Head office starts from a few ready-made lists and edits them to its own standards.
/// </summary>
public static class Ops
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public const long MaxPhotoBytes = 6 * 1024 * 1024;

    public static List<OpsItem> Read(string json) => JsonSerializer.Deserialize<List<OpsItem>>(json, Json) ?? [];
    static string Write(List<OpsItem> items) => JsonSerializer.Serialize(items, Json);
    public static string PhotoUrl(string file) => $"/api/ops/photos/{file}";

    /// <summary>Starting lists. Head office should change them to its own standards and local rules.</summary>
    public static IEnumerable<OpsTemplate> Defaults() =>
    [
        T("Opening checklist", OpsKind.Daily, 1,
            ("Fridge (0 to 5 °C) and freezer (-18 °C or colder) temperatures checked", true, true),
            ("Handwash basins have soap, running water and paper towels", false, true),
            ("Food in date, labelled and stored first in, first out", false, true),
            ("Gas lines and fire extinguisher checked", false, true),
            ("Floors, tables and counters clean", false, false),
            ("Staff in clean uniform, hair tied back, no jewellery", false, false),
            ("Till, card machine and receipt printer working", false, false),
            ("Toilets clean and stocked", false, false),
            ("Entrance and sign clean and lit", true, false)),
        T("Closing checklist", OpsKind.Daily, 2,
            ("Gas valves closed and equipment switched off", false, true),
            ("Fridge and freezer temperatures checked", true, true),
            ("All food covered, labelled and stored", false, true),
            ("Kitchen surfaces and equipment cleaned", false, false),
            ("Bins emptied, waste sorted, bin area clean", false, false),
            ("Cash counted and matches the till", false, false),
            ("Doors and windows locked", false, false)),
        T("Hygiene and brand audit", OpsKind.Audit, 3,
            ("No signs of pests (droppings, insects, gnawing)", true, true),
            ("Raw and cooked food kept apart in storage and prep", true, true),
            ("Food handlers trained in food safety, health cards current", false, true),
            ("Cooked food reaches 75 °C at the centre; hot holding above 63 °C", false, true),
            ("Drinking water filter serviced and water safe", false, true),
            ("Colour-coded chopping boards used correctly", false, false),
            ("Dishwashing hot enough, clean dishes stored covered", false, false),
            ("Waste sorted and bins lidded", false, false),
            ("Food licence and tax registration displayed", true, false),
            ("Brand standards: menu boards, uniforms, music, lighting", true, false),
            ("Dining area and toilets clean", true, false),
            ("Recipes followed: portion and presentation checked on two dishes", true, false)),
        T("New outlet onboarding", OpsKind.Onboarding, 4,
            ("Lease signed and site handed over", false, false),
            ("Company or firm registered; PAN/VAT (Nepal) or GSTIN (India)", false, false),
            ("Food licence (FSSAI in India; municipal and DFTQC in Nepal)", false, false),
            ("Fire safety approval", false, false),
            ("Kitchen fitted out to the brand layout", true, false),
            ("Equipment installed and tested", false, false),
            ("Sign and branding up", true, false),
            ("Outlet set up in the app: tables, menu prices, suppliers, delivery areas", false, false),
            ("Staff hired, sign-ins made, pay set up", false, false),
            ("Staff trained on recipes, hygiene and the till", false, false),
            ("SMS phone, receipt printer and card machine set up", false, false),
            ("Trial run for friends and family", false, false),
            ("Opening day", true, false)),
    ];

    static OpsTemplate T(string name, OpsKind kind, int order, params (string Text, bool Photo, bool Critical)[] items) =>
        new() { Name = name, Kind = kind, SortOrder = order, Items = Write(items.Select(i => new OpsItem(i.Text, i.Photo, i.Critical)).ToList()) };

    public static async Task EnsureDefaultsAsync(AppDb db)
    {
        if (await db.OpsTemplates.AnyAsync()) return;
        db.OpsTemplates.AddRange(Defaults());
        await db.SaveChangesAsync();
    }

    static OpsTemplateDto Dto(OpsTemplate t) => new(t.Id, t.Name, t.Kind.ToString(), t.CountryCode, t.Active, t.SortOrder, Read(t.Items));

    static OpsRunSummary Summary(OpsRun r)
    {
        var items = Read(r.Items);
        return new(r.Id, r.TemplateId, r.Name, r.Kind.ToString(), r.Date, r.CompletedAt, r.Score, r.CriticalFails, items.Count(i => i.Ok is not null), items.Count);
    }

    static async Task<OpsRunDto> DtoAsync(AppDb db, OpsRun r)
    {
        var ids = new[] { r.StartedByUserId, r.CompletedByUserId ?? 0 };
        var names = await db.Users.Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName);
        var items = Read(r.Items);
        return new(r.Id, r.OutletId, r.TemplateId, r.Name, r.Kind.ToString(), r.Date, r.StartedAt, names.GetValueOrDefault(r.StartedByUserId, "?"), r.CompletedAt,
            r.CompletedByUserId is int c ? names.GetValueOrDefault(c, "?") : null, r.Score, r.CriticalFails, items.Count(i => i.Ok is not null), items.Count,
            items.Select((i, n) => new OpsItemDto(n, i.Text, i.Photo, i.Critical, i.Ok, i.Note, i.PhotoFile is null ? null : PhotoUrl(i.PhotoFile), i.By, i.At)).ToList());
    }

    static OpsActionDto Dto(OpsAction a, DateOnly today) =>
        new(a.Id, a.RunId, a.Text, a.Note, a.Critical, a.Due, a.Status == OpsActionStatus.Open && a.Due < today, a.Status.ToString(), a.CreatedAt, a.DoneAt, a.DoneNote,
            a.DonePhoto is null ? null : PhotoUrl(a.DonePhoto));

    static DateOnly Today(Outlet o, DateTimeOffset now) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(Countries.Get(o.CountryCode).TimeZone)).DateTime);

    static bool Applies(OpsTemplate t, Outlet o) => t.Active && (t.CountryCode is null || t.CountryCode == o.CountryCode);

    /// <summary>Who may fill in a run: anyone at the outlet for daily lists; head office for audits; head office and the manager for onboarding.</summary>
    static bool CanAnswer(ClaimsPrincipal user, OpsKind kind) => kind switch
    {
        OpsKind.Daily => true,
        OpsKind.Audit => Roles.IsHeadOffice(user.Role()),
        _ => Roles.IsHeadOffice(user.Role()) || user.Role() == Roles.Manager,
    };

    static IResult Problem(string message) => Results.ValidationProblem(new Dictionary<string, string[]> { ["ops"] = [message] });

    /// <summary>Checks the file is a JPEG, PNG or WebP photo by its first bytes, and saves it under a random name.</summary>
    static async Task<(string? File, IResult? Error)> SavePhotoAsync(IFormFile file, IConfiguration cfg, IWebHostEnvironment env)
    {
        if (file.Length == 0 || file.Length > MaxPhotoBytes) return (null, Problem($"Send a photo up to {MaxPhotoBytes / 1024 / 1024} MB."));
        using var ms = new MemoryStream();
        await file.CopyToAsync(ms);
        var b = ms.ToArray();
        var ext = b is [0xFF, 0xD8, 0xFF, ..] ? "jpg" : b is [0x89, 0x50, 0x4E, 0x47, ..] ? "png"
            : b.Length > 12 && b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F' && b[8] == 'W' && b[9] == 'E' && b[10] == 'B' && b[11] == 'P' ? "webp" : null;
        if (ext is null) return (null, Problem("Send a JPEG, PNG or WebP photo."));
        var folder = ArMenu.Folder(cfg, env);
        Directory.CreateDirectory(folder);
        var name = $"ops-{Guid.NewGuid():N}.{ext}";
        await File.WriteAllBytesAsync(Path.Combine(folder, name), b);
        return (name, null);
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        // ---- Head office: the lists and every outlet at a glance ----
        var hq = app.MapGroup("/api/ops").WithTags("Operations").RequireAuthorization(Access.HeadOfficePolicy);

        hq.MapGet("/templates", async (AppDb db) =>
        {
            await EnsureDefaultsAsync(db);
            return (await db.OpsTemplates.OrderBy(t => t.SortOrder).ThenBy(t => t.Id).ToListAsync()).Select(Dto);
        });

        hq.MapPost("/templates", (SaveOpsTemplate req, AppDb db) => SaveTemplate(null, req, db));
        hq.MapPut("/templates/{id:int}", (int id, SaveOpsTemplate req, AppDb db) => SaveTemplate(id, req, db));

        hq.MapGet("/overview", async (AppDb db, TimeProvider clock) =>
        {
            await EnsureDefaultsAsync(db);
            var now = clock.GetUtcNow();
            var templates = await db.OpsTemplates.Where(t => t.Active && t.Kind == OpsKind.Daily).ToListAsync();
            var rows = new List<OpsOverviewRow>();
            foreach (var o in await db.Outlets.OrderBy(o => o.Id).ToListAsync())
            {
                var today = Today(o, now);
                var mine = templates.Where(t => Applies(t, o)).ToList();
                var runs = await db.OpsRuns.Where(r => r.OutletId == o.Id && r.Kind == OpsKind.Daily && r.Date == today && r.CompletedAt != null).Select(r => r.TemplateId).ToListAsync();
                var audit = await db.OpsRuns.Where(r => r.OutletId == o.Id && r.Kind == OpsKind.Audit && r.CompletedAt != null).OrderByDescending(r => r.CompletedAt).FirstOrDefaultAsync();
                var onboarding = await db.OpsRuns.Where(r => r.OutletId == o.Id && r.Kind == OpsKind.Onboarding && r.CompletedAt == null).OrderByDescending(r => r.Id).FirstOrDefaultAsync();
                var open = await db.OpsActions.Where(a => a.OutletId == o.Id && a.Status == OpsActionStatus.Open).Select(a => a.Due).ToListAsync();
                rows.Add(new OpsOverviewRow(o.Id, o.Name, mine.Count(t => runs.Contains(t.Id)), mine.Count, mine.Where(t => !runs.Contains(t.Id)).Select(t => t.Name).ToList(),
                    audit is null ? null : Summary(audit), open.Count, open.Count(d => d < today), onboarding is null ? null : Summary(onboarding)));
            }
            return Results.Ok(rows);
        });

        // Photos have random names that can't be guessed, so images load without a sign-in header.
        app.MapGet("/api/ops/photos/{file}", (string file, IConfiguration cfg, IWebHostEnvironment env, HttpContext http) =>
        {
            var m = System.Text.RegularExpressions.Regex.Match(file, "^ops-[0-9a-f]{32}\\.(jpg|png|webp)$");
            if (!m.Success) return Results.NotFound();
            var path = Path.Combine(ArMenu.Folder(cfg, env), file);
            if (!File.Exists(path)) return Results.NotFound();
            http.Response.Headers.CacheControl = "private, max-age=31536000, immutable";
            return Results.File(path, m.Groups[1].Value switch { "jpg" => "image/jpeg", "png" => "image/png", _ => "image/webp" });
        }).WithTags("Operations");

        // ---- Outlet ----
        var g = app.MapGroup("/api/outlets/{outletId:int}/ops").WithTags("Operations").ForOutlet(Roles.Manager, Roles.Cashier, Roles.Cook);

        g.MapGet("/", async (int outletId, AppDb db, TimeProvider clock) =>
        {
            await EnsureDefaultsAsync(db);
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var today = Today(o, clock.GetUtcNow());
            var templates = (await db.OpsTemplates.OrderBy(t => t.SortOrder).ThenBy(t => t.Id).ToListAsync()).Where(t => Applies(t, o)).ToList();
            var todays = await db.OpsRuns.Where(r => r.OutletId == outletId && r.Kind == OpsKind.Daily && r.Date == today).ToListAsync();
            var audits = await db.OpsRuns.Where(r => r.OutletId == outletId && r.Kind == OpsKind.Audit).OrderByDescending(r => r.Id).Take(10).ToListAsync();
            var onboarding = await db.OpsRuns.Where(r => r.OutletId == outletId && r.Kind == OpsKind.Onboarding).OrderByDescending(r => r.Id).FirstOrDefaultAsync();
            var actions = await db.OpsActions.Where(a => a.OutletId == outletId && a.Status == OpsActionStatus.Open).OrderBy(a => a.Due).ThenBy(a => a.Id).ToListAsync();
            return Results.Ok(new OutletOps(today,
                templates.Where(t => t.Kind == OpsKind.Daily).Select(t => new OpsDaily(Dto(t), todays.FirstOrDefault(r => r.TemplateId == t.Id) is { } r ? Summary(r) : null)).ToList(),
                audits.Select(Summary).ToList(), onboarding is null ? null : Summary(onboarding), actions.Select(a => Dto(a, today)).ToList(),
                templates.Where(t => t.Kind == OpsKind.Audit).Select(Dto).ToList(), templates.Where(t => t.Kind == OpsKind.Onboarding).Select(Dto).ToList()));
        });

        // Start a list, or carry on with today's if someone already started it.
        g.MapPost("/runs", async (int outletId, StartRun req, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            var t = await db.OpsTemplates.FindAsync(req.TemplateId);
            if (o is null || t is null || !Applies(t, o)) return Results.NotFound();
            if (t.Kind != OpsKind.Daily && !Roles.IsHeadOffice(user.Role())) return Results.Forbid();
            var now = clock.GetUtcNow();
            var today = Today(o, now);
            var existing = t.Kind switch
            {
                OpsKind.Daily => await db.OpsRuns.FirstOrDefaultAsync(r => r.OutletId == outletId && r.TemplateId == t.Id && r.Date == today),
                OpsKind.Onboarding => await db.OpsRuns.FirstOrDefaultAsync(r => r.OutletId == outletId && r.Kind == OpsKind.Onboarding && r.CompletedAt == null),
                _ => await db.OpsRuns.FirstOrDefaultAsync(r => r.OutletId == outletId && r.TemplateId == t.Id && r.CompletedAt == null),
            };
            if (existing is not null) return Results.Ok(await DtoAsync(db, existing));
            var run = new OpsRun { OutletId = outletId, TemplateId = t.Id, Name = t.Name, Kind = t.Kind, Date = today, Items = t.Items, StartedAt = now, StartedByUserId = user.UserId() };
            db.OpsRuns.Add(run);
            await db.SaveChangesAsync();
            return Results.Created($"/api/outlets/{outletId}/ops/runs/{run.Id}", await DtoAsync(db, run));
        });

        g.MapGet("/runs/{runId:int}", async (int outletId, int runId, AppDb db) =>
            await db.OpsRuns.SingleOrDefaultAsync(r => r.Id == runId && r.OutletId == outletId) is { } r ? Results.Ok(await DtoAsync(db, r)) : Results.NotFound());

        g.MapPut("/runs/{runId:int}/items/{index:int}", async (int outletId, int runId, int index, AnswerItem req, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var r = await db.OpsRuns.SingleOrDefaultAsync(x => x.Id == runId && x.OutletId == outletId);
            if (r is null) return Results.NotFound();
            if (!CanAnswer(user, r.Kind)) return Results.Forbid();
            if (r.CompletedAt is not null) return Results.Conflict("This list is finished.");
            var items = Read(r.Items);
            if (index < 0 || index >= items.Count) return Results.NotFound();
            var note = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim()[..Math.Min(300, req.Note.Trim().Length)];
            items[index] = items[index] with { Ok = req.Ok, Note = note, By = user.FindFirstValue(Claims.DisplayName) ?? user.Identity?.Name, At = clock.GetUtcNow() };
            r.Items = Write(items);
            await db.SaveChangesAsync();
            return Results.Ok(await DtoAsync(db, r));
        });

        g.MapPost("/runs/{runId:int}/items/{index:int}/photo", async (int outletId, int runId, int index, [FromForm] IFormFile file, AppDb db, ClaimsPrincipal user,
            IConfiguration cfg, IWebHostEnvironment env) =>
        {
            var r = await db.OpsRuns.SingleOrDefaultAsync(x => x.Id == runId && x.OutletId == outletId);
            if (r is null) return Results.NotFound();
            if (!CanAnswer(user, r.Kind)) return Results.Forbid();
            if (r.CompletedAt is not null) return Results.Conflict("This list is finished.");
            var items = Read(r.Items);
            if (index < 0 || index >= items.Count) return Results.NotFound();
            var (name, error) = await SavePhotoAsync(file, cfg, env);
            if (error is not null) return error;
            var old = items[index].PhotoFile;
            items[index] = items[index] with { PhotoFile = name };
            r.Items = Write(items);
            await db.SaveChangesAsync();
            if (old is not null) File.Delete(Path.Combine(ArMenu.Folder(cfg, env), old));
            return Results.Ok(await DtoAsync(db, r));
        }).DisableAntiforgery();

        // Finish: every item answered, photos where asked. Anything failed becomes an action, due tomorrow if critical, else in a week.
        g.MapPost("/runs/{runId:int}/complete", async (int outletId, int runId, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var r = await db.OpsRuns.SingleOrDefaultAsync(x => x.Id == runId && x.OutletId == outletId);
            var o = await db.Outlets.FindAsync(outletId);
            if (r is null || o is null) return Results.NotFound();
            if (!CanAnswer(user, r.Kind)) return Results.Forbid();
            if (r.CompletedAt is not null) return Results.Conflict("This list is already finished.");
            var items = Read(r.Items);
            if (items.FirstOrDefault(i => i.Ok is null) is { } open) return Problem($"Answer every item first: \"{open.Text}\".");
            if (items.FirstOrDefault(i => i.Photo && i.Ok == true && i.PhotoFile is null) is { } nophoto) return Problem($"Add a photo for \"{nophoto.Text}\".");
            if (r.Kind == OpsKind.Onboarding && items.Any(i => i.Ok != true)) return Problem("Every step must be done before onboarding is finished.");
            var now = clock.GetUtcNow();
            var today = Today(o, now);
            (r.CompletedAt, r.CompletedByUserId) = (now, user.UserId());
            r.Score = items.Count == 0 ? 1 : Math.Round((decimal)items.Count(i => i.Ok == true) / items.Count, 3);
            r.CriticalFails = items.Count(i => i.Critical && i.Ok == false);
            if (r.Kind != OpsKind.Onboarding)
                foreach (var i in items.Where(i => i.Ok == false))
                    db.OpsActions.Add(new OpsAction { OutletId = outletId, RunId = r.Id, Text = i.Text[..Math.Min(200, i.Text.Length)], Note = i.Note, Critical = i.Critical,
                        Due = today.AddDays(i.Critical ? 1 : 7), Status = OpsActionStatus.Open, CreatedAt = now });
            await db.SaveChangesAsync();
            return Results.Ok(await DtoAsync(db, r));
        });

        g.MapGet("/actions", async (int outletId, bool? open, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var today = Today(o, clock.GetUtcNow());
            var q = db.OpsActions.Where(a => a.OutletId == outletId);
            if (open != false) q = q.Where(a => a.Status == OpsActionStatus.Open);
            return Results.Ok((await q.OrderByDescending(a => a.Status == OpsActionStatus.Open).ThenBy(a => a.Due).Take(200).ToListAsync()).Select(a => Dto(a, today)));
        });

        g.MapPost("/actions/{id:int}/photo", async (int outletId, int id, [FromForm] IFormFile file, AppDb db, IConfiguration cfg, IWebHostEnvironment env, TimeProvider clock) =>
        {
            var a = await db.OpsActions.SingleOrDefaultAsync(x => x.Id == id && x.OutletId == outletId);
            var o = await db.Outlets.FindAsync(outletId);
            if (a is null || o is null) return Results.NotFound();
            if (a.Status != OpsActionStatus.Open) return Results.Conflict("This action is closed.");
            var (name, error) = await SavePhotoAsync(file, cfg, env);
            if (error is not null) return error;
            if (a.DonePhoto is not null) File.Delete(Path.Combine(ArMenu.Folder(cfg, env), a.DonePhoto));
            a.DonePhoto = name;
            await db.SaveChangesAsync();
            return Results.Ok(Dto(a, Today(o, clock.GetUtcNow())));
        }).DisableAntiforgery();

        // Put right: a note saying what was done; critical ones need a photo as proof.
        g.MapPost("/actions/{id:int}/done", async (int outletId, int id, DoneAction req, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var a = await db.OpsActions.SingleOrDefaultAsync(x => x.Id == id && x.OutletId == outletId);
            var o = await db.Outlets.FindAsync(outletId);
            if (a is null || o is null) return Results.NotFound();
            if (a.Status != OpsActionStatus.Open) return Results.Conflict("This action is already closed.");
            if (string.IsNullOrWhiteSpace(req.Note)) return Problem("Say what was done.");
            if (a.Critical && a.DonePhoto is null) return Problem("Add a photo showing it's put right.");
            var now = clock.GetUtcNow();
            (a.Status, a.DoneAt, a.DoneByUserId, a.DoneNote) = (OpsActionStatus.Done, now, user.UserId(), req.Note.Trim()[..Math.Min(300, req.Note.Trim().Length)]);
            await db.SaveChangesAsync();
            return Results.Ok(Dto(a, Today(o, now)));
        });
    }

    static async Task<IResult> SaveTemplate(int? id, SaveOpsTemplate req, AppDb db)
    {
        if (string.IsNullOrWhiteSpace(req.Name) || req.Name.Trim().Length > 80) return Problem("Give the list a name, up to 80 letters.");
        if (req.CountryCode is not (null or "NP" or "IN")) return Problem("Country is NP, IN, or empty for every outlet.");
        var items = (req.Items ?? []).Where(i => !string.IsNullOrWhiteSpace(i.Text))
            .Select(i => new OpsItem(i.Text.Trim()[..Math.Min(200, i.Text.Trim().Length)], i.Photo, i.Critical)).ToList();
        if (items.Count is 0 or > 60) return Problem("A list needs 1 to 60 items.");
        var t = id is int x ? await db.OpsTemplates.FindAsync(x) : new OpsTemplate { Name = "", Items = "[]" };
        if (t is null) return Results.NotFound();
        (t.Name, t.Kind, t.CountryCode, t.Active, t.SortOrder, t.Items) = (req.Name.Trim(), req.Kind, req.CountryCode, req.Active, req.SortOrder, Write(items));
        if (id is null) db.OpsTemplates.Add(t);
        await db.SaveChangesAsync();
        return id is null ? Results.Created($"/api/ops/templates/{t.Id}", Dto(t)) : Results.Ok(Dto(t));
    }
}
