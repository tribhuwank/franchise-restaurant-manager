using System.Security.Claims;
using System.Security.Cryptography;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Franchise.Api.Hosting;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Growth;

public record SaveCampaign(string Name, string Text, string? CountryCode = null, int? OutletId = null, int MinPoints = 0, int? AwayDays = null, int BonusPoints = 0);
public record CampaignDto(int Id, string Name, string Text, string? CountryCode, int? OutletId, string? Outlet, int MinPoints, int? AwayDays, int BonusPoints,
    string Status, DateTimeOffset CreatedAt, DateTimeOffset? SentAt, int Recipients, int Delivered, int Failed, int Pending);
public record CampaignPreview(int Members, int OptedIn, int Reachable, int NoGateway, string Sample);
public record MarketingChoice(bool OptIn);
public record StopResult(string Phone, bool Stopped);

/// <summary>
/// Texts to loyalty members who said yes to offers, sent from each outlet's own SMS gateway phone (free), with optional bonus points.
/// Each member gets the text from the outlet they last ate at. Every text ends with a stop link, and a member who stops is never texted again.
/// </summary>
public static class Campaigns
{
    public const int MaxText = 300;
    static readonly CampaignStatus[] Done = [CampaignStatus.Sending, CampaignStatus.Sent];

    static string Link(IConfiguration cfg, string path) => $"{Hosting.CurrentRestaurant.SiteUrl(cfg)}{path}";

    public static string Fill(string text, Customer c, int bonus) =>
        text.Replace("{name}", string.IsNullOrWhiteSpace(c.Name) ? "there" : c.Name.Split(' ')[0]).Replace("{points}", (c.Points + bonus).ToString("N0"));

    /// <summary>Opted-in members who match the campaign, each with the outlet whose gateway will text them (where they last ate).</summary>
    static async Task<(int Members, int OptedIn, List<(Customer Customer, int? OutletId)> Targets)> AudienceAsync(AppDb db, Campaign c, DateTimeOffset now)
    {
        var q = db.Customers.AsQueryable();
        if (c.CountryCode is not null) q = q.Where(x => x.CountryCode == c.CountryCode);
        if (c.OutletId is int oid) q = q.Where(x => db.Orders.Any(o => o.CustomerId == x.Id && o.OutletId == oid));
        if (c.MinPoints > 0) q = q.Where(x => x.Points >= c.MinPoints);
        if (c.AwayDays is int days) { var since = now.AddDays(-days); q = q.Where(x => x.LastVisitAt == null || x.LastVisitAt < since); }
        var members = await q.CountAsync();
        var opted = await q.Where(x => x.MarketingOptIn).ToListAsync();
        var ids = opted.Select(x => x.Id).ToList();
        var last = await db.Orders.Where(o => o.CustomerId != null && ids.Contains(o.CustomerId.Value) && (c.OutletId == null || o.OutletId == c.OutletId))
            .GroupBy(o => o.CustomerId!.Value).Select(g => new { Id = g.Key, OutletId = g.OrderByDescending(o => o.CreatedAt).Select(o => o.OutletId).First() })
            .ToDictionaryAsync(x => x.Id, x => x.OutletId);
        return (members, opted.Count, opted.Select(x => (x, last.TryGetValue(x.Id, out var o) ? o : (int?)null)).ToList());
    }

    /// <summary>The advertiser's name and address, which Nepal's Advertisement Act 2076 wants on every advert. Empty elsewhere, or when head office hasn't filled them in.</summary>
    static string Advertiser(Settings settings, string? country) =>
        country == "NP" && settings.Text(SettingKeys.CompanyName, country) is { Length: > 0 } name && settings.Text(SettingKeys.CompanyAddress, country) is { Length: > 0 } address
            ? $"{name}, {address}. " : "";

    static bool CanText(Outlet o) => o.SmsAlerts && !string.IsNullOrEmpty(o.SmsGatewayUrl);

    static string? Invalid(SaveCampaign r)
    {
        if (string.IsNullOrWhiteSpace(r.Name) || r.Name.Trim().Length > 80) return "Give the campaign a name.";
        if (string.IsNullOrWhiteSpace(r.Text) || r.Text.Trim().Length > MaxText) return $"Write the text, up to {MaxText} characters.";
        if (r.CountryCode is not null and not ("NP" or "IN")) return "Pick Nepal or India.";
        if (r.MinPoints < 0 || r.BonusPoints is < 0 or > 1000 || r.AwayDays is < 1 or > 730) return "Check the numbers.";
        return null;
    }

    static CampaignDto Dto(Campaign c, string? outlet, int pending) => new(c.Id, c.Name, c.Text, c.CountryCode, c.OutletId, outlet, c.MinPoints, c.AwayDays, c.BonusPoints,
        c.Status.ToString(), c.CreatedAt, c.SentAt, c.Recipients, c.Delivered, c.Failed, pending);

    /// <summary>Sends waiting campaign texts, a batch at a time, and marks campaigns sent when nothing is left.</summary>
    public static async Task<int> SendPendingAsync(AppDb db, ISmsSender sms, int batch, DateTimeOffset now, CancellationToken ct = default)
    {
        var waiting = await db.CampaignMessages.Where(m => m.Sent == null).OrderBy(m => m.Id).Take(batch).ToListAsync(ct);
        var outlets = await db.Outlets.ToDictionaryAsync(o => o.Id, ct);
        var customers = await db.Customers.Where(c => waiting.Select(m => m.CustomerId).Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        foreach (var m in waiting)
        {
            var o = outlets[m.OutletId];
            // Someone who tapped stop after the campaign was queued isn't texted.
            if (!customers.TryGetValue(m.CustomerId, out var c) || !c.MarketingOptIn) { (m.Sent, m.Error) = (false, "Stopped"); continue; }
            var ok = await Bookings.TextAsync(db, sms, o, c.Phone, m.Text, now, ct);
            m.Sent = ok;
            m.SentAt = now;
            if (!ok) m.Error = CanText(o) ? "The gateway didn't send it" : "This outlet has no SMS gateway";
        }
        await db.SaveChangesAsync(ct);
        foreach (var id in waiting.Select(m => m.CampaignId).Distinct())
        {
            var camp = await db.Campaigns.FindAsync([id], ct);
            if (camp is null) continue;
            camp.Delivered = await db.CampaignMessages.CountAsync(m => m.CampaignId == id && m.Sent == true, ct);
            camp.Failed = await db.CampaignMessages.CountAsync(m => m.CampaignId == id && m.Sent == false, ct);
            if (!await db.CampaignMessages.AnyAsync(m => m.CampaignId == id && m.Sent == null, ct)) camp.Status = CampaignStatus.Sent;
        }
        await db.SaveChangesAsync(ct);
        return waiting.Count;
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var hq = app.In(Part.Regulars).MapGroup("/api/campaigns").WithTags("Campaigns").RequireAuthorization(Access.HeadOfficePolicy);

        hq.MapGet("/", async (AppDb db) =>
        {
            var list = await db.Campaigns.OrderByDescending(c => c.Id).Take(100).ToListAsync();
            var outlets = await db.Outlets.ToDictionaryAsync(o => o.Id, o => o.Name);
            var pending = await db.CampaignMessages.Where(m => m.Sent == null).GroupBy(m => m.CampaignId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
            return list.Select(c => Dto(c, c.OutletId is int o ? outlets.GetValueOrDefault(o) : null, pending.GetValueOrDefault(c.Id)));
        });

        hq.MapPost("/", async (SaveCampaign req, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            if (Invalid(req) is { } bad) return Results.ValidationProblem(new Dictionary<string, string[]> { ["campaign"] = [bad] });
            Outlet? o = null;
            if (req.OutletId is int oid && (o = await db.Outlets.FindAsync(oid)) is null) return Results.ValidationProblem(new Dictionary<string, string[]> { ["campaign"] = ["No such outlet."] });
            var c = new Campaign { Name = req.Name.Trim(), Text = req.Text.Trim(), CountryCode = o?.CountryCode ?? req.CountryCode, OutletId = req.OutletId, MinPoints = req.MinPoints,
                AwayDays = req.AwayDays, BonusPoints = req.BonusPoints, Status = CampaignStatus.Draft, CreatedAt = clock.GetUtcNow(), CreatedByUserId = user.UserId() };
            db.Campaigns.Add(c);
            await db.SaveChangesAsync();
            return Results.Created($"/api/campaigns/{c.Id}", Dto(c, o?.Name, 0));
        });

        hq.MapPut("/{id:int}", async (int id, SaveCampaign req, AppDb db) =>
        {
            var c = await db.Campaigns.FindAsync(id);
            if (c is null) return Results.NotFound();
            if (c.Status != CampaignStatus.Draft) return Results.Conflict("This campaign has been sent.");
            if (Invalid(req) is { } bad) return Results.ValidationProblem(new Dictionary<string, string[]> { ["campaign"] = [bad] });
            var o = req.OutletId is int oid ? await db.Outlets.FindAsync(oid) : null;
            (c.Name, c.Text, c.CountryCode, c.OutletId, c.MinPoints, c.AwayDays, c.BonusPoints) =
                (req.Name.Trim(), req.Text.Trim(), o?.CountryCode ?? req.CountryCode, o?.Id, req.MinPoints, req.AwayDays, req.BonusPoints);
            await db.SaveChangesAsync();
            return Results.Ok(Dto(c, o?.Name, 0));
        });

        hq.MapDelete("/{id:int}", async (int id, AppDb db) =>
        {
            var c = await db.Campaigns.FindAsync(id);
            if (c is null) return Results.NotFound();
            if (c.Status != CampaignStatus.Draft) return Results.Conflict("A sent campaign stays on record.");
            db.Campaigns.Remove(c);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        // Who it would reach, before sending.
        hq.MapGet("/{id:int}/preview", async (int id, AppDb db, IConfiguration cfg, Settings settings, TimeProvider clock) =>
        {
            var c = await db.Campaigns.FindAsync(id);
            if (c is null) return Results.NotFound();
            var (members, opted, targets) = await AudienceAsync(db, c, clock.GetUtcNow());
            var outlets = await db.Outlets.ToDictionaryAsync(o => o.Id);
            var reachable = targets.Count(t => t.OutletId is int o && CanText(outlets[o]));
            var sample = targets.FirstOrDefault().Customer is { } first ? Fill(c.Text, first, c.BonusPoints) : Fill(c.Text, new Customer { CountryCode = "NP", Phone = "", Name = "Asha", Points = 240 }, c.BonusPoints);
            return Results.Ok(new CampaignPreview(members, opted, reachable, targets.Count - reachable, $"{sample} {Advertiser(settings, c.CountryCode ?? targets.FirstOrDefault().Customer?.CountryCode)}Stop: {Link(cfg, "/stop/…")}"));
        });

        // Queue the texts and add any bonus points. The sweeper sends them a batch at a time.
        hq.MapPost("/{id:int}/send", async (int id, AppDb db, IConfiguration cfg, Settings settings, ISmsSender sms, HttpContext http, TimeProvider clock) =>
        {
            var c = await db.Campaigns.FindAsync(id);
            if (c is null) return Results.NotFound();
            if (Done.Contains(c.Status)) return Results.Conflict("Already sent.");
            var now = clock.GetUtcNow();
            var (_, _, targets) = await AudienceAsync(db, c, now);
            var outlets = await db.Outlets.ToDictionaryAsync(o => o.Id);
            if (targets.Any(t => t.OutletId is int o && CanText(outlets[o]) && outlets[o].CountryCode == "NP") && Advertiser(settings, "NP") == "")
                return Results.Conflict("In Nepal an advert has to say who sends it and where they are. Fill in the company name and registered office on the Settings page first.");
            var queued = 0;
            foreach (var (customer, outletId) in targets)
            {
                if (outletId is not int oid || !CanText(outlets[oid])) continue;
                customer.StopToken ??= Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12));
                if (c.BonusPoints > 0)
                {
                    customer.Points += c.BonusPoints;
                    db.LoyaltyEntries.Add(new LoyaltyEntry { CustomerId = customer.Id, Points = c.BonusPoints, Reason = $"Bonus: {c.Name}"[..Math.Min(60, c.Name.Length + 7)], CreatedAt = now });
                }
                db.CampaignMessages.Add(new CampaignMessage { CampaignId = c.Id, CustomerId = customer.Id, OutletId = oid,
                    Text = $"{Brand.Name}: {Fill(c.Text, customer, 0)} {Advertiser(settings, outlets[oid].CountryCode)}Stop: {Link(cfg, $"/stop/{customer.StopToken}")}" });
                queued++;
            }
            c.Status = queued == 0 ? CampaignStatus.Sent : CampaignStatus.Sending;
            c.SentAt = now;
            c.Recipients = queued;
            await db.SaveChangesAsync();
            http.AuditNote($"{c.Name}: {queued} texts, {c.BonusPoints} bonus points");
            if (cfg.GetValue("Alerts:Inline", false)) await SendPendingAsync(db, sms, 10_000, now);
            var pending = await db.CampaignMessages.CountAsync(m => m.CampaignId == c.Id && m.Sent == null);
            return Results.Ok(Dto(c, c.OutletId is int o ? outlets[o].Name : null, pending));
        });

        // At the till: the member says yes (or no) to offers by text.
        app.MapPut("/api/outlets/{outletId:int}/customers/{customerId:int}/marketing", async (int outletId, int customerId, MarketingChoice req, AppDb db, HttpContext http, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            var c = await db.Customers.FindAsync(customerId);
            if (o is null || c is null || c.CountryCode != o.CountryCode) return Results.NotFound();
            c.MarketingOptIn = req.OptIn;
            c.MarketingChangedAt = clock.GetUtcNow();
            await db.SaveChangesAsync();
            http.AuditNote(req.OptIn ? "offers by SMS: yes" : "offers by SMS: no");
            return Results.Ok(Loyalty.ToDto(c, http.RequestServices.GetRequiredService<Settings>()));
        }).WithTags("Offers and loyalty").ForOutlet(Roles.Manager, Roles.Cashier);

        // The stop link in every campaign text. No sign-in; the token is the member's secret.
        app.MapPost("/api/shop/stop/{token}", async (string token, AppDb db, TimeProvider clock) =>
        {
            if (token.Length is < 8 or > 32) return Results.NotFound();
            var c = await db.Customers.SingleOrDefaultAsync(x => x.StopToken == token);
            if (c is null) return Results.NotFound();
            c.MarketingOptIn = false;
            c.MarketingChangedAt = clock.GetUtcNow();
            await db.SaveChangesAsync();
            return Results.Ok(new StopResult(new string('•', c.Phone.Length - 3) + c.Phone[^3..], true));
        }).AllowAnonymous().WithTags("Shop").RequireRateLimiting(Shop.RateLimit);
    }
}

/// <summary>Sends queued campaign texts slowly, so an outlet's gateway phone and SIM aren't flooded.</summary>
public class CampaignSweeper(IServiceScopeFactory scopes, Hosting.Restaurants restaurants, IConfiguration cfg, TimeProvider clock, ILogger<CampaignSweeper> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var seconds = cfg.GetValue("Campaigns:SweepSeconds", 60);
        if (seconds <= 0) return;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(seconds));
        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                await restaurants.ForEachAsync("Campaign sweep", async () =>
                {
                    if (!Parts.Has(Part.Regulars)) return;
                    using var scope = scopes.CreateScope();
                    await Campaigns.SendPendingAsync(scope.ServiceProvider.GetRequiredService<AppDb>(), scope.ServiceProvider.GetRequiredService<ISmsSender>(),
                        cfg.GetValue("Campaigns:PerMinute", 20), clock.GetUtcNow(), ct);
                }, ct);
            }
            catch (Exception e) when (e is not OperationCanceledException) { log.LogWarning(e, "Campaign sweep failed"); }
        }
    }
}
