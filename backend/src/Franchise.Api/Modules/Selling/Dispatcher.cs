using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Selling;

public record DispatchSettings(bool AutoAssign, int MaxPerRider);
public record SetAutoAssign(bool On);
public record SetDuty(bool OnDuty);
public record DutyDto(bool OnDuty, DateTimeOffset? Since);
public record AssignedCount(int Assigned);

/// <summary>
/// Gives waiting deliveries to riders on duty, when the outlet has automatic assignment on. The best rider is the one
/// with the fewest deliveries in hand, then the one nearest the outlet, then the one who has waited longest since their last.
/// A rider can carry <see cref="MaxPerRider"/> at once, picked up together; one already on the road gets nothing new.
/// </summary>
public static class Dispatcher
{
    public const int MaxPerRider = 2;

    static readonly OrderStatus[] Sendable = [OrderStatus.New, OrderStatus.Preparing, OrderStatus.Ready];

    public static bool Declined(DeliveryJob j, int riderId) =>
        j.DeclinedBy is { } list && list.Split(',').Contains(riderId.ToString());

    /// <summary>Assigns what it can at one outlet. Returns how many deliveries were given out.</summary>
    public static async Task<int> AssignAsync(AppDb db, int outletId, DateTimeOffset now, CancellationToken ct = default)
    {
        var outlet = await db.Outlets.FindAsync([outletId], ct);
        if (outlet is null || !outlet.AutoAssign) return 0;
        var waiting = await db.DeliveryJobs.Include(j => j.Order)
            .Where(j => j.OutletId == outletId && j.Status == DeliveryStatus.Waiting && Sendable.Contains(j.Order!.Status))
            .OrderBy(j => j.CreatedAt).ToListAsync(ct);
        if (waiting.Count == 0) return 0;

        var onDuty = await db.RiderDuties.Where(d => d.OutletId == outletId && d.OnDuty).Select(d => d.UserId).ToListAsync(ct);
        var riders = await db.Users.Where(u => onDuty.Contains(u.Id) && u.Active && u.Role == Roles.Rider && u.OutletId == outletId).ToListAsync(ct);
        if (riders.Count == 0) return 0;
        var ids = riders.Select(r => r.Id).ToList();
        var inHand = await db.DeliveryJobs.Where(j => j.RiderId != null && ids.Contains(j.RiderId.Value)
            && (j.Status == DeliveryStatus.Assigned || j.Status == DeliveryStatus.OnTheWay)).ToListAsync(ct);
        var lastDone = await db.DeliveryJobs.Where(j => j.RiderId != null && ids.Contains(j.RiderId.Value) && j.FinishedAt != null)
            .GroupBy(j => j.RiderId!.Value).Select(g => new { Id = g.Key, At = g.Max(j => j.FinishedAt) }).ToDictionaryAsync(x => x.Id, x => x.At, ct);
        var fresh = now.AddMinutes(-Shop.RiderFreshMinutes);
        var where = await db.RiderPositions.Where(p => ids.Contains(p.UserId) && p.At >= fresh).ToDictionaryAsync(p => p.UserId, ct);

        int Load(int id) => inHand.Count(j => j.RiderId == id);
        bool OnRoad(int id) => inHand.Any(j => j.RiderId == id && j.Status == DeliveryStatus.OnTheWay);
        double Away(int id) => where.TryGetValue(id, out var p) && outlet.Latitude is double la && outlet.Longitude is double lo
            ? Geo.Km(p.Latitude, p.Longitude, la, lo) : 50;

        var given = 0;
        foreach (var job in waiting)
        {
            var pick = riders.Where(r => !OnRoad(r.Id) && Load(r.Id) < MaxPerRider && !Declined(job, r.Id))
                .OrderBy(r => Load(r.Id)).ThenBy(r => Away(r.Id)).ThenBy(r => lastDone.GetValueOrDefault(r.Id) ?? DateTimeOffset.MinValue)
                .FirstOrDefault();
            if (pick is null) continue;
            // Someone may have taken it by hand a moment ago: only change it if it is still waiting.
            var changed = await db.DeliveryJobs.Where(j => j.Id == job.Id && j.Status == DeliveryStatus.Waiting && j.RiderId == null)
                .ExecuteUpdateAsync(s => s.SetProperty(j => j.Status, DeliveryStatus.Assigned).SetProperty(j => j.RiderId, pick.Id)
                    .SetProperty(j => j.RiderName, pick.DisplayName).SetProperty(j => j.AssignedAt, now).SetProperty(j => j.AutoAssigned, true), ct);
            if (changed == 0) continue;
            await AlertInterceptor.RaiseAsync(db, new(AlertKind.RiderAssigned, job.OrderId, pick.Id));
            inHand.Add(new DeliveryJob { RiderId = pick.Id, Status = DeliveryStatus.Assigned, Phone = "", Address = "", ZoneName = "" });
            given++;
        }
        return given;
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/outlets/{outletId:int}").WithTags("Own delivery");

        g.MapGet("/dispatch", async (int outletId, AppDb db) =>
            await db.Outlets.FindAsync(outletId) is { } o ? Results.Ok(new DispatchSettings(o.AutoAssign, MaxPerRider)) : Results.NotFound())
            .ForOutlet(Roles.Manager, Roles.Cashier, Roles.Rider);

        g.MapPut("/dispatch", async (int outletId, SetAutoAssign req, AppDb db, TimeProvider clock, HttpContext http) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            o.AutoAssign = req.On;
            await db.SaveChangesAsync();
            http.AuditNote(req.On ? "automatic assignment on" : "automatic assignment off");
            await AssignAsync(db, outletId, clock.GetUtcNow());
            return Results.Ok(new DispatchSettings(o.AutoAssign, MaxPerRider));
        }).ForOutlet(Roles.Manager);

        g.MapPost("/deliveries/auto-assign", async (int outletId, AppDb db, TimeProvider clock) =>
            Results.Ok(new AssignedCount(await AssignAsync(db, outletId, clock.GetUtcNow())))).ForOutlet(Roles.Manager, Roles.Cashier);

        g.MapGet("/duty", async (int outletId, HttpContext http, AppDb db) =>
        {
            var d = await db.RiderDuties.FindAsync(http.User.UserId());
            return Results.Ok(d is { OnDuty: true } && d.OutletId == outletId ? new DutyDto(true, d.Since) : new DutyDto(false, d?.Since));
        }).ForOutlet(Roles.Rider);

        g.MapPut("/duty", async (int outletId, SetDuty req, HttpContext http, AppDb db, TimeProvider clock) =>
        {
            var id = http.User.UserId();
            var now = clock.GetUtcNow();
            if (!req.OnDuty && await db.DeliveryJobs.AnyAsync(j => j.RiderId == id && (j.Status == DeliveryStatus.Assigned || j.Status == DeliveryStatus.OnTheWay)))
                return Results.Conflict("Finish your deliveries, or hand them back, before going off duty.");
            var d = await db.RiderDuties.FindAsync(id);
            if (d is null) db.RiderDuties.Add(d = new RiderDuty { UserId = id });
            if (d.OnDuty != req.OnDuty || d.OutletId != outletId) d.Since = now;
            d.OutletId = outletId;
            d.OnDuty = req.OnDuty;
            await db.SaveChangesAsync();
            http.AuditNote(req.OnDuty ? "on duty" : "off duty");
            if (req.OnDuty) await AssignAsync(db, outletId, now);
            return Results.Ok(new DutyDto(d.OnDuty, d.Since));
        }).ForOutlet(Roles.Rider);
    }
}

/// <summary>Runs the dispatcher every few seconds at outlets with automatic assignment, so orders the kitchen finishes go out on their own.</summary>
public sealed class DispatchSweeper(IServiceScopeFactory scopes, Hosting.Restaurants restaurants, IConfiguration cfg, TimeProvider clock, ILogger<DispatchSweeper> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        var seconds = cfg.GetValue("Delivery:DispatchSeconds", 20);
        if (seconds <= 0) return;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(seconds), clock);
        while (await timer.WaitForNextTickAsync(stop))
        {
            try
            {
                await restaurants.ForEachAsync("Dispatch round", async () =>
                {
                    using var scope = scopes.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<AppDb>();
                    foreach (var id in await db.Outlets.Where(o => o.AutoAssign).Select(o => o.Id).ToListAsync(stop))
                        await Dispatcher.AssignAsync(db, id, clock.GetUtcNow(), stop);
                }, stop);
            }
            catch (Exception e) when (e is not OperationCanceledException) { log.LogWarning(e, "Dispatch round failed"); }
        }
    }
}
