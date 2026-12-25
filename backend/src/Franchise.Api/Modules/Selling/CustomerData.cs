using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Selling;

public record CustomerDataRequest(string Country, string Phone);
public record ErasedDto(int Orders, int Deliveries, int Bookings, int Other, string Kept);

/// <summary>
/// A customer's right to see what's held about them, and to have it removed. Everything is found by their mobile number.
/// Removing replaces names, numbers, addresses and notes; sales figures stay, and so do issued tax invoices, which the law says to keep.
/// </summary>
public static class CustomerData
{
    const string Gone = "Removed";
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    /// <summary>A number stored as typed or with the country code still ends with the ten digits.</summary>
    static string Pattern(string phone) => "%" + phone;

    static async Task<object> CollectAsync(AppDb db, string country, string phone)
    {
        var like = Pattern(phone);
        var outlets = await db.Outlets.Where(o => o.CountryCode == country).ToDictionaryAsync(o => o.Id, o => o.Name);
        var ids = outlets.Keys.ToList();
        var member = await db.Customers.SingleOrDefaultAsync(c => c.CountryCode == country && c.Phone == phone);
        var account = await db.CustomerAccounts.Include(a => a.Addresses).SingleOrDefaultAsync(a => a.CountryCode == country && a.Phone == phone);
        int memberId = member?.Id ?? -1, accountId = account?.Id ?? -1;
        var orders = await db.Orders.Include(o => o.Lines).Where(o => ids.Contains(o.OutletId)
            && (o.CustomerId == memberId || o.AccountId == accountId || o.ContactPhone != null && EF.Functions.Like(o.ContactPhone, like))).OrderBy(o => o.CreatedAt).ToListAsync();
        var khata = await db.CreditAccounts.Where(a => ids.Contains(a.OutletId) && a.Phone == phone).ToListAsync();
        var khataIds = khata.Select(a => a.Id).ToList();
        var entries = await db.CreditEntries.Where(e => khataIds.Contains(e.AccountId)).OrderBy(e => e.Id).ToListAsync();
        return new
        {
            phone, country,
            loyalty = member is null ? null : new { member.Name, member.Points, member.Visits, member.WalletBalance, member.CreatedAt, member.LastVisitAt, member.MarketingOptIn,
                member.Allergies, member.Preferences, member.Vip, member.GuestNote },
            points = await db.LoyaltyEntries.Where(e => e.CustomerId == memberId).OrderBy(e => e.Id).Select(e => new { e.CreatedAt, e.Points, e.Reason }).ToListAsync(),
            wallet = await db.WalletEntries.Where(e => e.CustomerId == memberId).OrderBy(e => e.Id).Select(e => new { e.At, e.Kind, e.Amount, e.BalanceAfter, e.Currency, e.Note }).ToListAsync(),
            websiteAccount = account is null ? null : new { account.Name, account.CreatedAt, addresses = account.Addresses.Select(a => new { a.Label, a.Address, a.Note, a.Latitude, a.Longitude }) },
            khata = khata.Select(a => new { outlet = outlets[a.OutletId], a.Name, a.Note, a.Limit, a.Balance,
                entries = entries.Where(e => e.AccountId == a.Id).Select(e => new { e.At, e.Kind, e.Amount, e.BalanceAfter, e.Method, e.Note }) }),
            orders = orders.Select(o => new { outlet = outlets[o.OutletId], o.Number, o.CreatedAt, o.Total, o.Currency, o.PaymentMethod, o.ContactName, o.Note, items = o.Lines.Select(l => new { l.Name, l.Quantity }) }),
            deliveries = await db.DeliveryJobs.Where(j => ids.Contains(j.OutletId) && EF.Functions.Like(j.Phone, like)).Select(j => new { j.CreatedAt, j.CustomerName, j.Address, j.Note, j.Latitude, j.Longitude }).ToListAsync(),
            bookings = await db.Reservations.Where(r => ids.Contains(r.OutletId) && EF.Functions.Like(r.Phone, like)).Select(r => new { r.At, r.Name, r.PartySize, r.Note }).ToListAsync(),
            waitingList = await db.WaitList.Where(w => ids.Contains(w.OutletId) && w.Phone != null && EF.Functions.Like(w.Phone, like)).Select(w => new { w.AddedAt, w.Name, w.PartySize }).ToListAsync(),
            catering = await db.CateringOrders.Where(c => ids.Contains(c.OutletId) && EF.Functions.Like(c.Phone, like)).Select(c => new { c.EventDate, c.CustomerName, c.Email, c.Company, c.Address, c.Notes, c.Total }).ToListAsync(),
            complaints = await db.Complaints.Where(c => ids.Contains(c.OutletId) && (c.CustomerId == memberId || c.Phone != null && EF.Functions.Like(c.Phone, like))).Select(c => new { c.CreatedAt, c.Name, c.Category, c.Details, c.Resolution }).ToListAsync(),
            giftCardsBought = await db.GiftCardPurchases.Where(p => ids.Contains(p.OutletId) && EF.Functions.Like(p.BuyerPhone, like)).Select(p => new { p.CreatedAt, p.Amount, p.BuyerName, p.RecipientName, p.Message }).ToListAsync(),
            hotel = await GuestRegister.CollectAsync(db, ids, phone),
            messages = await db.AlertLogs.Where(a => ids.Contains(a.OutletId) && EF.Functions.Like(a.To, like)).Select(a => new { a.At, a.Channel, a.Sent }).ToListAsync(),
        };
    }

    /// <summary>Why this person's data can't be removed yet: money is owed one way or the other, or an order is still going.</summary>
    static async Task<string?> BlockedAsync(AppDb db, string country, string phone)
    {
        var like = Pattern(phone);
        var ids = await db.Outlets.Where(o => o.CountryCode == country).Select(o => o.Id).ToListAsync();
        var member = await db.Customers.SingleOrDefaultAsync(c => c.CountryCode == country && c.Phone == phone);
        if (member is { WalletBalance: not 0 }) return $"Their wallet still holds {Invoicing.Money(member.WalletBalance)}. Settle that first.";
        if (await db.CreditAccounts.Where(a => ids.Contains(a.OutletId) && a.Phone == phone && a.Balance != 0).Select(a => (decimal?)a.Balance).FirstOrDefaultAsync() is decimal b)
            return $"Their khata isn't settled ({Invoicing.Money(b)}). Settle or write it off first.";
        if (await db.DeliveryJobs.AnyAsync(j => ids.Contains(j.OutletId) && EF.Functions.Like(j.Phone, like) && j.Status != DeliveryStatus.Delivered && j.Status != DeliveryStatus.Failed
            && j.Order!.Status != OrderStatus.Cancelled)) return "A delivery to them is still going. Try again when it's done.";
        if (await db.CateringOrders.AnyAsync(c => ids.Contains(c.OutletId) && EF.Functions.Like(c.Phone, like) && c.Status != CateringStatus.Closed && c.Status != CateringStatus.Cancelled))
            return "They have a catering order that isn't closed. Close or cancel it first.";
        if (await GuestRegister.StayingAsync(db, ids, phone)) return "They have a hotel booking or are staying now. Try again after they check out.";
        return null;
    }

    static async Task<ErasedDto> EraseAsync(AppDb db, string country, string phone)
    {
        var like = Pattern(phone);
        var ids = await db.Outlets.Where(o => o.CountryCode == country).Select(o => o.Id).ToListAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var member = await db.Customers.SingleOrDefaultAsync(c => c.CountryCode == country && c.Phone == phone);
        var account = await db.CustomerAccounts.SingleOrDefaultAsync(a => a.CountryCode == country && a.Phone == phone);
        int memberId = member?.Id ?? -1, accountId = account?.Id ?? -1;

        var orders = await db.Orders.Where(o => ids.Contains(o.OutletId) && (o.CustomerId == memberId || o.AccountId == accountId || o.ContactPhone != null && EF.Functions.Like(o.ContactPhone, like)))
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.ContactName, (string?)null).SetProperty(o => o.ContactPhone, (string?)null).SetProperty(o => o.AccountId, (int?)null).SetProperty(o => o.Note, (string?)null));
        var deliveries = await db.DeliveryJobs.Where(j => ids.Contains(j.OutletId) && EF.Functions.Like(j.Phone, like))
            .ExecuteUpdateAsync(s => s.SetProperty(j => j.CustomerName, (string?)null).SetProperty(j => j.Phone, "").SetProperty(j => j.Address, Gone).SetProperty(j => j.Note, (string?)null).SetProperty(j => j.AwayReason, (string?)null)
                .SetProperty(j => j.Latitude, (double?)null).SetProperty(j => j.Longitude, (double?)null));
        var bookings = await db.Reservations.Where(r => ids.Contains(r.OutletId) && EF.Functions.Like(r.Phone, like))
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Name, Gone).SetProperty(r => r.Phone, "").SetProperty(r => r.Note, (string?)null));
        bookings += await db.WaitList.Where(w => ids.Contains(w.OutletId) && w.Phone != null && EF.Functions.Like(w.Phone, like))
            .ExecuteUpdateAsync(s => s.SetProperty(w => w.Name, Gone).SetProperty(w => w.Phone, (string?)null));
        var other = await db.CateringOrders.Where(c => ids.Contains(c.OutletId) && EF.Functions.Like(c.Phone, like))
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.CustomerName, Gone).SetProperty(c => c.Phone, "").SetProperty(c => c.Email, (string?)null).SetProperty(c => c.Company, (string?)null)
                .SetProperty(c => c.Address, (string?)null).SetProperty(c => c.Notes, (string?)null));
        var complaints = await db.Complaints.Include(c => c.Notes).Where(c => ids.Contains(c.OutletId) && (c.CustomerId == memberId || c.Phone != null && EF.Functions.Like(c.Phone, like))).ToListAsync();
        foreach (var c in complaints)
        {
            (c.Name, c.Phone, c.CustomerId, c.Details) = (Gone, null, null, Gone);
            foreach (var n in c.Notes) (n.Text, n.Author) = (Gone, n.FromCustomer ? null : n.Author);
        }
        other += complaints.Count;
        bookings += await GuestRegister.ForgetAsync(db, ids, phone, Gone);
        other += await db.GiftCardPurchases.Where(p => ids.Contains(p.OutletId) && EF.Functions.Like(p.BuyerPhone, like))
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.BuyerName, Gone).SetProperty(p => p.BuyerPhone, "").SetProperty(p => p.Message, (string?)null));
        other += await db.GiftCardPurchases.Where(p => ids.Contains(p.OutletId) && p.RecipientPhone != null && EF.Functions.Like(p.RecipientPhone, like))
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.RecipientName, (string?)null).SetProperty(p => p.RecipientPhone, (string?)null).SetProperty(p => p.Message, (string?)null));
        other += await db.AlertLogs.Where(a => ids.Contains(a.OutletId) && EF.Functions.Like(a.To, like)).ExecuteUpdateAsync(s => s.SetProperty(a => a.To, "").SetProperty(a => a.Text, Gone));
        other += await db.CampaignMessages.Where(m => m.CustomerId == memberId).ExecuteDeleteAsync();
        foreach (var a in await db.CreditAccounts.Where(a => ids.Contains(a.OutletId) && a.Phone == phone).ToListAsync())
        {
            (a.Name, a.Phone, a.Note, a.Active) = (Gone, $"x{a.Id}", null, false);
            other++;
        }
        await db.PhoneCodes.Where(c => c.CountryCode == country && c.Phone == phone).ExecuteDeleteAsync();
        if (account is not null)
        {
            await db.CustomerSessions.Where(s => s.AccountId == account.Id).ExecuteDeleteAsync();
            db.CustomerAccounts.Remove(account); // saved addresses go with it
            other++;
        }
        if (member is not null)
        {
            // The row stays, without the person, because visits, points and wallet lines in the books point at it.
            (member.Name, member.Phone, member.Allergies, member.Preferences, member.GuestNote, member.Vip) = (null, $"x{member.Id}", null, null, null, false);
            (member.MarketingOptIn, member.StopToken, member.Points, member.WalletCodeHash) = (false, null, 0, null);
            other++;
        }
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new ErasedDto(orders, deliveries, bookings, other,
            "Sales figures stay without the person's details. Tax invoices already issued to them are kept, because tax law requires it, and so is the hotel guest register, which hotels must keep. Backups made before today still hold the old details until they are replaced.");
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        // Head office only: a customer can be known at several outlets. POST keeps the number out of web addresses and logs.
        var g = app.MapGroup("/api/privacy/customers").WithTags("Data").RequireAuthorization(Access.HeadOfficePolicy);

        static (string? Phone, IResult? Error) Read(CustomerDataRequest req)
        {
            var phone = Countries.All.ContainsKey(req.Country ?? "") ? Loyalty.NormalizePhone(req.Country!, req.Phone) : null;
            return phone is null ? (null, Results.BadRequest("Enter a valid mobile number for that country.")) : (phone, null);
        }

        g.MapPost("/export", async (CustomerDataRequest req, AppDb db) =>
        {
            var (phone, error) = Read(req);
            return error ?? Results.File(JsonSerializer.SerializeToUtf8Bytes(await CollectAsync(db, req.Country, phone!), Json), "application/json", "customer-data.json");
        });

        g.MapPost("/erase", async (CustomerDataRequest req, AppDb db, HttpContext http) =>
        {
            var (phone, error) = Read(req);
            if (error is not null) return error;
            if (await BlockedAsync(db, req.Country, phone!) is { } why) return Results.Conflict(why);
            var done = await EraseAsync(db, req.Country, phone!);
            http.AuditNote($"{done.Orders} orders, {done.Deliveries} deliveries, {done.Bookings} bookings, {done.Other} other records");
            return Results.Ok(done);
        });
    }
}
