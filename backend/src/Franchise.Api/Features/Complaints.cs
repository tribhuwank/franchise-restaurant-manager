using System.Security.Claims;
using Franchise.Api.Alerts;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Features;

public record NewComplaint(int? OutletId, string? TrackingCode, string Name, string? Phone, string Category, string Details);
public record StaffComplaint(string Name, string? Phone, string Category, string Details, long? OrderNumber, string? Channel);
public record ComplaintReply(string Text, bool Public = true);
public record AssignComplaint(int? UserId);
public record ResolveComplaint(string Resolution, string Remedy, decimal? Amount);
public record ComplaintFeedback(bool Satisfied, string? Text);
public record ComplaintNoteDto(int Id, bool Public, bool FromCustomer, string? Author, string Text, DateTimeOffset At);
public record ComplaintDto(int Id, string Code, int OutletId, string Outlet, int? OrderId, long? OrderNumber, string Name, string? Phone, string Channel, string Category,
    string Details, bool Urgent, string Status, int? AssignedToUserId, string? AssignedTo, DateTimeOffset CreatedAt, DateTimeOffset DueAt, bool Overdue, int HoursOpen,
    DateTimeOffset? FirstReplyAt, DateTimeOffset? ResolvedAt, string? ResolvedBy, string? Resolution, string? Remedy, decimal? RemedyAmount, string Currency,
    string? GiftCardCode, bool? Satisfied, int Reopened, bool HasWallet, IReadOnlyList<ComplaintNoteDto> Notes);
public record ComplaintStaff(int Id, string Name, string Role);
public record OutletComplaints(IReadOnlyList<ComplaintDto> Open, IReadOnlyList<ComplaintDto> Recent, IReadOnlyList<ComplaintStaff> Staff, int Overdue,
    IReadOnlyList<string> Categories, IReadOnlyList<string> Remedies, decimal MaxGoodwill, string Currency);
public record ComplaintPublic(string Code, string Outlet, string? OutletPhone, long? OrderNumber, string Name, string Category, string Details, string Status,
    DateTimeOffset CreatedAt, DateTimeOffset DueAt, string? Resolution, string? Remedy, decimal? RemedyAmount, string Currency, string? GiftCardCode, bool? Satisfied,
    IReadOnlyList<ComplaintNoteDto> Replies);
public record ComplaintOutletRow(int OutletId, string Outlet, int Open, int Overdue, int Received, int Resolved, double? AvgHoursToResolve, int? OnTimePercent,
    int? SatisfiedPercent, decimal GoodwillInr);
public record CategoryCount(string Category, int Count);
public record ComplaintOverview(IReadOnlyList<ComplaintOutletRow> Outlets, IReadOnlyList<CategoryCount> ByCategory, IReadOnlyList<ComplaintDto> Items,
    int Open, int Overdue, int Received, int? OnTimePercent, int? SatisfiedPercent, double? AvgHoursToResolve, decimal GoodwillInr, int Days);

/// <summary>
/// Complaints desk: customers complain on the website (or staff log it at the till or from a call, or a 1-2 star rating opens one),
/// the outlet replies and puts it right within a target time, with a refund, replacement, wallet credit or a goodwill gift card,
/// and the customer says whether they are happy with the fix. Head office sees every outlet's complaints and how fast they are closed.
/// </summary>
public static class Complaints
{
    public const string GoodwillMethod = "Goodwill";
    public static readonly string[] Categories = ["Food quality", "Wrong or missing item", "Late delivery", "Rider", "Staff", "Food safety", "Hygiene", "Billing", "Other"];
    static readonly string[] UrgentCategories = ["Food safety", "Hygiene"];
    public static readonly string[] Remedies = ["None", "Apology", "Replacement", "Refund", "WalletCredit", "GiftCard"];
    static readonly string[] StaffChannels = ["Till", "Phone"];

    static IResult Problem(string message) => Results.ValidationProblem(new Dictionary<string, string[]> { ["complaint"] = [message] });
    static string? Clean(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim()[..Math.Min(max, s.Trim().Length)];
    static bool CanManage(ClaimsPrincipal user) => user.Role() is Roles.Manager || Roles.IsHeadOffice(user.Role());
    static string Link(IConfiguration cfg, string path) => $"{(cfg["Shop:PublicUrl"] ?? "http://localhost:3000").TrimEnd('/')}{path}";

    /// <summary>Hours to put it right. Placeholders: 4 hours for food safety and hygiene, 24 for the rest.</summary>
    static int TargetHours(Settings s, bool urgent) => s.Int(urgent ? SettingKeys.ComplaintUrgentHours : SettingKeys.ComplaintNormalHours);
    /// <summary>Most a manager can give back as wallet credit or a gift card without head office (Settings page).</summary>
    public static decimal MaxGoodwill(Settings s, string countryCode) => s.Num(SettingKeys.ComplaintGoodwillMax, countryCode);

    static Complaint Make(Settings settings, Outlet o, Order? order, string name, string? phone, string channel, string category, string details, DateTimeOffset now)
    {
        var urgent = UrgentCategories.Contains(category);
        return new Complaint
        {
            Code = Shop.NewCode(), OutletId = o.Id, OrderId = order?.Id, CustomerId = order?.CustomerId, Name = name, Phone = phone, Channel = channel, Category = category,
            Details = details, Urgent = urgent, Status = ComplaintStatus.Open, CreatedAt = now, DueAt = now.AddHours(TargetHours(settings, urgent)),
            Currency = Countries.Get(o.CountryCode).Currency,
        };
    }

    /// <summary>Opens a complaint for a 1 or 2 star rating so the outlet calls the customer back. Not texted: staff ring them.</summary>
    public static async Task FromRatingAsync(AppDb db, Settings settings, Order order, OrderRating r, DateTimeOffset now)
    {
        if (r.Food > 2 && r.Rider is null or > 2) return;
        if (await db.Complaints.AnyAsync(c => c.OrderId == order.Id && c.Channel == "Rating")) return;
        var o = await db.Outlets.FindAsync(order.OutletId);
        if (o is null) return;
        var foodBad = r.Food <= 2;
        var stars = foodBad ? $"Food {r.Food}★" : "";
        if (r.Rider is <= 2) stars += (stars.Length > 0 ? ", " : "") + $"rider {r.Rider}★";
        var c = Make(settings, o, order, order.ContactName ?? "Customer", Loyalty.NormalizePhone(o.CountryCode, order.ContactPhone) ?? order.ContactPhone, "Rating", foodBad ? "Food quality" : "Rider",
            $"Rated order #{order.Number}: {stars}.{(r.Comment is null ? "" : $" \"{r.Comment}\"")}", now);
        db.Complaints.Add(c);
        await db.SaveChangesAsync();
    }

    static async Task<List<ComplaintDto>> DtosAsync(AppDb db, List<Complaint> list, DateTimeOffset now)
    {
        var outletIds = list.Select(c => c.OutletId).Distinct().ToList();
        var outlets = await db.Outlets.Where(o => outletIds.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => o.Name);
        var orderIds = list.Where(c => c.OrderId != null).Select(c => c.OrderId!.Value).ToList();
        var numbers = await db.Orders.Where(o => orderIds.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => o.Number);
        var userIds = list.SelectMany(c => new[] { c.AssignedToUserId, c.ResolvedByUserId }).Where(x => x != null).Select(x => x!.Value).Distinct().ToList();
        var users = await db.Users.Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName);
        var cardIds = list.Where(c => c.GiftCardId != null).Select(c => c.GiftCardId!.Value).ToList();
        var cards = await db.GiftCards.Where(g => cardIds.Contains(g.Id)).ToDictionaryAsync(g => g.Id, g => g.Code);
        var phones = list.Where(c => c.Phone != null).Select(c => c.Phone!).Distinct().ToList();
        var wallets = await db.Customers.Where(c => phones.Contains(c.Phone)).Select(c => new { c.CountryCode, c.Phone }).ToListAsync();
        var countries = await db.Outlets.Where(o => outletIds.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => o.CountryCode);
        return list.Select(c => new ComplaintDto(c.Id, c.Code, c.OutletId, outlets.GetValueOrDefault(c.OutletId, "?"), c.OrderId,
            c.OrderId is int oid ? numbers.GetValueOrDefault(oid) : null, c.Name, c.Phone, c.Channel, c.Category, c.Details, c.Urgent, c.Status.ToString(),
            c.AssignedToUserId, c.AssignedToUserId is int a ? users.GetValueOrDefault(a) : null, c.CreatedAt, c.DueAt, Overdue(c, now),
            (int)((c.ResolvedAt ?? now) - c.CreatedAt).TotalHours, c.FirstReplyAt, c.ResolvedAt, c.ResolvedByUserId is int rb ? users.GetValueOrDefault(rb) : null,
            c.Resolution, c.Remedy, c.RemedyAmount, c.Currency, c.GiftCardId is int g ? cards.GetValueOrDefault(g) : null, c.Satisfied, c.Reopened,
            c.Phone is not null && wallets.Any(w => w.Phone == c.Phone && w.CountryCode == countries.GetValueOrDefault(c.OutletId)),
            c.Notes.OrderBy(n => n.At).Select(Note).ToList())).ToList();
    }

    static bool Overdue(Complaint c, DateTimeOffset now) => c.Status is ComplaintStatus.Open or ComplaintStatus.InProgress ? now > c.DueAt : c.ResolvedAt > c.DueAt;
    static ComplaintNoteDto Note(ComplaintNote n) => new(n.Id, n.Public, n.FromCustomer, n.Author, n.Text, n.At);

    static async Task<ComplaintPublic> PublicAsync(AppDb db, Complaint c)
    {
        var o = await db.Outlets.FindAsync(c.OutletId);
        var number = c.OrderId is int oid ? (await db.Orders.FindAsync(oid))?.Number : null;
        var card = c.GiftCardId is int g ? (await db.GiftCards.FindAsync(g))?.Code : null;
        // Staff names stay private: replies are signed by the outlet.
        return new ComplaintPublic(c.Code, o!.Name, o.Phone, number, c.Name.Split(' ')[0], c.Category, c.Details,
            c.Status.ToString(), c.CreatedAt, c.DueAt, c.Resolution, c.Remedy, c.RemedyAmount, c.Currency, card, c.Satisfied,
            c.Notes.Where(n => n.Public).OrderBy(n => n.At).Select(n => new ComplaintNoteDto(n.Id, true, n.FromCustomer, n.FromCustomer ? "You" : $"{Brand.Name} {o.Name}", n.Text, n.At)).ToList());
    }

    static Task<bool> TextAsync(AppDb db, ISmsSender sms, IConfiguration cfg, Outlet o, Complaint c, string message, DateTimeOffset now) =>
        Bookings.TextAsync(db, sms, o, c.Phone, $"{Brand.Name}: {message} {Link(cfg, $"/help/{c.Code}")}", now);

    public static void Map(IEndpointRouteBuilder app)
    {
        // ---- Customers ----
        var shop = app.MapGroup("/api/shop/complaints").WithTags("Shop").AllowAnonymous().RequireRateLimiting(Shop.RateLimit);

        shop.MapPost("/", async (NewComplaint req, AppDb db, ISmsSender sms, IConfiguration cfg, Settings settings, TimeProvider clock) =>
        {
            Order? order = null;
            Outlet? o = null;
            if (!string.IsNullOrWhiteSpace(req.TrackingCode))
            {
                var code = req.TrackingCode.Trim();
                order = code.Length <= 16 ? await db.Orders.SingleOrDefaultAsync(x => x.TrackingCode == code) : null;
                if (order is null) return Problem("We couldn't find that order link. Leave it empty and pick the outlet instead.");
                o = await db.Outlets.FindAsync(order.OutletId);
            }
            else if (req.OutletId is int oid) o = await db.Outlets.FindAsync(oid);
            if (o is null) return Problem("Pick the outlet.");
            var name = Clean(req.Name, 80);
            var details = Clean(req.Details, 2000);
            if (name is null) return Problem("Tell us your name.");
            if (!Categories.Contains(req.Category)) return Problem("Pick what it is about.");
            if (details is null || details.Length < 10) return Problem("Tell us what happened (a sentence or two).");
            var phone = Loyalty.NormalizePhone(o.CountryCode, req.Phone);
            if (phone is null) return Problem($"Give a {Countries.Get(o.CountryCode).Name} mobile number so we can reach you.");
            var now = clock.GetUtcNow();
            var c = Make(settings, o, order, name, phone, "Website", req.Category, details, now);
            c.CustomerId ??= await db.Customers.Where(x => x.CountryCode == o.CountryCode && x.Phone == phone).Select(x => (int?)x.Id).FirstOrDefaultAsync();
            db.Complaints.Add(c);
            await db.SaveChangesAsync();
            await TextAsync(db, sms, cfg, o, c, $"sorry about this. We have your complaint and will reply within {TargetHours(settings, c.Urgent)} hours. Follow it here:", now);
            return Results.Created($"/api/shop/complaints/{c.Code}", await PublicAsync(db, c));
        });

        shop.MapGet("/{code}", async (string code, AppDb db) =>
        {
            var c = code.Length <= 16 ? await db.Complaints.Include(x => x.Notes).SingleOrDefaultAsync(x => x.Code == code) : null;
            return c is null ? Results.NotFound() : Results.Ok(await PublicAsync(db, c));
        });

        shop.MapPost("/{code}/reply", async (string code, ComplaintReply req, AppDb db, TimeProvider clock) =>
        {
            var c = code.Length <= 16 ? await db.Complaints.Include(x => x.Notes).SingleOrDefaultAsync(x => x.Code == code) : null;
            if (c is null) return Results.NotFound();
            if (c.Status == ComplaintStatus.Closed) return Problem("This complaint is closed. Start a new one if something else went wrong.");
            var text = Clean(req.Text, 1000);
            if (text is null) return Problem("Write a message.");
            if (c.Notes.Count(n => n.FromCustomer) >= 20) return Problem("Please call the outlet instead.");
            c.Notes.Add(new ComplaintNote { Public = true, FromCustomer = true, Author = c.Name, Text = text, At = clock.GetUtcNow() });
            await db.SaveChangesAsync();
            return Results.Ok(await PublicAsync(db, c));
        });

        // After the fix: happy closes it; not happy opens it again with a fresh target time.
        shop.MapPost("/{code}/feedback", async (string code, ComplaintFeedback req, AppDb db, Settings settings, TimeProvider clock) =>
        {
            var c = code.Length <= 16 ? await db.Complaints.Include(x => x.Notes).SingleOrDefaultAsync(x => x.Code == code) : null;
            if (c is null) return Results.NotFound();
            if (c.Status != ComplaintStatus.Resolved) return Results.Conflict("You can tell us once we have replied with a fix.");
            var now = clock.GetUtcNow();
            c.Satisfied = req.Satisfied;
            if (Clean(req.Text, 1000) is { } text) c.Notes.Add(new ComplaintNote { Public = true, FromCustomer = true, Author = c.Name, Text = text, At = now });
            if (req.Satisfied) c.Status = ComplaintStatus.Closed;
            else
            {
                c.Status = ComplaintStatus.Open; c.Reopened++; c.ResolvedAt = null; c.DueAt = now.AddHours(TargetHours(settings, c.Urgent));
            }
            await db.SaveChangesAsync();
            return Results.Ok(await PublicAsync(db, c));
        });

        // ---- Outlet staff (and head office for any outlet) ----
        var g = app.MapGroup("/api/outlets/{outletId:int}/complaints").WithTags("Complaints").ForOutlet(Roles.Manager, Roles.Cashier);

        g.MapGet("/", async (int outletId, AppDb db, Settings settings, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var now = clock.GetUtcNow();
            var since = now.AddDays(-30);
            var list = await db.Complaints.Include(c => c.Notes).Where(c => c.OutletId == outletId
                && (c.Status == ComplaintStatus.Open || c.Status == ComplaintStatus.InProgress || c.CreatedAt >= since)).ToListAsync();
            var dtos = await DtosAsync(db, list, now);
            var open = dtos.Where(d => d.Status is "Open" or "InProgress").OrderByDescending(d => d.Overdue).ThenByDescending(d => d.Urgent).ThenBy(d => d.DueAt).ToList();
            var recent = dtos.Where(d => d.Status is "Resolved" or "Closed").OrderByDescending(d => d.ResolvedAt).Take(30).ToList();
            var staff = await db.Users.Where(u => u.OutletId == outletId && u.Active && (u.Role == Roles.Manager || u.Role == Roles.Cashier))
                .OrderBy(u => u.Role).ThenBy(u => u.DisplayName).Select(u => new ComplaintStaff(u.Id, u.DisplayName, u.Role)).ToListAsync();
            return Results.Ok(new OutletComplaints(open, recent, staff, open.Count(d => d.Overdue), Categories, Remedies, MaxGoodwill(settings, o.CountryCode), Countries.Get(o.CountryCode).Currency));
        });

        // Logged by staff at the counter or from a phone call.
        g.MapPost("/", async (int outletId, StaffComplaint req, AppDb db, ClaimsPrincipal user, Settings settings, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var name = Clean(req.Name, 80) ?? "Walk-in customer";
            var details = Clean(req.Details, 2000);
            if (!Categories.Contains(req.Category)) return Problem("Pick what it is about.");
            if (details is null) return Problem("Write what happened.");
            var channel = StaffChannels.Contains(req.Channel) ? req.Channel! : "Till";
            string? phone = null;
            if (!string.IsNullOrWhiteSpace(req.Phone) && (phone = Loyalty.NormalizePhone(o.CountryCode, req.Phone)) is null)
                return Problem($"{req.Phone} isn't a {Countries.Get(o.CountryCode).Name} mobile number.");
            Order? order = null;
            if (req.OrderNumber is long n && (order = await db.Orders.Where(x => x.OutletId == outletId && x.Number == n).OrderByDescending(x => x.Id).FirstOrDefaultAsync()) is null)
                return Problem($"No bill #{n} at this outlet.");
            var now = clock.GetUtcNow();
            var c = Make(settings, o, order, name, phone ?? order?.ContactPhone, channel, req.Category, details, now);
            if (phone is not null) c.CustomerId ??= await db.Customers.Where(x => x.CountryCode == o.CountryCode && x.Phone == phone).Select(x => (int?)x.Id).FirstOrDefaultAsync();
            c.Notes.Add(new ComplaintNote { Public = false, Author = user.FindFirstValue(Claims.DisplayName), UserId = user.UserId(), Text = $"Logged at the {channel.ToLowerInvariant()}.", At = now });
            db.Complaints.Add(c);
            await db.SaveChangesAsync();
            return Results.Created($"/api/outlets/{outletId}/complaints/{c.Id}", (await DtosAsync(db, [c], now))[0]);
        });

        g.MapPost("/{id:int}/notes", async (int outletId, int id, ComplaintReply req, AppDb db, ClaimsPrincipal user, ISmsSender sms, IConfiguration cfg, TimeProvider clock) =>
        {
            var c = await db.Complaints.Include(x => x.Notes).SingleOrDefaultAsync(x => x.Id == id && x.OutletId == outletId);
            if (c is null) return Results.NotFound();
            var text = Clean(req.Text, 1000);
            if (text is null) return Problem("Write a reply.");
            var now = clock.GetUtcNow();
            c.Notes.Add(new ComplaintNote { Public = req.Public, Author = user.FindFirstValue(Claims.DisplayName), UserId = user.UserId(), Text = text, At = now });
            if (req.Public)
            {
                c.FirstReplyAt ??= now;
                if (c.Status == ComplaintStatus.Open) c.Status = ComplaintStatus.InProgress;
            }
            await db.SaveChangesAsync();
            if (req.Public) await TextAsync(db, sms, cfg, (await db.Outlets.FindAsync(outletId))!, c, "we've replied about your complaint:", now);
            return Results.Ok((await DtosAsync(db, [c], now))[0]);
        });

        g.MapPost("/{id:int}/assign", async (int outletId, int id, AssignComplaint req, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            if (!CanManage(user)) return Results.Forbid();
            var c = await db.Complaints.Include(x => x.Notes).SingleOrDefaultAsync(x => x.Id == id && x.OutletId == outletId);
            if (c is null) return Results.NotFound();
            if (req.UserId is int uid && !await db.Users.AnyAsync(u => u.Id == uid && u.OutletId == outletId && u.Active)) return Problem("Pick someone from this outlet.");
            c.AssignedToUserId = req.UserId;
            if (c.Status == ComplaintStatus.Open && req.UserId is not null) c.Status = ComplaintStatus.InProgress;
            await db.SaveChangesAsync();
            return Results.Ok((await DtosAsync(db, [c], clock.GetUtcNow()))[0]);
        });

        // Put it right: what was done, and anything given back. Wallet credit and gift cards are booked to 6130 Complaint goodwill.
        g.MapPost("/{id:int}/resolve", async (int outletId, int id, ResolveComplaint req, AppDb db, ClaimsPrincipal user, HttpContext http, ISmsSender sms,
            IConfiguration cfg, Settings settings, TimeProvider clock) =>
        {
            if (!CanManage(user)) return Results.Forbid();
            var c = await db.Complaints.Include(x => x.Notes).SingleOrDefaultAsync(x => x.Id == id && x.OutletId == outletId);
            var o = await db.Outlets.FindAsync(outletId);
            if (c is null || o is null) return Results.NotFound();
            if (c.Status is ComplaintStatus.Resolved or ComplaintStatus.Closed) return Results.Conflict("Already resolved.");
            var resolution = Clean(req.Resolution, 1000);
            if (resolution is null) return Problem("Write what you did to put it right.");
            if (!Remedies.Contains(req.Remedy)) return Problem("Pick what you gave back.");
            var amount = req.Amount is decimal a ? Math.Round(a, 2) : (decimal?)null;
            var money = req.Remedy is "Refund" or "WalletCredit" or "GiftCard";
            if (money && amount is not > 0) return Problem("Enter the amount.");
            if (!money) amount = null;
            var hq = Roles.IsHeadOffice(user.Role());
            if (req.Remedy is "WalletCredit" or "GiftCard" && amount > MaxGoodwill(settings, o.CountryCode) && !hq)
                return Problem($"Above {MaxGoodwill(settings, o.CountryCode):N0} {c.Currency} needs head office.");
            var now = clock.GetUtcNow();

            await using var tx = await db.Database.BeginTransactionAsync();
            if (req.Remedy == "WalletCredit")
            {
                if (c.Phone is null) return Problem("Wallet credit needs the customer's mobile number. Choose a gift card or refund instead.");
                var cust = await db.Customers.SingleOrDefaultAsync(x => x.CountryCode == o.CountryCode && x.Phone == c.Phone);
                if (cust is null)
                {
                    cust = new Customer { CountryCode = o.CountryCode, Phone = c.Phone, Name = c.Name, CreatedAt = now };
                    db.Customers.Add(cust);
                    await db.SaveChangesAsync();
                }
                if (cust.WalletBalance + amount!.Value > Wallets.MaxBalance(settings, o.CountryCode)) return Problem("That would take their wallet over its limit. Give a gift card instead.");
                var e = Wallets.Goodwill(db, cust, amount.Value, outletId, user.UserId(), $"Sorry about complaint {c.Code[..4]}", now);
                await db.SaveChangesAsync();
                c.WalletEntryId = e.Id;
                c.CustomerId ??= cust.Id;
            }
            GiftCard? card = null;
            if (req.Remedy == "GiftCard")
            {
                card = GiftCards.Goodwill(settings, o, amount!.Value, c.Name, c.Phone, user.FindFirstValue(Claims.DisplayName) ?? "Staff", user.UserId(), now);
                db.GiftCards.Add(card);
                await db.SaveChangesAsync();
                c.GiftCardId = card.Id;
            }
            c.Status = ComplaintStatus.Resolved; c.ResolvedAt = now; c.ResolvedByUserId = user.UserId(); c.Resolution = resolution; c.Remedy = req.Remedy; c.RemedyAmount = amount;
            c.FirstReplyAt ??= now;
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            http.AuditNote($"complaint {c.Id} {req.Remedy} {amount}");

            var given = req.Remedy switch
            {
                "WalletCredit" => $" We've added {Invoicing.Money(amount!.Value)} {c.Currency} to your {Brand.Name} wallet.",
                "GiftCard" => $" Here's a {Invoicing.Money(amount!.Value)} {c.Currency} gift card: code {card!.Code}.",
                "Refund" => $" Your refund of {Invoicing.Money(amount!.Value)} {c.Currency} is on its way.",
                _ => "",
            };
            await TextAsync(db, sms, cfg, o, c, $"we've sorted your complaint.{given} Tell us if you're happy:", now);
            return Results.Ok((await DtosAsync(db, [c], now))[0]);
        });

        // ---- Head office ----
        app.MapGet("/api/complaints", async (int? days, int? outletId, AppDb db, TimeProvider clock) =>
        {
            var now = clock.GetUtcNow();
            var span = days is > 0 and <= 365 ? days.Value : 30;
            var since = now.AddDays(-span);
            var outlets = await db.Outlets.OrderBy(o => o.CountryCode).ThenBy(o => o.Name).ToListAsync();
            var list = await db.Complaints.Include(c => c.Notes).Where(c => (outletId == null || c.OutletId == outletId)
                && (c.CreatedAt >= since || c.Status == ComplaintStatus.Open || c.Status == ComplaintStatus.InProgress)).ToListAsync();
            var dtos = await DtosAsync(db, list, now);
            bool Live(ComplaintDto d) => d.Status is "Open" or "InProgress";
            decimal Inr(ComplaintDto d) => d.Remedy is "WalletCredit" or "GiftCard" && d.RemedyAmount is decimal v
                ? Billing.ToInr(Countries.Get(outlets.First(o => o.Id == d.OutletId).CountryCode), v) : 0;
            int? Pct(int part, int all) => all == 0 ? null : (int)Math.Round(100.0 * part / all);
            double? Avg(IEnumerable<ComplaintDto> done) => done.Any() ? Math.Round(done.Average(d => (d.ResolvedAt!.Value - d.CreatedAt).TotalHours), 1) : null;
            var period = dtos.Where(d => d.CreatedAt >= since).ToList();
            var done = period.Where(d => d.ResolvedAt is not null).ToList();
            var rows = outlets.Where(o => outletId == null || o.Id == outletId).Select(o =>
            {
                var mine = dtos.Where(d => d.OutletId == o.Id).ToList();
                var p = mine.Where(d => d.CreatedAt >= since).ToList();
                var r = p.Where(d => d.ResolvedAt is not null).ToList();
                var rated = p.Where(d => d.Satisfied is not null).ToList();
                return new ComplaintOutletRow(o.Id, o.Name, mine.Count(Live), mine.Count(d => Live(d) && d.Overdue), p.Count, r.Count, Avg(r),
                    Pct(r.Count(d => !d.Overdue), r.Count), Pct(rated.Count(d => d.Satisfied == true), rated.Count), p.Sum(Inr));
            }).ToList();
            var ratedAll = period.Where(d => d.Satisfied is not null).ToList();
            var items = dtos.OrderByDescending(Live).ThenByDescending(d => Live(d) && d.Overdue).ThenByDescending(d => d.CreatedAt).Take(200).ToList();
            return Results.Ok(new ComplaintOverview(rows, period.GroupBy(d => d.Category).OrderByDescending(x => x.Count()).Select(x => new CategoryCount(x.Key, x.Count())).ToList(),
                items, dtos.Count(Live), dtos.Count(d => Live(d) && d.Overdue), period.Count, Pct(done.Count(d => !d.Overdue), done.Count),
                Pct(ratedAll.Count(d => d.Satisfied == true), ratedAll.Count), Avg(done), period.Sum(Inr), span));
        }).RequireAuthorization(Access.HeadOfficePolicy).WithTags("Complaints");
    }
}
