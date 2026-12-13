using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.MenuSupply;

public record ArDto(int MenuItemId, string Name, bool Enabled, string? ModelUrl, double? SizeCm, string? Aroma, string? Taste, int? Spice, string? Portion);
public record SaveAr(bool Enabled, string? Aroma, string? Taste, int? Spice, string? Portion);
public record ArUpload(ArDto Ar, int Meshes, long Bytes, IReadOnlyList<string> Warnings);
/// <summary>What the customer's menu shows for a dish in AR.</summary>
public record ShopAr(string ModelUrl, double? SizeCm, string? Aroma, string? Taste, int? Spice, string? Portion);

/// <summary>
/// The AR menu: head office turns a menu item into one customers can place life-size on their table with the phone camera,
/// by uploading a 3D model (.glb) and describing the aroma and taste.
/// </summary>
public static class ArMenu
{
    public static string Folder(IConfiguration cfg, IWebHostEnvironment env) =>
        Path.GetFullPath(cfg["Storage:LocalPath"] ?? Path.Combine(env.ContentRootPath, "data", "uploads"), env.ContentRootPath);

    public static string Url(string file) => $"/api/shop/ar/{file}";

    static ArDto ToDto(MenuItem m) => new(m.Id, m.Name, m.ArEnabled, m.ArModel is null ? null : Url(m.ArModel), m.ArSizeCm, m.Aroma, m.Taste, m.Spice, m.Portion);

    public static ShopAr? ForShop(MenuItem m) =>
        m.ArEnabled && m.ArModel is not null ? new ShopAr(Url(m.ArModel), m.ArSizeCm, m.Aroma, m.Taste, m.Spice, m.Portion) : null;

    static IResult Invalid(string message) => Results.ValidationProblem(new Dictionary<string, string[]> { ["ar"] = [message] });
    static string? Clean(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim()[..Math.Min(s.Trim().Length, max)];

    public static void Map(IEndpointRouteBuilder app)
    {
        var hq = app.MapGroup("/api/menu").WithTags("AR menu").RequireAuthorization(Access.HeadOfficePolicy);

        hq.MapGet("/ar", async (AppDb db) => (await db.MenuItems.OrderBy(m => m.Category).ThenBy(m => m.Name).ToListAsync()).Select(ToDto));

        hq.MapPut("/{id:int}/ar", async (int id, SaveAr req, AppDb db) =>
        {
            var m = await db.MenuItems.FindAsync(id);
            if (m is null) return Results.NotFound();
            if (req.Spice is < 0 or > 3) return Invalid("Heat goes from 0 (mild) to 3 (very hot).");
            if (req.Enabled && m.ArModel is null) return Invalid("Upload the 3D model before showing it in AR.");
            (m.ArEnabled, m.Aroma, m.Taste, m.Spice, m.Portion) = (req.Enabled, Clean(req.Aroma, 200), Clean(req.Taste, 200), req.Spice, Clean(req.Portion, 80));
            await db.SaveChangesAsync();
            return Results.Ok(ToDto(m));
        });

        // A new model replaces the old one. The file name changes each time, so phones never show a stale cached model.
        hq.MapPost("/{id:int}/ar/model", async (int id, [FromForm] IFormFile file, AppDb db, IConfiguration cfg, IWebHostEnvironment env, HttpContext http) =>
        {
            var m = await db.MenuItems.FindAsync(id);
            if (m is null) return Results.NotFound();
            if (file.Length > Glb.MaxBytes) return Invalid($"Keep the model under {Glb.MaxBytes / 1024 / 1024} MB so it opens quickly on phones.");
            using var ms = new MemoryStream();
            await file.CopyToAsync(ms);
            var (info, error) = Glb.Read(ms.GetBuffer().AsSpan(0, (int)ms.Length));
            if (error is not null) return Invalid(error);
            var folder = Folder(cfg, env);
            Directory.CreateDirectory(folder);
            var name = $"dish-{m.Id}-{Guid.NewGuid():N}.glb";
            await File.WriteAllBytesAsync(Path.Combine(folder, name), ms.ToArray());
            var old = m.ArModel;
            (m.ArModel, m.ArSizeCm) = (name, info!.SizeCm);
            await db.SaveChangesAsync();
            if (old is not null) File.Delete(Path.Combine(folder, old));
            http.AuditNote($"{m.Name}: {ms.Length / 1024} KB, {info.SizeCm} cm");
            return Results.Ok(new ArUpload(ToDto(m), info.Meshes, ms.Length, info.Warnings));
        }).DisableAntiforgery();

        hq.MapDelete("/{id:int}/ar/model", async (int id, AppDb db, IConfiguration cfg, IWebHostEnvironment env) =>
        {
            var m = await db.MenuItems.FindAsync(id);
            if (m is null) return Results.NotFound();
            if (m.ArModel is not null) File.Delete(Path.Combine(Folder(cfg, env), m.ArModel));
            (m.ArModel, m.ArSizeCm, m.ArEnabled) = (null, null, false);
            await db.SaveChangesAsync();
            return Results.Ok(ToDto(m));
        });

        // Public: the model file itself, for the customer's phone. Names are random, so they can't be guessed.
        app.MapGet("/api/shop/ar/{file}", (string file, IConfiguration cfg, IWebHostEnvironment env, HttpContext http) =>
        {
            if (!System.Text.RegularExpressions.Regex.IsMatch(file, "^dish-[0-9]+-[0-9a-f]{32}\\.glb$")) return Results.NotFound();
            var path = Path.Combine(Folder(cfg, env), file);
            if (!File.Exists(path)) return Results.NotFound();
            http.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
            return Results.File(path, "model/gltf-binary");
        }).WithTags("AR menu");
    }
}
