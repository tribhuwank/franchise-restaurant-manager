using Franchise.Api.Hosting;
using System.Security.Claims;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Platform;

public record SettingValueDto(string Scope, string? Value, string? Default, bool Set, DateTimeOffset? UpdatedAt, string? UpdatedBy);
public record SettingDto(string Key, string Group, string Label, string Help, string Kind, bool PerCountry, decimal? Min, decimal? Max, bool Required,
    IReadOnlyList<SettingValueDto> Values);
public record OutletSetupDto(int Id, string Name, string CountryCode, string? LegalName, string? TaxRegistration, string? Phone, bool OnMap, int DeliveryAreas,
    bool OwnRiderPay, bool Agreement, bool OwnPayrollTerms, IReadOnlyList<string> Missing);
public record SettingsPage(IReadOnlyList<SettingDto> Settings, IReadOnlyList<OutletSetupDto> Outlets, int Placeholders, int MissingRequired);
public record SaveSetting(string Key, string? Scope, string? Value);
public record SaveSettings(IReadOnlyList<SaveSetting> Values);
public record ShopRules(int CateringMinGuests, int CateringLeadDays, decimal CateringDepositPercent, int ComplaintUrgentHours, int ComplaintNormalHours);

/// <summary>
/// One page for every franchise-wide number the app started with a guess for: limits, rates, targets and registration numbers.
/// A value nobody has saved is shown as a placeholder. Per-outlet setup (tax number, delivery areas, agreements) is listed with what's missing.
/// </summary>
public static class SettingsEndpoints
{
    static readonly string[] Countries_ = ["NP", "IN"];

    /// <summary>The part a group of settings is for: nobody has to fill in the numbers of something they don't have.</summary>
    static Part? PartOf(SettingDef d) => d.Key == SettingKeys.FoodLicence ? Part.Franchise : d.Group switch
    {
        "Online orders and riders" or "Catering" => Part.Online,
        "Loyalty points" or "Wallet and gift cards" or "Complaints" => Part.Regulars,
        "New franchisee terms" or "Central kitchen" => Part.Franchise,
        _ => null,
    };

    static async Task<SettingsPage> PageAsync(AppDb db, Settings settings)
    {
        var rows = await db.Settings.AsNoTracking().ToListAsync();
        var userIds = rows.Where(r => r.UpdatedByUserId != null).Select(r => r.UpdatedByUserId!.Value).Distinct().ToList();
        var users = await db.Users.Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName);
        var list = SettingKeys.All.Where(d => PartOf(d) is not { } p || Parts.Has(p)).Select(d =>
        {
            var scopes = d.OnlyIn is { } only ? [only] : d.PerCountry ? Countries_ : [""];
            return new SettingDto(d.Key, d.Group, d.Label, d.Help, d.Kind.ToString(), d.PerCountry, d.Min, d.Max, d.Required, scopes.Select(s =>
            {
                var row = rows.FirstOrDefault(r => r.Key == d.Key && r.Scope == s);
                var country = s == "" ? null : s;
                return new SettingValueDto(s, settings.Text(d.Key, country), d.Default(country), row is not null, row?.UpdatedAt,
                    row?.UpdatedByUserId is int u ? users.GetValueOrDefault(u) : null);
            }).ToList());
        }).ToList();

        var outlets = await db.Outlets.OrderBy(o => o.CountryCode).ThenBy(o => o.Name).ToListAsync();
        var zones = await db.DeliveryZones.GroupBy(z => z.OutletId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        var agreements = await db.Agreements.Select(a => a.OutletId).ToListAsync();
        var setups = outlets.Select(o =>
        {
            var missing = new List<string>();
            if (string.IsNullOrWhiteSpace(o.LegalName)) missing.Add("legal name");
            if (string.IsNullOrWhiteSpace(o.TaxRegistration)) missing.Add(o.CountryCode == "IN" ? "GSTIN" : "PAN/VAT number");
            if (string.IsNullOrWhiteSpace(o.Phone)) missing.Add("phone");
            if (string.IsNullOrWhiteSpace(o.FoodLicence)) missing.Add(o.CountryCode == "IN" ? "FSSAI licence" : "food licence");
            if (o.Latitude is null) missing.Add("map spot");
            if (Parts.Has(Part.Franchise) && !agreements.Contains(o.Id)) missing.Add("franchise agreement");
            return new OutletSetupDto(o.Id, o.Name, o.CountryCode, o.LegalName, o.TaxRegistration, o.Phone, o.Latitude is not null, zones.GetValueOrDefault(o.Id),
                o.RiderBasePay is not null || o.RiderPerKm is not null, agreements.Contains(o.Id), !string.IsNullOrEmpty(o.PayrollTerms), missing);
        }).ToList();

        var values = list.SelectMany(s => s.Values.Select(v => (s, v))).ToList();
        return new SettingsPage(list, setups, values.Count(x => !x.v.Set && !x.s.Required), values.Count(x => x.s.Required && string.IsNullOrWhiteSpace(x.v.Value)));
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var hq = app.MapGroup("/api/settings").WithTags("Settings").RequireAuthorization(Access.HeadOfficePolicy);

        hq.MapGet("/", async (AppDb db, Settings settings) => Results.Ok(await PageAsync(db, settings)));

        // Save any number of values at once. An empty value puts a number back to its starting default (or clears a text).
        hq.MapPut("/", async (SaveSettings req, AppDb db, Settings settings, ClaimsPrincipal user, HttpContext http, TimeProvider clock) =>
        {
            if (req.Values is not { Count: > 0 and <= 200 }) return Results.ValidationProblem(new Dictionary<string, string[]> { ["settings"] = ["Nothing to save."] });
            var errors = new Dictionary<string, string[]>();
            var now = clock.GetUtcNow();
            var changed = new List<string>();
            foreach (var v in req.Values)
            {
                var def = SettingKeys.Find(v.Key);
                var scope = v.Scope ?? "";
                if (def is null || (def.OnlyIn is { } only ? scope != only : def.PerCountry ? !Countries_.Contains(scope) : scope != "")) { errors[$"{v.Key}:{scope}"] = ["Unknown setting."]; continue; }
                var row = await db.Settings.FindAsync(def.Key, scope);
                if (string.IsNullOrWhiteSpace(v.Value) && def.Kind != SettingKind.Text)
                {
                    if (row is not null) { db.Settings.Remove(row); changed.Add($"{def.Key}{(scope == "" ? "" : $"[{scope}]")}=default"); }
                    continue;
                }
                var (clean, error) = Settings.Clean(def, v.Value);
                if (error is not null) { errors[$"{def.Key}:{scope}"] = [$"{def.Label}{(scope == "" ? "" : $" ({scope})")}: {error}"]; continue; }
                if (row is null) db.Settings.Add(row = new Setting { Key = def.Key, Scope = scope, Value = clean! });
                else if (row.Value == clean) continue;
                row.Value = clean!; row.UpdatedAt = now; row.UpdatedByUserId = user.UserId();
                changed.Add($"{def.Key}{(scope == "" ? "" : $"[{scope}]")}={clean}");
            }
            if (errors.Count > 0) return Results.ValidationProblem(errors);
            await db.SaveChangesAsync();
            settings.Reload();
            if (changed.Count > 0) http.AuditNote(string.Join("; ", changed)[..Math.Min(400, string.Join("; ", changed).Length)]);
            return Results.Ok(await PageAsync(db, settings));
        });

        // What the customer website needs to show the right rules.
        app.MapGet("/api/shop/rules", (Settings s) => Results.Ok(new ShopRules(s.Int(SettingKeys.CateringMinGuests), s.Int(SettingKeys.CateringLeadDays),
            s.Num(SettingKeys.CateringDeposit), s.Int(SettingKeys.ComplaintUrgentHours), s.Int(SettingKeys.ComplaintNormalHours))))
            .WithTags("Shop").AllowAnonymous();
    }
}
