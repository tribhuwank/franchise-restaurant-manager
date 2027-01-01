using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Franchise.Api.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Franchise.Api.Modules.Selling;

public record RegisterCustomer(string CountryCode, string Phone, string Name, string Password);
/// <param name="Password">Only to keep an account made on this number before numbers were checked.</param>
/// <param name="StartFresh">Replace that older account with a new one instead.</param>
public record SignInWithCode(string CountryCode, string Phone, string Code, string? Name = null, string? Password = null, bool StartFresh = false);
/// <param name="Need">What to ask before the sign-in can finish: "name" for a new customer, "password" for an older account that never proved this number.</param>
public record SignInDto(string? Need, CustomerSessionDto? Session);
public record VerifyPhone(string Code);
public record CustomerLogin(string CountryCode, string Phone, string Password);
public record AddressDto(int Id, string Label, string Address, string? Note, double? Latitude, double? Longitude);
public record SaveAddress(string Label, string Address, string? Note, double? Latitude, double? Longitude);
public record AccountDto(int Id, string CountryCode, string Phone, string Name, IReadOnlyList<AddressDto> Addresses, bool PhoneVerified, bool HasPassword);
public record CustomerSessionDto(string Token, DateTimeOffset ExpiresAt, AccountDto Account);
public record PastOrder(string Code, int OutletId, string OutletName, int Number, string Type, string Status, decimal Total, string Currency,
    DateTimeOffset CreatedAt, IReadOnlyList<OrderLineDto> Lines, int? Food, bool Delivered);
public record DeleteAccount(string? Password = null, string? Code = null);
public record ClaimOrder(string Code);
public record RateOrder(int Food, int? Rider, string? Comment);
public record RatingDto(int Food, int? Rider, string? Comment);
public record OutletRating(int OutletId, string Outlet, double Food, int Ratings);
public record RiderRating(int RiderId, string Rider, int OutletId, double Stars, int Ratings);
public record RatingComment(DateTimeOffset At, string Outlet, int OrderNumber, int Food, int? Rider, string? RiderName, string Comment);
public record RatingsReport(DateOnly From, DateOnly To, IReadOnlyList<OutletRating> Outlets, IReadOnlyList<RiderRating> Riders, IReadOnlyList<RatingComment> Comments);

/// <summary>
/// Customer accounts on the ordering website and in the customer app: saved addresses, past orders and ratings. Customers sign in with
/// their mobile number and a code texted to it (PhoneCheck). A password is only for when no text can be sent, so nobody is locked out.
/// An account made that way, or before codes, is unchecked. So an account only ever shows orders placed while signed in, or claimed with the order's own tracking link, and
/// an unchecked one has no wallet: knowing a phone number doesn't reveal anyone's orders, addresses or money.
/// </summary>
public static class Customers
{
    public const string Header = "X-Customer-Token";
    public static readonly TimeSpan SessionLife = TimeSpan.FromDays(90);
    public const int MaxAddresses = 10;

    static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    /// <summary>The signed-in customer, from the token header, or null.</summary>
    public static async Task<CustomerAccount?> CurrentAsync(HttpContext http, AppDb db, DateTimeOffset now)
    {
        var token = http.Request.Headers[Header].FirstOrDefault();
        if (string.IsNullOrEmpty(token) || token.Length > 100) return null;
        var hash = Hash(token);
        var s = await db.CustomerSessions.SingleOrDefaultAsync(x => x.TokenHash == hash && x.ExpiresAt > now);
        return s is null ? null : await db.CustomerAccounts.Include(a => a.Addresses).SingleOrDefaultAsync(a => a.Id == s.AccountId);
    }

    static AccountDto ToDto(CustomerAccount a) => new(a.Id, a.CountryCode, a.Phone, a.Name,
        a.Addresses.OrderBy(x => x.Id).Select(x => new AddressDto(x.Id, x.Label, x.Address, x.Note, x.Latitude, x.Longitude)).ToList(), a.PhoneVerifiedAt is not null, a.PasswordHash != "");

    static async Task<CustomerSessionDto> StartAsync(AppDb db, CustomerAccount a, DateTimeOffset now)
    {
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var s = new CustomerSession { AccountId = a.Id, TokenHash = Hash(token), CreatedAt = now, ExpiresAt = now + SessionLife };
        db.CustomerSessions.Add(s);
        // Old expired sessions go as new ones come.
        await db.CustomerSessions.Where(x => x.AccountId == a.Id && x.ExpiresAt <= now).ExecuteDeleteAsync();
        await db.SaveChangesAsync();
        return new CustomerSessionDto(token, s.ExpiresAt, ToDto(a));
    }

    static IResult Problem(string key, string message) => Results.ValidationProblem(new Dictionary<string, string[]> { [key] = [message] });
    static string? Clean(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim()[..Math.Min(s.Trim().Length, max)];

    /// <summary>Refuses a wrong password for a known account and counts it towards the lock; null when it's right.</summary>
    static async Task<IResult?> WrongPasswordAsync(AppDb db, IPasswordHasher<CustomerAccount> hasher, CustomerAccount a, string? password, DateTimeOffset now)
    {
        if (a.LockedUntil > now) return Results.Problem("Too many wrong passwords. Try again in 15 minutes.", statusCode: StatusCodes.Status429TooManyRequests);
        if (hasher.VerifyHashedPassword(a, a.PasswordHash, password ?? "") != PasswordVerificationResult.Failed) return null;
        int failed = a.FailedLogins; DateTimeOffset? until = a.LockedUntil;
        Passwords.Failed(ref failed, ref until, now);
        (a.FailedLogins, a.LockedUntil) = (failed, until);
        await db.SaveChangesAsync();
        return Problem("password", "That password isn't right.");
    }

    const string Taken = "This number already has an account. Sign in instead.";
    const string UseCode = "Sign in with the code we text to your number.";
    const string WrongCode = "That code is wrong or has run out. Check it, or ask for a new one.";

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/shop/account").WithTags("Shop accounts").AllowAnonymous();

        // Texts a code to the number, to sign in or up. It never says whether the number has an account.
        g.MapPost("/code", async (AskPhoneCode req, AppDb db, ISmsSender sms, IConfiguration cfg, TimeProvider clock) =>
        {
            if (!Countries.All.ContainsKey(req.CountryCode ?? "")) return Problem("country", "Choose Nepal or India.");
            var c = Countries.Get(req.CountryCode!);
            var phone = Loyalty.NormalizePhone(c.Code, req.Phone);
            if (phone is null) return Problem("phone", $"Enter a {c.Name} mobile number.");
            return Results.Ok(await PhoneCheck.SendAsync(db, sms, cfg, c.Code, phone, req.App, clock.GetUtcNow()));
        }).RequireRateLimiting(AuthEndpoints.LoginRateLimit);

        // Signs in or up with the texted code. The code is used up only once nothing more has to be asked. A code allows five guesses, so this
        // has the shop's wider limit: many phones share one address on mobile data or a restaurant's wifi.
        g.MapPost("/sign-in", async (SignInWithCode req, AppDb db, IPasswordHasher<CustomerAccount> hasher, TimeProvider clock) =>
        {
            if (!Countries.All.ContainsKey(req.CountryCode ?? "")) return Problem("country", "Choose Nepal or India.");
            var c = Countries.Get(req.CountryCode!);
            var phone = Loyalty.NormalizePhone(c.Code, req.Phone);
            if (phone is null) return Problem("phone", $"Enter a {c.Name} mobile number.");
            var now = clock.GetUtcNow();
            if (!await PhoneCheck.MatchesAsync(db, c.Code, phone, req.Code, now)) return Problem("code", WrongCode);
            var a = await db.CustomerAccounts.Include(x => x.Addresses).SingleOrDefaultAsync(x => x.CountryCode == c.Code && x.Phone == phone);

            // An account that never proved this number may be a stranger's. Its password shows it's the same person; otherwise they start clean.
            var older = a is { PhoneVerifiedAt: null } ? a : null;
            if (older is not null && !req.StartFresh)
            {
                if (string.IsNullOrEmpty(req.Password)) return Results.Ok(new SignInDto("password", null));
                if (await WrongPasswordAsync(db, hasher, older, req.Password, now) is { } refused) return refused;
            }
            var name = Clean(req.Name, 80);
            var isNew = a is null || older is not null && req.StartFresh;
            if (isNew && name is null) return Results.Ok(new SignInDto("name", null));
            if (isNew && name!.Length < 2) return Problem("name", "Enter your name.");
            if (!await PhoneCheck.UseAsync(db, c.Code, phone, req.Code, now)) return Problem("code", WrongCode);

            await using var tx = await db.Database.BeginTransactionAsync();
            if (isNew)
            {
                if (older is not null)
                {
                    await db.Orders.Where(o => o.AccountId == older.Id).ExecuteUpdateAsync(s => s.SetProperty(o => o.AccountId, (int?)null));
                    await db.CustomerSessions.Where(s => s.AccountId == older.Id).ExecuteDeleteAsync();
                    db.CustomerAccounts.Remove(older);
                    await db.SaveChangesAsync();
                }
                a = new CustomerAccount { CountryCode = c.Code, Phone = phone, Name = name!, PasswordHash = "", CreatedAt = now };
                db.CustomerAccounts.Add(a);
            }
            a!.PhoneVerifiedAt ??= now;
            (a.FailedLogins, a.LockedUntil) = (0, null);
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }) { return Results.Conflict(Taken); }
            var session = await StartAsync(db, a, now);
            await tx.CommitAsync();
            return Results.Ok(new SignInDto(null, session));
        }).RequireRateLimiting(Shop.RateLimit);

        g.MapPost("/verify", async (VerifyPhone req, HttpContext http, AppDb db, TimeProvider clock) =>
        {
            var now = clock.GetUtcNow();
            var a = await CurrentAsync(http, db, now);
            if (a is null) return Results.Unauthorized();
            if (a.PhoneVerifiedAt is not null) return Results.Ok(ToDto(a));
            if (!await PhoneCheck.UseAsync(db, a.CountryCode, a.Phone, req.Code, now)) return Problem("code", WrongCode);
            a.PhoneVerifiedAt = now;
            await db.SaveChangesAsync();
            return Results.Ok(ToDto(a));
        }).RequireRateLimiting(AuthEndpoints.LoginRateLimit);

        // Only while no text can be sent: signing up with a password. The account stays unchecked.
        g.MapPost("/register", async (RegisterCustomer req, AppDb db, IPasswordHasher<CustomerAccount> hasher, TimeProvider clock) =>
        {
            if (!Countries.All.ContainsKey(req.CountryCode ?? "")) return Problem("country", "Choose Nepal or India.");
            var c = Countries.Get(req.CountryCode!);
            var phone = Loyalty.NormalizePhone(c.Code, req.Phone);
            if (phone is null) return Problem("phone", $"Enter a {c.Name} mobile number.");
            var name = Clean(req.Name, 80);
            if (name is null || name.Length < 2) return Problem("name", "Enter your name.");
            if ((req.Password ?? "").Length < 8) return Problem("password", "Choose a password of 8 or more characters.");
            var now = clock.GetUtcNow();
            if (await db.CustomerAccounts.AnyAsync(a => a.CountryCode == c.Code && a.Phone == phone)) return Results.Conflict(Taken);
            if (await PhoneCheck.NeededAsync(db, c.Code, phone, now)) return Problem("code", UseCode);
            var a = new CustomerAccount { CountryCode = c.Code, Phone = phone, Name = name, PasswordHash = "", CreatedAt = now };
            a.PasswordHash = hasher.HashPassword(a, req.Password!);
            db.CustomerAccounts.Add(a);
            // The same number can sign up on another device after the check above.
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }) { return Results.Conflict(Taken); }
            return Results.Ok(await StartAsync(db, a, now));
        }).RequireRateLimiting(AuthEndpoints.LoginRateLimit);

        g.MapPost("/login", async (CustomerLogin req, AppDb db, IPasswordHasher<CustomerAccount> hasher, TimeProvider clock) =>
        {
            var now = clock.GetUtcNow();
            var phone = Countries.All.ContainsKey(req.CountryCode ?? "") ? Loyalty.NormalizePhone(req.CountryCode!, req.Phone) : null;
            if (phone is not null && await PhoneCheck.NeededAsync(db, req.CountryCode!, phone, now)) return Problem("code", UseCode);
            var a = phone is null ? null : await db.CustomerAccounts.Include(x => x.Addresses).SingleOrDefaultAsync(x => x.CountryCode == req.CountryCode && x.Phone == phone);
            var wrong = Results.Problem("That number and password don't match.", statusCode: StatusCodes.Status401Unauthorized);
            if (a is null)
            {
                hasher.VerifyHashedPassword(new CustomerAccount { CountryCode = "", Phone = "", Name = "", PasswordHash = "" }, Passwords.DummyHash, req.Password ?? "");
                return wrong;
            }
            if (a.LockedUntil > now)
                return Results.Problem("Too many wrong passwords. Try again in 15 minutes.", statusCode: StatusCodes.Status429TooManyRequests);
            if (hasher.VerifyHashedPassword(a, a.PasswordHash, req.Password ?? "") == PasswordVerificationResult.Failed)
            {
                int failed = a.FailedLogins; DateTimeOffset? until = a.LockedUntil;
                Passwords.Failed(ref failed, ref until, now);
                (a.FailedLogins, a.LockedUntil) = (failed, until);
                await db.SaveChangesAsync();
                return wrong;
            }
            if (a.FailedLogins > 0 || a.LockedUntil is not null) { a.FailedLogins = 0; a.LockedUntil = null; }
            return Results.Ok(await StartAsync(db, a, now));
        }).RequireRateLimiting(AuthEndpoints.LoginRateLimit);

        g.MapPost("/logout", async (HttpContext http, AppDb db) =>
        {
            var token = http.Request.Headers[Header].FirstOrDefault();
            if (!string.IsNullOrEmpty(token)) await db.CustomerSessions.Where(s => s.TokenHash == Hash(token)).ExecuteDeleteAsync();
            return Results.NoContent();
        });

        // The customer deletes their own account (app stores require it). Only what belongs to the account goes, not everything under
        // the number: an account may be unchecked, so it doesn't always prove its number. Head office can remove the rest (CustomerData).
        g.MapPost("/delete", async (DeleteAccount req, HttpContext http, AppDb db, IPasswordHasher<CustomerAccount> hasher, TimeProvider clock) =>
        {
            var now = clock.GetUtcNow();
            var a = await CurrentAsync(http, db, now);
            if (a is null) return Results.Unauthorized();
            // An account made with a code has no password, so a new code confirms it.
            if (!string.IsNullOrWhiteSpace(req.Code))
            {
                if (!await PhoneCheck.UseAsync(db, a.CountryCode, a.Phone, req.Code, now)) return Problem("code", WrongCode);
            }
            else if (await WrongPasswordAsync(db, hasher, a, req.Password, now) is { } refused) return refused;
            var since = now.AddDays(-1);
            if (await db.Orders.AnyAsync(o => o.AccountId == a.Id && o.CreatedAt >= since && o.Status != OrderStatus.Cancelled && (o.Status != OrderStatus.Served
                    || db.DeliveryJobs.Any(j => j.OrderId == o.Id && j.Status != DeliveryStatus.Delivered && j.Status != DeliveryStatus.Failed))))
                return Results.Conflict("You have an order on the way. Delete your account once it's finished.");
            if (a.PhoneVerifiedAt is not null && await db.Customers.AnyAsync(c => c.CountryCode == a.CountryCode && c.Phone == a.Phone && c.WalletBalance > 0))
                return Results.Conflict("Your wallet still has money in it. Spend it first, or ask the restaurant.");

            await using var tx = await db.Database.BeginTransactionAsync();
            await db.DeliveryJobs.Where(j => db.Orders.Any(o => o.Id == j.OrderId && o.AccountId == a.Id))
                .ExecuteUpdateAsync(s => s.SetProperty(j => j.CustomerName, (string?)null).SetProperty(j => j.Phone, "").SetProperty(j => j.Address, "Removed").SetProperty(j => j.Note, (string?)null).SetProperty(j => j.AwayReason, (string?)null)
                    .SetProperty(j => j.Latitude, (double?)null).SetProperty(j => j.Longitude, (double?)null));
            // The sale itself stays for the books, without the person.
            await db.Orders.Where(o => o.AccountId == a.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.ContactName, (string?)null).SetProperty(o => o.ContactPhone, (string?)null).SetProperty(o => o.Note, (string?)null).SetProperty(o => o.AccountId, (int?)null));
            await db.CustomerSessions.Where(s => s.AccountId == a.Id).ExecuteDeleteAsync();
            db.CustomerAccounts.Remove(a); // saved addresses go with it
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Results.NoContent();
        }).RequireRateLimiting(AuthEndpoints.LoginRateLimit);

        g.MapGet("/", async (HttpContext http, AppDb db, TimeProvider clock) =>
            await CurrentAsync(http, db, clock.GetUtcNow()) is { } a ? Results.Ok(ToDto(a)) : Results.Unauthorized());

        g.MapPost("/addresses", async (SaveAddress req, HttpContext http, AppDb db, TimeProvider clock) =>
        {
            var a = await CurrentAsync(http, db, clock.GetUtcNow());
            if (a is null) return Results.Unauthorized();
            var address = Clean(req.Address, 200);
            if (address is null || address.Length < 5) return Problem("address", "Enter the address.");
            if (a.Addresses.Count >= MaxAddresses) return Problem("address", $"You can keep up to {MaxAddresses} addresses. Remove one first.");
            var geo = Geo.Valid(req.Latitude, req.Longitude);
            a.Addresses.Add(new SavedAddress { Label = Clean(req.Label, 30) ?? "Home", Address = address, Note = Clean(req.Note, 200),
                Latitude = geo ? req.Latitude : null, Longitude = geo ? req.Longitude : null });
            await db.SaveChangesAsync();
            return Results.Ok(ToDto(a));
        });

        g.MapDelete("/addresses/{id:int}", async (int id, HttpContext http, AppDb db, TimeProvider clock) =>
        {
            var a = await CurrentAsync(http, db, clock.GetUtcNow());
            if (a is null) return Results.Unauthorized();
            var x = a.Addresses.SingleOrDefault(x => x.Id == id);
            if (x is null) return Results.NotFound();
            a.Addresses.Remove(x);
            db.SavedAddresses.Remove(x);
            await db.SaveChangesAsync();
            return Results.Ok(ToDto(a));
        });

        g.MapGet("/orders", async (HttpContext http, AppDb db, TimeProvider clock) =>
        {
            var a = await CurrentAsync(http, db, clock.GetUtcNow());
            if (a is null) return Results.Unauthorized();
            var orders = await db.Orders.Include(o => o.Lines).Where(o => o.AccountId == a.Id && o.TrackingCode != null)
                .OrderByDescending(o => o.CreatedAt).Take(50).ToListAsync();
            var ids = orders.Select(o => o.Id).ToList();
            var outlets = await db.Outlets.ToDictionaryAsync(o => o.Id, o => o.Name);
            var rated = await db.OrderRatings.Where(r => ids.Contains(r.OrderId)).ToDictionaryAsync(r => r.OrderId, r => r.Food);
            var delivered = await db.DeliveryJobs.Where(j => ids.Contains(j.OrderId) && j.Status == DeliveryStatus.Delivered).Select(j => j.OrderId).ToListAsync();
            return Results.Ok(orders.Select(o => new PastOrder(o.TrackingCode!, o.OutletId, outlets[o.OutletId], o.Number, o.Type == OrderType.Delivery ? "Delivery" : "Pickup",
                o.Status.ToString(), o.Total, o.Currency, o.CreatedAt, o.Lines.Select(l => new OrderLineDto(l.MenuItemId, l.Name, l.Quantity, l.UnitPrice)).ToList(),
                rated.TryGetValue(o.Id, out var f) ? f : null, delivered.Contains(o.Id))));
        });

        // An order placed before signing up, proven by its tracking link and the account's phone number.
        g.MapPost("/claim", async (ClaimOrder req, HttpContext http, AppDb db, TimeProvider clock) =>
        {
            var a = await CurrentAsync(http, db, clock.GetUtcNow());
            if (a is null) return Results.Unauthorized();
            var code = (req.Code ?? "").Trim().Split('/').Last();
            var o = code.Length is > 0 and <= 16 ? await db.Orders.SingleOrDefaultAsync(x => x.TrackingCode == code) : null;
            var job = o is null ? null : await db.DeliveryJobs.SingleOrDefaultAsync(j => j.OrderId == o.Id);
            if (o is null || (o.ContactPhone ?? job?.Phone) != a.Phone) return Problem("code", "We couldn't find an order with that link for your number.");
            if (o.AccountId is not null && o.AccountId != a.Id) return Problem("code", "That order is already in another account.");
            o.AccountId = a.Id;
            await db.SaveChangesAsync();
            return Results.NoContent();
        }).RequireRateLimiting(Shop.RateLimit);

        // Stars for a finished order, once, from whoever has the tracking link.
        app.MapPost("/api/shop/track/{code}/rate", async (string code, RateOrder req, AppDb db, Settings settings, TimeProvider clock) =>
        {
            if (code.Length is 0 or > 16) return Results.NotFound();
            var o = await db.Orders.SingleOrDefaultAsync(x => x.TrackingCode == code);
            if (o is null) return Results.NotFound();
            var job = await db.DeliveryJobs.SingleOrDefaultAsync(j => j.OrderId == o.Id);
            var finished = job is null ? o.Status == OrderStatus.Served : job.Status == DeliveryStatus.Delivered;
            if (!finished) return Results.Conflict("You can rate the order once you have it.");
            if (await db.OrderRatings.AnyAsync(r => r.OrderId == o.Id)) return Results.Conflict("Thanks, this order is already rated.");
            if (req.Food is < 1 or > 5 || req.Rider is < 1 or > 5) return Problem("stars", "Give 1 to 5 stars.");
            db.OrderRatings.Add(new OrderRating
            {
                OrderId = o.Id, OutletId = o.OutletId, Food = req.Food, Rider = job is null ? null : req.Rider, RiderId = job is null || req.Rider is null ? null : job.RiderId,
                Comment = Clean(req.Comment, 500), At = clock.GetUtcNow(),
            });
            await db.SaveChangesAsync();
            await Complaints.FromRatingAsync(db, settings, o, (await db.OrderRatings.FindAsync(o.Id))!, clock.GetUtcNow());
            return Results.Ok(await Shop.TrackAsync(db, code, clock.GetUtcNow()));
        }).WithTags("Shop").AllowAnonymous().RequireRateLimiting(Shop.RateLimit);

        // Head office sees every outlet; a manager their own.
        app.In(Part.Regulars).MapGet("/api/reports/ratings", async (DateOnly? from, DateOnly? to, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var hq = Roles.IsHeadOffice(user.Role());
            if (!hq && user.Role() != Roles.Manager) return Results.Forbid();
            var end = to ?? DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
            var start = from ?? end.AddDays(-29);
            var since = new DateTimeOffset(start.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            var until = new DateTimeOffset(end.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            var mine = hq ? (int?)null : user.OutletId();
            var rows = await db.OrderRatings.Where(r => r.At >= since && r.At < until && (mine == null || r.OutletId == mine)).ToListAsync();
            var outlets = await db.Outlets.ToDictionaryAsync(o => o.Id, o => o.Name);
            var riderIds = rows.Where(r => r.RiderId != null).Select(r => r.RiderId!.Value).Distinct().ToList();
            var riders = await db.Users.Where(u => riderIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName);
            var orderIds = rows.Where(r => r.Comment != null).Select(r => r.OrderId).ToList();
            var numbers = await db.Orders.Where(o => orderIds.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => o.Number);
            return Results.Ok(new RatingsReport(start, end,
                rows.GroupBy(r => r.OutletId).Select(g => new OutletRating(g.Key, outlets[g.Key], Math.Round(g.Average(r => r.Food), 2), g.Count())).OrderBy(x => x.Outlet).ToList(),
                rows.Where(r => r.RiderId != null && r.Rider != null).GroupBy(r => r.RiderId!.Value)
                    .Select(g => new RiderRating(g.Key, riders.GetValueOrDefault(g.Key) ?? "Rider", g.First().OutletId, Math.Round(g.Average(r => r.Rider!.Value), 2), g.Count()))
                    .OrderByDescending(x => x.Stars).ToList(),
                rows.Where(r => r.Comment != null).OrderByDescending(r => r.At).Take(30)
                    .Select(r => new RatingComment(r.At, outlets[r.OutletId], numbers.GetValueOrDefault(r.OrderId), r.Food, r.Rider,
                        r.RiderId is int rid ? riders.GetValueOrDefault(rid) : null, r.Comment!)).ToList()));
        }).WithTags("Reports").RequireAuthorization();
    }
}
