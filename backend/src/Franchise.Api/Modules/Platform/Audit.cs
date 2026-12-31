using System.Security.Claims;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Platform;

public record AuditDto(long Id, DateTimeOffset At, int? UserId, string? User, string? Role, int? OutletId, string? Outlet, string Action, string Method,
    string Path, int Status, string? Note, string? Ip);
public record AuditPage(IReadOnlyList<AuditDto> Entries, long? Next);

/// <summary>
/// Who changed what, and when. Every request that changes something (POST, PUT, PATCH, DELETE) by a signed-in user is written
/// down after it finishes, whether it worked or was refused. Request bodies are never stored, so passwords and codes stay out.
/// The table can only be added to: the database refuses edits and deletes.
/// </summary>
public static class Audit
{
    const string NoteKey = "audit.note";

    /// <summary>Adds a detail to this request's audit entry, such as the amount of a refund.</summary>
    public static void AuditNote(this HttpContext http, string note) =>
        http.Items[NoteKey] = http.Items[NoteKey] is string before ? $"{before}; {note}" : note;

    /// <summary>Plain names for the actions people look for most. Anything else is shown by its route.</summary>
    static readonly Dictionary<string, string> Names = new()
    {
        ["POST /api/outlets/{outletId:int}/orders"] = "Order placed",
        ["POST /api/outlets/{outletId:int}/orders/{orderId:int}/cancel"] = "Order cancelled",
        ["POST /api/outlets/{outletId:int}/orders/{orderId:int}/advance"] = "Order moved on in the kitchen",
        ["POST /api/outlets/{outletId:int}/orders/{orderId:int}/payment/settle"] = "Payment settled by cash or card",
        ["POST /api/outlets/{outletId:int}/orders/{orderId:int}/payment/retry"] = "Payment tried again",
        ["POST /api/outlets/{outletId:int}/orders/{orderId:int}/refunds"] = "Refund",
        ["POST /api/outlets/{outletId:int}/orders/{orderId:int}/invoice"] = "Tax invoice issued",
        ["POST /api/outlets/{outletId:int}/orders/{orderId:int}/invoice/cancel"] = "Tax invoice cancelled",
        ["POST /api/outlets/{outletId:int}/orders/{orderId:int}/invoice/print"] = "Tax invoice reprinted",
        ["POST /api/outlets/{outletId:int}/tables/{tableId:int}/tabs"] = "Table opened",
        ["POST /api/outlets/{outletId:int}/tabs/{tabId:int}/bills"] = "Table billed",
        ["POST /api/outlets/{outletId:int}/tabs/{tabId:int}/close"] = "Table closed",
        ["PUT /api/outlets/{outletId:int}/tabs/{tabId:int}"] = "Table moved or guests changed",
        ["PUT /api/outlets/{outletId:int}/menu/{itemId:int}/availability"] = "Item switched on or off",
        ["PUT /api/menu/{id:int}/prices/{country}"] = "Menu price changed",
        ["POST /api/menu"] = "Menu item added",
        ["PUT /api/menu/{id:int}"] = "Menu item renamed or moved",
        ["POST /api/menu/{id:int}/photo"] = "Dish photo changed",
        ["DELETE /api/menu/{id:int}/photo"] = "Dish photo removed",
        ["PUT /api/menu/{id:int}/active"] = "Menu item taken off or brought back",
        ["POST /api/outlets/{outletId:int}/stock/{ingredientId:int}/count"] = "Stock count corrected",
        ["POST /api/outlets/{outletId:int}/stock-counts/{id:int}/undo"] = "Stock count taken back",
        ["POST /api/program-keys"] = "Key for another program made",
        ["DELETE /api/program-keys/{id:int}"] = "Key for another program taken back",
        ["PUT /api/outlets/{outletId:int}/billing-link"] = "Billing server connection changed",
        ["POST /api/users/{id:int}/reset-code"] = "Password reset code given",
        ["POST /api/users"] = "User added",
        ["PUT /api/users/{id:int}/role"] = "User's role changed",
        ["PUT /api/users/{id:int}/active"] = "User enabled or disabled",
        ["PUT /api/users/{id:int}/password"] = "Password set by admin",
        ["POST /api/auth/two-step/confirm"] = "Two-step sign-in switched on",
        ["POST /api/auth/two-step/off"] = "Two-step sign-in switched off",
        ["POST /api/auth/two-step/start"] = "Two-step sign-in started",
        ["POST /api/users/{id:int}/two-step-off"] = "Two-step sign-in switched off by admin",
        ["POST /api/export"] = "All data downloaded",
        ["POST /api/privacy/customers/export"] = "Customer's data downloaded",
        ["POST /api/privacy/customers/erase"] = "Customer's data removed",
        ["POST /api/outlets/{outletId:int}/pay-qr"] = "Payment QR changed",
        ["DELETE /api/outlets/{outletId:int}/pay-qr"] = "Payment QR removed",
        ["PUT /api/outlets/{outletId:int}/cbms"] = "Tax department sending changed",
        ["POST /api/outlets/{outletId:int}/khata"] = "Khata opened",
        ["PUT /api/outlets/{outletId:int}/khata/{id:int}"] = "Khata changed",
        ["POST /api/outlets/{outletId:int}/khata/{id:int}/payments"] = "Khata payment taken",
        ["POST /api/outlets/{outletId:int}/khata/{id:int}/write-off"] = "Khata written off",
        ["POST /api/outlets/{outletId:int}/khata/{id:int}/remind"] = "Khata reminder sent",
        ["PUT /api/outlets/{outletId:int}/hotel/settings"] = "Hotel settings changed",
        ["POST /api/outlets/{outletId:int}/hotel/stays"] = "Room booked",
        ["PUT /api/outlets/{outletId:int}/hotel/stays/{id:int}"] = "Room booking changed",
        ["POST /api/outlets/{outletId:int}/hotel/stays/{id:int}/check-in"] = "Guest checked in",
        ["POST /api/outlets/{outletId:int}/hotel/stays/{id:int}/check-out"] = "Guest checked out",
        ["POST /api/outlets/{outletId:int}/hotel/stays/{id:int}/cancel"] = "Room booking cancelled",
        ["POST /api/outlets/{outletId:int}/hotel/stays/{id:int}/move"] = "Guest moved to another room",
        ["POST /api/outlets/{outletId:int}/hotel/stays/{id:int}/extras"] = "Extra added to a guest's bill",
        ["POST /api/outlets/{outletId:int}/hotel/stays/{id:int}/discounts"] = "Discount on a guest's bill",
        ["POST /api/outlets/{outletId:int}/hotel/stays/{id:int}/lines/{lineId:long}/undo"] = "Line taken off a guest's bill",
        ["POST /api/outlets/{outletId:int}/hotel/stays/{id:int}/payments"] = "Hotel payment taken",
        ["POST /api/outlets/{outletId:int}/hotel/stays/{id:int}/give-back"] = "Hotel payment given back",
        ["POST /api/outlets/{outletId:int}/hotel/stays/{id:int}/refund"] = "Hotel bill refunded",
        ["POST /api/outlets/{outletId:int}/hotel/stays/{id:int}/guests"] = "Guest added to the register",
        ["PUT /api/outlets/{outletId:int}/hotel/guests/{guestId:int}"] = "Guest register changed",
        ["DELETE /api/outlets/{outletId:int}/hotel/guests/{guestId:int}"] = "Guest taken off a booking",
        ["POST /api/outlets/{outletId:int}/hotel/guests/{guestId:int}/document"] = "Guest's document number looked at",
        ["POST /api/outlets/{outletId:int}/hotel/guests/{guestId:int}/erase"] = "Guest removed from the register",
        ["PUT /api/outlets/{outletId:int}/hotel/guests/{guestId:int}/fnmis"] = "Guest marked in FNMIS",
        ["POST /api/outlets/{outletId:int}/hotel/register/export"] = "Guest register downloaded",
        ["PUT /api/outlets/{outletId:int}/hotel/online"] = "Hotel's online booking changed",
        ["POST /api/outlets/{outletId:int}/hotel/services"] = "Hotel service added",
        ["PUT /api/outlets/{outletId:int}/hotel/services/{id:int}"] = "Hotel service changed",
        ["POST /api/outlets/{outletId:int}/hotel/bookings"] = "Hotel service booked",
        ["PUT /api/outlets/{outletId:int}/hotel/bookings/{id:int}"] = "Hotel service booking changed",
        ["POST /api/outlets/{outletId:int}/hotel/bookings/{id:int}/confirm"] = "Online hotel request confirmed",
        ["POST /api/outlets/{outletId:int}/hotel/bookings/{id:int}/decline"] = "Online hotel request declined",
        ["POST /api/outlets/{outletId:int}/hotel/bookings/{id:int}/done"] = "Hotel service marked done",
        ["POST /api/outlets/{outletId:int}/hotel/bookings/{id:int}/cancel"] = "Hotel service booking cancelled",
        ["PUT /api/outlets/{outletId:int}/hotel/rooms/{roomId:int}/state"] = "Room cleaning state changed",
        ["POST /api/auth/password"] = "Own password changed",
        ["POST /api/discounts"] = "Offer added",
        ["PUT /api/channels/{id:int}"] = "Delivery app terms changed",
        ["PUT /api/discounts/{id:int}"] = "Offer changed",
        ["PUT /api/outlets/{outletId:int}/agreement"] = "Franchise terms changed",
        ["POST /api/royalties/generate"] = "Royalty statements worked out",
        ["POST /api/royalties/{id:int}/issue"] = "Royalty statement issued",
        ["POST /api/royalties/{id:int}/paid"] = "Royalty statement marked paid",
        ["POST /api/outlets/{outletId:int}/rota/publish"] = "Rota published",
        ["POST /api/outlets/{outletId:int}/waste"] = "Waste logged",
        ["POST /api/outlets/{outletId:int}/deliveries/{id:int}/assign"] = "Delivery given to a rider",
        ["POST /api/outlets/{outletId:int}/deliveries/{id:int}/pickup"] = "Delivery picked up",
        ["POST /api/outlets/{outletId:int}/deliveries/{id:int}/delivered"] = "Delivered",
        ["POST /api/outlets/{outletId:int}/deliveries/{id:int}/failed"] = "Delivery failed",
        ["POST /api/outlets/{outletId:int}/riders/{userId:int}/cash-in"] = "Rider handed in cash",
        ["POST /api/outlets/{outletId:int}/delivery-zones"] = "Delivery area added",
        ["PUT /api/outlets/{outletId:int}/delivery-zones/{id:int}"] = "Delivery area changed",
        ["POST /api/outlets/{outletId:int}/waste/{id:int}/undo"] = "Waste entry taken back",
        ["POST /api/outlets/{outletId:int}/purchase-orders"] = "Stock ordered",
        ["POST /api/outlets/{outletId:int}/purchase-orders/{id:int}/receive"] = "Stock received",
        ["POST /api/suppliers"] = "Supplier added",
        ["PUT /api/suppliers/{id:int}"] = "Supplier or prices changed",
        ["POST /api/outlets/{outletId:int}/staff/{staffId:int}/clock-in"] = "Clocked in",
        ["POST /api/outlets/{outletId:int}/staff/{staffId:int}/clock-out"] = "Clocked out",
    };

    static readonly HashSet<string> Writes = ["POST", "PUT", "PATCH", "DELETE"];

    /// <summary>Records the request once it has finished. A failure to record is logged and never breaks the request.</summary>
    static readonly HashSet<string> NotAudited = ["POST /api/outlets/{outletId:int}/rider-location"];

    public static async Task Middleware(HttpContext http, Func<Task> next)
    {
        await next();
        if (!Writes.Contains(http.Request.Method) || http.User.Identity?.IsAuthenticated != true) return;
        if (!http.Request.Path.StartsWithSegments("/api")) return;
        var route = (http.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? http.Request.Path.Value ?? "";
        if (route.Length > 1) route = route.TrimEnd('/');
        var key = $"{http.Request.Method} {route}";
        // Rider positions arrive every half minute: routine, not something anyone needs to audit.
        if (NotAudited.Contains(key)) return;
        int? outletId = http.Request.RouteValues.TryGetValue("outletId", out var v) && int.TryParse(v?.ToString(), out var o) ? o : http.User.OutletId();
        var entry = new AuditEntry
        {
            At = DateTimeOffset.UtcNow,
            UserId = int.TryParse(http.User.FindFirstValue("sub"), out var uid) ? uid : null,
            User = http.User.FindFirstValue(Claims.DisplayName),
            Role = http.User.Role(),
            OutletId = outletId,
            Action = Names.GetValueOrDefault(key) ?? System.Text.RegularExpressions.Regex.Replace(key, ":[a-z]+}", "}"),
            Method = http.Request.Method,
            Path = Trim(http.Request.Path.Value, 200)!,
            Status = http.Response.StatusCode,
            Note = Trim(http.Items[NoteKey] as string, 300),
            Ip = Trim(http.Connection.RemoteIpAddress?.ToString(), 45),
        };
        try
        {
            using var scope = http.RequestServices.GetRequiredService<IServiceScopeFactory>().CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDb>();
            db.AuditEntries.Add(entry);
            await db.SaveChangesAsync();
        }
        catch (Exception e)
        {
            http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Audit").LogError(e, "Audit entry not saved: {Action} {Path}", entry.Action, entry.Path);
        }
    }

    /// <summary>
    /// Writes down a failed sign-in, so a break-in attempt shows in the log. The typed name isn't kept when no user has it:
    /// people sometimes type their password there by mistake.
    /// </summary>
    public static async Task SignInFailedAsync(HttpContext http, AppUser? user, string why)
    {
        var db = http.RequestServices.GetRequiredService<AppDb>();
        db.AuditEntries.Add(new AuditEntry
        {
            At = DateTimeOffset.UtcNow, UserId = user?.Id, User = user?.DisplayName, Role = user?.Role, OutletId = user?.OutletId, Action = "Sign-in failed",
            Method = http.Request.Method, Path = "/api/auth/login", Status = StatusCodes.Status401Unauthorized, Note = why, Ip = Trim(http.Connection.RemoteIpAddress?.ToString(), 45),
        });
        await db.SaveChangesAsync();
    }

    static string? Trim(string? s, int max) => s is null ? null : s.Length <= max ? s : s[..max];

    static async Task<AuditPage> QueryAsync(AppDb db, int? outletId, int? userId, DateOnly? from, DateOnly? to, string? action, bool refusedOnly, long? before)
    {
        var q = db.AuditEntries.AsQueryable();
        if (outletId is int oid) q = q.Where(e => e.OutletId == oid);
        if (userId is int u) q = q.Where(e => e.UserId == u);
        if (from is { } f) q = q.Where(e => e.At >= new DateTimeOffset(f.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddHours(-6));
        if (to is { } t) q = q.Where(e => e.At < new DateTimeOffset(t.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddDays(1));
        if (!string.IsNullOrWhiteSpace(action)) q = q.Where(e => EF.Functions.ILike(e.Action, $"%{action}%"));
        if (refusedOnly) q = q.Where(e => e.Status >= 400);
        if (before is long b) q = q.Where(e => e.Id < b);
        var rows = await q.OrderByDescending(e => e.Id).Take(101).ToListAsync();
        var names = await db.Outlets.ToDictionaryAsync(o => o.Id, o => o.Name);
        var page = rows.Take(100).Select(e => new AuditDto(e.Id, e.At, e.UserId, e.User, e.Role, e.OutletId,
            e.OutletId is int x ? names.GetValueOrDefault(x) : null, e.Action, e.Method, e.Path, e.Status, e.Note, e.Ip)).ToList();
        return new AuditPage(page, rows.Count > 100 ? page[^1].Id : null);
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/audit", (int? outletId, int? userId, DateOnly? from, DateOnly? to, string? action, bool? refused, long? before, AppDb db) =>
            QueryAsync(db, outletId, userId, from, to, action, refused == true, before))
            .WithTags("Audit").RequireAuthorization(Access.HeadOfficePolicy);

        // A manager sees what happened at their own outlet.
        app.MapGet("/api/outlets/{outletId:int}/audit", (int outletId, int? userId, DateOnly? from, DateOnly? to, string? action, bool? refused, long? before, AppDb db) =>
            QueryAsync(db, outletId, userId, from, to, action, refused == true, before))
            .WithTags("Audit").ForOutlet(Roles.Manager);
    }
}
