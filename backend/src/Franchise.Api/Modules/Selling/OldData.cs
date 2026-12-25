using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Selling;

/// <summary>
/// Removes customers' and riders' personal details once they have served their purpose, as the privacy page promises.
/// The sale, its amounts and the tax invoice always stay. How long each kind is kept is on the Settings page.
/// </summary>
public static class OldData
{
    const string Gone = "Removed";
    /// <summary>Only a rider's last position is ever kept, and it is of no use the next day.</summary>
    static readonly TimeSpan RiderSpot = TimeSpan.FromDays(1);

    /// <summary>Returns how many rows lost something.</summary>
    public static async Task<int> CleanAsync(AppDb db, Settings settings, DateTimeOffset now, CancellationToken ct = default)
    {
        var spots = now.AddDays(-settings.Int(SettingKeys.KeepSpotsDays));
        var messages = now.AddDays(-settings.Int(SettingKeys.KeepMessagesDays));
        var contact = now.AddYears(-settings.Int(SettingKeys.KeepContactYears));
        var riders = now - RiderSpot;

        var n = await db.RiderPositions.Where(p => p.At < riders).ExecuteDeleteAsync(ct);
        n += await db.PhoneCodes.Where(c => c.SentAt < now.AddDays(-2)).ExecuteDeleteAsync(ct);
        n += await db.CustomerSessions.Where(s => s.ExpiresAt < now).ExecuteDeleteAsync(ct);
        n += await db.DeliveryJobs.Where(j => j.CreatedAt < spots && (j.Latitude != null || j.Longitude != null || j.Note != null || j.AwayReason != null))
            .ExecuteUpdateAsync(s => s.SetProperty(j => j.Latitude, (double?)null).SetProperty(j => j.Longitude, (double?)null)
                .SetProperty(j => j.Note, (string?)null).SetProperty(j => j.AwayReason, (string?)null), ct);

        n += await db.AlertLogs.Where(a => a.At < messages && a.Text != Gone).ExecuteUpdateAsync(s => s.SetProperty(a => a.To, "").SetProperty(a => a.Text, Gone), ct);
        n += await db.Reservations.Where(r => r.At < messages && r.Name != Gone)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Name, Gone).SetProperty(r => r.Phone, "").SetProperty(r => r.Note, (string?)null), ct);
        n += await db.WaitList.Where(w => w.AddedAt < messages && w.Name != Gone).ExecuteUpdateAsync(s => s.SetProperty(w => w.Name, Gone).SetProperty(w => w.Phone, (string?)null), ct);

        // Gift card sales are orders too, hidden from ordinary queries.
        n += await db.Orders.IgnoreQueryFilters().Where(o => o.CreatedAt < contact && (o.ContactName != null || o.ContactPhone != null || o.Note != null))
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.ContactName, (string?)null).SetProperty(o => o.ContactPhone, (string?)null).SetProperty(o => o.Note, (string?)null), ct);
        n += await db.DeliveryJobs.Where(j => j.CreatedAt < contact && j.Address != Gone)
            .ExecuteUpdateAsync(s => s.SetProperty(j => j.CustomerName, (string?)null).SetProperty(j => j.Phone, "").SetProperty(j => j.Address, Gone), ct);
        n += await db.GiftCardPurchases.Where(p => p.CreatedAt < contact && p.BuyerName != Gone)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.BuyerName, Gone).SetProperty(p => p.BuyerPhone, "").SetProperty(p => p.RecipientName, (string?)null)
                .SetProperty(p => p.RecipientPhone, (string?)null).SetProperty(p => p.Message, (string?)null), ct);
        var events = DateOnly.FromDateTime(contact.UtcDateTime);
        n += await db.CateringOrders.Where(c => c.EventDate < events && c.CustomerName != Gone)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.CustomerName, Gone).SetProperty(c => c.Phone, "").SetProperty(c => c.Email, (string?)null).SetProperty(c => c.Company, (string?)null)
                .SetProperty(c => c.Address, (string?)null).SetProperty(c => c.Notes, (string?)null), ct);
        var complaints = await db.Complaints.Include(c => c.Notes).Where(c => c.CreatedAt < contact && c.Name != Gone).ToListAsync(ct);
        foreach (var c in complaints)
        {
            (c.Name, c.Phone, c.CustomerId, c.Details) = (Gone, null, null, Gone);
            foreach (var x in c.Notes) (x.Text, x.Author) = (Gone, x.FromCustomer ? null : x.Author);
        }
        await db.SaveChangesAsync(ct);
        return n + complaints.Count;
    }
}

/// <summary>Cleans up once a day.</summary>
public class OldDataSweeper(IServiceScopeFactory scopes, Hosting.Restaurants restaurants, IConfiguration cfg, TimeProvider clock, ILogger<OldDataSweeper> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var hours = cfg.GetValue("Privacy:CleanHours", 24);
        if (hours <= 0) return;
        using var timer = new PeriodicTimer(TimeSpan.FromHours(hours));
        do
        {
            try
            {
                await restaurants.ForEachAsync("Old personal data", async () =>
                {
                    using var scope = scopes.CreateScope();
                    var n = await OldData.CleanAsync(scope.ServiceProvider.GetRequiredService<AppDb>(), scope.ServiceProvider.GetRequiredService<Settings>(), clock.GetUtcNow(), ct);
                    if (n > 0) log.LogInformation("Removed old personal data from {Count} records", n);
                }, ct);
            }
            catch (Exception e) when (e is not OperationCanceledException) { log.LogWarning(e, "Removing old personal data failed"); }
        } while (await timer.WaitForNextTickAsync(ct));
    }
}
