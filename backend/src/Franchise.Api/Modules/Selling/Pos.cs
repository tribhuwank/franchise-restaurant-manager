using System.Security.Claims;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Franchise.Api.Hosting;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Selling;

public record OpenTill(decimal OpeningFloat);
public record TillMove(bool In, decimal Amount, string Reason);
public record CloseTill(decimal CountedCash, string? Note = null);
public record TillMoveDto(int Id, bool In, decimal Amount, string Reason, string By, DateTimeOffset At);
public record TillDto(int Id, string Currency, DateTimeOffset OpenedAt, string OpenedBy, decimal OpeningFloat,
    decimal CashSales, decimal CashRefunds, decimal PaidIn, decimal PaidOut, decimal ExpectedCash,
    DateTimeOffset? ClosedAt, string? ClosedBy, decimal? CountedCash, decimal? Difference, string? Note, IReadOnlyList<TillMoveDto> Movements,
    /// <summary>Cash customers paid in on their khata while the drawer was open.</summary>
    decimal CashKhata = 0,
    /// <summary>Cash hotel guests paid at the front desk while the drawer was open, less cash given back to them.</summary>
    decimal CashHotel = 0,
    /// <summary>Cash riders collected at the door and handed in while the drawer was open. Until then it is with the rider, not in the drawer.</summary>
    decimal CashDelivery = 0,
    /// <summary>Cash for gift cards and wallet top-ups sold while the drawer was open, less cards cancelled and paid back.</summary>
    decimal CashPrepaid = 0);
public record TillState(TillDto? Open, IReadOnlyList<TillDto> Recent);

public record PosBill(int Id, int Number, DateTimeOffset At, string Kind, string Type, string Status, string Method, string? Table, string? Channel,
    decimal Subtotal, decimal Discount, string? DiscountLabel, decimal Tax, decimal Total, decimal Refunded, int Items, bool Online);
public record PosMethod(string Method, int Count, decimal Amount);
public record PosDay(DateOnly Date, string Currency, int Bills, decimal Sales, decimal Discounts, decimal Tax, decimal Refunds, int Voids, decimal VoidAmount,
    int Waiting, IReadOnlyList<PosMethod> Methods, IReadOnlyList<PosBill> List);
public record PosSettings(bool OnlineOrdering, bool QrOrdering, bool Bookings, bool AutoAssign, bool HasKitchenScreen, string? OrderHours = null);

/// <summary>
/// The outlet's point of sale, from the manager's side: the day's bills, voids and refunds, and the cash drawer
/// (open with a float, money in and out, count and close). Orders themselves are still taken on the till app.
/// </summary>
public static class Pos
{
    internal static (DateTimeOffset Start, DateTimeOffset End) DayBounds(CountryRules c, DateOnly day)
    {
        var tz = TimeZoneInfo.FindSystemTimeZoneById(c.TimeZone);
        var start = day.ToDateTime(TimeOnly.MinValue);
        DateTimeOffset At(DateTime local) => new DateTimeOffset(local, tz.GetUtcOffset(local)).ToUniversalTime();
        return (At(start), At(start.AddDays(1)));
    }

    /// <summary>What the restaurant still has to do before its pages can be hidden, or null when nothing is left.</summary>
    public static async Task<string?> UnfinishedAsync(AppDb db, int outletId, DateTimeOffset now) =>
        await db.Orders.AnyAsync(o => o.OutletId == outletId && o.Status != OrderStatus.Served && o.Status != OrderStatus.Cancelled) || await db.Tabs.AnyAsync(t => t.OutletId == outletId && t.Status == TabStatus.Open)
            ? "The restaurant still has open orders or tables. Finish or cancel them before hiding its pages."
        : await db.Reservations.AnyAsync(r => r.OutletId == outletId && r.Status == BookingStatus.Booked && r.At > now)
            ? "There are table bookings to come. Cancel them before hiding the restaurant's pages." : null;

    public static DateOnly Today(CountryRules c, DateTimeOffset now) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(c.TimeZone)).DateTime);

    public static async Task<PosDay> DayAsync(AppDb db, Outlet outlet, DateOnly day)
    {
        var c = Countries.Get(outlet.CountryCode);
        var (start, end) = DayBounds(c, day);
        // Rounds sent to the kitchen from a table are paid on the table's bill, so the bill stands for them here.
        var orders = await db.Orders.Include(o => o.Lines).Include(o => o.Payments)
            .Where(o => o.OutletId == outlet.Id && o.Kind != OrderKind.TabRound && o.CreatedAt >= start && o.CreatedAt < end)
            .OrderByDescending(o => o.CreatedAt).ToListAsync();
        var ids = orders.Select(o => o.Id).ToList();
        var refunds = await db.Refunds.Where(r => ids.Contains(r.OrderId) && r.Status != RefundStatus.Failed)
            .GroupBy(r => r.OrderId).Select(g => new { g.Key, Sum = g.Sum(r => r.Amount) }).ToDictionaryAsync(x => x.Key, x => x.Sum);
        var refundsToday = await db.Refunds.Where(r => r.OutletId == outlet.Id && r.Status != RefundStatus.Failed && r.CreatedAt >= start && r.CreatedAt < end)
            .Where(r => db.Orders.Any(o => o.Id == r.OrderId && o.Status != OrderStatus.Cancelled)).SumAsync(r => (decimal?)r.Amount) ?? 0;

        var sold = orders.Where(o => o.Status is not (OrderStatus.Cancelled or OrderStatus.AwaitingPayment)).ToList();
        var voids = orders.Where(o => o.Status == OrderStatus.Cancelled).ToList();
        var methods = sold.GroupBy(o => o.PaymentMethod).Select(g => new PosMethod(g.Key, g.Count(), g.Sum(o => o.Total + o.Tip)))
            .OrderByDescending(m => m.Amount).ToList();
        var list = orders.Select(o => new PosBill(o.Id, o.Number, o.CreatedAt, o.Kind.ToString(), o.Type.ToString(), o.Status.ToString(), o.PaymentMethod,
            o.TableName, o.Channel, o.Subtotal, o.Discount, o.DiscountLabel, o.Tax, o.Total, refunds.GetValueOrDefault(o.Id),
            o.Lines.Sum(l => l.Quantity), o.Online)).ToList();
        return new PosDay(day, c.Currency, sold.Count, sold.Sum(o => o.Total), sold.Sum(o => o.Discount), sold.Sum(o => o.Tax), refundsToday,
            voids.Count, voids.Sum(o => o.Total), orders.Count(o => o.Status == OrderStatus.AwaitingPayment), methods, list);
    }

    /// <summary>The drawer's figures so far: cash payments taken and cash handed back while it was open.</summary>
    public static async Task<TillDto> BuildAsync(AppDb db, TillSession s, DateTimeOffset now)
    {
        var until = s.ClosedAt ?? now;
        // An own-delivery order's cash is with the rider until they hand it in, and never comes when nobody was home.
        var sales = await db.Payments.Where(p => p.OutletId == s.OutletId && p.Method == "Cash" && p.Status == PaymentStatus.Paid
            && !db.DeliveryJobs.Any(j => j.OrderId == p.OrderId) && p.PaidAt >= s.OpenedAt && p.PaidAt < until).SumAsync(p => (decimal?)p.Amount) ?? 0;
        var refunds = await db.Refunds.Where(r => r.OutletId == s.OutletId && r.Method == "Cash" && !r.ByProvider && r.Status == RefundStatus.Processed
            && !db.DeliveryJobs.Any(j => j.OrderId == r.OrderId && (j.CashCollected == null || j.CashCollected == 0))
            && r.ProcessedAt >= s.OpenedAt && r.ProcessedAt < until).SumAsync(r => (decimal?)r.Amount) ?? 0;
        var delivered = await db.DeliveryJobs.Where(j => j.OutletId == s.OutletId && j.CashHandedInAt >= s.OpenedAt && j.CashHandedInAt < until)
            .SumAsync(j => j.CashCollected) ?? 0;
        var prepaid = await GiftCards.CashAsync(db, s.OutletId, s.OpenedAt, until) + await Wallets.CashAsync(db, s.OutletId, s.OpenedAt, until);
        var khata = -(await db.CreditEntries.Where(e => e.OutletId == s.OutletId && e.Kind == CreditEntryKind.Payment && e.Method == "Cash"
            && e.At >= s.OpenedAt && e.At < until).SumAsync(e => (decimal?)e.Amount) ?? 0);
        var hotel = await Stays.CashAsync(db, s.OutletId, s.OpenedAt, until);
        var paidIn = s.Movements.Where(m => m.In).Sum(m => m.Amount);
        var paidOut = s.Movements.Where(m => !m.In).Sum(m => m.Amount);
        var expected = s.ExpectedCash ?? s.OpeningFloat + sales + delivered + prepaid + khata + hotel - refunds + paidIn - paidOut;
        var userIds = s.Movements.Select(m => m.UserId).Append(s.OpenedByUserId).Concat(s.ClosedByUserId is int c ? [c] : []).Distinct().ToList();
        var names = await db.Users.Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName);
        string Name(int id) => names.GetValueOrDefault(id) ?? "?";
        return new TillDto(s.Id, s.Currency, s.OpenedAt, Name(s.OpenedByUserId), s.OpeningFloat, sales, refunds, paidIn, paidOut, expected,
            s.ClosedAt, s.ClosedByUserId is int by ? Name(by) : null, s.CountedCash, s.CountedCash is decimal counted ? counted - expected : null, s.Note,
            s.Movements.OrderBy(m => m.At).Select(m => new TillMoveDto(m.Id, m.In, m.Amount, m.Reason, Name(m.UserId), m.At)).ToList(), khata, hotel, delivered, prepaid);
    }

    static Task<TillSession?> OpenSession(AppDb db, int outletId) =>
        db.TillSessions.Include(s => s.Movements).SingleOrDefaultAsync(s => s.OutletId == outletId && s.ClosedAt == null);

    static IResult Bad(string field, string message) => Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

    const decimal MaxCash = 10_000_000m;

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/outlets/{outletId:int}/pos").WithTags("Point of sale").ForOutlet(Roles.Manager);

        g.MapGet("/day", async (int outletId, DateOnly? date, AppDb db, TimeProvider clock) =>
        {
            var outlet = await db.Outlets.FindAsync(outletId);
            if (outlet is null) return Results.NotFound();
            return Results.Ok(await DayAsync(db, outlet, date ?? Today(Countries.Get(outlet.CountryCode), clock.GetUtcNow())));
        });

        g.MapGet("/settings", async (int outletId, AppDb db) =>
            await db.Outlets.FindAsync(outletId) is { } o
                ? Results.Ok(new PosSettings(o.OnlineOrdering && Parts.Has(Part.Online), o.QrOrdering, o.Bookings, o.AutoAssign, o.KitchenAddress is not null, o.OrderHours))
                : Results.NotFound());

        // The drawer: cashiers open, move money and close it on the till; managers see and do the same here.
        var till = app.MapGroup("/api/outlets/{outletId:int}/till").WithTags("Point of sale").ForOutlet(Roles.Manager, Roles.Cashier);

        till.MapGet("/", async (int outletId, AppDb db, TimeProvider clock) =>
        {
            var now = clock.GetUtcNow();
            var open = await OpenSession(db, outletId);
            var recent = await db.TillSessions.Include(s => s.Movements).Where(s => s.OutletId == outletId && s.ClosedAt != null)
                .OrderByDescending(s => s.ClosedAt).Take(14).ToListAsync();
            var list = new List<TillDto>();
            foreach (var s in recent) list.Add(await BuildAsync(db, s, now));
            return Results.Ok(new TillState(open is null ? null : await BuildAsync(db, open, now), list));
        });

        till.MapPost("/open", async (int outletId, OpenTill req, AppDb db, ClaimsPrincipal user, TimeProvider clock, HttpContext http) =>
        {
            if (req.OpeningFloat < 0 || req.OpeningFloat > MaxCash) return Bad("openingFloat", "Enter the cash in the drawer, zero or more.");
            var outlet = await db.Outlets.FindAsync(outletId);
            if (outlet is null) return Results.NotFound();
            if (await OpenSession(db, outletId) is not null) return Results.Conflict("The till is already open. Close it before opening it again.");
            var s = new TillSession { OutletId = outletId, Currency = Countries.Get(outlet.CountryCode).Currency, OpenedAt = clock.GetUtcNow(),
                OpenedByUserId = user.UserId(), OpeningFloat = Math.Round(req.OpeningFloat, 2) };
            db.TillSessions.Add(s);
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateException) { return Results.Conflict("The till is already open. Close it before opening it again."); }
            http.AuditNote($"till opened with {s.OpeningFloat}");
            return Results.Ok(await BuildAsync(db, s, clock.GetUtcNow()));
        });

        till.MapPost("/moves", async (int outletId, TillMove req, AppDb db, ClaimsPrincipal user, TimeProvider clock, HttpContext http) =>
        {
            if (req.Amount <= 0 || req.Amount > MaxCash) return Bad("amount", "Enter an amount above zero.");
            var reason = req.Reason?.Trim();
            if (string.IsNullOrEmpty(reason)) return Bad("reason", "Say what the money was for.");
            var s = await OpenSession(db, outletId);
            if (s is null) return Results.Conflict("Open the till first.");
            s.Movements.Add(new TillMovement { In = req.In, Amount = Math.Round(req.Amount, 2), Reason = reason[..Math.Min(reason.Length, 200)],
                UserId = user.UserId(), At = clock.GetUtcNow() });
            await db.SaveChangesAsync();
            http.AuditNote($"{(req.In ? "paid in" : "paid out")} {req.Amount}: {reason}");
            return Results.Ok(await BuildAsync(db, s, clock.GetUtcNow()));
        });

        till.MapPost("/close", async (int outletId, CloseTill req, AppDb db, ClaimsPrincipal user, TimeProvider clock, HttpContext http) =>
        {
            if (req.CountedCash < 0 || req.CountedCash > MaxCash) return Bad("countedCash", "Enter the cash you counted, zero or more.");
            var s = await OpenSession(db, outletId);
            if (s is null) return Results.Conflict("The till isn't open.");
            var now = clock.GetUtcNow();
            var figures = await BuildAsync(db, s, now);
            var difference = Math.Round(req.CountedCash, 2) - figures.ExpectedCash;
            var note = req.Note?.Trim();
            if (difference != 0 && string.IsNullOrEmpty(note)) return Bad("note", "The count doesn't match. Add a note on why.");
            (s.ClosedAt, s.ClosedByUserId, s.ExpectedCash, s.CountedCash) = (now, user.UserId(), figures.ExpectedCash, Math.Round(req.CountedCash, 2));
            s.Note = string.IsNullOrEmpty(note) ? null : note[..Math.Min(note.Length, 300)];
            await db.SaveChangesAsync();
            http.AuditNote($"till closed, counted {s.CountedCash}, expected {s.ExpectedCash}");
            return Results.Ok(await BuildAsync(db, s, now));
        });
    }
}
