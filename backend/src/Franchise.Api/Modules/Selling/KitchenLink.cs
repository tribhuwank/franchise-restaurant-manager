using System.Net;
using System.Security.Cryptography;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Selling;

public record KitchenLinkDto(string? Address, DateTimeOffset? UpdatedAt, string Key);
public record SaveKitchenLink(string? Address);
/// <summary>A kitchen screen moving a ticket on. OrderId, or the id the till made (for orders the kitchen first saw over the outlet's Wi-Fi).</summary>
public record KitchenStatus(int? OrderId, Guid? ClientOrderId, OrderStatus Status, DateTimeOffset? At);

/// <summary>
/// Keeps the kitchen working when the internet drops. The kitchen tablet tells the server its address on the outlet's own Wi-Fi;
/// tills remember it, and while offline they hand tickets straight to the tablet, signed with the outlet's kitchen key.
/// When the connection is back, the kitchen sends what it did, with the times it did it.
/// </summary>
public static class KitchenLink
{
    public const int Port = 8899;

    static readonly OrderStatus[] Flow = [OrderStatus.New, OrderStatus.Preparing, OrderStatus.Ready, OrderStatus.Served];

    /// <summary>A private (Wi-Fi) IPv4 address with the kitchen port, or null.</summary>
    public static string? Clean(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var parts = raw.Trim().Split(':');
        if (parts.Length != 2 || !int.TryParse(parts[1], out var port) || port is < 1024 or > 65535) return null;
        if (!IPAddress.TryParse(parts[0], out var ip) || ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) return null;
        var b = ip.GetAddressBytes();
        var isPrivate = b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168);
        return isPrivate ? $"{ip}:{port}" : null;
    }

    static string NewKey() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/outlets/{outletId:int}").WithTags("Kitchen");

        g.MapGet("/kitchen-link", async (int outletId, AppDb db) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            if (o.KitchenKey is null) { o.KitchenKey = NewKey(); await db.SaveChangesAsync(); }
            return Results.Ok(new KitchenLinkDto(o.KitchenAddress, o.KitchenAddressAt, o.KitchenKey));
        }).ForOutlet(Roles.Manager, Roles.Cashier, Roles.Cook, Roles.TableManager);

        g.MapPut("/kitchen-link", async (int outletId, SaveKitchenLink req, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var address = Clean(req.Address);
            if (req.Address is not null && address is null)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["address"] = ["Use the tablet's Wi-Fi address, like 192.168.1.20:8899."] });
            o.KitchenAddress = address;
            o.KitchenAddressAt = clock.GetUtcNow();
            o.KitchenKey ??= NewKey();
            await db.SaveChangesAsync();
            return Results.Ok(new KitchenLinkDto(o.KitchenAddress, o.KitchenAddressAt, o.KitchenKey));
        }).ForOutlet(Roles.Manager, Roles.Cook);

        // A new key: tills that cached the old one can't send local tickets until they're next online.
        g.MapPost("/kitchen-link/new-key", async (int outletId, AppDb db, HttpContext http) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            o.KitchenKey = NewKey();
            await db.SaveChangesAsync();
            http.AuditNote("new kitchen key");
            return Results.Ok(new KitchenLinkDto(o.KitchenAddress, o.KitchenAddressAt, o.KitchenKey));
        }).ForOutlet(Roles.Manager);

        // Moves a ticket forward to a status, never back. Sending the same status twice is fine, so a kitchen can retry safely.
        g.MapPost("/orders/kitchen-status", async (int outletId, KitchenStatus req, AppDb db, IHubContext<KitchenHub> hub, TimeProvider clock) =>
        {
            if (req.OrderId is null && req.ClientOrderId is null) return Results.BadRequest("Say which order.");
            var target = Array.IndexOf(Flow, req.Status);
            if (target < 1) return Results.BadRequest("A kitchen can only start, finish or serve an order.");
            var order = await db.Orders.Include(o => o.Lines).Include(o => o.Payments).SingleOrDefaultAsync(o => o.OutletId == outletId
                && (req.OrderId != null ? o.Id == req.OrderId : o.ClientOrderId == req.ClientOrderId));
            if (order is null) return Results.NotFound(); // The till hasn't sent it yet: the kitchen keeps it and tries again.
            var now = clock.GetUtcNow();
            var at = req.At is { } a && a <= now ? (a < order.CreatedAt ? order.CreatedAt : a) : now;
            var current = Array.IndexOf(Flow, order.Status);
            if (current < 0) return Results.Ok(Orders.ToDto(order)); // Cancelled or still awaiting payment: leave it.
            if (target <= current) return Results.Ok(Orders.ToDto(order));
            for (var i = current + 1; i <= target; i++)
            {
                if (Flow[i] == OrderStatus.Preparing) order.StartedAt ??= at;
                if (Flow[i] == OrderStatus.Ready) { order.StartedAt ??= at; order.ReadyAt ??= at; }
            }
            order.Status = req.Status;
            order.UpdatedAt = now;
            await db.SaveChangesAsync();
            var dto = Orders.ToDto(order);
            await hub.Clients.Group(KitchenHub.Group(outletId)).SendAsync("orderChanged", dto);
            return Results.Ok(dto);
        }).ForOutlet(Roles.OutletRoles);
    }
}
