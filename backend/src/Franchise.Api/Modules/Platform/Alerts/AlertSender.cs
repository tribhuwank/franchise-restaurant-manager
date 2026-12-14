using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Platform;

/// <summary>Works out who hears about an event, writes the words, sends them on each channel and logs the result.</summary>
public class AlertSender(AppDb db, IPushSender push, IWebPushSender web, ISmsSender sms, IConfiguration cfg, TimeProvider clock)
{
    static readonly string[] KitchenRoles = [Roles.Manager, Roles.Cashier, Roles.Cook];
    /// <summary>Texts cost the outlet money, so only the two that matter most go by SMS; the rest go to the browser.</summary>
    static readonly AlertKind[] SmsKinds = [AlertKind.Confirmed, AlertKind.OnTheWay, AlertKind.Ready];

    public static string? E164(string countryCode, string? phone) =>
        Loyalty.NormalizePhone(countryCode, phone) is { } p ? (countryCode == "NP" ? "+977" : "+91") + p : null;

    public async Task SendAsync(AlertEvent ev, CancellationToken ct)
    {
        var o = await db.Orders.Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == ev.OrderId, ct);
        if (o is null) return;
        var outlet = await db.Outlets.FindAsync([o.OutletId], ct);
        if (outlet is null) return;
        var job = await db.DeliveryJobs.SingleOrDefaultAsync(j => j.OrderId == o.Id, ct);
        var link = o.TrackingCode is null ? null : $"{(cfg["Shop:PublicUrl"] ?? "").TrimEnd('/')}/track/{o.TrackingCode}";
        var items = o.Lines.Sum(l => l.Quantity);
        var pickup = job is null;

        switch (ev.Kind)
        {
            case AlertKind.NewOrder:
                await StaffAsync(outlet, o, $"New website order #{o.Number}",
                    $"{items} item{(items == 1 ? "" : "s")} · {(pickup ? "Pickup" : $"Delivery to {job!.Address}")} · {o.PaymentMethod}", ct);
                break;
            case AlertKind.RiderAssigned when ev.RiderId is int r && job is not null:
                await RiderAsync(outlet, o, r, $"New delivery #{o.Number}", $"{job.Address}{(job.CashToCollect > 0 ? $" · collect {job.CashToCollect:0} {o.Currency}" : "")}", ct);
                break;
            case AlertKind.Ready when job?.RiderId is int rider && job.Status == DeliveryStatus.Assigned:
                await RiderAsync(outlet, o, rider, $"Order #{o.Number} is ready", "Pick it up at the counter.", ct);
                break;
        }

        if (o.TrackingCode is null) return;
        var (title, body) = ev.Kind switch
        {
            AlertKind.Confirmed => ($"Order #{o.Number} confirmed", $"{outlet.Name} is making your food."),
            AlertKind.Ready when pickup => ($"Order #{o.Number} is ready", $"Collect it at Nepali Grains {outlet.Name}."),
            AlertKind.OnTheWay => ($"Order #{o.Number} is on the way", job?.RiderName is { } n ? $"{n.Split(' ')[0]} is bringing it now." : "Your rider is bringing it now."),
            AlertKind.Delivered => ($"Order #{o.Number} delivered", "Enjoy your meal! Tap to rate it."),
            AlertKind.Failed => ($"We couldn't deliver order #{o.Number}", "The restaurant will call you."),
            _ => ((string?)null, (string?)null),
        };
        if (title is null) return;

        foreach (var s in await db.WebPushSubscriptions.Where(s => s.OrderId == o.Id).ToListAsync(ct))
        {
            var res = await web.SendAsync(s.Endpoint, s.P256dh, s.Auth, title, body!, link, ct);
            Log(outlet.Id, o.Id, "web", "Customer's browser", $"{title}. {body}", res);
            if (res.Gone) db.WebPushSubscriptions.Remove(s);
        }
        if (SmsKinds.Contains(ev.Kind) && outlet.SmsAlerts && !string.IsNullOrEmpty(outlet.SmsGatewayUrl)
            && E164(outlet.CountryCode, o.ContactPhone ?? job?.Phone) is { } to)
        {
            var text = $"Nepali Grains: {title}. {body}{(link is null ? "" : $" Track: {link}")}";
            Log(outlet.Id, o.Id, "sms", to, text, await sms.SendAsync(outlet.SmsGatewayUrl!, outlet.SmsGatewayUser ?? "", outlet.SmsGatewayPassword ?? "", to, text, ct));
        }
        await db.SaveChangesAsync(ct);
    }

    async Task StaffAsync(Outlet outlet, Order o, string title, string body, CancellationToken ct)
    {
        var ids = await db.Users.Where(u => u.OutletId == outlet.Id && u.Active && KitchenRoles.Contains(u.Role)).Select(u => u.Id).ToListAsync(ct);
        await PushAsync(outlet, o.Id, ids, "Staff phones", title, body, "/deliveries", ct);
    }

    Task RiderAsync(Outlet outlet, Order o, int riderId, string title, string body, CancellationToken ct) =>
        PushAsync(outlet, o.Id, [riderId], "Rider's phone", title, body, "/deliveries", ct);

    /// <summary>
    /// Tells an outlet's managers about something that needs a person now (a fridge out of range, a breakdown), by push to their phones.
    /// Always logs, so a missed alarm can be traced even when nobody has a phone registered.
    /// </summary>
    public async Task ManagersAsync(int outletId, string title, string body, string path, CancellationToken ct = default)
    {
        var outlet = await db.Outlets.FindAsync([outletId], ct);
        if (outlet is null) return;
        var ids = await db.Users.Where(u => u.OutletId == outletId && u.Active && u.Role == Roles.Manager).Select(u => u.Id).ToListAsync(ct);
        if (!await PushAsync(outlet, null, ids, "Managers' phones", title, body, path, ct))
        {
            Log(outletId, null, "push", "Managers' phones", $"{title}. {body}", new SendResult(false, "No manager phone is set up for alerts.", false));
            await db.SaveChangesAsync(ct);
        }
    }

    async Task<bool> PushAsync(Outlet outlet, int? orderId, List<int> userIds, string who, string title, string body, string path, CancellationToken ct)
    {
        var devices = await db.PushDevices.Where(d => userIds.Contains(d.UserId)).ToListAsync(ct);
        if (devices.Count == 0) return false;
        var results = await push.SendAsync(devices.Select(d => d.Token).ToList(), title, body, path, ct);
        for (var i = 0; i < devices.Count && i < results.Count; i++)
        {
            Log(outlet.Id, orderId, "push", who, $"{title}. {body}", results[i]);
            if (results[i].Gone) db.PushDevices.Remove(devices[i]);
        }
        await db.SaveChangesAsync(ct);
        return true;
    }

    void Log(int outletId, int? orderId, string channel, string to, string text, SendResult r) =>
        db.AlertLogs.Add(new AlertLog { OutletId = outletId, OrderId = orderId, At = clock.GetUtcNow(), Channel = channel, To = to.Length > 200 ? to[..200] : to,
            Text = text.Length > 500 ? text[..500] : text, Sent = r.Sent, Error = r.Error is { Length: > 300 } e ? e[..300] : r.Error });
}
