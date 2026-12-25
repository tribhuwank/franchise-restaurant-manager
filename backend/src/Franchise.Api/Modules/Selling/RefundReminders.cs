using System.Globalization;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Selling;

/// <summary>Money a manager still has to send back.</summary>
/// <param name="Todo">Refund: no refund entered yet, or it failed. Confirm: entered, but nobody has said the money was sent.</param>
/// <param name="Why">Cancelled, NotDelivered, or Refund for one given on a finished order.</param>
/// <param name="Error">Why the last try failed.</param>
public record RefundDue(int OrderId, int Number, string? Name, string? Phone, string Todo, string Why, int? RefundId, string Method, decimal Amount, string Currency,
    DateTimeOffset Since, DateTimeOffset DueBy, int DaysLeft, bool Overdue, string? Error);

/// <summary>Finds paid orders whose money hasn't gone back, and reminds the outlet's managers every morning until it has. Never refunds by itself.</summary>
public static class RefundReminders
{
    /// <summary>
    /// Days to send the money back, counted from the cancellation or the failed delivery, which is the careful reading.
    /// Nepal: news reports agree that the E-Commerce Directive 2082 gives seven (the E-Commerce Act 2081 itself has no day count).
    /// We haven't seen the official text, so have a lawyer confirm the words and when the clock starts.
    /// India: the E-Commerce Rules 2020 only ask for a reasonable time; using seven there too is our own choice.
    /// </summary>
    public const int Days = 7;
    /// <summary>From here on a refund is shown as urgent.</summary>
    public const int UrgentDaysLeft = 2;
    /// <summary>The local hours reminders go out in.</summary>
    const int FromHour = 10, ToHour = 21;

    public static async Task<List<RefundDue>> DueAsync(AppDb db, int outletId, DateTimeOffset now, CancellationToken ct = default)
    {
        // Delivery apps pay their own customers back, and a room's bill is settled at check-out.
        var noFood = await db.Orders.Include(o => o.Payments)
            .Where(o => o.OutletId == outletId && o.Channel == null && o.StayId == null && o.Payments.Any(p => p.Status == PaymentStatus.Paid && p.Method != "Cash")
                && (o.Status == OrderStatus.Cancelled || db.DeliveryJobs.Any(j => j.OrderId == o.Id && j.Status == DeliveryStatus.Failed))
                && o.Payments.Where(p => p.Status == PaymentStatus.Paid).OrderByDescending(p => p.Id).Select(p => p.Amount).First()
                    > (db.Refunds.Where(r => r.OrderId == o.Id && r.Status != RefundStatus.Failed).Sum(r => (decimal?)r.Amount) ?? 0))
            .AsNoTracking().ToListAsync(ct);
        var unconfirmed = await db.Refunds.Where(r => r.OutletId == outletId && r.Status == RefundStatus.Processed && !r.ByProvider && r.HandedBackAt == null)
            .AsNoTracking().ToListAsync(ct);
        var ids = noFood.Select(o => o.Id).Concat(unconfirmed.Select(r => r.OrderId)).Distinct().ToList();
        var orders = await db.Orders.Where(o => ids.Contains(o.Id)).AsNoTracking().ToDictionaryAsync(o => o.Id, ct);
        var jobs = await db.DeliveryJobs.Where(j => ids.Contains(j.OrderId)).AsNoTracking().ToDictionaryAsync(j => j.OrderId, ct);
        var refunds = (await db.Refunds.Where(r => ids.Contains(r.OrderId)).AsNoTracking().ToListAsync(ct)).ToLookup(r => r.OrderId);

        RefundDue Row(Order o, string todo, int? refundId, string method, decimal amount, DateTimeOffset refundedAt, string? error)
        {
            var job = jobs.GetValueOrDefault(o.Id);
            var none = RefundStatusOf.NoFood(o, job);
            var since = none ? RefundStatusOf.NoFoodSince(o, job) : refundedAt;
            var by = since.AddDays(Days);
            return new(o.Id, o.Number, o.ContactName ?? job?.CustomerName, o.ContactPhone ?? job?.Phone, todo,
                !none ? "Refund" : o.Status == OrderStatus.Cancelled ? "Cancelled" : "NotDelivered",
                refundId, method, amount, o.Currency, since, by, Math.Max(0, (int)Math.Ceiling((by - now).TotalDays)), now > by, error);
        }

        var list = new List<RefundDue>();
        foreach (var o in noFood)
        {
            var paid = o.Payments.Where(p => p.Status == PaymentStatus.Paid).MaxBy(p => p.Id)!;
            if (paid.Method == "Cash") continue;
            var last = refunds[o.Id].MaxBy(r => r.Id);
            list.Add(Row(o, "Refund", null, paid.Method, paid.Amount - refunds[o.Id].Where(r => r.Status != RefundStatus.Failed).Sum(r => r.Amount), now,
                last?.Status == RefundStatus.Failed ? last.LastError : null));
        }
        foreach (var r in unconfirmed)
            if (orders.GetValueOrDefault(r.OrderId) is { } o && RefundStatusOf.AwaitsStaff(r, o) && RefundStatusOf.MoneyIsIn(r.Method, o, jobs.GetValueOrDefault(o.Id)))
                list.Add(Row(o, "Confirm", r.Id, r.Method, r.Amount, r.CreatedAt, null));
        return [.. list.OrderBy(d => d.DueBy).ThenBy(d => d.OrderId)];
    }

    public static string Count(int n) => $"{n} refund{(n == 1 ? "" : "s")} to send back";
    public static string Left(RefundDue d) => d.Overdue ? "overdue" : d.DaysLeft == 0 ? "due today" : $"{d.DaysLeft} day{(d.DaysLeft == 1 ? "" : "s")} left";

    /// <summary>One push a day to each outlet's managers while anything is due. Returns how many outlets were reminded.</summary>
    public static async Task<int> RemindAsync(AppDb db, AlertSender alerts, DateTimeOffset now, CancellationToken ct)
    {
        var sent = 0;
        foreach (var outlet in await db.Outlets.OrderBy(o => o.Id).ToListAsync(ct))
        {
            var c = Countries.Get(outlet.CountryCode);
            var hour = TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(c.TimeZone)).Hour;
            if (hour is < FromHour or >= ToHour) continue;
            var (start, end) = Pos.DayBounds(c, Pos.Today(c, now));
            // The alert log remembers today's reminder, also across a restart.
            if (await db.AlertLogs.AnyAsync(a => a.OutletId == outlet.Id && a.OrderId == null && a.At >= start && a.At < end && a.Text.Contains(" to send back. "), ct)) continue;
            var due = await DueAsync(db, outlet.Id, now, ct);
            if (due.Count == 0) continue;
            var lines = due.Take(3).Select(d => string.Create(CultureInfo.InvariantCulture, $"#{d.Number} {d.Currency} {d.Amount:0.##} by {d.Method}, {Left(d)}"));
            await alerts.ManagersAsync(outlet.Id, Count(due.Count), $"{string.Join("; ", lines)}{(due.Count > 3 ? $"; and {due.Count - 3} more" : "")}", "/orders", ct);
            sent++;
        }
        return sent;
    }
}

/// <summary>Looks every half hour for outlets whose managers haven't had today's refund reminder.</summary>
public class RefundReminderSweeper(IServiceScopeFactory scopes, Hosting.Restaurants restaurants, IConfiguration cfg, TimeProvider clock, ILogger<RefundReminderSweeper> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var minutes = cfg.GetValue("Refunds:RemindMinutes", 30);
        if (minutes <= 0) return;
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(minutes));
        do
        {
            try
            {
                await restaurants.ForEachAsync("Refund reminders", async () =>
                {
                    using var scope = scopes.CreateScope();
                    await RefundReminders.RemindAsync(scope.ServiceProvider.GetRequiredService<AppDb>(), scope.ServiceProvider.GetRequiredService<AlertSender>(), clock.GetUtcNow(), ct);
                }, ct);
            }
            catch (Exception e) when (e is not OperationCanceledException) { log.LogWarning(e, "Refund reminders failed"); }
        } while (await timer.WaitForNextTickAsync(ct));
    }
}
