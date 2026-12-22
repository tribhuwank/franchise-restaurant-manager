using System.Text.RegularExpressions;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Selling;

public record PayQrDto(string? Url, string? Name);

/// <summary>
/// Payment on the outlet's own bank or wallet QR, the printed one most counters already have. No merchant keys needed: the till shows the
/// QR, the customer pays, and the cashier checks the outlet's own phone or bank app and types in the transaction number.
/// The app can't see the money arrive, so it relies on the cashier's check; the same transaction number is never accepted twice.
/// </summary>
public static partial class OwnQr
{
    public const string Method = "QR";
    public const int MaxBytes = 2 * 1024 * 1024;

    [GeneratedRegex("^pay-qr-[0-9a-f]{32}\\.(png|jpg|webp)$")] private static partial Regex FileName();

    public static PayQrDto ToDto(Outlet o) => new(o.PayQrFile is null ? null : $"/api/pay-qr/{o.PayQrFile}", o.PayQrName);

    public static string? CleanReference(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim().ToUpperInvariant();

    /// <summary>Checks a payment the cashier says came in on the QR.</summary>
    public static async Task<string?> ProblemAsync(AppDb db, Outlet o, string? reference)
    {
        if (o.PayQrFile is null) return "This outlet hasn't added its payment QR yet. A manager adds it under Bills & cash.";
        if (CleanReference(reference) is not { } r) return "Type the transaction number from your bank or wallet app.";
        if (r.Length is < 4 or > 40) return "A transaction number has 4 to 40 characters.";
        var used = await db.Payments.Where(p => p.OutletId == o.Id && p.Method == Method && p.TransactionId == r && p.Status == PaymentStatus.Paid)
            .Select(p => (int?)p.Order!.Number).FirstOrDefaultAsync();
        if (used is null && await Stays.ReferenceUsedAsync(db, o.Id, r)) return $"Transaction {r} already paid for a hotel stay. Ask the customer to show the new payment.";
        return used is int n ? $"Transaction {r} already paid for bill #{n}. Ask the customer to show the new payment." : null;
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/pay-qr/{file}", (string file, IConfiguration cfg, IWebHostEnvironment env, HttpContext http) =>
        {
            if (!FileName().IsMatch(file)) return Results.NotFound();
            var path = Path.Combine(Hosting.CurrentRestaurant.UploadFolder(cfg, env), file);
            if (!File.Exists(path)) return Results.NotFound();
            http.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
            return Results.File(path, Path.GetExtension(file) switch { ".png" => "image/png", ".jpg" => "image/jpeg", _ => "image/webp" });
        }).WithTags("Payments").AllowAnonymous();

        app.MapGet("/api/outlets/{outletId:int}/pay-qr", async (int outletId, AppDb db) =>
            await db.Outlets.FindAsync(outletId) is { } o ? Results.Ok(ToDto(o)) : Results.NotFound())
            .WithTags("Payments").ForOutlet(Roles.Manager, Roles.Cashier);

        // Only a manager can change it: whoever controls this picture controls where customers' money goes. Every change is in the audit log.
        var g = app.MapGroup("/api/outlets/{outletId:int}/pay-qr").WithTags("Payments").ForOutlet(Roles.Manager);
        g.MapPost("/", async (int outletId, [FromForm] IFormFile file, [FromForm] string? name, AppDb db, HttpContext http, IConfiguration cfg, IWebHostEnvironment env) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            IResult Bad(string m) => Results.ValidationProblem(new Dictionary<string, string[]> { ["file"] = [m] });
            if (file.Length is 0 or > MaxBytes) return Bad("Keep the picture under 2 MB.");
            using var ms = new MemoryStream();
            await file.CopyToAsync(ms);
            if (Platform.Branding.ImageKind(ms.GetBuffer().AsSpan(0, (int)ms.Length)) is not { } kind) return Bad("Use a PNG, JPEG or WebP picture.");
            var folder = Hosting.CurrentRestaurant.UploadFolder(cfg, env);
            Directory.CreateDirectory(folder);
            var old = o.PayQrFile;
            o.PayQrFile = $"pay-qr-{Guid.NewGuid():N}.{kind}";
            o.PayQrName = string.IsNullOrWhiteSpace(name) ? null : name.Trim()[..Math.Min(name.Trim().Length, 60)];
            await File.WriteAllBytesAsync(Path.Combine(folder, o.PayQrFile), ms.ToArray());
            await db.SaveChangesAsync();
            if (old is not null) File.Delete(Path.Combine(folder, old));
            http.AuditNote($"payment QR {(old is null ? "added" : "replaced")}{(o.PayQrName is null ? "" : $", name {o.PayQrName}")}");
            return Results.Ok(ToDto(o));
        }).DisableAntiforgery();

        g.MapDelete("/", async (int outletId, AppDb db, HttpContext http, IConfiguration cfg, IWebHostEnvironment env) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var old = o.PayQrFile;
            (o.PayQrFile, o.PayQrName) = (null, null);
            await db.SaveChangesAsync();
            if (old is not null) File.Delete(Path.Combine(Hosting.CurrentRestaurant.UploadFolder(cfg, env), old));
            http.AuditNote("payment QR removed");
            return Results.Ok(ToDto(o));
        });
    }
}
