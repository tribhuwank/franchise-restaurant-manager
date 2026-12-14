using System.Security.Claims;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Platform;

public record SaveNotice(string Title, string Body, string? CountryCode = null, int? OutletId = null, bool Urgent = false, DateOnly? ShowUntil = null);
public record NoticeDto(int Id, string Title, string Body, string For, bool Urgent, DateOnly? ShowUntil, string From, DateTimeOffset At, bool Read, int ReadBy = 0, int Managers = 0);

/// <summary>Head office notices to outlets (a new price list, a hygiene reminder, a holiday rota), shown on the outlet site until read.</summary>
public static class Notices
{
    static IQueryable<Notice> Live(AppDb db, DateOnly today) => db.Notices.Where(n => !n.Removed && (n.ShowUntil == null || n.ShowUntil >= today));

    static string For(Notice n, Dictionary<int, string> outlets) =>
        n.OutletId is int o ? outlets.GetValueOrDefault(o) ?? "One outlet" : n.CountryCode switch { "NP" => "Nepal outlets", "IN" => "India outlets", _ => "All outlets" };

    static DateOnly Today(TimeProvider clock) => DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);

    public static void Map(IEndpointRouteBuilder app)
    {
        var hq = app.MapGroup("/api/notices").WithTags("Notices").RequireAuthorization(Access.HeadOfficePolicy);

        hq.MapGet("/", async (AppDb db) =>
        {
            var list = await db.Notices.Where(n => !n.Removed).OrderByDescending(n => n.CreatedAt).Take(100).ToListAsync();
            var outlets = await db.Outlets.ToDictionaryAsync(o => o.Id, o => o.Name);
            var managers = await db.Users.Where(u => u.Role == Roles.Manager && u.Active && u.OutletId != null).Select(u => new { u.Id, u.OutletId }).ToListAsync();
            var outletCountry = await db.Outlets.ToDictionaryAsync(o => o.Id, o => o.CountryCode);
            var ids = list.Select(n => n.Id).ToList();
            var reads = await db.NoticeReads.Where(r => ids.Contains(r.NoticeId)).ToListAsync();
            var names = await db.Users.Where(u => list.Select(n => n.CreatedByUserId).Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName);
            return list.Select(n =>
            {
                var meant = managers.Where(m => n.OutletId is int o ? m.OutletId == o : n.CountryCode is null || outletCountry.GetValueOrDefault(m.OutletId!.Value) == n.CountryCode)
                    .Select(m => m.Id).ToHashSet();
                return new NoticeDto(n.Id, n.Title, n.Body, For(n, outlets), n.Urgent, n.ShowUntil, names.GetValueOrDefault(n.CreatedByUserId) ?? "Head office", n.CreatedAt,
                    false, reads.Count(r => r.NoticeId == n.Id && meant.Contains(r.UserId)), meant.Count);
            });
        });

        hq.MapPost("/", async (SaveNotice req, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var title = req.Title?.Trim() ?? "";
            var body = req.Body?.Trim() ?? "";
            var errors = new Dictionary<string, string[]>();
            if (title.Length is 0 or > 120) errors["title"] = ["Give the notice a short title (up to 120 letters)."];
            if (body.Length is 0 or > 2000) errors["body"] = ["Write the notice (up to 2000 letters)."];
            if (req.CountryCode is not (null or "NP" or "IN")) errors["countryCode"] = ["Choose Nepal, India or all countries."];
            if (req.OutletId is int oid && !await db.Outlets.AnyAsync(o => o.Id == oid)) errors["outletId"] = ["That outlet doesn't exist."];
            if (errors.Count > 0) return Results.ValidationProblem(errors);
            var n = new Notice { Title = title, Body = body, CountryCode = req.OutletId is null ? req.CountryCode : null, OutletId = req.OutletId, Urgent = req.Urgent,
                ShowUntil = req.ShowUntil, CreatedByUserId = user.UserId(), CreatedAt = clock.GetUtcNow() };
            db.Notices.Add(n);
            await db.SaveChangesAsync();
            return Results.Created($"/api/notices/{n.Id}", new { n.Id });
        });

        hq.MapDelete("/{id:int}", async (int id, AppDb db) =>
        {
            var n = await db.Notices.FindAsync(id);
            if (n is null) return Results.NotFound();
            n.Removed = true;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        var g = app.MapGroup("/api/outlets/{outletId:int}/notices").WithTags("Notices").ForOutlet(Roles.Manager);

        g.MapGet("/", async (int outletId, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var me = user.UserId();
            var list = await Live(db, Today(clock)).Where(n => n.OutletId == outletId || (n.OutletId == null && (n.CountryCode == null || n.CountryCode == o.CountryCode)))
                .OrderByDescending(n => n.CreatedAt).Take(50).ToListAsync();
            var ids = list.Select(n => n.Id).ToList();
            var read = await db.NoticeReads.Where(r => r.UserId == me && ids.Contains(r.NoticeId)).Select(r => r.NoticeId).ToListAsync();
            var names = await db.Users.Where(u => list.Select(n => n.CreatedByUserId).Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName);
            var outlets = new Dictionary<int, string> { [o.Id] = o.Name };
            return Results.Ok(list.Select(n => new NoticeDto(n.Id, n.Title, n.Body, For(n, outlets), n.Urgent, n.ShowUntil,
                names.GetValueOrDefault(n.CreatedByUserId) ?? "Head office", n.CreatedAt, read.Contains(n.Id))));
        });

        g.MapPost("/{id:int}/read", async (int outletId, int id, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var me = user.UserId();
            if (!await db.Notices.AnyAsync(n => n.Id == id)) return Results.NotFound();
            if (!await db.NoticeReads.AnyAsync(r => r.NoticeId == id && r.UserId == me))
            {
                db.NoticeReads.Add(new NoticeRead { NoticeId = id, UserId = me, ReadAt = clock.GetUtcNow() });
                try { await db.SaveChangesAsync(); } catch (DbUpdateException) { }
            }
            return Results.NoContent();
        });
    }
}
