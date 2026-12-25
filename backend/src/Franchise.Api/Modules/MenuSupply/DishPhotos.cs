using System.Text.RegularExpressions;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.AspNetCore.Mvc;

namespace Franchise.Api.Modules.MenuSupply;

/// <summary>The dish's photo after a change. Sample is true for a stock photo, false for one the restaurant took.</summary>
public record DishPhotoDto(string? PhotoUrl, bool PhotoIsSample);

/// <summary>
/// Photos on the dish cards staff order from. Head office uploads its own; common dishes start with a stock photo, matched by name
/// (sources and licences are in docs/DISH-PHOTOS.md). Stock photos are for staff screens only: customers must not take one for the real dish.
/// </summary>
public static partial class DishPhotos
{
    public const long MaxBytes = 6 * 1024 * 1024;
    /// <summary>Saved as the photo when head office removes it, so the stock photo doesn't come back by itself.</summary>
    const string None = "";

    [GeneratedRegex("^photo-[0-9]+-[0-9a-f]{32}\\.(jpg|png|webp)$")]
    private static partial Regex UploadName();

    /// <summary>Stock photo files by dish name.</summary>
    static readonly Dictionary<string, string> Samples = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Classic veg burger"] = "classic-veg-burger",
        ["Crispy chicken burger"] = "crispy-chicken-burger",
        ["Paneer tikka burger"] = "paneer-tikka-burger",
        ["Margherita pizza"] = "margherita-pizza",
        ["Chicken tikka pizza"] = "chicken-tikka-pizza",
        ["Chicken biryani bowl"] = "chicken-biryani-bowl",
        ["Paneer rice bowl"] = "paneer-rice-bowl",
        ["Peri peri fries"] = "peri-peri-fries",
        ["Cold coffee"] = "cold-coffee",
        ["Chicken momo"] = "chicken-momo",
        ["Veg momo"] = "veg-momo",
        ["Dal bhat set"] = "dal-bhat-set",
        ["Thakali chicken set"] = "thakali-chicken-set",
        ["Milk tea"] = "milk-tea",
    };

    static string SampleFolder => Path.Combine(AppContext.BaseDirectory, "Assets", "dishes");
    static string Url(string file) => $"/api/shop/dish-photos/{file}";

    public static DishPhotoDto For(string name, string? photo) =>
        photo is null ? Samples.TryGetValue(name.Trim(), out var sample) ? new(Url($"{sample}.jpg"), true) : new(null, false)
        : photo == None ? new(null, false)
        : new(Url(photo), false);

    static IResult Invalid(string message) => Results.ValidationProblem(new Dictionary<string, string[]> { ["photo"] = [message] });

    public static void Map(IEndpointRouteBuilder app)
    {
        var hq = app.MapGroup("/api/menu/{id:int}/photo").WithTags("Menu").RequireAuthorization(Access.HeadOfficePolicy);

        // A new photo gets a new file name, so screens never show an old cached one.
        hq.MapPost("/", async (int id, [FromForm] IFormFile file, AppDb db, IConfiguration cfg, IWebHostEnvironment env, HttpContext http) =>
        {
            var m = await db.MenuItems.FindAsync(id);
            if (m is null) return Results.NotFound();
            if (file.Length is 0 or > MaxBytes) return Invalid($"Send a photo up to {MaxBytes / 1024 / 1024} MB.");
            using var ms = new MemoryStream();
            await file.CopyToAsync(ms);
            var kind = Branding.ImageKind(ms.GetBuffer().AsSpan(0, (int)ms.Length));
            if (kind is null) return Invalid("Send a JPEG, PNG or WebP photo.");
            var folder = Hosting.CurrentRestaurant.UploadFolder(cfg, env);
            Directory.CreateDirectory(folder);
            var name = $"photo-{m.Id}-{Guid.NewGuid():N}.{kind}";
            await File.WriteAllBytesAsync(Path.Combine(folder, name), ms.ToArray());
            await SetAsync(m, name, db, folder);
            http.AuditNote(m.Name);
            return Results.Ok(For(m.Name, m.Photo));
        }).DisableAntiforgery();

        hq.MapDelete("/", async (int id, AppDb db, IConfiguration cfg, IWebHostEnvironment env, HttpContext http) =>
        {
            var m = await db.MenuItems.FindAsync(id);
            if (m is null) return Results.NotFound();
            await SetAsync(m, None, db, Hosting.CurrentRestaurant.UploadFolder(cfg, env));
            http.AuditNote(m.Name);
            return Results.Ok(For(m.Name, m.Photo));
        });

        // Public, as an <img> can't send a sign-in. Uploaded names are random, so they can't be guessed.
        app.MapGet("/api/shop/dish-photos/{file}", (string file, IConfiguration cfg, IWebHostEnvironment env, HttpContext http) =>
        {
            var path = UploadName().IsMatch(file) ? Path.Combine(Hosting.CurrentRestaurant.UploadFolder(cfg, env), file)
                : Samples.Values.Any(s => $"{s}.jpg" == file) ? Path.Combine(SampleFolder, file) : null;
            if (path is null || !File.Exists(path)) return Results.NotFound();
            http.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
            return Results.File(path, Path.GetExtension(file) switch { ".png" => "image/png", ".webp" => "image/webp", _ => "image/jpeg" });
        }).WithTags("Menu");
    }

    static async Task SetAsync(MenuItem m, string photo, AppDb db, string folder)
    {
        var old = m.Photo;
        m.Photo = photo;
        await db.SaveChangesAsync();
        if (!string.IsNullOrEmpty(old)) File.Delete(Path.Combine(folder, old));
    }
}
