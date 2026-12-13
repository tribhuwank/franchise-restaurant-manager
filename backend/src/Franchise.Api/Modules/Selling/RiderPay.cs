using System.Security.Claims;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Selling;

public record RiderPayTerms(decimal BasePay, decimal PerKm, string Currency, bool Default);
public record SaveRiderPayTerms(decimal? BasePay, decimal? PerKm);
public record RiderOwed(int RiderId, string Name, int Deliveries, double Km, decimal Pay, decimal Tips, decimal Total, decimal CashHeld,
    int TodayDeliveries, decimal TodayTotal);
public record PayJob(int JobId, int OrderNumber, string Status, DateTimeOffset? FinishedAt, double? Km, decimal Pay, decimal Tip);
public record PayoutDto(int Id, int RiderId, string RiderName, int Deliveries, double Km, decimal Pay, decimal Tips, decimal Total, string Currency,
    string Method, string? Note, DateTimeOffset PaidAt);
public record RiderPaySheet(RiderPayTerms Terms, IReadOnlyList<RiderOwed> Riders, IReadOnlyList<PayJob> Unpaid, IReadOnlyList<PayoutDto> Payouts);
public record PayRider(string Method, string? Note);
public record RiderPayRow(int OutletId, string Outlet, int RiderId, string Rider, string Currency, int Deliveries, double Km, decimal Pay, decimal Tips,
    decimal Paid, decimal Owed, decimal TotalInr);
public record RiderPayReport(DateOnly From, DateOnly To, IReadOnlyList<RiderPayRow> Rows);

/// <summary>
/// What riders earn: a fixed amount per delivery plus an amount per road kilometre, and every tip.
/// Pay is worked out when a delivery finishes and stays on the job; a manager pays out what is owed.
/// </summary>
public static class RiderPay
{
    /// <summary>Straight-line distance times this is roughly the distance by road in a city.</summary>
    public const double RoadFactor = 1.4;
    public static readonly string[] PayoutMethods = ["Cash", "Bank", "eSewa", "Khalti", "UPI"];

    /// <summary>Rates for outlets that haven't set their own (Settings page).</summary>
    public static (decimal Base, decimal PerKm) Defaults(Settings s, string countryCode) => (s.Num(SettingKeys.RiderBase, countryCode), s.Num(SettingKeys.RiderPerKm, countryCode));

    public static RiderPayTerms Terms(Settings s, Outlet o)
    {
        var (b, k) = Defaults(s, o.CountryCode);
        return new(o.RiderBasePay ?? b, o.RiderPerKm ?? k, Countries.Get(o.CountryCode).Currency, o.RiderBasePay is null && o.RiderPerKm is null);
    }

    /// <summary>
    /// Puts the rider's pay on a job that just finished. A delivery earns the fixed amount, the distance and the tip.
    /// A failed one earns only the fixed amount, and only if the rider had set off with it.
    /// </summary>
    public static void Settle(Settings s, DeliveryJob job, Outlet outlet)
    {
        if (job.RiderId is null) return;
        var t = Terms(s, outlet);
        double? km = Geo.Valid(outlet.Latitude, outlet.Longitude) && Geo.Valid(job.Latitude, job.Longitude)
            ? Math.Round(Geo.Km(outlet.Latitude!.Value, outlet.Longitude!.Value, job.Latitude!.Value, job.Longitude!.Value) * RoadFactor, 1)
            : null;
        job.Km = km;
        if (job.Status == DeliveryStatus.Delivered)
        {
            job.RiderPay = t.BasePay + Math.Round(t.PerKm * (decimal)(km ?? 0), 0, MidpointRounding.AwayFromZero);
            job.Tip = job.Order?.Tip ?? job.Tip;
        }
        else
        {
            job.RiderPay = job.PickedUpAt is not null ? t.BasePay : 0;
            job.Tip = 0;
        }
    }

    static PayoutDto ToDto(RiderPayout p) => new(p.Id, p.RiderId, p.RiderName, p.Deliveries, p.Km, p.Pay, p.Tips, p.Total, p.Currency, p.Method, p.Note, p.PaidAt);

    static IResult Invalid(string message) => Results.ValidationProblem(new Dictionary<string, string[]> { ["pay"] = [message] });

    static IQueryable<DeliveryJob> Owed(AppDb db, int outletId) => db.DeliveryJobs.Include(j => j.Order)
        .Where(j => j.OutletId == outletId && j.RiderId != null && j.PayoutId == null
            && (j.Status == DeliveryStatus.Delivered || j.Status == DeliveryStatus.Failed) && (j.RiderPay > 0 || j.Tip > 0));

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/outlets/{outletId:int}").WithTags("Rider pay");

        g.MapGet("/rider-pay/terms", async (int outletId, AppDb db, Settings settings) =>
            await db.Outlets.FindAsync(outletId) is { } o ? Results.Ok(Terms(settings, o)) : Results.NotFound())
            .ForOutlet(Roles.Manager, Roles.Rider);

        g.MapPut("/rider-pay/terms", async (int outletId, SaveRiderPayTerms req, AppDb db, HttpContext http, Settings settings) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            if (req.BasePay is < 0 or > 10_000 || req.PerKm is < 0 or > 1_000) return Invalid("Pay per delivery up to 10,000 and per km up to 1,000.");
            (o.RiderBasePay, o.RiderPerKm) = (req.BasePay, req.PerKm);
            await db.SaveChangesAsync();
            var t = Terms(settings, o);
            http.AuditNote($"{t.BasePay} + {t.PerKm}/km {t.Currency}");
            return Results.Ok(t);
        }).ForOutlet(Roles.Manager);

        // A manager sees every rider at the outlet; a rider sees only themselves.
        g.MapGet("/rider-pay", async (int outletId, int? riderId, AppDb db, ClaimsPrincipal user, TimeProvider clock, Settings settings) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var c = Countries.Get(o.CountryCode);
            int? only = user.Role() == Roles.Rider ? user.UserId() : riderId;
            var riders = await db.Users.Where(u => u.Role == Roles.Rider && u.OutletId == outletId && u.Active && (only == null || u.Id == only))
                .OrderBy(u => u.DisplayName).ToListAsync();
            var ids = riders.Select(r => r.Id).ToList();
            var owed = await Owed(db, outletId).Where(j => ids.Contains(j.RiderId!.Value)).ToListAsync();
            var cash = await db.DeliveryJobs.Where(j => j.OutletId == outletId && ids.Contains(j.RiderId!.Value) && j.CashCollected > 0 && j.CashHandedInAt == null)
                .GroupBy(j => j.RiderId!.Value).Select(x => new { x.Key, Sum = x.Sum(j => j.CashCollected ?? 0) }).ToDictionaryAsync(x => x.Key, x => x.Sum);
            var today = Loyalty.Today(c, clock.GetUtcNow());
            var since = clock.GetUtcNow().AddDays(-2);
            var recent = await db.DeliveryJobs.Where(j => j.OutletId == outletId && ids.Contains(j.RiderId!.Value) && j.FinishedAt >= since
                && (j.Status == DeliveryStatus.Delivered || j.Status == DeliveryStatus.Failed)).ToListAsync();
            var todays = recent.Where(j => Loyalty.Today(c, j.FinishedAt!.Value) == today).ToList();
            var payouts = await db.RiderPayouts.Where(p => p.OutletId == outletId && (only == null || p.RiderId == only))
                .OrderByDescending(p => p.PaidAt).Take(20).ToListAsync();
            return Results.Ok(new RiderPaySheet(Terms(settings, o),
                riders.Select(r =>
                {
                    var mine = owed.Where(j => j.RiderId == r.Id).ToList();
                    var day = todays.Where(j => j.RiderId == r.Id).ToList();
                    return new RiderOwed(r.Id, r.DisplayName, mine.Count(j => j.Status == DeliveryStatus.Delivered), Math.Round(mine.Sum(j => j.Km ?? 0), 1),
                        mine.Sum(j => j.RiderPay), mine.Sum(j => j.Tip), mine.Sum(j => j.RiderPay + j.Tip), cash.GetValueOrDefault(r.Id),
                        day.Count(j => j.Status == DeliveryStatus.Delivered), day.Sum(j => j.RiderPay + j.Tip));
                }).ToList(),
                only is null ? [] : owed.OrderByDescending(j => j.FinishedAt)
                    .Select(j => new PayJob(j.Id, j.Order!.Number, j.Status.ToString(), j.FinishedAt, j.Km, j.RiderPay, j.Tip)).ToList(),
                payouts.Select(ToDto).ToList()));
        }).ForOutlet(Roles.Manager, Roles.Rider);

        // Pays the rider everything they are owed now, in one payout.
        g.MapPost("/riders/{userId:int}/payouts", async (int outletId, int userId, PayRider req, AppDb db, ClaimsPrincipal user, TimeProvider clock, HttpContext http) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var rider = await db.Users.SingleOrDefaultAsync(u => u.Id == userId && u.OutletId == outletId && u.Role == Roles.Rider);
            if (rider is null) return Results.NotFound();
            if (!PayoutMethods.Contains(req.Method)) return Invalid("Choose how you paid.");
            var note = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim();
            if (note?.Length > 200) return Invalid("Keep the note under 200 characters.");
            var jobs = await Owed(db, outletId).Where(j => j.RiderId == userId).ToListAsync();
            if (jobs.Count == 0) return Results.Conflict($"{rider.DisplayName} isn't owed anything right now.");
            var payout = new RiderPayout
            {
                OutletId = outletId, RiderId = userId, RiderName = rider.DisplayName, Deliveries = jobs.Count(j => j.Status == DeliveryStatus.Delivered),
                Km = Math.Round(jobs.Sum(j => j.Km ?? 0), 1), Pay = jobs.Sum(j => j.RiderPay), Tips = jobs.Sum(j => j.Tip),
                Currency = Countries.Get(o.CountryCode).Currency, Method = req.Method, Note = note, PaidAt = clock.GetUtcNow(), PaidById = user.UserId(),
            };
            payout.Total = payout.Pay + payout.Tips;
            db.RiderPayouts.Add(payout);
            await db.SaveChangesAsync();
            foreach (var j in jobs) j.PayoutId = payout.Id;
            await db.SaveChangesAsync();
            http.AuditNote($"{payout.Total} {payout.Currency} to {rider.DisplayName} by {req.Method}");
            return Results.Ok(ToDto(payout));
        }).ForOutlet(Roles.Manager);

        // Head office sees every outlet; a manager sees their own. Earned in the dates, by when the delivery finished.
        app.MapGet("/api/reports/rider-pay", async (DateOnly? from, DateOnly? to, int? outletId, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var today = Countries.All.Values.Max(c => Loyalty.Today(c, clock.GetUtcNow()));
            var (f, t) = (from ?? today.AddDays(-29), to ?? today);
            if (t < f || t.DayNumber - f.DayNumber > SalesReport.MaxDays) return Invalid("Pick a range of up to a year, ending after it starts.");
            if (!Roles.IsHeadOffice(user.Role()))
            {
                if (user.Role() != Roles.Manager || (outletId is int asked && asked != user.OutletId())) return Results.Forbid();
                outletId = user.OutletId();
            }
            var start = new DateTimeOffset(f.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddDays(-1);
            var end = new DateTimeOffset(t.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddDays(2);
            var rows = new List<RiderPayRow>();
            foreach (var o in await db.Outlets.Where(o => outletId == null || o.Id == outletId).OrderBy(o => o.Id).ToListAsync())
            {
                var c = Countries.Get(o.CountryCode);
                var jobs = (await db.DeliveryJobs.Where(j => j.OutletId == o.Id && j.RiderId != null && j.FinishedAt >= start && j.FinishedAt < end
                        && (j.RiderPay > 0 || j.Tip > 0)).ToListAsync())
                    .Where(j => Loyalty.Today(c, j.FinishedAt!.Value) is var d && d >= f && d <= t).ToList();
                var names = await db.Users.Where(u => u.OutletId == o.Id && u.Role == Roles.Rider).ToDictionaryAsync(u => u.Id, u => u.DisplayName);
                rows.AddRange(jobs.GroupBy(j => j.RiderId!.Value).OrderBy(x => names.GetValueOrDefault(x.Key)).Select(x =>
                {
                    var total = x.Sum(j => j.RiderPay + j.Tip);
                    var paid = x.Where(j => j.PayoutId != null).Sum(j => j.RiderPay + j.Tip);
                    return new RiderPayRow(o.Id, o.Name, x.Key, names.GetValueOrDefault(x.Key) ?? x.First().RiderName ?? "Rider", c.Currency,
                        x.Count(j => j.Status == DeliveryStatus.Delivered), Math.Round(x.Sum(j => j.Km ?? 0), 1), x.Sum(j => j.RiderPay), x.Sum(j => j.Tip),
                        paid, total - paid, Billing.ToInr(c, total));
                }));
            }
            return Results.Ok(new RiderPayReport(f, t, rows));
        }).WithTags("Rider pay").RequireAuthorization();
    }
}
