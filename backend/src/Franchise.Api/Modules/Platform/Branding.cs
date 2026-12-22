using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Platform;

public record ThemeDto(string Primary, string Accent, string Mode, string? LogoUrl, string Version, DateTimeOffset? UpdatedAt, string? UpdatedBy,
    string Name, string? SiteUrl);
public record SaveTheme(string? Primary, string? Accent, string? Mode);

/// <summary>
/// Our own colour theme: head office picks a main colour, a second colour, light/dark and a logo on Admin &gt; Theme.
/// Every web app and the staff phone app read it from GET /api/theme and work out the shades themselves.
/// Kept as one JSON row in the settings table (key brand.theme), so there's no new table; the logo file sits with other uploads.
/// </summary>
public static partial class Branding
{
    public const string Key = "brand.theme";
    public const string DefaultPrimary = "#f2621c", DefaultAccent = "#22a05e";
    public static readonly string[] Modes = ["system", "light", "dark"];
    public const int LogoMaxBytes = 1024 * 1024;

    public sealed record Stored(string Primary, string Accent, string Mode, string? Logo);
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [GeneratedRegex("^#[0-9a-f]{6}$")] private static partial Regex Hex();
    [GeneratedRegex("^brand-logo-[0-9a-f]{32}\\.(png|jpg|webp)$")] private static partial Regex LogoName();

    public static Stored Read(Settings settings)
    {
        try
        {
            if (settings.Raw(Key) is { } raw && JsonSerializer.Deserialize<Stored>(raw, Json) is { } s && Hex().IsMatch(s.Primary) && Hex().IsMatch(s.Accent))
                return s with { Mode = Modes.Contains(s.Mode) ? s.Mode : "system" };
        }
        catch (JsonException) { /* fall back to the shipped theme */ }
        return new(DefaultPrimary, DefaultAccent, "system", null);
    }

    /// <summary>WCAG 2.x contrast ratio between two #rrggbb colours (1 to 21).</summary>
    public static double Contrast(string a, string b)
    {
        static double Lum(string hex)
        {
            double Ch(int i) { var v = int.Parse(hex.AsSpan(i, 2), NumberStyles.HexNumber) / 255.0; return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4); }
            return 0.2126 * Ch(1) + 0.7152 * Ch(3) + 0.0722 * Ch(5);
        }
        var (x, y) = (Lum(a), Lum(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    /// <summary>Checks a theme; returns the cleaned colours or the reason it can't be used.</summary>
    public static (Stored? Theme, string? Error) Clean(SaveTheme req, string? logo)
    {
        var p = req.Primary?.Trim().ToLowerInvariant() ?? "";
        var a = req.Accent?.Trim().ToLowerInvariant() ?? "";
        var m = req.Mode?.Trim().ToLowerInvariant() ?? "system";
        if (!Hex().IsMatch(p) || !Hex().IsMatch(a)) return (null, "Colours are 6-digit hex codes, like #f2621c.");
        if (!Modes.Contains(m)) return (null, "Pick light, dark or follow the device.");
        // Buttons carry white text on the main colour: 3:1 is the WCAG AA floor for bold text and controls.
        if (Contrast("#ffffff", p) < 3) return (null, $"White text on {p} is too faint to read ({Contrast("#ffffff", p):0.0}:1, needs 3:1). Pick a darker main colour.");
        return (new(p, a, m, logo), null);
    }

    static string Folder(IConfiguration cfg, IWebHostEnvironment env) =>
        Hosting.CurrentRestaurant.UploadFolder(cfg, env);

    static async Task<ThemeDto> DtoAsync(Stored s, AppDb db)
    {
        var row = await db.Settings.AsNoTracking().FirstOrDefaultAsync(x => x.Key == Key && x.Scope == "");
        var by = row?.UpdatedByUserId is int u ? await db.Users.Where(x => x.Id == u).Select(x => x.DisplayName).FirstOrDefaultAsync() : null;
        var version = row is null ? "default" : row.UpdatedAt.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        return new(s.Primary, s.Accent, s.Mode, s.Logo is null ? null : $"/api/theme/logo/{s.Logo}", version, row?.UpdatedAt, by,
            Brand.Name, Hosting.CurrentRestaurant.Value is { IsMain: false } r ? r.Site : null);
    }

    static async Task SaveAsync(Stored s, AppDb db, Settings settings, ClaimsPrincipal user, TimeProvider clock)
    {
        var row = await db.Settings.FindAsync(Key, "");
        if (row is null) db.Settings.Add(row = new Setting { Key = Key, Scope = "", Value = "" });
        row.Value = JsonSerializer.Serialize(s, Json);
        row.UpdatedAt = clock.GetUtcNow();
        row.UpdatedByUserId = user.UserId();
        await db.SaveChangesAsync();
        settings.Reload();
    }

    /// <summary>Works out the image type from its first bytes; only PNG, JPEG and WebP (no SVG, which can carry scripts).</summary>
    public static string? ImageKind(ReadOnlySpan<byte> b) =>
        b.Length >= 8 && b[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }) ? "png"
        : b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF ? "jpg"
        : b.Length >= 12 && b[..4].SequenceEqual("RIFF"u8) && b.Slice(8, 4).SequenceEqual("WEBP"u8) ? "webp"
        : null;

    public static void Map(IEndpointRouteBuilder app)
    {
        // Public: every app needs the theme before anyone signs in (login pages, the customer website).
        app.MapGet("/api/theme", async (Settings settings, AppDb db, HttpContext http) =>
        {
            http.Response.Headers.CacheControl = "no-cache";
            return Results.Ok(await DtoAsync(Read(settings), db));
        }).WithTags("Theme").AllowAnonymous();

        app.MapGet("/api/theme/logo/{file}", (string file, IConfiguration cfg, IWebHostEnvironment env, HttpContext http) =>
        {
            if (!LogoName().IsMatch(file)) return Results.NotFound();
            var path = Path.Combine(Folder(cfg, env), file);
            if (!File.Exists(path)) return Results.NotFound();
            http.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
            var type = Path.GetExtension(file) switch { ".png" => "image/png", ".jpg" => "image/jpeg", _ => "image/webp" };
            return Results.File(path, type);
        }).WithTags("Theme").AllowAnonymous();

        var hq = app.MapGroup("/api/theme").WithTags("Theme").RequireAuthorization(Access.HeadOfficePolicy);

        hq.MapPut("/", async (SaveTheme req, AppDb db, Settings settings, ClaimsPrincipal user, HttpContext http, TimeProvider clock) =>
        {
            var (theme, error) = Clean(req, Read(settings).Logo);
            if (error is not null) return Results.ValidationProblem(new Dictionary<string, string[]> { ["theme"] = [error] });
            await SaveAsync(theme!, db, settings, user, clock);
            http.AuditNote($"theme {theme!.Primary} / {theme.Accent}, {theme.Mode}");
            return Results.Ok(await DtoAsync(theme, db));
        });

        hq.MapPost("/logo", async ([FromForm] IFormFile file, AppDb db, Settings settings, ClaimsPrincipal user, HttpContext http,
            IConfiguration cfg, IWebHostEnvironment env, TimeProvider clock) =>
        {
            if (file.Length is 0 or > LogoMaxBytes)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["file"] = ["Keep the logo under 1 MB."] });
            using var ms = new MemoryStream();
            await file.CopyToAsync(ms);
            var kind = ImageKind(ms.GetBuffer().AsSpan(0, (int)ms.Length));
            if (kind is null) return Results.ValidationProblem(new Dictionary<string, string[]> { ["file"] = ["Use a PNG, JPEG or WebP picture."] });
            var folder = Folder(cfg, env);
            Directory.CreateDirectory(folder);
            var name = $"brand-logo-{Guid.NewGuid():N}.{kind}";
            await File.WriteAllBytesAsync(Path.Combine(folder, name), ms.ToArray());
            var old = Read(settings);
            var next = old with { Logo = name };
            await SaveAsync(next, db, settings, user, clock);
            if (old.Logo is not null) File.Delete(Path.Combine(folder, old.Logo));
            http.AuditNote($"logo {ms.Length / 1024} KB");
            return Results.Ok(await DtoAsync(next, db));
        }).DisableAntiforgery();

        hq.MapDelete("/logo", async (AppDb db, Settings settings, ClaimsPrincipal user, HttpContext http, IConfiguration cfg, IWebHostEnvironment env, TimeProvider clock) =>
        {
            var old = Read(settings);
            var next = old with { Logo = null };
            await SaveAsync(next, db, settings, user, clock);
            if (old.Logo is not null) File.Delete(Path.Combine(Folder(cfg, env), old.Logo));
            http.AuditNote("logo removed");
            return Results.Ok(await DtoAsync(next, db));
        });
    }
}
