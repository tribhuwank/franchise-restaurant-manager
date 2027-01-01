using System.Threading.Channels;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Franchise.Api.Modules.Platform;

public enum AlertKind { NewOrder, Confirmed, Ready, RiderAssigned, OnTheWay, Delivered, Failed, Test }

/// <summary>Something happened that someone should hear about. Sent after the change is saved.</summary>
public record AlertEvent(AlertKind Kind, int OrderId, int? RiderId = null, string? Phone = null, int? OutletId = null);

/// <summary>Alerts waiting to go out. A background worker sends them, so a slow provider never slows the till.</summary>
public class AlertQueue
{
    readonly Channel<(Hosting.Restaurant? For, AlertEvent Event)> channel = Channel.CreateUnbounded<(Hosting.Restaurant?, AlertEvent)>();
    public ChannelReader<(Hosting.Restaurant? For, AlertEvent Event)> Reader => channel.Reader;
    public void Enqueue(AlertEvent e) => channel.Writer.TryWrite((Hosting.CurrentRestaurant.Value, e));
}

/// <summary>
/// Watches every save for order and delivery changes and turns them into alerts, so every path (till, website,
/// payments, the dispatcher, riders) alerts the same way without each endpoint remembering to.
/// </summary>
public class AlertInterceptor(AlertQueue queue, IServiceProvider services, IConfiguration cfg) : SaveChangesInterceptor, IDbTransactionInterceptor
{
    // Changes seen while saving, per context, sent once the save succeeded.
    readonly System.Runtime.CompilerServices.ConditionalWeakTable<DbContext, List<Func<AlertEvent?>>> pending = new();

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData e, InterceptionResult<int> result, CancellationToken ct = default)
    {
        Collect(e.Context);
        return base.SavingChangesAsync(e, result, ct);
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData e, InterceptionResult<int> result)
    {
        Collect(e.Context);
        return base.SavingChanges(e, result);
    }

    public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData e, int result, CancellationToken ct = default)
    {
        await FlushAsync(e.Context);
        return await base.SavedChangesAsync(e, result, ct);
    }

    public override int SavedChanges(SaveChangesCompletedEventData e, int result)
    {
        FlushAsync(e.Context).GetAwaiter().GetResult();
        return base.SavedChanges(e, result);
    }

    void Collect(DbContext? db)
    {
        if (db is null) return;
        var list = new List<Func<AlertEvent?>>();
        foreach (var entry in db.ChangeTracker.Entries<Order>())
        {
            var o = entry.Entity;
            if (o.Kind != OrderKind.Normal) continue;
            if (entry.State == EntityState.Added)
            {
                if (o.Online && o.Status == OrderStatus.New) list.Add(() => new(AlertKind.NewOrder, o.Id));
            }
            else if (entry.State == EntityState.Modified && entry.Property(x => x.Status).IsModified)
            {
                var was = (OrderStatus)entry.Property(x => x.Status).OriginalValue!;
                if (o.Status <= was) continue; // a cook stepping back isn't news, and neither is the step taken again
                if (was == OrderStatus.AwaitingPayment && o.Status == OrderStatus.New && o.Online) list.Add(() => new(AlertKind.NewOrder, o.Id));
                if (o.Status == OrderStatus.Preparing) list.Add(() => new(AlertKind.Confirmed, o.Id));
                if (o.Status == OrderStatus.Ready) list.Add(() => new(AlertKind.Ready, o.Id));
            }
        }
        foreach (var entry in db.ChangeTracker.Entries<DeliveryJob>())
        {
            var j = entry.Entity;
            if (entry.State == EntityState.Added)
            {
                if (j.RiderId is int r) list.Add(() => new(AlertKind.RiderAssigned, j.OrderId, r));
                continue;
            }
            if (entry.State != EntityState.Modified) continue;
            if (entry.Property(x => x.RiderId).IsModified && j.RiderId is int rider && (int?)entry.Property(x => x.RiderId).OriginalValue != rider)
                list.Add(() => new(AlertKind.RiderAssigned, j.OrderId, rider));
            if (entry.Property(x => x.Status).IsModified && (DeliveryStatus)entry.Property(x => x.Status).OriginalValue! != j.Status)
            {
                if (j.Status == DeliveryStatus.OnTheWay) list.Add(() => new(AlertKind.OnTheWay, j.OrderId));
                if (j.Status == DeliveryStatus.Delivered) list.Add(() => new(AlertKind.Delivered, j.OrderId));
                if (j.Status == DeliveryStatus.Failed && j.FailReason != "Cancelled by the customer") list.Add(() => new(AlertKind.Failed, j.OrderId));
            }
        }
        if (list.Count > 0) pending.GetOrCreateValue(db).AddRange(list);
    }

    public override void SaveChangesFailed(DbContextErrorEventData e) { if (e.Context is not null) pending.Remove(e.Context); base.SaveChangesFailed(e); }
    public override Task SaveChangesFailedAsync(DbContextErrorEventData e, CancellationToken ct = default) { if (e.Context is not null) pending.Remove(e.Context); return base.SaveChangesFailedAsync(e, ct); }

    // Inside a transaction, wait for the commit: until then nobody else can read the new rows.
    public async Task TransactionCommittedAsync(System.Data.Common.DbTransaction t, TransactionEndEventData e, CancellationToken ct = default) => await FlushAsync(e.Context, committed: true);
    public void TransactionCommitted(System.Data.Common.DbTransaction t, TransactionEndEventData e) => FlushAsync(e.Context, committed: true).GetAwaiter().GetResult();
    public Task TransactionRolledBackAsync(System.Data.Common.DbTransaction t, TransactionEndEventData e, CancellationToken ct = default) { if (e.Context is not null) pending.Remove(e.Context); return Task.CompletedTask; }
    public void TransactionRolledBack(System.Data.Common.DbTransaction t, TransactionEndEventData e) { if (e.Context is not null) pending.Remove(e.Context); }

    /// <summary>For changes made with ExecuteUpdate, which skips the change tracker: alert by hand once it ran.</summary>
    public static async Task RaiseAsync(DbContext db, AlertEvent ev)
    {
        var me = Microsoft.EntityFrameworkCore.Infrastructure.AccessorExtensions.GetService<Microsoft.EntityFrameworkCore.Infrastructure.IDbContextOptions>(db)
            .FindExtension<Microsoft.EntityFrameworkCore.Infrastructure.CoreOptionsExtension>()?.Interceptors?.OfType<AlertInterceptor>().FirstOrDefault();
        if (me is null) return;
        me.pending.GetOrCreateValue(db).Add(() => ev);
        await me.FlushAsync(db);
    }

    async Task FlushAsync(DbContext? db, bool committed = false)
    {
        if (db is null || !pending.TryGetValue(db, out var list) || list.Count == 0) return;
        if (!committed && db.Database.CurrentTransaction is not null) return;
        var events = list.Select(f => f()).OfType<AlertEvent>().Where(x => x.OrderId > 0).Distinct().ToList();
        list.Clear();
        // Tests send at once so they can check what went out; the app hands them to the background worker.
        if (cfg.GetValue<bool>("Alerts:Inline"))
        {
            using var scope = services.CreateScope();
            var sender = scope.ServiceProvider.GetRequiredService<AlertSender>();
            foreach (var ev in events) await sender.SendAsync(ev, CancellationToken.None);
        }
        else foreach (var ev in events) queue.Enqueue(ev);
    }
}

/// <summary>Sends queued alerts one by one. A failure is logged and never stops the next one.</summary>
public class AlertWorker(AlertQueue queue, IServiceScopeFactory scopes, ILogger<AlertWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        await foreach (var (restaurant, ev) in queue.Reader.ReadAllAsync(stop))
        {
            // Sent for the restaurant whose order it is.
            using var working = restaurant is null ? null : Hosting.CurrentRestaurant.Use(restaurant);
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<AlertSender>().SendAsync(ev, stop);
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { log.LogWarning(ex, "Alert {Kind} for order {Order} failed", ev.Kind, ev.OrderId); }
        }
    }
}
