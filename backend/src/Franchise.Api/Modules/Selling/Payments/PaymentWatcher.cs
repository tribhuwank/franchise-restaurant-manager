using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Selling;

/// <summary>
/// eSewa, Khalti and Fonepay don't call us when a customer pays, so the server asks them itself every few seconds for
/// payments still open. A paid order then reaches the kitchen even if the cashier's phone closed the payment screen
/// or lost its connection. Razorpay also tells us by webhook, which is quicker.
/// </summary>
public sealed class PaymentWatcher(IServiceScopeFactory scopes, Hosting.Restaurants restaurants, IConfiguration cfg, TimeProvider clock, ILogger<PaymentWatcher> log) : BackgroundService
{
    /// <summary>Open payments older than this are left alone; the cashier settles or cancels them.</summary>
    static readonly TimeSpan MaxAge = TimeSpan.FromHours(2);

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        var seconds = cfg.GetValue("Payments:WatchSeconds", new PaymentOptions().WatchSeconds);
        if (seconds <= 0) return;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(seconds), clock);
        while (await timer.WaitForNextTickAsync(stop))
        {
            try { await restaurants.ForEachAsync("Payment check round", () => CheckOpenPaymentsAsync(stop), stop); }
            catch (Exception e) when (e is not OperationCanceledException) { log.LogWarning(e, "Payment check round failed"); }
        }
    }

    public async Task<int> CheckOpenPaymentsAsync(CancellationToken ct = default)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var svc = scope.ServiceProvider.GetRequiredService<PaymentService>();
        var since = clock.GetUtcNow() - MaxAge;
        var open = await db.Payments.Where(p => p.Status == PaymentStatus.Pending && p.ProviderReference != null && p.CreatedAt >= since)
            .OrderBy(p => p.Id).Take(50).ToListAsync(ct);
        foreach (var p in open) await svc.CheckAsync(p, ct);
        return open.Count;
    }
}
