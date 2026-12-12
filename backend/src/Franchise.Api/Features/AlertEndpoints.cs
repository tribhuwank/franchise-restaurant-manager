using System.Security.Claims;
using Franchise.Api.Alerts;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Features;

public record RegisterDevice(string Token, string? Platform);
public record WebPushKeys(string P256dh, string Auth);
public record SubscribeWeb(string Endpoint, WebPushKeys Keys);
public record SmsGatewayDto(bool Enabled, string? Url, string? User, bool HasPassword);
public record SaveSmsGateway(bool Enabled, string? Url, string? User, string? Password);
public record TestSms(string Phone);
public record AlertLogDto(DateTimeOffset At, string Channel, string To, string Text, bool Sent, string? Error, int? OrderId);

/// <summary>Signing phones and browsers up for alerts, the outlet's SMS phone, and the log of what was sent.</summary>
public static class AlertEndpoints
{
    static IResult Invalid(string message) => Results.ValidationProblem(new Dictionary<string, string[]> { ["alerts"] = [message] });

    static SmsGatewayDto ToDto(Outlet o) => new(o.SmsAlerts, o.SmsGatewayUrl, o.SmsGatewayUser, !string.IsNullOrEmpty(o.SmsGatewayPassword));

    public static void Map(IEndpointRouteBuilder app)
    {
        // A staff phone signs up for push after signing in. One token belongs to one person: signing in as someone else moves it.
        app.MapPost("/api/devices", async (RegisterDevice req, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var token = req.Token?.Trim() ?? "";
            if (!System.Text.RegularExpressions.Regex.IsMatch(token, @"^Expo(nent)?PushToken\[[A-Za-z0-9_\-]{10,100}\]$")) return Invalid("That isn't an Expo push token.");
            var now = clock.GetUtcNow();
            var d = await db.PushDevices.SingleOrDefaultAsync(x => x.Token == token);
            if (d is null) db.PushDevices.Add(d = new PushDevice { Token = token, CreatedAt = now });
            (d.UserId, d.Platform, d.LastSeenAt) = (user.UserId(), req.Platform is { Length: <= 20 } p ? p : null, now);
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).WithTags("Alerts").RequireAuthorization();

        app.MapDelete("/api/devices", async (string token, AppDb db, ClaimsPrincipal user) =>
        {
            await db.PushDevices.Where(x => x.Token == token && x.UserId == user.UserId()).ExecuteDeleteAsync();
            return Results.NoContent();
        }).WithTags("Alerts").RequireAuthorization();

        // Customers: the public key their browser needs, and signing a browser up for one order's news.
        app.MapGet("/api/shop/push-key", (IWebPushSender web) => web.Configured ? Results.Ok(new { publicKey = web.PublicKey }) : Results.NotFound())
            .WithTags("Alerts");

        app.MapPost("/api/shop/track/{code}/subscribe", async (string code, SubscribeWeb req, AppDb db, IWebPushSender web, TimeProvider clock) =>
        {
            if (!web.Configured) return Results.NotFound();
            var o = await db.Orders.SingleOrDefaultAsync(x => x.TrackingCode == code);
            if (o is null) return Results.NotFound();
            if (!Uri.TryCreate(req.Endpoint, UriKind.Absolute, out var uri) || uri.Scheme != "https" || req.Endpoint.Length > 1000
                || string.IsNullOrEmpty(req.Keys?.P256dh) || req.Keys.P256dh.Length > 200 || string.IsNullOrEmpty(req.Keys.Auth) || req.Keys.Auth.Length > 100)
                return Invalid("This browser's notification details aren't valid.");
            if (!await db.WebPushSubscriptions.AnyAsync(s => s.OrderId == o.Id && s.Endpoint == req.Endpoint))
            {
                if (await db.WebPushSubscriptions.CountAsync(s => s.OrderId == o.Id) >= 5) return Invalid("Five browsers already follow this order.");
                db.WebPushSubscriptions.Add(new WebPushSubscription { OrderId = o.Id, Endpoint = req.Endpoint, P256dh = req.Keys.P256dh, Auth = req.Keys.Auth, CreatedAt = clock.GetUtcNow() });
                await db.SaveChangesAsync();
            }
            return Results.NoContent();
        }).WithTags("Alerts").RequireRateLimiting(Shop.RateLimit);

        var g = app.MapGroup("/api/outlets/{outletId:int}").WithTags("Alerts");

        // The password is never sent back; leave it empty to keep the saved one.
        g.MapGet("/sms-gateway", async (int outletId, AppDb db) => await db.Outlets.FindAsync(outletId) is { } o ? Results.Ok(ToDto(o)) : Results.NotFound())
            .ForOutlet(Roles.Manager);

        g.MapPut("/sms-gateway", async (int outletId, SaveSmsGateway req, AppDb db) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var url = string.IsNullOrWhiteSpace(req.Url) ? null : req.Url.Trim();
            if (url is not null && (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https") || url.Length > 300))
                return Invalid("Enter the address the SMS Gateway app shows, for example http://192.168.1.20:8080.");
            if (req.Enabled && url is null) return Invalid("Enter the SMS phone's address first.");
            (o.SmsAlerts, o.SmsGatewayUrl, o.SmsGatewayUser) = (req.Enabled, url, string.IsNullOrWhiteSpace(req.User) ? null : req.User.Trim()[..Math.Min(req.User.Trim().Length, 100)]);
            if (!string.IsNullOrEmpty(req.Password)) o.SmsGatewayPassword = req.Password.Length > 200 ? req.Password[..200] : req.Password;
            await db.SaveChangesAsync();
            return Results.Ok(ToDto(o));
        }).ForOutlet(Roles.Manager);

        g.MapPost("/sms-gateway/test", async (int outletId, TestSms req, AppDb db, ISmsSender sms, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            if (string.IsNullOrEmpty(o.SmsGatewayUrl)) return Invalid("Save the SMS phone's address first.");
            var to = AlertSender.E164(o.CountryCode, req.Phone);
            if (to is null) return Invalid($"Enter a {Countries.Get(o.CountryCode).Name} mobile number.");
            const string text = "Nepali Grains: test message. Text alerts to customers are working.";
            var r = await sms.SendAsync(o.SmsGatewayUrl, o.SmsGatewayUser ?? "", o.SmsGatewayPassword ?? "", to, text, CancellationToken.None);
            db.AlertLogs.Add(new AlertLog { OutletId = o.Id, At = clock.GetUtcNow(), Channel = "sms", To = to, Text = text, Sent = r.Sent, Error = r.Error });
            await db.SaveChangesAsync();
            return r.Sent ? Results.Ok(new { sent = true }) : Invalid(r.Error ?? "The SMS phone didn't send it.");
        }).ForOutlet(Roles.Manager);

        g.MapGet("/alerts", async (int outletId, AppDb db) =>
            (await db.AlertLogs.Where(a => a.OutletId == outletId).OrderByDescending(a => a.At).ThenByDescending(a => a.Id).Take(50).ToListAsync())
                .Select(a => new AlertLogDto(a.At, a.Channel, a.To, a.Text, a.Sent, a.Error, a.OrderId)))
            .ForOutlet(Roles.Manager);
    }
}
