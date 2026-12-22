using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Franchise.Api.Modules.Reporting;

/// <summary>
/// The owner's copy of everything the restaurant has put into the app: one ZIP with a file per table, so nobody is locked in.
/// Passwords, sign-in keys, codes and other secrets are left out.
/// </summary>
public static partial class DataExport
{
    /// <summary>Tables that hold only sign-ins and devices: no use to anyone outside this server.</summary>
    static readonly HashSet<string> Skipped = [nameof(CustomerSession), nameof(PushDevice), nameof(WebPushSubscription)];

    [GeneratedRegex("(Hash|Hashes|Password|Token|Secret|Key|Stamp|Auth|P256dh)$")] private static partial Regex Secret();
    // Named like secrets, but ordinary data.
    static readonly HashSet<string> NotSecret = ["Setting.Key", "Journal.SourceKey"];

    public static bool IsSecret(string entity, string property) =>
        !NotSecret.Contains($"{entity}.{property}") && Secret().IsMatch(property)
        // A gift card's code is money, and texts sent to customers can hold one.
        || entity == nameof(GiftCard) && property == nameof(GiftCard.Code) || entity == nameof(AlertLog) && property == nameof(AlertLog.Text);

    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public static async Task WriteAsync(AppDb db, Stream output, CancellationToken ct)
    {
        await using var zip = await ZipArchive.CreateAsync(output, ZipArchiveMode.Create, leaveOpen: true, entryNameEncoding: null, ct);
        var write = typeof(DataExport).GetMethod(nameof(TableAsync), System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
        var types = db.Model.GetEntityTypes().Where(t => !t.IsOwned() && !Skipped.Contains(t.ClrType.Name)).OrderBy(t => t.GetSchema()).ThenBy(t => t.GetTableName()).ToList();
        await using (var readme = await zip.CreateEntry("README.txt").OpenAsync(ct))
        await using (var w = new StreamWriter(readme))
            await w.WriteAsync("Your restaurant's data, one JSON file per table, grouped by area.\nAmounts are in the outlet's currency and times are UTC.\n" +
                "Passwords, sign-in keys and gift card codes are left out. Uploaded pictures are not included: they are in the server's uploads backup.\n" +
                "This holds customers' names, phone numbers and addresses, and hotel guests' identity document numbers. Keep it somewhere safe.\n");
        foreach (var t in types)
        {
            await using var file = await zip.CreateEntry($"{t.GetSchema()}/{t.GetTableName()}.json").OpenAsync(ct);
            await (Task)write.MakeGenericMethod(t.ClrType).Invoke(null, [db, t, file, ct])!;
        }
    }

    static async Task TableAsync<T>(AppDb db, IEntityType type, Stream file, CancellationToken ct) where T : class
    {
        var props = type.GetProperties().Where(p => p.PropertyInfo is not null && !p.IsConcurrencyToken && !IsSecret(type.ClrType.Name, p.Name)).ToList();
        await using var w = new Utf8JsonWriter(file, new JsonWriterOptions { Indented = false });
        w.WriteStartArray();
        var n = 0;
        // Row by row, so a big table never sits in memory.
        await foreach (var row in db.Set<T>().IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking().AsAsyncEnumerable().WithCancellation(ct))
        {
            w.WriteStartObject();
            foreach (var p in props)
            {
                w.WritePropertyName(JsonNamingPolicy.CamelCase.ConvertName(p.Name));
                JsonSerializer.Serialize(w, p.PropertyInfo!.GetValue(row), p.ClrType, Json);
            }
            w.WriteEndObject();
            if (++n % 500 == 0) await w.FlushAsync(ct);
        }
        w.WriteEndArray();
        await w.FlushAsync(ct);
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        // POST so it lands in the audit log: taking a copy of every customer's details is worth writing down.
        app.MapPost("/api/export", async (AppDb db, TimeProvider clock, CancellationToken ct) =>
        {
            // Built on disk first (it can be large), so a failure is an error and never half a file. The file goes when it has been sent.
            var file = new FileStream(Path.Combine(Path.GetTempPath(), $"export-{Guid.NewGuid():N}.zip"), new FileStreamOptions
            {
                Mode = FileMode.CreateNew, Access = FileAccess.ReadWrite, Options = FileOptions.DeleteOnClose | FileOptions.Asynchronous,
                UnixCreateMode = OperatingSystem.IsWindows() ? null : UnixFileMode.UserRead | UnixFileMode.UserWrite,
            });
            try
            {
                await WriteAsync(db, file, ct);
                file.Position = 0;
                return Results.File(file, "application/zip", $"restaurant-data-{clock.GetUtcNow():yyyy-MM-dd}.zip");
            }
            catch
            {
                await file.DisposeAsync();
                throw;
            }
        }).WithTags("Data").RequireAuthorization(p => p.RequireRole(Roles.Owner));
    }
}
