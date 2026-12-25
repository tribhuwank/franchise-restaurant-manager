using System.Security.Claims;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Selling;

public record ZoneDto(int Id, string Name, decimal Fee, decimal MinOrder, int Minutes, bool Active, int SortOrder,
    IReadOnlyList<double[]>? Shape = null, double? MaxKm = null, decimal FeePerKm = 0);
/// <summary>Shape, MaxKm and FeePerKm are optional; a save without Shape keeps the drawn area unless ClearShape is set.</summary>
public record SaveZone(string Name, decimal Fee, decimal MinOrder, int Minutes, bool Active, int SortOrder = 0,
    IReadOnlyList<double[]>? Shape = null, double? MaxKm = null, decimal FeePerKm = 0, bool ClearShape = false);
public record DeliveryDto(int Id, int OrderId, int OrderNumber, string OrderStatus, string Items, decimal Total, string Currency, string PaymentMethod,
    string? Zone, string? CustomerName, string Phone, string Address, string? Note, string Status, int? RiderId, string? RiderName,
    decimal CashToCollect, decimal? CashCollected, bool CashHandedIn, int PromisedMinutes,
    DateTimeOffset CreatedAt, DateTimeOffset? AssignedAt, DateTimeOffset? PickedUpAt, DateTimeOffset? FinishedAt, string? FailReason, string? TrackingCode = null, double? Latitude = null, double? Longitude = null, bool AutoAssigned = false,
    decimal Tip = 0, decimal RiderPay = 0, double? Km = null,
    int DeliverWithin = 0, int? AwayMeters = null, string? AwayReason = null);
public record AssignDelivery(int? RiderId);
/// <summary>Where the rider's phone is, and why they finish it away from the customer's place on the map, when they do.</summary>
public record FinishDelivery(decimal? CashCollected, double? Latitude = null, double? Longitude = null, string? Reason = null);
public record FailDelivery(string Reason);
public record RiderDto(int UserId, string Name, int Active, int DeliveredToday, decimal CashHeld,
    double? Latitude = null, double? Longitude = null, DateTimeOffset? SeenAt = null, bool OnDuty = false, double? Stars = null);
public record RiderLocation(double Latitude, double Longitude, double? Accuracy);
public record MapRider(int UserId, string Name, int OutletId, double Latitude, double Longitude, DateTimeOffset At, int Active);
public record MapOutlet(int Id, string Name, string City, double? Latitude, double? Longitude);
public record MapDrop(int OrderNumber, int OutletId, string Status, string Address, double Latitude, double Longitude, string? RiderName);
public record DeliveryMap(IReadOnlyList<MapOutlet> Outlets, IReadOnlyList<MapRider> Riders, IReadOnlyList<MapDrop> Drops);
public record CashIn(int Deliveries, decimal Amount, string Currency);
public record LastAddress(string? CustomerName, string Address, string? Note, int? ZoneId);
public record OwnDeliveryRow(int OutletId, string Outlet, string Currency, int Orders, int Delivered, int Failed, decimal Fees, decimal FeesInr,
    double? AverageMinutes, int OnTime, decimal CashNotHandedIn);
public record OwnDeliveryReport(DateOnly From, DateOnly To, IReadOnlyList<OwnDeliveryRow> Rows);

/// <summary>Deliveries by the outlet's own riders: delivery areas and charges, assigning riders, and the cash they bring back.</summary>
public static class OwnDelivery
{
    static ZoneDto ToDto(DeliveryZone z) => new(z.Id, z.Name, z.Fee, z.MinOrder, z.Minutes, z.Active, z.SortOrder, Areas.Points(z), z.MaxKm, z.FeePerKm);

    static DeliveryDto ToDto(DeliveryJob j) => new(j.Id, j.OrderId, j.Order!.Number, j.Order.Status.ToString(),
        string.Join(", ", j.Order.Lines.Select(l => $"{l.Quantity}× {l.Name}")), j.Order.Total, j.Order.Currency, j.Order.PaymentMethod,
        j.ZoneName, j.CustomerName, j.Phone, j.Address, j.Note, j.Status.ToString(), j.RiderId, j.RiderName,
        j.CashToCollect, j.CashCollected, j.CashHandedInAt is not null, j.PromisedMinutes, j.CreatedAt, j.AssignedAt, j.PickedUpAt, j.FinishedAt, j.FailReason, j.Order.TrackingCode, j.Latitude, j.Longitude, j.AutoAssigned,
        j.Tip, j.RiderPay, j.Km, 0, j.AwayMeters, j.AwayReason);

    static IResult Invalid(string message) => Results.ValidationProblem(new Dictionary<string, string[]> { ["delivery"] = [message] });

    static readonly DeliveryStatus[] Open = [DeliveryStatus.Waiting, DeliveryStatus.Assigned, DeliveryStatus.OnTheWay];

    /// <summary>Demo-friendly starting areas for a new outlet. Managers change them on the phone.</summary>
    public static IEnumerable<DeliveryZone> DefaultZones(int outletId, string countryCode) => countryCode == "NP"
        ? [new() { OutletId = outletId, Name = "Within 3 km", Fee = 100, MinOrder = 500, Minutes = 40, SortOrder = 1 },
           new() { OutletId = outletId, Name = "3 to 6 km", Fee = 150, MinOrder = 800, Minutes = 60, SortOrder = 2 }]
        : [new() { OutletId = outletId, Name = "Within 3 km", Fee = 30, MinOrder = 200, Minutes = 35, SortOrder = 1 },
           new() { OutletId = outletId, Name = "3 to 6 km", Fee = 50, MinOrder = 400, Minutes = 50, SortOrder = 2 }];

    static DateOnly LocalDate(CountryRules c, DateTimeOffset at) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, TimeZoneInfo.FindSystemTimeZoneById(c.TimeZone)).DateTime);

    static IQueryable<DeliveryJob> Jobs(AppDb db, int outletId) =>
        db.DeliveryJobs.Include(j => j.Order).ThenInclude(o => o!.Lines).Where(j => j.OutletId == outletId);

    /// <summary>Loads a job the caller may act on: managers and cashiers any at their outlet, a rider only one assigned to them.</summary>
    static async Task<(DeliveryJob? Job, IResult? Error)> FindAsync(AppDb db, int outletId, int id, ClaimsPrincipal user)
    {
        var job = await Jobs(db, outletId).SingleOrDefaultAsync(j => j.Id == id);
        if (job is null) return (null, Results.NotFound());
        if (user.Role() == Roles.Rider && job.RiderId != user.UserId()) return (null, Results.Forbid());
        if (job.Order!.Status is OrderStatus.Cancelled) return (null, Results.Conflict("This order was cancelled."));
        if (job.Order.Status is OrderStatus.AwaitingPayment) return (null, Results.Conflict("This order isn't paid yet."));
        return (job, null);
    }

    /// <summary>
    /// A rider finishes a delivery at the customer's place on the map. Further away, or when the pin or the phone's position is missing,
    /// they say why; the manager sees it on the deliveries page. Returns what to tell the rider when it can't be finished yet.
    /// </summary>
    static string? Arrive(DeliveryJob job, FinishDelivery req, int within)
    {
        var pinned = Geo.Valid(job.Latitude, job.Longitude);
        job.AwayMeters = pinned && Geo.Valid(req.Latitude, req.Longitude)
            ? (int)Math.Round(Geo.Km(req.Latitude!.Value, req.Longitude!.Value, job.Latitude!.Value, job.Longitude!.Value) * 1000) : null;
        if (within <= 0 || job.AwayMeters <= within) return null;
        var reason = req.Reason?.Trim() ?? "";
        if (reason.Length > 200) return "Keep the reason under 200 characters.";
        if (reason.Length > 0) { job.AwayReason = reason; return null; }
        return !pinned ? "This order has no place on the map. Say how you handed it over."
            : job.AwayMeters is not int m ? "Your phone's position is needed to mark this delivered. Turn on location, or say why it can't be used."
            : $"You are {(m < 1000 ? $"{m} m" : $"{m / 1000.0:0.0} km")} from the customer. Go to the address, or say why you are marking it here.";
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/outlets/{outletId:int}").WithTags("Own delivery");

        g.MapGet("/delivery-zones", async (int outletId, AppDb db) =>
            (await db.DeliveryZones.Where(z => z.OutletId == outletId).OrderBy(z => z.SortOrder).ThenBy(z => z.Name).ToListAsync()).Select(ToDto))
            .ForOutlet(Roles.Manager, Roles.Cashier);
        g.MapPost("/delivery-zones", (int outletId, SaveZone req, AppDb db) => SaveZoneAsync(outletId, null, req, db)).ForOutlet(Roles.Manager);
        g.MapPut("/delivery-zones/{id:int}", (int outletId, int id, SaveZone req, AppDb db) => SaveZoneAsync(outletId, id, req, db)).ForOutlet(Roles.Manager);

        // The address used last time for this phone number, so regulars don't have to spell it out again.
        g.MapGet("/deliveries/last-address", async (int outletId, string phone, AppDb db) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            var p = o is null ? null : Loyalty.NormalizePhone(o.CountryCode, phone);
            if (p is null) return Results.NotFound();
            var last = await db.DeliveryJobs.Where(j => j.OutletId == outletId && j.Phone == p).OrderByDescending(j => j.Id).FirstOrDefaultAsync();
            return last is null ? Results.NotFound() : Results.Ok(new LastAddress(last.CustomerName, last.Address, last.Note, last.ZoneId));
        }).ForOutlet(Roles.Manager, Roles.Cashier);

        // Open deliveries plus today's finished ones. A rider sees the ones waiting for a rider and their own.
        g.MapGet("/deliveries", async (int outletId, AppDb db, ClaimsPrincipal user, TimeProvider clock, Settings settings) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var c = Countries.Get(o.CountryCode);
            var now = clock.GetUtcNow();
            var today = LocalDate(c, now);
            var since = now.AddHours(-36);
            var rider = user.Role() == Roles.Rider ? user.UserId() : (int?)null;
            var list = await Jobs(db, outletId)
                .Where(j => j.Order!.Status != OrderStatus.AwaitingPayment && j.Order.Status != OrderStatus.Cancelled)
                .Where(j => Open.Contains(j.Status) || j.FinishedAt >= since)
                .Where(j => rider == null || j.RiderId == rider || (j.Status == DeliveryStatus.Waiting))
                .OrderBy(j => j.CreatedAt).ToListAsync();
            var within = settings.Int(SettingKeys.DeliverWithin);
            return Results.Ok(list.Where(j => Open.Contains(j.Status) || LocalDate(c, j.FinishedAt!.Value) == today).Select(j => ToDto(j) with { DeliverWithin = within }));
        }).ForOutlet(Roles.Manager, Roles.Cashier, Roles.Rider);

        // A manager or cashier gives it to a rider; a rider takes a waiting one for themselves.
        g.MapPost("/deliveries/{id:int}/assign", async (int outletId, int id, AssignDelivery req, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var job = await Jobs(db, outletId).SingleOrDefaultAsync(j => j.Id == id);
            if (job is null) return Results.NotFound();
            if (job.Order!.Status is OrderStatus.Cancelled or OrderStatus.AwaitingPayment) return Results.Conflict("This order can't go out.");
            var isRider = user.Role() == Roles.Rider;
            var riderId = isRider ? user.UserId() : req.RiderId;
            if (isRider && req.RiderId is int other && other != riderId) return Results.Forbid();
            if (riderId is null) return Invalid("Pick a rider.");
            var rider = await db.Users.SingleOrDefaultAsync(u => u.Id == riderId && u.Role == Roles.Rider && u.OutletId == outletId && u.Active);
            if (rider is null) return Invalid("That rider doesn't work at this outlet.");
            // Riders may only take waiting deliveries; managers and cashiers may also hand one to another rider before it leaves.
            if (isRider ? job.Status != DeliveryStatus.Waiting : job.Status is not (DeliveryStatus.Waiting or DeliveryStatus.Assigned))
                return Results.Conflict(job.Status == DeliveryStatus.Assigned ? $"{job.RiderName} already has this one." : "This delivery has already left.");
            var now = clock.GetUtcNow();
            var expected = job.Status;
            // Two riders tapping at once: only the first one gets it.
            var changed = await db.DeliveryJobs.Where(j => j.Id == id && j.Status == expected && j.RiderId == job.RiderId)
                .ExecuteUpdateAsync(s => s.SetProperty(j => j.Status, DeliveryStatus.Assigned).SetProperty(j => j.RiderId, rider.Id)
                    .SetProperty(j => j.RiderName, rider.DisplayName).SetProperty(j => j.AssignedAt, now));
            if (changed == 0) return Results.Conflict("Someone else just took this delivery.");
            await AlertInterceptor.RaiseAsync(db, new(AlertKind.RiderAssigned, job.OrderId, rider.Id));
            await db.Entry(job).ReloadAsync();
            return Results.Ok(ToDto(job));
        }).ForOutlet(Roles.Manager, Roles.Cashier, Roles.Rider);

        // A rider says no to a delivery the dispatcher gave them; it goes back to waiting and to someone else.
        g.MapPost("/deliveries/{id:int}/decline", async (int outletId, int id, AppDb db, ClaimsPrincipal user, TimeProvider clock, HttpContext http) =>
        {
            var (job, error) = await FindAsync(db, outletId, id, user);
            if (error is not null) return error;
            if (job!.Status != DeliveryStatus.Assigned) return Results.Conflict("Only a delivery that hasn't left can be handed back.");
            var me = job.RiderId!.Value;
            job.DeclinedBy = string.Join(',', (job.DeclinedBy?.Split(',', StringSplitOptions.RemoveEmptyEntries) ?? []).Append(me.ToString()).Distinct().TakeLast(20));
            job.Status = DeliveryStatus.Waiting;
            job.RiderId = null;
            job.RiderName = null;
            job.AssignedAt = null;
            job.AutoAssigned = false;
            await db.SaveChangesAsync();
            http.AuditNote($"#{job.Order!.Number} handed back");
            await Dispatcher.AssignAsync(db, outletId, clock.GetUtcNow());
            await db.Entry(job).ReloadAsync();
            return Results.Ok(ToDto(job));
        }).ForOutlet(Roles.Rider);

        // Leaving with the food: the order counts as served.
        g.MapPost("/deliveries/{id:int}/pickup", async (int outletId, int id, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var (job, error) = await FindAsync(db, outletId, id, user);
            if (error is not null) return error;
            if (job!.Status != DeliveryStatus.Assigned) return Results.Conflict(job.Status == DeliveryStatus.Waiting ? "Give it to a rider first." : "Already on its way or finished.");
            if (job.Order!.Status is not (OrderStatus.Ready or OrderStatus.Served)) return Results.Conflict("The kitchen hasn't finished this order yet.");
            var now = clock.GetUtcNow();
            job.Status = DeliveryStatus.OnTheWay;
            job.PickedUpAt = now;
            if (job.Order.Status == OrderStatus.Ready) { job.Order.Status = OrderStatus.Served; job.Order.UpdatedAt = now; }
            await db.SaveChangesAsync();
            return Results.Ok(ToDto(job));
        }).ForOutlet(Roles.Manager, Roles.Cashier, Roles.Rider);

        g.MapPost("/deliveries/{id:int}/delivered", async (int outletId, int id, FinishDelivery req, AppDb db, ClaimsPrincipal user, TimeProvider clock, HttpContext http) =>
        {
            var (job, error) = await FindAsync(db, outletId, id, user);
            if (error is not null) return error;
            if (job!.Status != DeliveryStatus.OnTheWay) return Results.Conflict("Mark it picked up first.");
            if (user.Role() == Roles.Rider && Arrive(job, req, http.RequestServices.GetRequiredService<Settings>().Int(SettingKeys.DeliverWithin)) is string away) return Invalid(away);
            if (job.CashToCollect > 0)
            {
                if (req.CashCollected is not decimal cash || cash < 0 || cash > job.CashToCollect * 10) return Invalid("Enter the cash you collected.");
                job.CashCollected = cash;
                if (cash != job.CashToCollect) http.AuditNote($"#{job.Order!.Number} collected {cash} of {job.CashToCollect}");
            }
            if (job.AwayReason is not null) http.AuditNote($"#{job.Order!.Number} finished {(job.AwayMeters is int m ? $"{m} m away" : "without a position")}: {job.AwayReason}");
            job.Status = DeliveryStatus.Delivered;
            job.FinishedAt = clock.GetUtcNow();
            RiderPay.Settle(http.RequestServices.GetRequiredService<Settings>(), job, (await db.Outlets.FindAsync(outletId))!);
            await db.SaveChangesAsync();
            await Dispatcher.AssignAsync(db, outletId, clock.GetUtcNow()); // the rider is free for the next one
            return Results.Ok(ToDto(job));
        }).ForOutlet(Roles.Manager, Roles.Cashier, Roles.Rider);

        // Nobody home, wrong address, refused: the food comes back and a manager decides whether to cancel the order.
        g.MapPost("/deliveries/{id:int}/failed", async (int outletId, int id, FailDelivery req, AppDb db, ClaimsPrincipal user, TimeProvider clock, HttpContext http) =>
        {
            var (job, error) = await FindAsync(db, outletId, id, user);
            if (error is not null) return error;
            if (!Open.Contains(job!.Status)) return Results.Conflict("This delivery is already finished.");
            var reason = req.Reason?.Trim() ?? "";
            if (reason.Length is 0 or > 200) return Invalid("Say why it couldn't be delivered.");
            job.Status = DeliveryStatus.Failed;
            job.FailReason = reason;
            job.FinishedAt = clock.GetUtcNow();
            RiderPay.Settle(http.RequestServices.GetRequiredService<Settings>(), job, (await db.Outlets.FindAsync(outletId))!);
            await db.SaveChangesAsync();
            http.AuditNote($"#{job.Order!.Number}: {reason}");
            await Dispatcher.AssignAsync(db, outletId, clock.GetUtcNow()); // the rider is free for the next one
            return Results.Ok(ToDto(job));
        }).ForOutlet(Roles.Manager, Roles.Cashier, Roles.Rider);

        // The rider app sends its position every half minute or so while the rider has deliveries.
        g.MapPost("/rider-location", async (int outletId, RiderLocation req, HttpContext http, AppDb db, TimeProvider clock) =>
        {
            if (!Geo.Valid(req.Latitude, req.Longitude)) return Invalid("That isn't a position on the map.");
            var id = http.User.UserId();
            var pos = await db.RiderPositions.FindAsync(id);
            if (pos is null) db.RiderPositions.Add(pos = new RiderPosition { UserId = id });
            pos.OutletId = outletId;
            pos.Latitude = req.Latitude;
            pos.Longitude = req.Longitude;
            pos.Accuracy = req.Accuracy is >= 0 and < 100_000 ? req.Accuracy : null;
            pos.At = clock.GetUtcNow();
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).ForOutlet(Roles.Rider);

        g.MapGet("/riders", async (int outletId, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var c = Countries.Get(o.CountryCode);
            var now = clock.GetUtcNow();
            var today = LocalDate(c, now);
            var riders = await db.Users.Where(u => u.OutletId == outletId && u.Role == Roles.Rider && u.Active).OrderBy(u => u.DisplayName).ToListAsync();
            var ids = riders.Select(r => r.Id).ToList();
            var since = now.AddDays(-3);
            var seen = await db.RiderPositions.Where(p => ids.Contains(p.UserId)).ToDictionaryAsync(p => p.UserId);
            var monthAgo = now.AddDays(-30);
            var stars = await db.OrderRatings.Where(r => r.RiderId != null && ids.Contains(r.RiderId.Value) && r.Rider != null && r.At >= monthAgo)
                .GroupBy(r => r.RiderId!.Value).Select(g => new { Id = g.Key, Avg = g.Average(r => r.Rider!.Value) }).ToDictionaryAsync(x => x.Id, x => Math.Round(x.Avg, 1));
            var duty = await db.RiderDuties.Where(d => ids.Contains(d.UserId) && d.OnDuty && d.OutletId == outletId).Select(d => d.UserId).ToListAsync();
            var jobs = await db.DeliveryJobs.Where(j => j.OutletId == outletId && j.RiderId != null && ids.Contains(j.RiderId.Value)
                && (Open.Contains(j.Status) || j.FinishedAt >= since || (j.CashCollected > 0 && j.CashHandedInAt == null))).ToListAsync();
            return Results.Ok(riders.Select(r =>
            {
                var mine = jobs.Where(j => j.RiderId == r.Id).ToList();
                return new RiderDto(r.Id, r.DisplayName, mine.Count(j => Open.Contains(j.Status)),
                    mine.Count(j => j.Status == DeliveryStatus.Delivered && LocalDate(c, j.FinishedAt!.Value) == today),
                    mine.Where(j => j.CashHandedInAt is null).Sum(j => j.CashCollected ?? 0),
                    seen.GetValueOrDefault(r.Id)?.Latitude, seen.GetValueOrDefault(r.Id)?.Longitude, seen.GetValueOrDefault(r.Id)?.At, duty.Contains(r.Id), stars.TryGetValue(r.Id, out var st) ? st : null);
            }));
        }).ForOutlet(Roles.Manager, Roles.Cashier);

        // The rider hands the cash they collected to the manager.
        g.MapPost("/riders/{userId:int}/cash-in", async (int outletId, int userId, AppDb db, TimeProvider clock, HttpContext http) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var jobs = await db.DeliveryJobs.Where(j => j.OutletId == outletId && j.RiderId == userId && j.CashCollected > 0 && j.CashHandedInAt == null).ToListAsync();
            var now = clock.GetUtcNow();
            foreach (var j in jobs) j.CashHandedInAt = now;
            await db.SaveChangesAsync();
            var amount = jobs.Sum(j => j.CashCollected ?? 0);
            http.AuditNote($"{amount} {Countries.Get(o.CountryCode).Currency} from {jobs.FirstOrDefault()?.RiderName ?? $"user {userId}"}");
            return Results.Ok(new CashIn(jobs.Count, amount, Countries.Get(o.CountryCode).Currency));
        }).ForOutlet(Roles.Manager);

        // Head office sees every outlet; a manager sees their own.
        // Head office (all outlets) or a manager (their own): outlets, riders seen lately, and open drop-offs with a position.
        app.MapGet("/api/delivery-map", async (int? outletId, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var hq = Roles.IsHeadOffice(user.Role());
            var only = hq ? outletId : user.OutletId();
            if (!hq && (only is null || !user.CanUseOutlet(only.Value, Roles.Manager, Roles.Cashier))) return Results.Forbid();
            var since = clock.GetUtcNow().AddMinutes(-Shop.RiderFreshMinutes);
            var outlets = await db.Outlets.Where(o => only == null || o.Id == only).OrderBy(o => o.Name)
                .Select(o => new MapOutlet(o.Id, o.Name, o.City, o.Latitude, o.Longitude)).ToListAsync();
            var ids = outlets.Select(o => o.Id).ToList();
            var positions = await db.RiderPositions.Where(p => ids.Contains(p.OutletId) && p.At >= since).ToListAsync();
            var riderIds = positions.Select(p => p.UserId).ToList();
            var names = await db.Users.Where(u => riderIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName);
            var open = await db.DeliveryJobs.Include(j => j.Order).Where(j => ids.Contains(j.OutletId) && Open.Contains(j.Status)).ToListAsync();
            return Results.Ok(new DeliveryMap(outlets,
                positions.Select(p => new MapRider(p.UserId, names.GetValueOrDefault(p.UserId) ?? "Rider", p.OutletId, p.Latitude, p.Longitude, p.At,
                    open.Count(j => j.RiderId == p.UserId))).ToList(),
                open.Where(j => j.Latitude is not null && j.Longitude is not null)
                    .Select(j => new MapDrop(j.Order!.Number, j.OutletId, j.Status.ToString(), j.Address, j.Latitude!.Value, j.Longitude!.Value, j.RiderName)).ToList()));
        }).WithTags("Own delivery").RequireAuthorization();

        app.MapGet("/api/reports/own-delivery", async (DateOnly? from, DateOnly? to, int? outletId, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var today = Countries.All.Values.Max(c => Loyalty.Today(c, clock.GetUtcNow()));
            var (f, t) = (from ?? today.AddDays(-6), to ?? today);
            if (t < f || t.DayNumber - f.DayNumber > SalesReport.MaxDays) return Invalid("Pick a range of up to a year, ending after it starts.");
            if (!Roles.IsHeadOffice(user.Role()))
            {
                if (user.Role() != Roles.Manager || (outletId is int asked && asked != user.OutletId())) return Results.Forbid();
                outletId = user.OutletId();
            }
            var start = new DateTimeOffset(f.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddDays(-1);
            var end = new DateTimeOffset(t.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddDays(2);
            var rows = new List<OwnDeliveryRow>();
            foreach (var o in await db.Outlets.Where(o => outletId == null || o.Id == outletId).OrderBy(o => o.Id).ToListAsync())
            {
                var c = Countries.Get(o.CountryCode);
                var jobs = (await db.DeliveryJobs.Include(j => j.Order).Where(j => j.OutletId == o.Id && j.CreatedAt >= start && j.CreatedAt < end
                        && j.Order!.Status != OrderStatus.AwaitingPayment && j.Order.Status != OrderStatus.Cancelled).ToListAsync())
                    .Where(j => LocalDate(c, j.CreatedAt) is var d && d >= f && d <= t).ToList();
                var done = jobs.Where(j => j.Status == DeliveryStatus.Delivered).ToList();
                var minutes = done.Select(j => (j.FinishedAt!.Value - j.CreatedAt).TotalMinutes).ToList();
                var fees = jobs.Sum(j => j.Order!.DeliveryFee);
                rows.Add(new OwnDeliveryRow(o.Id, o.Name, c.Currency, jobs.Count, done.Count, jobs.Count(j => j.Status == DeliveryStatus.Failed),
                    fees, Billing.ToInr(c, fees), minutes.Count == 0 ? null : Math.Round(minutes.Average(), 1),
                    done.Count(j => (j.FinishedAt!.Value - j.CreatedAt).TotalMinutes <= j.PromisedMinutes),
                    jobs.Where(j => j.CashHandedInAt is null).Sum(j => j.CashCollected ?? 0)));
            }
            return Results.Ok(new OwnDeliveryReport(f, t, rows));
        }).WithTags("Own delivery").RequireAuthorization();
    }

    static async Task<IResult> SaveZoneAsync(int outletId, int? id, SaveZone req, AppDb db)
    {
        var name = req.Name?.Trim() ?? "";
        if (name.Length is 0 or > 40) return Invalid("Name the area in up to 40 characters.");
        if (req.Fee is < 0 or > 100_000 || req.MinOrder is < 0 or > 1_000_000) return Invalid("Charge and minimum order can't be negative.");
        if (req.Minutes is < 5 or > 240) return Invalid("Promise between 5 and 240 minutes.");
        if (req.MaxKm is <= 0 or > 50) return Invalid("The furthest distance is between 0 and 50 km.");
        if (req.FeePerKm is < 0 or > 1_000) return Invalid("The charge per km is between 0 and 1,000.");
        var (shape, shapeError) = Areas.Clean(req.Shape);
        if (shapeError is not null) return Invalid(shapeError);
        if (await db.DeliveryZones.AnyAsync(z => z.OutletId == outletId && z.Name == name && z.Id != id)) return Results.Conflict("There is already an area with that name.");
        DeliveryZone z;
        if (id is int existing)
        {
            var found = await db.DeliveryZones.SingleOrDefaultAsync(x => x.Id == existing && x.OutletId == outletId);
            if (found is null) return Results.NotFound();
            z = found;
        }
        else db.DeliveryZones.Add(z = new DeliveryZone { OutletId = outletId, Name = name });
        (z.Name, z.Fee, z.MinOrder, z.Minutes, z.Active, z.SortOrder) = (name, req.Fee, req.MinOrder, req.Minutes, req.Active, req.SortOrder);
        (z.MaxKm, z.FeePerKm) = (req.MaxKm, req.FeePerKm);
        if (shape is not null || req.ClearShape) z.Shape = shape;
        await db.SaveChangesAsync();
        return id is null ? Results.Created($"/api/outlets/{outletId}/delivery-zones/{z.Id}", ToDto(z)) : Results.Ok(ToDto(z));
    }
}
