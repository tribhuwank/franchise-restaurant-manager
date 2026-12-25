using System.Collections.Concurrent;
using System.Globalization;
using Franchise.Api.Data;
using Franchise.Api.Modules;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Domain;

public enum SettingKind { Number, Money, Percent, Hours, Days, Text, MoneyList }

/// <summary>
/// One setting head office can change on the Settings page. Defaults are the starting guesses the app shipped with;
/// until someone saves a value, the page marks the setting as a placeholder. A per-country setting has a default for each country.
/// </summary>
public sealed record SettingDef(string Key, string Group, string Label, string Help, SettingKind Kind, bool PerCountry,
    string? Np, string? In, string? Global = null, decimal? Min = null, decimal? Max = null, string? ConfigKey = null, bool Required = false,
    /// <summary>A per-country setting that only one country has.</summary>
    string? OnlyIn = null)
{
    public string? Default(string? country) => PerCountry ? country switch { "NP" => Np, "IN" => In, _ => null } : Global;
}

public static class SettingKeys
{
    public const string WalletMax = "wallet.maxBalance", WalletCashback = "wallet.cashbackPercent";
    public const string GiftMax = "giftCard.maxValue", GiftExpiry = "giftCard.expiryMonths";
    public const string ComplaintUrgentHours = "complaints.urgentHours", ComplaintNormalHours = "complaints.normalHours", ComplaintGoodwillMax = "complaints.managerGoodwillMax";
    public const string CateringMinGuests = "catering.minGuests", CateringLeadDays = "catering.minLeadDays", CateringDeposit = "catering.depositPercent";
    public const string RiderBase = "rider.basePay", RiderPerKm = "rider.perKm", DeliverWithin = "rider.deliverWithin", NeedsPin = "orders.needsPin", TipChoices = "tips.choices", TipMax = "tips.max";
    public const string RoyaltyRate = "franchise.royaltyPercent", MarketingRate = "franchise.marketingPercent", MonthlyFee = "franchise.monthlyFee", FeeTax = "franchise.feeTaxPercent";
    public const string WaitBase = "waitlist.baseMinutes", WaitPerParty = "waitlist.perPartyMinutes";
    public const string KitchenMarkup = "kitchen.markupPercent";
    public const string LoyaltyEarnPer = "loyalty.earnPer", LoyaltyPointValue = "loyalty.pointValue", LoyaltyMinRedeem = "loyalty.minRedeem";
    public const string AssistantLimit = "assistant.dailyLimit";
    public const string FoodLicence = "business.packagedFoodLicence", CompanyName = "business.companyName", CompanyTaxId = "business.companyTaxId";
    public const string CompanyAddress = "business.address", CompanyRegistration = "business.registration", EcommerceListing = "business.ecommerceListing",
        SupportPhone = "business.supportPhone", SupportEmail = "business.supportEmail",
        GrievanceName = "business.grievanceName", GrievancePhone = "business.grievancePhone", GrievanceEmail = "business.grievanceEmail";
    public const string KeepSpotsDays = "privacy.keepSpotsDays", KeepMessagesDays = "privacy.keepMessagesDays", KeepContactYears = "privacy.keepContactYears";

    const string WhoRunsIt = "Shown to customers";

    public static readonly IReadOnlyList<SettingDef> All =
    [
        new(CompanyName, "Business and tax", "Company's legal name", "Head office's registered name in each country. Outlets have their own name and tax number on the Outlets page.",
            SettingKind.Text, true, null, null, Required: true),
        new(CompanyTaxId, "Business and tax", "Head office PAN / GSTIN", "Nepal: 9-digit PAN/VAT number. India: 15-character GSTIN.", SettingKind.Text, true, null, null, Required: true),
        new(FoodLicence, "Business and tax", "Packaged food licence", "Printed on Ready to Cook pack labels. India: FSSAI licence number of the kitchen that packs them. Nepal: DFTQC registration.",
            SettingKind.Text, true, null, null, Required: true),

        // Nepal's E-Commerce Act 2081 (section 4) and India's E-Commerce Rules 2020 (rule 4) say what a website that sells has to show about its owner.
        new(CompanyAddress, WhoRunsIt, "Registered office", "The company's address in each country.", SettingKind.Text, true, null, null, Required: true),
        new(CompanyRegistration, WhoRunsIt, "Registering office and number", "Nepal: for example Office of the Company Registrar, and the number on the certificate. India: the CIN.", SettingKind.Text, true, null, null, Required: true),
        new(EcommerceListing, WhoRunsIt, "E-commerce listing number", "From the Department of Commerce, Supplies and Consumer Protection's portal. Selling online in Nepal needs it.", SettingKind.Text, true, null, null, Required: true, OnlyIn: "NP"),
        new(SupportPhone, WhoRunsIt, "Customer care phone", "For questions the outlet can't answer.", SettingKind.Text, true, null, null, Required: true),
        new(SupportEmail, WhoRunsIt, "Customer care email", "", SettingKind.Text, true, null, null, Required: true),
        new(GrievanceName, WhoRunsIt, "Who handles complaints", "Name and job title. India's rules call this person the grievance officer. The same person answers questions about personal data.", SettingKind.Text, true, null, null, Required: true),
        new(GrievancePhone, WhoRunsIt, "Their phone", "", SettingKind.Text, true, null, null, Required: true),
        new(GrievanceEmail, WhoRunsIt, "Their email", "", SettingKind.Text, true, null, null, Required: true),

        new(KeepSpotsDays, "Personal data", "Keep map spots and directions", "Days after a delivery. Then the customer's map spot and directions are removed; the written address stays with the bill.",
            SettingKind.Days, false, null, null, "90", 30, 3650),
        new(KeepMessagesDays, "Personal data", "Keep messages, bookings and waiting lists", "Days before the names, numbers and texts in them are removed.", SettingKind.Days, false, null, null, "365", 90, 3650),
        new(KeepContactYears, "Personal data", "Keep names on old orders", "Years before a customer's name, number and address are removed from an order or complaint. Nepal's e-commerce directive asks for at least 5 years. Tax invoices are never changed.",
            SettingKind.Number, false, null, null, "6", 5, 20),

        new(TipChoices, "Online orders and riders", "Tip choices", "Amounts offered at checkout, separated by commas.", SettingKind.MoneyList, true, "20,50,100", "10,20,50"),
        new(TipMax, "Online orders and riders", "Largest tip", "Most a customer can add as a tip.", SettingKind.Money, true, "1000", "500", Min: 0, Max: 100000),
        new(RiderBase, "Online orders and riders", "Rider pay per delivery", "Starting rate for outlets that haven't set their own.", SettingKind.Money, true, "50", "30", Min: 0, Max: 10000),
        new(RiderPerKm, "Online orders and riders", "Rider pay per km", "Added per kilometre, for outlets that haven't set their own.", SettingKind.Money, true, "15", "8", Min: 0, Max: 1000),
        new(NeedsPin, "Online orders and riders", "Customers must mark the map for delivery", "1: a website delivery order needs a place on the map, so the rider can be checked at the address. 0: the written address is enough.",
            SettingKind.Number, false, null, null, "1", 0, 1),
        new(DeliverWithin, "Online orders and riders", "Mark delivered within (metres)", "How close a rider must be to the customer's place on the map. Further away, or without a map pin, they give a reason that the manager sees. 0 switches the check off.",
            SettingKind.Number, false, null, null, "100", 0, 5000),

        new(LoyaltyEarnPer, "Loyalty points", "Spend for 1 point", "Members earn 1 point for every this much paid on a bill.", SettingKind.Money, true, "100", "100", Min: 1, Max: 100000),
        new(LoyaltyPointValue, "Loyalty points", "Each point is worth", "Taken off a later bill for every point used. Changing it changes the worth of points members already hold.",
            SettingKind.Money, true, "1", "1", Min: 0.01m, Max: 1000),
        new(LoyaltyMinRedeem, "Loyalty points", "Fewest points used at a time", "Members need at least this many points to use them on a bill.", SettingKind.Number, true, "100", "100", Min: 1, Max: 100000),

        new(WalletMax, "Wallet and gift cards", "Largest wallet balance", "Most a member's wallet can hold. Kept low like a small prepaid instrument: confirm the RBI/NRB position first.",
            SettingKind.Money, true, "25000", "10000", Min: 100, Max: 1000000),
        new(WalletCashback, "Wallet and gift cards", "Cashback on wallet bills", "Paid back into the wallet. 0 switches it off.", SettingKind.Percent, false, null, null, "0", 0, 20, "Wallet:CashbackPercent"),
        new(GiftMax, "Wallet and gift cards", "Largest gift card", "Most one card can hold.", SettingKind.Money, true, "25000", "10000", Min: 100, Max: 1000000),
        new(GiftExpiry, "Wallet and gift cards", "Gift cards expire after", "Months from the day it's bought. 0 means they never expire.", SettingKind.Number, false, null, null, "0", 0, 120, "GiftCards:ExpiryMonths"),

        new(ComplaintUrgentHours, "Complaints", "Target for food safety and hygiene", "Hours to put it right.", SettingKind.Hours, false, null, null, "4", 1, 168, "Complaints:UrgentHours"),
        new(ComplaintNormalHours, "Complaints", "Target for everything else", "Hours to put it right.", SettingKind.Hours, false, null, null, "24", 1, 720, "Complaints:NormalHours"),
        new(ComplaintGoodwillMax, "Complaints", "Most a manager can give back", "Wallet credit or gift card per complaint without head office.", SettingKind.Money, true, "2000", "1000", Min: 0, Max: 1000000),

        new(CateringMinGuests, "Catering", "Fewest guests online", "Smallest catering order customers can ask for on the website.", SettingKind.Number, false, null, null, "10", 1, 1000),
        new(CateringLeadDays, "Catering", "Days' notice online", "How far ahead customers must ask.", SettingKind.Days, false, null, null, "2", 0, 60),
        new(CateringDeposit, "Catering", "Deposit to confirm", "Share of the total paid up front.", SettingKind.Percent, false, null, null, "50", 0, 100),

        new(RoyaltyRate, "New franchisee terms", "Royalty", "Share of sales, for new franchise leads and agreements.", SettingKind.Percent, true, "6", "6", Min: 0, Max: 50),
        new(MarketingRate, "New franchisee terms", "Marketing fund", "Share of sales.", SettingKind.Percent, true, "2", "2", Min: 0, Max: 50),
        new(MonthlyFee, "New franchisee terms", "Monthly fee", "Fixed fee each month.", SettingKind.Money, true, "15000", "10000", Min: 0, Max: 10000000),
        new(FeeTax, "New franchisee terms", "Tax on franchise fees", "Nepal VAT or India GST charged on royalty and fees.", SettingKind.Percent, true, "13", "18", Min: 0, Max: 50),

        new(WaitBase, "Bookings and waiting list", "First wait guess", "Minutes quoted when nobody is ahead.", SettingKind.Number, false, null, null, "15", 0, 240),
        new(WaitPerParty, "Bookings and waiting list", "Extra per party ahead", "Minutes added for each party waiting ahead.", SettingKind.Number, false, null, null, "10", 0, 120),

        new(KitchenMarkup, "Central kitchen", "Markup on kitchen deliveries", "Added to cost when outlets are charged for central kitchen goods.", SettingKind.Percent, false, null, null, "0", 0, 100, "Kitchen:MarkupPercent"),

        new(AssistantLimit, "Assistant", "AI answers a day", "Most questions and drafts a day, for everyone together. 0 switches the assistant off.", SettingKind.Number, false, null, null, "200", 0, 100000),
    ];

    public static SettingDef? Find(string key) => All.FirstOrDefault(d => d.Key == key);
}

/// <summary>
/// Reads settings: the saved value if head office set one, otherwise the old configuration key (if any), otherwise the shipped default.
/// Values are cached and reloaded after each save. One instance per running app. When modules run as separate services the save may
/// happen in another one, so the cache is also read again after <see cref="SplitMaxAge"/>.
/// </summary>
public sealed class Settings(IServiceScopeFactory scopes, IConfiguration cfg, ModuleHosting hosting, Hosting.Restaurants restaurants)
{
    static readonly TimeSpan SplitMaxAge = TimeSpan.FromSeconds(10);
    sealed record Cache(IReadOnlyDictionary<(string Key, string Scope), string> Values, long ReadAt);
    readonly ConcurrentDictionary<string, Cache> saved = new(); // by restaurant

    IReadOnlyDictionary<(string, string), string> Saved()
    {
        var restaurant = restaurants.Current.Slug;
        if (saved.TryGetValue(restaurant, out var s) && (!hosting.Split || Environment.TickCount64 - s.ReadAt < SplitMaxAge.TotalMilliseconds)) return s.Values;
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var values = db.Settings.AsNoTracking().ToList().ToDictionary(x => (x.Key, x.Scope), x => x.Value);
        saved[restaurant] = new Cache(values, Environment.TickCount64);
        return values;
    }

    public void Reload() => saved.TryRemove(restaurants.Current.Slug, out _);

    /// <summary>A saved row that isn't on the Settings page (for example the brand theme), or null.</summary>
    public string? Raw(string key) => Saved().TryGetValue((key, ""), out var v) ? v : null;

    public bool IsSet(string key, string? country)
    {
        var def = SettingKeys.Find(key) ?? throw new ArgumentException($"Unknown setting {key}");
        return Saved().ContainsKey((key, def.PerCountry ? country ?? "" : ""));
    }

    public string? Text(string key, string? country = null)
    {
        var def = SettingKeys.Find(key) ?? throw new ArgumentException($"Unknown setting {key}");
        var scope = def.PerCountry ? country ?? "" : "";
        if (Saved().TryGetValue((key, scope), out var v)) return v;
        if (def.ConfigKey is { } ck && cfg[ck] is { Length: > 0 } c) return c;
        return def.Default(country);
    }

    public decimal Num(string key, string? country = null) =>
        decimal.TryParse(Text(key, country), NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : 0;

    public int Int(string key, string? country = null) => (int)Math.Round(Num(key, country));

    public IReadOnlyList<decimal> List(string key, string? country = null) =>
        (Text(key, country) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => decimal.TryParse(x, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : -1).Where(v => v > 0).ToList();

    /// <summary>Checks a value against the setting's kind and range; returns the cleaned value or an error.</summary>
    public static (string? Value, string? Error) Clean(SettingDef def, string? raw)
    {
        var s = raw?.Trim() ?? "";
        if (def.Kind == SettingKind.Text) return s.Length > 200 ? (null, "Keep it under 200 characters.") : (s, null);
        if (def.Kind == SettingKind.MoneyList)
        {
            var parts = s.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length is 0 or > 5) return (null, "Give 1 to 5 amounts, separated by commas.");
            var nums = new List<decimal>();
            foreach (var p in parts)
            {
                if (!decimal.TryParse(p, NumberStyles.Number, CultureInfo.InvariantCulture, out var n) || n <= 0) return (null, $"{p} isn't an amount.");
                nums.Add(n);
            }
            return (string.Join(",", nums.Distinct().Order().Select(n => n.ToString("0.##", CultureInfo.InvariantCulture))), null);
        }
        if (!decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out var v)) return (null, "Enter a number.");
        if (def.Min is { } min && v < min || def.Max is { } max && v > max) return (null, $"Use {def.Min:0.##} to {def.Max:0.##}.");
        if (def.Kind is SettingKind.Number or SettingKind.Days or SettingKind.Hours && v != Math.Round(v)) return (null, "Use a whole number.");
        return (v.ToString("0.####", CultureInfo.InvariantCulture), null);
    }
}
