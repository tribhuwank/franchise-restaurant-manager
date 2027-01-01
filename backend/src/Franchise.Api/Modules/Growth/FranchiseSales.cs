using System.Security.Claims;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Growth;

public record FranchiseEnquiry(string Name, string Phone, string? Email, string CountryCode, string City, string? Area, string? Investment, string? Experience, string? Message);
public record CreateLead(string Name, string Phone, string? Email, string CountryCode, string City, string? Area, string? Investment, string? Experience, string? Message,
    LeadSource Source);
public record SaveLead(string Name, string Phone, string? Email, string City, string? Area, string? Investment, string? Experience, string? CompanyName,
    int? OwnerUserId, string? NextStep, DateOnly? NextStepDue, decimal? FranchiseFee, decimal? RoyaltyRate, decimal? MarketingRate, decimal? MonthlyFee,
    DateOnly? AgreementSignedOn, DateOnly? TargetOpenDate);
public record MoveLead(LeadStage Stage, string? Note);
public record LeadNote(string Text);
public record FeePaid(string? Reference, DateOnly? PaidOn);
public record OpenOutlet(string Name, string? Region, string? Address, string? Phone, double? Latitude, double? Longitude, decimal DailyTarget);

public record LeadRow(int Id, string Name, string Phone, string CountryCode, string City, string? CompanyName, string Source, string Stage, string? Owner,
    string? NextStep, DateOnly? NextStepDue, bool FollowUpDue, int DaysInStage, decimal? FranchiseFee, string Currency, bool FeePaid, DateOnly? TargetOpenDate,
    int? OutletId, DateTimeOffset CreatedAt);
public record LeadEventDto(DateTimeOffset At, string? By, string Kind, string Text);
public record LeadTerms(decimal RoyaltyRate, decimal MarketingRate, decimal MonthlyFee, decimal FeeTaxRate);
public record LeadDto(int Id, string Name, string Phone, string? Email, string CountryCode, string Currency, string City, string? Area, string? Investment,
    string? Experience, string? Message, string Source, string Stage, string? LostReason, int? OwnerUserId, string? NextStep, DateOnly? NextStepDue,
    string? CompanyName, decimal? FranchiseFee, decimal? FeeTax, DateTimeOffset? FeePaidAt, string? FeeReference, decimal? RoyaltyRate, decimal? MarketingRate,
    decimal? MonthlyFee, LeadTerms Defaults, DateOnly? AgreementSignedOn, DateOnly? TargetOpenDate, int? OutletId, string? OutletName, DateTimeOffset CreatedAt,
    DateTimeOffset StageChangedAt, IReadOnlyList<string> Missing, IReadOnlyList<LeadEventDto> Events);
public record StageCount(string Stage, int Count);
public record PersonDto(int Id, string Name);
public record LeadsPage(IReadOnlyList<LeadRow> Leads, IReadOnlyList<StageCount> Stages, int Open, int NewThisMonth, int FollowUpsDue, int OpenedThisYear,
    decimal FeesReceivedInr, decimal? ConversionPercent, IReadOnlyList<PersonDto> People);

/// <summary>
/// Franchise sales: people who want to open a Nepali Grains outlet, from the first enquiry (website form or entered by head office)
/// through qualifying, application, approval, signed agreement and franchise fee, fit-out, and finally a new outlet in the system
/// with its franchise terms, tables, delivery areas, stock list and onboarding checklist ready.
/// </summary>
public static class FranchiseSales
{
    static readonly LeadStage[] Order = [LeadStage.New, LeadStage.Contacted, LeadStage.Qualified, LeadStage.Applied, LeadStage.Approved, LeadStage.Agreement, LeadStage.FitOut, LeadStage.Opened];

    /// <summary>Starting terms when a lead has none of its own (Settings page, "New franchisee terms").</summary>
    public static LeadTerms Defaults(Settings s, string countryCode) => new(s.Num(SettingKeys.RoyaltyRate, countryCode) / 100m,
        s.Num(SettingKeys.MarketingRate, countryCode) / 100m, s.Num(SettingKeys.MonthlyFee, countryCode), s.Num(SettingKeys.FeeTax, countryCode) / 100m);

    /// <summary>Tax rate on a lead's franchise fee: fixed when the fee is recorded, so later changes to the setting don't rewrite the books.</summary>
    public static decimal FeeTaxRate(Settings s, FranchiseLead l) => l.FeeTaxRate ?? Defaults(s, l.CountryCode).FeeTaxRate;

    static IResult Problem(string message) => Results.ValidationProblem(new Dictionary<string, string[]> { ["lead"] = [message] });
    static string? Clean(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim()[..Math.Min(max, s.Trim().Length)];
    static bool IsOpen(LeadStage s) => s is not (LeadStage.Lost or LeadStage.Opened);

    static DateOnly Today(string countryCode, DateTimeOffset now) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(Countries.Get(countryCode).TimeZone)).DateTime);

    /// <summary>What still has to be filled in before the lead can move on to the next stage.</summary>
    public static List<string> Missing(FranchiseLead l, LeadStage to)
    {
        var m = new List<string>();
        if (to >= LeadStage.Agreement && to != LeadStage.Lost)
        {
            if (l.CompanyName is null) m.Add("company name");
            if (l.FranchiseFee is null) m.Add("franchise fee");
        }
        if (to >= LeadStage.FitOut && to != LeadStage.Lost)
        {
            if (l.AgreementSignedOn is null) m.Add("date the agreement was signed");
            if (l.FeePaidAt is null) m.Add("franchise fee paid");
        }
        return m;
    }

    static LeadStage? Next(LeadStage s) => Array.IndexOf(Order, s) is var i and >= 0 && i + 1 < Order.Length ? Order[i + 1] : null;

    static void Log(FranchiseLead l, int? userId, string kind, string text, DateTimeOffset now) =>
        l.Events.Add(new FranchiseLeadEvent { At = now, UserId = userId, Kind = kind, Text = text.Length > 1000 ? text[..1000] : text });

    static async Task<LeadDto> DtoAsync(AppDb db, Settings settings, FranchiseLead l)
    {
        var ids = l.Events.Select(e => e.UserId ?? 0).Distinct().ToList();
        var names = await db.Users.Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName);
        var c = Countries.Get(l.CountryCode);
        var d = Defaults(settings, l.CountryCode);
        var outlet = l.OutletId is int o ? (await db.Outlets.FindAsync(o))?.Name : null;
        var next = l.Stage == LeadStage.FitOut ? null : Next(l.Stage);
        return new(l.Id, l.Name, l.Phone, l.Email, l.CountryCode, c.Currency, l.City, l.Area, l.Investment, l.Experience, l.Message, l.Source.ToString(),
            l.Stage.ToString(), l.LostReason, l.OwnerUserId, l.NextStep, l.NextStepDue, l.CompanyName, l.FranchiseFee,
            l.FranchiseFee is decimal f ? Math.Round(f * FeeTaxRate(settings, l), 2) : null, l.FeePaidAt, l.FeeReference, l.RoyaltyRate, l.MarketingRate, l.MonthlyFee, d,
            l.AgreementSignedOn, l.TargetOpenDate, l.OutletId, outlet, l.CreatedAt, l.StageChangedAt, next is LeadStage n ? Missing(l, n) : [],
            l.Events.OrderBy(e => e.At).ThenBy(e => e.Id).Select(e => new LeadEventDto(e.At, e.UserId is int u ? names.GetValueOrDefault(u) : null, e.Kind, e.Text)).ToList());
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        // Public form on the website. Same answer whether it made a new lead or added to an open one.
        app.MapPost("/api/shop/franchise-enquiry", async (FranchiseEnquiry req, AppDb db, TimeProvider clock) =>
        {
            if (!Countries.All.ContainsKey(req.CountryCode ?? "")) return Problem("Choose Nepal or India.");
            var name = Clean(req.Name, 80);
            var city = Clean(req.City, 60);
            if (name is null || city is null) return Problem("Your name and the city you want to open in are needed.");
            var phone = Loyalty.NormalizePhone(req.CountryCode!, req.Phone ?? "");
            if (phone is null) return Problem("That phone number doesn't look right.");
            var email = Clean(req.Email, 120);
            if (email is not null && !email.Contains('@')) return Problem("That email address doesn't look right.");
            var now = clock.GetUtcNow();
            var summary = string.Join(" · ", new[] { city, Clean(req.Area, 80), Clean(req.Investment, 60) }.Where(s => s is not null));
            var existing = await db.FranchiseLeads.Include(l => l.Events)
                .FirstOrDefaultAsync(l => l.Phone == phone && l.Stage != LeadStage.Lost && l.Stage != LeadStage.Opened);
            if (existing is not null)
            {
                Log(existing, null, "Enquiry", $"Asked again on the website: {summary}. {Clean(req.Message, 800)}".Trim(), now);
            }
            else
            {
                var lead = new FranchiseLead
                {
                    Name = name, Phone = phone, Email = email, CountryCode = req.CountryCode!, City = city, Area = Clean(req.Area, 80), Investment = Clean(req.Investment, 60),
                    Experience = Clean(req.Experience, 500), Message = Clean(req.Message, 1000), Source = LeadSource.Website, Stage = LeadStage.New,
                    CreatedAt = now, StageChangedAt = now,
                };
                Log(lead, null, "Enquiry", $"Enquiry from the website: {summary}", now);
                db.FranchiseLeads.Add(lead);
            }
            await db.SaveChangesAsync();
            return Results.Accepted(value: new { received = true });
        }).RequireRateLimiting(Shop.RateLimit).WithTags("Franchise sales");

        var g = app.MapGroup("/api/franchise-leads").WithTags("Franchise sales").RequireAuthorization(Access.HeadOfficePolicy);

        g.MapGet("/", async (string? stage, string? q, string? country, AppDb db, Settings settings, TimeProvider clock) =>
        {
            var now = clock.GetUtcNow();
            var all = await db.FranchiseLeads.AsNoTracking().OrderByDescending(l => l.Id).ToListAsync();
            var people = await db.Users.Where(u => u.Active && u.KeyHash == null && Roles.HeadOfficeRoles.Contains(u.Role)).OrderBy(u => u.DisplayName)
                .Select(u => new PersonDto(u.Id, u.DisplayName)).ToListAsync();
            var names = people.ToDictionary(p => p.Id, p => p.Name);
            var paid = all.Where(l => l.FeePaidAt is not null && l.FranchiseFee is not null).Sum(l => Billing.ToInr(Countries.Get(l.CountryCode), l.FranchiseFee!.Value));
            var closed = all.Count(l => !IsOpen(l.Stage));
            var won = all.Count(l => l.Stage == LeadStage.Opened);
            var year = now.Year;
            bool Due(FranchiseLead l) => IsOpen(l.Stage) && l.NextStepDue is DateOnly d && d <= Today(l.CountryCode, now);

            var shown = all.AsEnumerable();
            if (Enum.TryParse<LeadStage>(stage, true, out var s)) shown = shown.Where(l => l.Stage == s);
            else if (stage == "open") shown = shown.Where(l => IsOpen(l.Stage));
            else if (stage == "due") shown = shown.Where(Due);
            if (!string.IsNullOrWhiteSpace(country)) shown = shown.Where(l => l.CountryCode == country);
            if (!string.IsNullOrWhiteSpace(q))
            {
                var t = q.Trim();
                shown = shown.Where(l => l.Name.Contains(t, StringComparison.OrdinalIgnoreCase) || l.Phone.Contains(t) || l.City.Contains(t, StringComparison.OrdinalIgnoreCase)
                    || (l.CompanyName ?? "").Contains(t, StringComparison.OrdinalIgnoreCase));
            }
            var rows = shown.Select(l => new LeadRow(l.Id, l.Name, l.Phone, l.CountryCode, l.City, l.CompanyName, l.Source.ToString(), l.Stage.ToString(),
                l.OwnerUserId is int o ? names.GetValueOrDefault(o) : null, l.NextStep, l.NextStepDue, Due(l), (int)(now - l.StageChangedAt).TotalDays,
                l.FranchiseFee, Countries.Get(l.CountryCode).Currency, l.FeePaidAt is not null, l.TargetOpenDate, l.OutletId, l.CreatedAt)).ToList();
            var stages = Order.Append(LeadStage.Lost).Select(x => new StageCount(x.ToString(), all.Count(l => l.Stage == x))).ToList();
            return Results.Ok(new LeadsPage(rows, stages, all.Count(l => IsOpen(l.Stage)),
                all.Count(l => l.CreatedAt.Year == now.Year && l.CreatedAt.Month == now.Month), all.Count(Due),
                all.Count(l => l.Stage == LeadStage.Opened && l.StageChangedAt.Year == year), paid,
                closed == 0 ? null : Math.Round(100m * won / closed, 1), people));
        });

        g.MapGet("/{id:int}", async (int id, AppDb db, Settings settings) =>
            await db.FranchiseLeads.Include(l => l.Events).SingleOrDefaultAsync(l => l.Id == id) is { } l ? Results.Ok(await DtoAsync(db, settings, l)) : Results.NotFound());

        g.MapPost("/", async (CreateLead req, AppDb db, Settings settings, ClaimsPrincipal user, TimeProvider clock) =>
        {
            if (!Countries.All.ContainsKey(req.CountryCode ?? "")) return Problem("Choose Nepal or India.");
            var name = Clean(req.Name, 80);
            var city = Clean(req.City, 60);
            if (name is null || city is null) return Problem("Name and city are needed.");
            var phone = Loyalty.NormalizePhone(req.CountryCode!, req.Phone ?? "");
            if (phone is null) return Problem("That phone number doesn't look right.");
            if (await db.FranchiseLeads.AnyAsync(l => l.Phone == phone && l.Stage != LeadStage.Lost && l.Stage != LeadStage.Opened))
                return Results.Conflict(new { message = "There is already an open lead with this phone number." });
            var now = clock.GetUtcNow();
            var lead = new FranchiseLead
            {
                Name = name, Phone = phone, Email = Clean(req.Email, 120), CountryCode = req.CountryCode!, City = city, Area = Clean(req.Area, 80),
                Investment = Clean(req.Investment, 60), Experience = Clean(req.Experience, 500), Message = Clean(req.Message, 1000), Source = req.Source,
                Stage = LeadStage.New, OwnerUserId = user.UserId(), CreatedAt = now, StageChangedAt = now,
            };
            Log(lead, user.UserId(), "Enquiry", $"Added by head office ({req.Source})", now);
            db.FranchiseLeads.Add(lead);
            await db.SaveChangesAsync();
            return Results.Created($"/api/franchise-leads/{lead.Id}", await DtoAsync(db, settings, lead));
        });

        g.MapPut("/{id:int}", async (int id, SaveLead req, AppDb db, Settings settings, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var l = await db.FranchiseLeads.Include(x => x.Events).SingleOrDefaultAsync(x => x.Id == id);
            if (l is null) return Results.NotFound();
            var name = Clean(req.Name, 80);
            var city = Clean(req.City, 60);
            if (name is null || city is null) return Problem("Name and city are needed.");
            var phone = Loyalty.NormalizePhone(l.CountryCode, req.Phone ?? "");
            if (phone is null) return Problem("That phone number doesn't look right.");
            if (req.FranchiseFee < 0 || req.MonthlyFee < 0) return Problem("Fees can't be negative.");
            if (req.RoyaltyRate is < 0 or > 0.5m || req.MarketingRate is < 0 or > 0.5m) return Problem("Rates are shares between 0 and 0.5 (6% is 0.06).");
            if (l.FeePaidAt is not null && req.FranchiseFee != l.FranchiseFee) return Problem("The franchise fee has been paid, so it can't be changed.");
            if (req.OwnerUserId is int o && !await db.Users.AnyAsync(u => u.Id == o && Roles.HeadOfficeRoles.Contains(u.Role))) return Problem("Choose someone from head office.");
            if (l.Stage == LeadStage.Opened && (req.RoyaltyRate != l.RoyaltyRate || req.MarketingRate != l.MarketingRate || req.MonthlyFee != l.MonthlyFee))
                return Problem("The outlet is open: change its terms on the Royalties page.");
            l.Name = name; l.Phone = phone; l.Email = Clean(req.Email, 120); l.City = city; l.Area = Clean(req.Area, 80); l.Investment = Clean(req.Investment, 60);
            l.Experience = Clean(req.Experience, 500); l.CompanyName = Clean(req.CompanyName, 120); l.OwnerUserId = req.OwnerUserId;
            if (Clean(req.NextStep, 200) != l.NextStep || req.NextStepDue != l.NextStepDue)
            {
                l.NextStep = Clean(req.NextStep, 200); l.NextStepDue = req.NextStepDue;
                if (l.NextStep is not null) Log(l, user.UserId(), "Next", $"Next step: {l.NextStep}{(l.NextStepDue is DateOnly d ? $" by {d:d MMM yyyy}" : "")}", clock.GetUtcNow());
            }
            l.FranchiseFee = req.FranchiseFee; l.RoyaltyRate = req.RoyaltyRate; l.MarketingRate = req.MarketingRate; l.MonthlyFee = req.MonthlyFee;
            l.AgreementSignedOn = req.AgreementSignedOn; l.TargetOpenDate = req.TargetOpenDate;
            await db.SaveChangesAsync();
            return Results.Ok(await DtoAsync(db, settings, l));
        });

        g.MapPost("/{id:int}/stage", async (int id, MoveLead req, AppDb db, Settings settings, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var l = await db.FranchiseLeads.Include(x => x.Events).SingleOrDefaultAsync(x => x.Id == id);
            if (l is null) return Results.NotFound();
            if (l.Stage == LeadStage.Opened) return Problem("This franchisee's outlet is already open.");
            if (req.Stage == LeadStage.Opened) return Problem("Use \"Open the outlet\" to finish: it sets up the outlet.");
            if (req.Stage == l.Stage) return Results.Ok(await DtoAsync(db, settings, l));
            var note = Clean(req.Note, 200);
            if (req.Stage == LeadStage.Lost && note is null) return Problem("Say why the lead was lost.");
            var missing = Missing(l, req.Stage);
            if (missing.Count > 0) return Problem($"Fill in first: {string.Join(", ", missing)}.");
            var now = clock.GetUtcNow();
            var from = l.Stage;
            l.Stage = req.Stage;
            l.StageChangedAt = now;
            l.LostReason = req.Stage == LeadStage.Lost ? note : null;
            Log(l, user.UserId(), "Stage", $"{from} → {req.Stage}{(note is null ? "" : $": {note}")}", now);
            await db.SaveChangesAsync();
            return Results.Ok(await DtoAsync(db, settings, l));
        });

        g.MapPost("/{id:int}/notes", async (int id, LeadNote req, AppDb db, Settings settings, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var l = await db.FranchiseLeads.Include(x => x.Events).SingleOrDefaultAsync(x => x.Id == id);
            if (l is null) return Results.NotFound();
            var text = Clean(req.Text, 1000);
            if (text is null) return Problem("Write a note.");
            Log(l, user.UserId(), "Note", text, clock.GetUtcNow());
            await db.SaveChangesAsync();
            return Results.Ok(await DtoAsync(db, settings, l));
        });

        g.MapPost("/{id:int}/fee-paid", async (int id, FeePaid req, AppDb db, Settings settings, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var l = await db.FranchiseLeads.Include(x => x.Events).SingleOrDefaultAsync(x => x.Id == id);
            if (l is null) return Results.NotFound();
            if (l.FranchiseFee is not decimal fee || fee <= 0) return Problem("Set the franchise fee first.");
            if (l.FeePaidAt is not null) return Results.Conflict(new { message = "The fee is already recorded as paid." });
            if (l.Stage is LeadStage.Lost) return Problem("This lead is lost.");
            var now = clock.GetUtcNow();
            var c = Countries.Get(l.CountryCode);
            var today = Today(l.CountryCode, now);
            if (req.PaidOn > today) return Problem("The payment date can't be in the future.");
            // Paid on a past day: noon local time on that day, so the books put it on the right date.
            l.FeePaidAt = req.PaidOn is DateOnly d && d != today
                ? new DateTimeOffset(d.ToDateTime(new TimeOnly(12, 0)), TimeZoneInfo.FindSystemTimeZoneById(c.TimeZone).GetUtcOffset(d.ToDateTime(new TimeOnly(12, 0)))).ToUniversalTime()
                : now;
            l.FeeReference = Clean(req.Reference, 80);
            l.FeeTaxRate = Defaults(settings, l.CountryCode).FeeTaxRate;
            var tax = Math.Round(fee * l.FeeTaxRate.Value, 2);
            Log(l, user.UserId(), "Fee", $"Franchise fee received: {c.Currency} {fee + tax:N2} ({fee:N2} + tax {tax:N2}){(l.FeeReference is null ? "" : $", ref {l.FeeReference}")}", now);
            await db.SaveChangesAsync();
            await Accounting.PostAsync(db, clock);
            return Results.Ok(await DtoAsync(db, settings, l));
        });

        g.MapPost("/{id:int}/open", async (int id, OpenOutlet req, AppDb db, Settings settings, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var l = await db.FranchiseLeads.Include(x => x.Events).SingleOrDefaultAsync(x => x.Id == id);
            if (l is null) return Results.NotFound();
            if (l.Stage != LeadStage.FitOut) return Problem("Move the lead to fit-out first.");
            var missing = Missing(l, LeadStage.Opened);
            if (missing.Count > 0) return Problem($"Fill in first: {string.Join(", ", missing)}.");
            var name = Clean(req.Name, 60);
            if (name is null) return Problem("Give the outlet a name.");
            if (await db.Outlets.AnyAsync(o => o.Name.ToLower() == name.ToLower())) return Problem("There is already an outlet with that name.");
            if (req.DailyTarget < 0) return Problem("The daily target can't be negative.");
            if (req.Latitude is < -90 or > 90 || req.Longitude is < -180 or > 180) return Problem("That map position doesn't look right.");
            var phone = Clean(req.Phone, 20); // the outlet's own line, which may be a landline
            var now = clock.GetUtcNow();
            var today = Today(l.CountryCode, now);
            var d = Defaults(settings, l.CountryCode);

            await using var tx = await db.Database.BeginTransactionAsync();
            // New outlets start quiet: no website orders, bookings or automatic reordering until the manager turns them on.
            var outlet = new Outlet
            {
                Name = name, City = l.City, CountryCode = l.CountryCode, Region = Clean(req.Region, 60), Address = Clean(req.Address, 200), Phone = phone,
                Latitude = req.Latitude, Longitude = req.Longitude, DailyTarget = req.DailyTarget, LegalName = l.CompanyName,
                OnlineOrdering = false, Bookings = false, AutoReorder = false,
            };
            db.Outlets.Add(outlet);
            await db.SaveChangesAsync();
            // Stock list: every ingredient the country's outlets keep, at the highest par level among them, starting empty.
            var pars = await db.StockLevels.Where(s => db.Outlets.Any(o => o.Id == s.OutletId && o.CountryCode == l.CountryCode && o.Id != outlet.Id))
                .GroupBy(s => s.IngredientId).Select(x => new { IngredientId = x.Key, Par = x.Max(s => s.ParLevel), At = x.Max(s => s.ReorderAt) }).ToListAsync();
            db.StockLevels.AddRange(pars.Select(p => new StockLevel { OutletId = outlet.Id, IngredientId = p.IngredientId, ParLevel = p.Par, ReorderAt = p.At, Quantity = 0 }));
            db.Tables.AddRange(Seed.DefaultTables(outlet.Id));
            db.DeliveryZones.AddRange(OwnDelivery.DefaultZones(outlet.Id, outlet.CountryCode));
            db.Agreements.Add(new FranchiseAgreement
            {
                OutletId = outlet.Id, FranchiseeName = l.CompanyName ?? l.Name, RoyaltyRate = l.RoyaltyRate ?? d.RoyaltyRate, MarketingRate = l.MarketingRate ?? d.MarketingRate,
                MonthlyFee = l.MonthlyFee ?? d.MonthlyFee, FeeTaxRate = d.FeeTaxRate, StartDate = l.TargetOpenDate ?? today,
            });
            await Ops.EnsureDefaultsAsync(db);
            var onboarding = await db.OpsTemplates.Where(t => t.Kind == OpsKind.Onboarding && t.Active && (t.CountryCode == null || t.CountryCode == l.CountryCode))
                .OrderBy(t => t.SortOrder).FirstOrDefaultAsync();
            if (onboarding is not null)
                db.OpsRuns.Add(new OpsRun { OutletId = outlet.Id, TemplateId = onboarding.Id, Name = onboarding.Name, Kind = onboarding.Kind, Date = today, Items = onboarding.Items,
                    StartedAt = now, StartedByUserId = user.UserId() });
            l.Stage = LeadStage.Opened;
            l.StageChangedAt = now;
            l.OutletId = outlet.Id;
            l.NextStep = null; l.NextStepDue = null;
            Log(l, user.UserId(), "Stage", $"FitOut → Opened: outlet \"{name}\" set up", now);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Results.Ok(await DtoAsync(db, settings, l));
        });
    }
}
