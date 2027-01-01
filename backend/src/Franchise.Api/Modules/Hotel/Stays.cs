using System.Globalization;
using System.Security.Claims;
using System.Text;
using System.Text.RegularExpressions;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Hotel;

public record StayMoney(decimal Amount, string Method, string? Reference = null);
public record SaveStay(int TypeId, DateOnly Arrive, DateOnly Depart, int Adults, string GuestName, string? Phone = null, int Children = 0, int? RoomId = null, string? Email = null,
    string Source = "Walk-in", string? SourceRef = null, string Meals = "None",
    /// <summary>A price for a night other than the room type's. Only a manager can go below it.</summary>
    decimal? Rate = null, string? Note = null,
    /// <summary>Paid in advance, when the booking is made.</summary>
    StayMoney? Advance = null);
/// <param name="Consent">Staff confirm each adult sharing the room has signed the consent form.</param>
public record CheckIn(int RoomId, bool Consent = false);
public record MoveRoom(int RoomId);
public record AddExtra(string Name, decimal Price, int Quantity = 1);
public record AddDiscount(decimal Amount, string Reason);
/// <param name="Payments">What the guest pays now. Must add up to what's left to pay.</param>
/// <param name="CreditAccountId">With a payment by "Credit": the company's or agent's khata.</param>
/// <param name="GiveBackMethod">When more was paid in advance than the bill comes to: how the rest is given back.</param>
/// <param name="ExpectedTotal">The total on the screen. If a restaurant bill came in meanwhile, check-out stops so the guest sees the new one.</param>
public record CheckOut(List<StayMoney>? Payments = null, int? CreditAccountId = null, string? GiveBackMethod = null, decimal? ExpectedTotal = null,
    string? BuyerName = null, string? BuyerAddress = null, string? BuyerTaxId = null, bool FullInvoice = false);
/// <param name="Keep">How much of the advance the hotel keeps as a cancellation charge. The rest goes back.</param>
public record CancelStay(string Reason, bool NoShow = false, decimal Keep = 0, string? GiveBackMethod = null, string? BuyerName = null, string? BuyerAddress = null, string? BuyerTaxId = null);
public record RefundStay(decimal Amount, string Method, string Reason);

public record StayRow(int Id, StayStatus Status, string GuestName, string? Phone, int? RoomId, string? RoomName, int TypeId, string TypeName, DateOnly Arrive, DateOnly Depart, int Nights,
    int Adults, int Children, string Source, string Meals, decimal Rate, string Currency, string? Note,
    /// <summary>Nights so far (or all of them, for a booking), extras and food, less what's been paid.</summary>
    decimal Total, decimal Paid, decimal Due,
    /// <summary>A bill for services only, without a room.</summary>
    bool Visit = false);
public record StayLine(long? Id, StayEntryKind Kind, string Text, int Quantity, decimal Amount, DateTimeOffset? At, string? Method, string? Reference, string? By, int? OrderId, bool Voided);
public record StayDto(StayRow Stay, string? Email, string? SourceRef, DateTimeOffset? CheckedInAt, DateTimeOffset? CheckedOutAt, DateTimeOffset? ConsentAt, string? CancelReason,
    IReadOnlyList<GuestDto> Guests, IReadOnlyList<VisitorDto> Visitors, IReadOnlyList<string> Missing, IReadOnlyList<StayLine> Lines,
    /// <summary>What the bill comes to if they leave today: fewer nights than planned cost less.</summary>
    int NightsToday, decimal TotalToday,
    decimal Tax, int? BillOrderId, int? BillNumber, string? InvoiceNumber, decimal Refunded, bool TaxReady,
    /// <summary>The guest's bill as plain text, 42 characters wide, for receipt printers. Not a tax invoice.</summary>
    string Text);
public record InHouseRoom(int StayId, int RoomId, string Room, string GuestName, int Guests, DateOnly Depart, string Meals, decimal Due);

/// <summary>
/// Bookings, check-in and check-out, and the guest's bill. Restaurant bills charged to the room are ordinary sales paid by "Room" (what the
/// guest then owes the hotel, 1060); at check-out one tax invoice covers the nights, the extras and that food.
/// </summary>
public static partial class Stays
{
    public const string Method = "Room";
    public const string Ledger = "1060", Income = "4200";
    public const int MaxNights = 180;
    const decimal MaxMoney = 10_000_000m;

    public static readonly string[] Sources = ["Walk-in", "Phone", "Website", "Travel agent", "Company", "Booking.com", "Agoda", "Expedia", "Airbnb", "Other"];
    public static readonly string[] MealPlans = ["None", "Breakfast", "HalfBoard", "FullBoard"];

    [GeneratedRegex(@"^\+?[0-9][0-9 \-]{4,18}$")] internal static partial Regex PhonePattern();

    public static IReadOnlyList<string> PaymentMethods(CountryRules c) => CreditAccounts.PaymentMethods(c);

    static IResult Bad(string message) => Rooms.Bad(message);
    static string? Clean(string? s, int max) => Rooms.Clean(s, max);
    static decimal R(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    // ---- The guest's bill ----

    /// <summary>Nights to charge: at least one, and every night past the planned leaving day for a guest who is still here.</summary>
    public static int NightsOf(Stay s, DateOnly today) => Math.Max(1, (s.Status == StayStatus.InHouse ? (s.Depart > today ? s.Depart : today) : s.Depart).DayNumber - s.Arrive.DayNumber);

    internal static bool IsMoney(StayEntry e) => e.Kind is StayEntryKind.Payment or StayEntryKind.PaidBack;

    /// <summary>What the stay costs and what's been paid. Until check-out the nights aren't a line yet, so they are worked out.</summary>
    public static (decimal Total, decimal Paid) Sums(Stay s, DateOnly today)
    {
        var charged = s.Entries.Where(e => !IsMoney(e)).Sum(e => e.Amount);
        if (s.Status is StayStatus.Booked or StayStatus.InHouse) charged += NightsOf(s, today) * s.Rate;
        return (charged, -s.Entries.Where(IsMoney).Sum(e => e.Amount));
    }

    /// <summary>Rows for lists. The stays must have their entries loaded.</summary>
    public static async Task<List<StayRow>> RowsAsync(AppDb db, IReadOnlyList<Stay> stays, DateOnly today)
    {
        if (stays.Count == 0) return [];
        var outlets = stays.Select(s => s.OutletId).Distinct().ToList();
        var types = await db.RoomTypes.Where(t => outlets.Contains(t.OutletId)).ToDictionaryAsync(t => t.Id, t => t.Name);
        var rooms = await db.Rooms.Where(r => outlets.Contains(r.OutletId)).ToDictionaryAsync(r => r.Id, r => r.Name);
        return stays.Select(s =>
        {
            var (total, paid) = Sums(s, today);
            return new StayRow(s.Id, s.Status, s.GuestName, s.Phone, s.RoomId, s.RoomId is int r ? rooms[r] : null, s.TypeId ?? 0, s.TypeId is int t ? types[t] : "Services, no room", s.Arrive, s.Depart, s.Visit ? 0 : NightsOf(s, today),
                s.Adults, s.Children, s.Source, s.Meals, s.Rate, s.Currency, s.Note, total, paid, total - paid, s.Visit);
        }).ToList();
    }

    internal static StayEntry Add(AppDb db, Stay s, StayEntryKind kind, decimal amount, string? note, int? userId, DateTimeOffset now, int quantity = 1)
    {
        var e = new StayEntry { StayId = s.Id, OutletId = s.OutletId, Kind = kind, Amount = R(amount), Quantity = quantity, Note = Clean(note, 200), At = now, UserId = userId };
        db.StayEntries.Add(e);
        return e;
    }

    /// <summary>Takes a line off again by adding its opposite.</summary>
    internal static void Void(AppDb db, Stay s, StayEntry e, int? userId, DateTimeOffset now) => Add(db, s, e.Kind, -e.Amount, $"Taken off: {e.Note}", userId, now, e.Quantity).VoidsId = e.Id;

    /// <summary>One change to a guest's bill at a time, so a dinner can't be charged to a room that is being checked out. Call inside a transaction.</summary>
    internal static async Task<Stay?> LockAsync(AppDb db, int outletId, int stayId)
    {
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(9, {stayId})");
        var s = await db.Stays.Include(x => x.Entries).Include(x => x.Guests).SingleOrDefaultAsync(x => x.Id == stayId && x.OutletId == outletId);
        if (s is not null) await db.Entry(s).ReloadAsync(); // it may have been read before the lock
        return s;
    }

    // ---- For the restaurant ----

    /// <summary>Checks a restaurant bill can go to this room, and holds the stay until the caller's transaction ends.</summary>
    public static async Task<(Stay? Stay, string? Room, string? Error)> ForBillAsync(AppDb db, int outletId, int? stayId)
    {
        if (stayId is not int id) return (null, null, "Pick the guest's room.");
        var s = await LockAsync(db, outletId, id);
        if (s is null) return (null, null, "No guest with that number at this hotel.");
        if (s.Status != StayStatus.InHouse) return (null, null, $"{s.GuestName} isn't staying now. Take another payment.");
        return (s, (await db.Rooms.FindAsync(s.RoomId!.Value))!.Name, null);
    }

    /// <summary>Puts a saved restaurant bill on the guest's bill. The caller saves, inside the order's transaction.</summary>
    public static void Charge(AppDb db, Stay s, Order order, int? userId, DateTimeOffset now) =>
        Add(db, s, StayEntryKind.Food, order.Total, $"Restaurant bill #{order.Number}", userId, now).OrderId = order.Id;

    /// <summary>Why a restaurant bill charged to a room can't be refunded by itself, if it can't.</summary>
    public static async Task<string?> RefundProblemAsync(AppDb db, int stayId) =>
        await db.Stays.AnyAsync(s => s.Id == stayId && s.Status == StayStatus.InHouse) ? null
            : "This guest has checked out and paid. Give the money back from their hotel bill instead.";

    /// <summary>Takes a refunded restaurant bill (or part of one) off the guest's bill.</summary>
    public static async Task RefundAsync(AppDb db, Refund refund, int stayId, DateTimeOffset now, CancellationToken ct)
    {
        var s = await db.Stays.SingleAsync(x => x.Id == stayId, ct);
        var e = Add(db, s, StayEntryKind.FoodRefund, -refund.Amount, refund.Reason, refund.CreatedByUserId, now);
        (e.OrderId, e.RefundId) = (refund.OrderId, refund.Id);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Holds the stay while a refund of its food is made, so check-out can't bill it in between.</summary>
    public static Task HoldAsync(AppDb db, int stayId, CancellationToken ct) => db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(9, {stayId})", ct);

    /// <summary>Cash the front desk took (less cash given back) between two moments, for the drawer count.</summary>
    public static async Task<decimal> CashAsync(AppDb db, int outletId, DateTimeOffset from, DateTimeOffset until) =>
        -(await db.StayEntries.Where(e => e.OutletId == outletId && e.Method == "Cash" && (e.Kind == StayEntryKind.Payment || e.Kind == StayEntryKind.PaidBack)
            && e.At >= from && e.At < until).SumAsync(e => (decimal?)e.Amount) ?? 0);

    /// <summary>For the accounts: bills made (room income and its VAT) and money in (positive) or given back (negative) that have no journal yet.</summary>
    /// <param name="Method">How money moved, or null for a bill.</param>
    public record Posting(int OutletId, DateTimeOffset At, string Source, string Key, string Memo, string Currency, decimal Net, decimal Tax, string? Method);

    public static async Task<List<Posting>> ToPostAsync(AppDb db, CancellationToken ct)
    {
        var bills = await (from s in db.Stays join x in db.Orders.IgnoreQueryFilters() on s.BillOrderId equals x.Id
            where !db.Journals.Any(j => j.SourceKey == "stay:" + s.Id.ToString()) && s.ChargesNet + s.ChargesTax > 0
            select new Posting(s.OutletId, x.CreatedAt, "stay", "stay:" + s.Id.ToString(), "Hotel bill #" + x.Number.ToString() + ", " + s.GuestName, s.Currency, s.ChargesNet, s.ChargesTax, null)).ToListAsync(ct);
        var money = await (from e in db.StayEntries join s in db.Stays on e.StayId equals s.Id
            where (e.Kind == StayEntryKind.Payment || e.Kind == StayEntryKind.PaidBack) && !db.Journals.Any(j => j.SourceKey == "stay-money:" + e.Id.ToString())
            select new { e, s.GuestName, s.Currency }).ToListAsync(ct);
        return [.. bills, .. money.Select(x => new Posting(x.e.OutletId, x.e.At, "stay-money", $"stay-money:{x.e.Id}",
            $"{(x.e.Kind == StayEntryKind.Payment ? "Hotel payment from" : "Given back to")} {x.GuestName}, {x.e.Method}", x.Currency, -x.e.Amount, 0, x.e.Method))];
    }

    // ---- One stay ----

    /// <summary>What still has to be written down before this party can check in.</summary>
    public static List<string> Missing(Stay s, bool consentRule)
    {
        var missing = new List<string>();
        var (have, need) = (s.Guests.Count, s.Adults + s.Children);
        if (have < need) missing.Add($"Record {(need - have == 1 && need == 1 ? "the guest" : $"{need - have} more guest{(need - have == 1 ? "" : "s")}")} with an identity document.");
        var adults = s.Guests.Count(g => !g.Minor);
        foreach (var g in s.Guests.Where(g => g.Minor))
        {
            if (g.GuardianRelation is null || g.GuardianName is null) missing.Add($"{g.Name} is under 18: record the parent or guardian and how they are related.");
            else if (adults == 0 && (g.GuardianPhone is null || !g.GuardianAgreed)) missing.Add($"{g.Name} is under 18 without an adult: phone the parent or guardian, and check in only if they agree. If you can't reach them, tell the nearest police office.");
        }
        if (consentRule && Math.Max(adults, s.Adults) > 1 && s.ConsentAt is null) missing.Add("Each adult sharing the room signs the consent form.");
        return missing;
    }

    static string EntryText(StayEntry e) => e.Kind switch
    {
        StayEntryKind.Payment => $"Paid by {(e.Method == CreditAccounts.Method ? "khata" : e.Method)}",
        StayEntryKind.PaidBack => $"Given back by {e.Method}",
        StayEntryKind.FoodRefund => $"Restaurant refund: {e.Note}",
        StayEntryKind.Discount when e.VoidsId is null => $"Discount: {e.Note}",
        _ => e.Note ?? e.Kind.ToString(),
    };

    static async Task<StayDto> BuildAsync(AppDb db, Outlet o, int stayId, DateTimeOffset now)
    {
        var s = await db.Stays.AsNoTracking().Include(x => x.Entries).Include(x => x.Guests).SingleAsync(x => x.Id == stayId);
        var c = Countries.Get(o.CountryCode);
        var today = Pos.Today(c, now);
        var row = (await RowsAsync(db, [s], today))[0];
        var nightsToday = s.Status == StayStatus.InHouse ? Math.Max(1, today.DayNumber - s.Arrive.DayNumber) : row.Nights;
        var visitors = await db.StayVisitors.Where(v => v.StayId == s.Id).OrderBy(v => v.ArrivedAt).ToListAsync();
        var userIds = s.Entries.Where(e => e.UserId != null).Select(e => e.UserId!.Value).Distinct().ToList();
        var names = await db.Users.Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName);
        var voided = s.Entries.Where(e => e.VoidsId is not null).Select(e => e.VoidsId!.Value).ToHashSet();
        var lines = s.Entries.OrderBy(e => e.Id).Select(e => new StayLine(e.Id, e.Kind, EntryText(e), e.Quantity, e.Amount, e.At, e.Method, e.Reference,
            e.UserId is int u ? names.GetValueOrDefault(u) : null, e.OrderId, voided.Contains(e.Id) || e.VoidsId is not null)).ToList();
        if (!s.Visit && s.Status is StayStatus.Booked or StayStatus.InHouse)
            lines.Insert(0, new StayLine(null, StayEntryKind.Nights, NightsText(row.RoomName, row.TypeName), row.Nights, row.Nights * s.Rate, null, null, null, null, null, false));
        var bill = s.BillOrderId is int b ? await db.Orders.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.Id == b) : null;
        var invoice = s.BillOrderId is int b2 ? await db.Invoices.Where(i => i.OrderId == b2 && i.Status == InvoiceStatus.Issued).Select(i => i.Number).FirstOrDefaultAsync() : null;
        var refunded = s.BillOrderId is int b3 ? await db.Refunds.Where(r => r.OrderId == b3 && r.Status != RefundStatus.Failed).SumAsync(r => (decimal?)r.Amount) ?? 0 : 0;
        var dto = new StayDto(row, s.Email, s.SourceRef, s.CheckedInAt, s.CheckedOutAt, s.ConsentAt, s.CancelReason, s.Guests.OrderBy(g => g.Id).Select(GuestRegister.ToDto).ToList(),
            visitors.Select(GuestRegister.ToDto).ToList(), s.Status == StayStatus.Booked && !s.Visit ? Missing(s, o.HotelConsent) : [], lines,
            nightsToday, row.Total - (row.Nights - nightsToday) * s.Rate,
            bill?.Tax ?? Billing.Calculate(c, Math.Max(0, row.Total)).Tax, bill?.Id, bill?.Number, invoice, refunded, !string.IsNullOrWhiteSpace(o.TaxRegistration), "");
        return dto with { Text = ToText(dto, o, c, now) };
    }

    static string NightsText(string? room, string type) => room is null ? $"{type} room" : $"Room {room}, {type}";

    static string ToText(StayDto d, Outlet o, CountryRules c, DateTimeOffset now)
    {
        const int W = Receipts.Width;
        var sb = new StringBuilder();
        void Center(string? s) { if (!string.IsNullOrWhiteSpace(s)) sb.AppendLine(s.Length >= W ? s[..W] : s.PadLeft((W + s.Length) / 2)); }
        void Pair(string l, string v) { var room = W - v.Length - 1; sb.AppendLine((l.Length > room ? l[..room] : l).PadRight(W - v.Length) + v); }
        var rule = new string('-', W);
        var s = d.Stay;
        Center(o.LegalName ?? o.Name);
        Center(o.Address ?? o.City);
        if (!string.IsNullOrWhiteSpace(o.TaxRegistration)) Center($"{c.TaxRegistrationLabel}: {o.TaxRegistration}");
        Center("GUEST BILL");
        Center("Not a tax invoice");
        sb.AppendLine(rule);
        Pair("Guest", s.GuestName);
        if (s.RoomName is not null) Pair("Room", $"{s.RoomName} {s.TypeName}");
        if (!s.Visit)
        {
            Pair("From", s.Arrive.ToString("dd MMM yyyy", CultureInfo.InvariantCulture));
            Pair("To", s.Depart.ToString("dd MMM yyyy", CultureInfo.InvariantCulture));
        }
        Pair("Printed", TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(c.TimeZone)).ToString("dd MMM yyyy, HH:mm", CultureInfo.InvariantCulture));
        if (BikramSambat.Miti(c, now) is { } miti) Pair("Miti", miti);
        sb.AppendLine(rule);
        foreach (var l in d.Lines.Where(l => !l.Voided)) Pair(l.Quantity > 1 ? $"{l.Quantity} x {l.Text}" : l.Text, Invoicing.Money(l.Amount));
        sb.AppendLine(rule);
        Pair($"Total {s.Currency} (incl. {c.TaxName})", Invoicing.Money(s.Total));
        Pair("Paid", Invoicing.Money(s.Paid));
        Pair(s.Due < 0 ? "To give back" : "Left to pay", Invoicing.Money(Math.Abs(s.Due)));
        if (d.InvoiceNumber is not null) Pair("Tax invoice", d.InvoiceNumber);
        return sb.ToString();
    }

    // ---- Billing ----

    /// <summary>
    /// Makes the one bill of the stay: an order of kind StayBill holding the nights, the extras and the food charged to the room, and its tax invoice when
    /// the hotel has a PAN. The food keeps the VAT it was sold with, so nothing is taxed twice. Returns a message when the invoice can't be made.
    /// </summary>
    static async Task<string?> MakeBillAsync(AppDb db, Outlet o, Stay s, string? roomName, string typeName, IReadOnlyList<StayMoney> paidBy, string? buyerName, string? buyerAddress, string? buyerTaxId,
        bool full, ClaimsPrincipal user, DateTimeOffset now, BillingLink link)
    {
        var c = Countries.Get(o.CountryCode);
        var voided = s.Entries.Where(e => e.VoidsId is not null).Select(e => e.VoidsId!.Value).ToHashSet();
        var live = s.Entries.Where(e => e.VoidsId is null && !voided.Contains(e.Id)).ToList();
        OrderLine Line(string name, int quantity, decimal price) => new() { Name = name.Length > 80 ? name[..80] : name, Quantity = quantity, UnitPrice = price };
        var lines = live.Where(e => e.Kind is StayEntryKind.Nights or StayEntryKind.CancelCharge)
            .Select(e => Line(e.Kind == StayEntryKind.Nights ? $"{NightsText(roomName, typeName)} (nights)" : e.Note!, e.Quantity, e.Amount / e.Quantity)).ToList();
        lines.AddRange(live.Where(e => e.Kind == StayEntryKind.Extra).Select(e => Line(e.Note!, e.Quantity, e.Amount / e.Quantity)));
        var ownDiscount = -live.Where(e => e.Kind == StayEntryKind.Discount).Sum(e => e.Amount);
        var charges = lines.Sum(l => l.Quantity * l.UnitPrice) - ownDiscount;
        if (charges < 0) return "The discount is more than the bill comes to. Take some of it off.";
        var own = Billing.Calculate(c, charges);
        (s.ChargesNet, s.ChargesTax) = (own.Subtotal, own.Tax);

        var (net, tax, discount) = (own.Subtotal, own.Tax, ownDiscount);
        var foodIds = live.Where(e => e.Kind == StayEntryKind.Food).Select(e => e.OrderId!.Value).ToList();
        var food = await db.Orders.Include(x => x.Lines).Where(x => foodIds.Contains(x.Id) && x.Status != OrderStatus.Cancelled).OrderBy(x => x.Id).ToListAsync();
        foreach (var f in food)
        {
            var back = -live.Where(e => e.Kind == StayEntryKind.FoodRefund && e.OrderId == f.Id).Sum(e => e.Amount);
            var backTax = f.Total == 0 ? 0 : R(back * f.Tax / f.Total);
            net += f.Subtotal - (back - backTax);
            tax += f.Tax - backTax;
            discount += f.Discount + back;
        }
        lines.AddRange(food.SelectMany(f => f.Lines).GroupBy(l => (l.Name, l.UnitPrice)).Select(g => Line(g.Key.Name, g.Sum(l => l.Quantity), g.Key.UnitPrice)));
        if (net + tax == 0) return null; // a free stay has nothing to bill

        var methods = paidBy.Select(p => p.Method).Concat(s.Entries.Where(e => e.Kind == StayEntryKind.Payment).Select(e => e.Method!)).Distinct().ToList();
        var bill = new Order
        {
            Kind = OrderKind.StayBill, OutletId = o.Id, Number = await Orders.NextNumberAsync(db, o.Id), Type = OrderType.DineIn, Status = OrderStatus.Served,
            PaymentMethod = methods.Count == 1 ? methods[0] : "Mixed", Currency = s.Currency, Subtotal = net, Tax = tax, Total = net + tax,
            Discount = discount, DiscountLabel = discount == 0 ? null : "discounts and returns", CreatedAt = now, ReceivedAt = now, UpdatedAt = now, Lines = lines, RoomName = roomName, StayId = s.Id,
        };
        // Refunds hang on a payment. The money itself is in the stay's own lines.
        bill.Payments.Add(new Payment { OutletId = o.Id, Method = Method, Amount = bill.Total, Currency = s.Currency, Status = PaymentStatus.Paid, CreatedAt = now, PaidAt = now });
        db.Orders.Add(bill);
        await db.SaveChangesAsync();
        s.BillOrderId = bill.Id;

        if (!string.IsNullOrWhiteSpace(o.TaxRegistration))
        {
            var lead = s.Guests.OrderBy(g => g.Id).FirstOrDefault(g => !g.Minor);
            try
            {
                var (_, error) = await Invoices.CreateAsync(db, o, bill, new IssueInvoice(Clean(buyerName, 120) ?? s.GuestName, Clean(buyerAddress, 200) ?? lead?.Address, buyerTaxId, null, full), user, now, link);
                if (error is not null) return error.Message;
            }
            // A guest can leave while the billing server can't be reached: the front desk makes the invoice from the bill afterwards.
            catch (BillingLinkException e) when (!e.Reached) { }
            catch (BillingLinkException e) { return e.Message; }
        }
        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>Checks money a guest pays or gets, and writes it on their bill. Returns a message if something's wrong with it.</summary>
    static async Task<string?> PayAsync(AppDb db, Outlet o, Stay s, StayMoney p, bool back, bool creditAllowed, int userId, DateTimeOffset now)
    {
        var amount = R(p.Amount);
        if (amount <= 0 || amount > MaxMoney) return "Enter an amount above zero.";
        if (!PaymentMethods(Countries.Get(o.CountryCode)).Contains(p.Method) && !(creditAllowed && p.Method == CreditAccounts.Method)) return back ? "Choose how the money is given back." : "Choose how it was paid.";
        if (p.Reference?.Trim().Length > 40) return "Keep the reference under 40 characters.";
        var reference = p.Method == OwnQr.Method ? OwnQr.CleanReference(p.Reference) : Clean(p.Reference, 40);
        if (!back && p.Method == OwnQr.Method)
        {
            if (await OwnQr.ProblemAsync(db, o, p.Reference) is { } qr) return qr;
        }
        var e = Add(db, s, back ? StayEntryKind.PaidBack : StayEntryKind.Payment, back ? amount : -amount, null, userId, now);
        (e.Method, e.Reference) = (p.Method, reference);
        return null;
    }

    /// <summary>A QR transaction number already used for a stay, so it can't pay for something else too.</summary>
    public static Task<bool> ReferenceUsedAsync(AppDb db, int outletId, string reference) =>
        db.StayEntries.AnyAsync(e => e.OutletId == outletId && e.Kind == StayEntryKind.Payment && e.Method == OwnQr.Method && e.Reference == reference);

    // ---- Endpoints ----

    static async Task<string?> BookingProblemAsync(AppDb db, Outlet o, SaveStay r, RoomType? type, bool manager, decimal? before, DateOnly today)
    {
        if (type is null) return "Pick a room type.";
        if (string.IsNullOrWhiteSpace(r.GuestName) || r.GuestName.Trim().Length > 80) return "Enter the guest's name, up to 80 characters.";
        if (!string.IsNullOrWhiteSpace(r.Phone) && !PhonePattern().IsMatch(r.Phone.Trim())) return "Check the phone number.";
        if (!string.IsNullOrWhiteSpace(r.Email) && (r.Email.Trim().Length > 120 || !r.Email.Contains('@'))) return "Check the email address.";
        if (r.Depart <= r.Arrive || r.Depart.DayNumber - r.Arrive.DayNumber > MaxNights) return $"Pick 1 to {MaxNights} nights.";
        if (r.Arrive > today.AddDays(730)) return "Bookings can be up to two years ahead.";
        if (r.Adults is < 0 or > 20 || r.Children is < 0 or > 20 || r.Adults + r.Children < 1) return "Enter how many guests.";
        if (!Sources.Contains(r.Source) || !MealPlans.Contains(r.Meals)) return "Pick where the booking came from and which meals are included.";
        if (r.Rate is < 0 or > 1_000_000) return "Check the price for a night.";
        // A price already agreed can stay, whoever saves the booking.
        if (r.Rate is decimal rate && rate < type.Rate && rate != before && !manager) return $"Only a manager can go below {Invoicing.Money(type.Rate)} a night.";
        if (r.RoomId is int room && !await db.Rooms.AnyAsync(x => x.Id == room && x.OutletId == o.Id && x.Active)) return "Pick one of the hotel's rooms.";
        return null;
    }

    /// <summary>Whether the room, or one of the type, is free for the dates. Call after <see cref="Rooms.LockAsync"/>.</summary>
    internal static async Task<string?> FreeProblemAsync(AppDb db, int outletId, int typeId, int? roomId, DateOnly from, DateOnly to, DateOnly today, int? except)
    {
        var free = await Rooms.FreeAsync(db, outletId, from, to, today, except);
        if (roomId is int id)
        {
            var room = (await db.Rooms.FindAsync(id))!;
            var v = free.FirstOrDefault(f => f.TypeId == room.TypeId);
            return v is null || !v.RoomIds.Contains(id) ? $"Room {room.Name} isn't free for all of those nights." : v.Free < 1 ? $"All {v.Name} rooms are booked on one of those nights." : null;
        }
        return free.FirstOrDefault(f => f.TypeId == typeId) is { Free: > 0 } ? null : "No room of that type is free for all of those nights.";
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/outlets/{outletId:int}/hotel").WithTags("Hotel").ForOutlet(Roles.HotelRoles);
        var manager = app.MapGroup("/api/outlets/{outletId:int}/hotel").WithTags("Hotel").ForOutlet(Roles.Manager);

        // Room bookings and guests. With open=true: every bill a service can go on, also those without a room.
        g.MapGet("/stays", async (int outletId, StayStatus? status, string? q, bool? open, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var list = db.Stays.Include(s => s.Entries).Where(s => s.OutletId == outletId);
            list = open == true ? list.Where(s => s.Status == StayStatus.InHouse || s.Status == StayStatus.Booked) : list.Where(s => !s.Visit);
            if (status is not null) list = list.Where(s => s.Status == status);
            if (!string.IsNullOrWhiteSpace(q))
            {
                var like = "%" + q.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
                list = list.Where(s => EF.Functions.ILike(s.GuestName, like) || s.Phone != null && EF.Functions.ILike(s.Phone, like) || s.SourceRef != null && EF.Functions.ILike(s.SourceRef, like));
            }
            var ordered = status == StayStatus.Booked ? list.OrderBy(s => s.Arrive).ThenBy(s => s.Id) : list.OrderByDescending(s => s.Arrive).ThenByDescending(s => s.Id);
            return Results.Ok(await RowsAsync(db, await ordered.Take(200).ToListAsync(), Pos.Today(Countries.Get(o.CountryCode), clock.GetUtcNow())));
        });

        // For the till: rooms a restaurant bill can go to.
        g.MapGet("/in-house", async (int outletId, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var stays = await db.Stays.Include(s => s.Entries).Where(s => s.OutletId == outletId && s.Status == StayStatus.InHouse).ToListAsync();
            return Results.Ok((await RowsAsync(db, stays, Pos.Today(Countries.Get(o.CountryCode), clock.GetUtcNow()))).OrderBy(s => s.RoomName!.Length).ThenBy(s => s.RoomName)
                .Select(s => new InHouseRoom(s.Id, s.RoomId!.Value, s.RoomName!, s.GuestName, s.Adults + s.Children, s.Depart, s.Meals, s.Due)));
        });

        g.MapGet("/stays/{id:int}", async (int outletId, int id, AppDb db, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            return o is null || !await db.Stays.AnyAsync(s => s.Id == id && s.OutletId == outletId) ? Results.NotFound() : Results.Ok(await BuildAsync(db, o, id, clock.GetUtcNow()));
        });

        g.MapPost("/stays", async (int outletId, SaveStay req, AppDb db, HttpContext http, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            if (!o.Hotel) return Results.Conflict("A manager must switch the hotel on first.");
            var (now, user) = (clock.GetUtcNow(), http.User);
            var today = Pos.Today(Countries.Get(o.CountryCode), now);
            var type = await db.RoomTypes.SingleOrDefaultAsync(t => t.Id == req.TypeId && t.OutletId == outletId && t.Active);
            if (await BookingProblemAsync(db, o, req, type, user.CanUseOutlet(outletId, Roles.Manager), null, today) is { } error) return Bad(error);
            if (req.Arrive < today) return Bad("The first night can't be in the past.");
            await using var tx = await db.Database.BeginTransactionAsync();
            await Rooms.LockAsync(db, outletId);
            if (await FreeProblemAsync(db, outletId, type!.Id, req.RoomId, req.Arrive, req.Depart, today, null) is { } full) return Results.Conflict(full);
            var s = new Stay
            {
                OutletId = outletId, TypeId = type.Id, RoomId = req.RoomId, Status = StayStatus.Booked, Arrive = req.Arrive, Depart = req.Depart, Adults = req.Adults, Children = req.Children,
                GuestName = req.GuestName.Trim(), Phone = Clean(req.Phone, 20), Email = Clean(req.Email, 120), Source = req.Source, SourceRef = Clean(req.SourceRef, 40), Meals = req.Meals,
                Rate = R(req.Rate ?? type.Rate), Currency = Countries.Get(o.CountryCode).Currency, Note = Clean(req.Note, 300), CreatedAt = now, CreatedByUserId = user.UserId(),
            };
            db.Stays.Add(s);
            await db.SaveChangesAsync();
            if (req.Advance is { } a && await PayAsync(db, o, s, a, back: false, creditAllowed: false, user.UserId(), now) is { } payError) return Bad(payError);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            http.AuditNote($"stay {s.Id}, {s.Arrive:yyyy-MM-dd} to {s.Depart:yyyy-MM-dd}, {s.Rate} a night{(req.Advance is null ? "" : $", {req.Advance.Amount} in advance by {req.Advance.Method}")}");
            return Results.Created($"/api/outlets/{outletId}/hotel/stays/{s.Id}", await BuildAsync(db, o, s.Id, now));
        });

        // Change a booking, or make a guest's stay longer or shorter.
        g.MapPut("/stays/{id:int}", async (int outletId, int id, SaveStay req, AppDb db, HttpContext http, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var now = clock.GetUtcNow();
            var today = Pos.Today(Countries.Get(o.CountryCode), now);
            await using var tx = await db.Database.BeginTransactionAsync();
            await Rooms.LockAsync(db, outletId);
            var s = await LockAsync(db, outletId, id);
            if (s is null) return Results.NotFound();
            if (s.Visit) return Results.Conflict("This bill has no room. Change the service booking instead.");
            if (s.Status is not (StayStatus.Booked or StayStatus.InHouse)) return Results.Conflict("This stay is over.");
            var inHouse = s.Status == StayStatus.InHouse;
            if (inHouse) req = req with { Arrive = s.Arrive, RoomId = s.RoomId, TypeId = s.TypeId!.Value };
            var type = await db.RoomTypes.SingleOrDefaultAsync(t => t.Id == req.TypeId && t.OutletId == outletId);
            if (await BookingProblemAsync(db, o, req, type, http.User.CanUseOutlet(outletId, Roles.Manager), s.Rate, today) is { } error) return Bad(error);
            if (inHouse && req.Adults + req.Children > s.Guests.Count) return Bad("Record the new guest with an identity document first, then change the number of guests.");
            if (!inHouse && req.Arrive < today && req.Arrive != s.Arrive) return Bad("The first night can't be in the past.");
            if (inHouse && req.Depart < today) return Bad("They are still here, so they can't leave before today.");
            if (await FreeProblemAsync(db, outletId, type!.Id, req.RoomId, req.Arrive, req.Depart, today, id) is { } full && (req.Arrive < s.Arrive || req.Depart > s.Depart || req.RoomId != s.RoomId || req.TypeId != s.TypeId))
                return Results.Conflict(full);
            if (req.Rate is decimal rate && R(rate) != s.Rate) http.AuditNote($"price {s.Rate} to {R(rate)} a night");
            if (req.Arrive != s.Arrive || req.Depart != s.Depart) http.AuditNote($"now {req.Arrive:yyyy-MM-dd} to {req.Depart:yyyy-MM-dd}");
            (s.TypeId, s.RoomId, s.Arrive, s.Depart, s.Adults, s.Children) = (type.Id, req.RoomId, req.Arrive, req.Depart, req.Adults, req.Children);
            (s.GuestName, s.Phone, s.Email, s.Source, s.SourceRef, s.Meals, s.Note) = (req.GuestName.Trim(), Clean(req.Phone, 20), Clean(req.Email, 120), req.Source, Clean(req.SourceRef, 40), req.Meals, Clean(req.Note, 300));
            if (req.Rate is decimal r) s.Rate = R(r);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Results.Ok(await BuildAsync(db, o, id, now));
        });

        g.MapPost("/stays/{id:int}/check-in", async (int outletId, int id, CheckIn req, AppDb db, HttpContext http, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var now = clock.GetUtcNow();
            var today = Pos.Today(Countries.Get(o.CountryCode), now);
            await using var tx = await db.Database.BeginTransactionAsync();
            await Rooms.LockAsync(db, outletId);
            var s = await LockAsync(db, outletId, id);
            if (s is null) return Results.NotFound();
            if (s.Visit) return Results.Conflict("This bill has no room. Book a room first.");
            if (s.Status != StayStatus.Booked) return Results.Conflict("This booking is already checked in, or was cancelled.");
            if (s.Arrive > today) return Results.Conflict($"This booking starts on {s.Arrive:d MMMM}. Change its first night if they came early.");
            var room = await db.Rooms.SingleOrDefaultAsync(r => r.Id == req.RoomId && r.OutletId == outletId && r.Active);
            if (room is null) return Bad("Pick the room.");
            if (room.State != RoomState.Clean) return Results.Conflict(room.State == RoomState.Dirty ? $"Room {room.Name} isn't clean yet. Mark it clean first." : $"Room {room.Name} is out of order.");
            if (await db.Stays.AnyAsync(x => x.RoomId == room.Id && x.Status == StayStatus.InHouse)) return Results.Conflict($"There are still guests in room {room.Name}.");
            // Came a day or more late: the nights they weren't here aren't charged. Take a no-show charge as an extra if the hotel has one.
            var depart = s.Depart > today ? s.Depart : today.AddDays(1);
            if (await FreeProblemAsync(db, outletId, s.TypeId!.Value, room.Id, today, depart, today, id) is { } full) return Results.Conflict(full);
            if (req.Consent && s.ConsentAt is null) s.ConsentAt = now;
            if (Missing(s, o.HotelConsent) is { Count: > 0 } missing) return Bad(string.Join(" ", missing));
            (s.RoomId, s.Status, s.CheckedInAt, s.Arrive, s.Depart) = (room.Id, StayStatus.InHouse, now, today, depart);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            http.AuditNote($"stay {s.Id} into room {room.Name}");
            return Results.Ok(await BuildAsync(db, o, id, now));
        });

        g.MapPost("/stays/{id:int}/move", async (int outletId, int id, MoveRoom req, AppDb db, HttpContext http, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var now = clock.GetUtcNow();
            var today = Pos.Today(Countries.Get(o.CountryCode), now);
            await using var tx = await db.Database.BeginTransactionAsync();
            await Rooms.LockAsync(db, outletId);
            var s = await LockAsync(db, outletId, id);
            var room = await db.Rooms.SingleOrDefaultAsync(r => r.Id == req.RoomId && r.OutletId == outletId && r.Active);
            if (s is null || room is null) return Results.NotFound();
            if (s.Status != StayStatus.InHouse) return Results.Conflict("They aren't checked in.");
            if (s.RoomId == room.Id) return Results.Conflict($"They are already in room {room.Name}.");
            if (room.State != RoomState.Clean) return Results.Conflict($"Room {room.Name} isn't ready.");
            var until = Rooms.Until(s, today);
            if (await FreeProblemAsync(db, outletId, room.TypeId, room.Id, today, until > today ? until : today.AddDays(1), today, id) is { } full) return Results.Conflict(full);
            var old = (await db.Rooms.FindAsync(s.RoomId!.Value))!;
            (old.State, old.StateNote, old.StateAt) = (RoomState.Dirty, null, now);
            s.RoomId = room.Id;
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            http.AuditNote($"stay {s.Id} from room {old.Name} to {room.Name}");
            return Results.Ok(await BuildAsync(db, o, id, now));
        });

        // Everything that adds a line to an open bill: lock the stay, check it, add, save.
        async Task<IResult> AddLineAsync(int outletId, int id, AppDb db, TimeProvider clock, Func<Outlet, Stay, DateTimeOffset, Task<IResult?>> add)
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var now = clock.GetUtcNow();
            await using var tx = await db.Database.BeginTransactionAsync();
            var s = await LockAsync(db, outletId, id);
            if (s is null) return Results.NotFound();
            if (s.Status is not (StayStatus.Booked or StayStatus.InHouse)) return Results.Conflict("This stay is over, so its bill can't change.");
            if (await add(o, s, now) is { } error) return error;
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Results.Ok(await BuildAsync(db, o, id, now));
        }

        g.MapPost("/stays/{id:int}/extras", (int outletId, int id, AddExtra req, AppDb db, HttpContext http, TimeProvider clock) => AddLineAsync(outletId, id, db, clock, (o, s, now) =>
        {
            if (Clean(req.Name, 80) is not { } name) return Task.FromResult<IResult?>(Bad("Say what it's for."));
            if (req.Quantity is < 1 or > 1000 || req.Price <= 0 || req.Price * req.Quantity > MaxMoney) return Task.FromResult<IResult?>(Bad("Enter a price above zero and how many."));
            Add(db, s, StayEntryKind.Extra, R(req.Price) * req.Quantity, name, http.User.UserId(), now, req.Quantity);
            http.AuditNote($"stay {s.Id}: {req.Quantity} x {name}, {req.Price}");
            return Task.FromResult<IResult?>(null);
        }));

        manager.MapPost("/stays/{id:int}/discounts", (int outletId, int id, AddDiscount req, AppDb db, HttpContext http, TimeProvider clock) => AddLineAsync(outletId, id, db, clock, (o, s, now) =>
        {
            if (Clean(req.Reason, 100) is not { } reason) return Task.FromResult<IResult?>(Bad("Say what the discount is for."));
            var today = Pos.Today(Countries.Get(o.CountryCode), now);
            var charges = (s.Visit ? 0 : NightsOf(s, today) * s.Rate) + s.Entries.Where(e => e.Kind is StayEntryKind.Extra or StayEntryKind.Discount).Sum(e => e.Amount);
            if (req.Amount <= 0 || R(req.Amount) > charges) return Task.FromResult<IResult?>(Bad($"Enter up to {Invoicing.Money(charges)}, what the bill comes to without food."));
            Add(db, s, StayEntryKind.Discount, -req.Amount, reason, http.User.UserId(), now);
            http.AuditNote($"stay {s.Id}: discount {req.Amount}, {reason}");
            return Task.FromResult<IResult?>(null);
        }));

        manager.MapPost("/stays/{id:int}/lines/{lineId:long}/undo", (int outletId, int id, long lineId, AppDb db, HttpContext http, TimeProvider clock) => AddLineAsync(outletId, id, db, clock, async (o, s, now) =>
        {
            var e = s.Entries.FirstOrDefault(x => x.Id == lineId);
            if (e is null) return Results.NotFound();
            if (e.Kind is not (StayEntryKind.Extra or StayEntryKind.Discount) || e.VoidsId is not null) return Bad("Only an extra or a discount can be taken off. Give a payment back instead.");
            if (s.Entries.Any(x => x.VoidsId == e.Id)) return Results.Conflict("That line was already taken off.");
            if (await db.HotelBookings.AnyAsync(b => b.EntryId == e.Id)) return Results.Conflict("This line is a booking. Cancel it under Trips, events & services.");
            Void(db, s, e, http.User.UserId(), now);
            http.AuditNote($"stay {s.Id}: took off {e.Note}, {e.Amount}");
            return null;
        }));

        g.MapPost("/stays/{id:int}/payments", (int outletId, int id, StayMoney req, AppDb db, HttpContext http, TimeProvider clock) => AddLineAsync(outletId, id, db, clock, async (o, s, now) =>
        {
            http.AuditNote($"stay {s.Id}: {req.Amount} by {req.Method}");
            return await PayAsync(db, o, s, req, back: false, creditAllowed: false, http.User.UserId(), now) is { } error ? Bad(error) : null;
        }));

        manager.MapPost("/stays/{id:int}/give-back", (int outletId, int id, StayMoney req, AppDb db, HttpContext http, TimeProvider clock) => AddLineAsync(outletId, id, db, clock, async (o, s, now) =>
        {
            var paid = -s.Entries.Where(IsMoney).Sum(e => e.Amount);
            if (R(req.Amount) > paid) return Bad($"They have paid {Invoicing.Money(paid)}. Give back that much or less.");
            http.AuditNote($"stay {s.Id}: gave back {req.Amount} by {req.Method}");
            return await PayAsync(db, o, s, req, back: true, creditAllowed: false, http.User.UserId(), now) is { } error ? Bad(error) : null;
        }));

        g.MapPost("/stays/{id:int}/check-out", async (int outletId, int id, CheckOut req, AppDb db, HttpContext http, TimeProvider clock, BillingLink link) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            var (now, user) = (clock.GetUtcNow(), http.User);
            var today = Pos.Today(Countries.Get(o.CountryCode), now);
            await using var tx = await db.Database.BeginTransactionAsync();
            var s = await LockAsync(db, outletId, id);
            if (s is null) return Results.NotFound();
            if (s.Status != (s.Visit ? StayStatus.Booked : StayStatus.InHouse)) return Results.Conflict(s.Visit ? "This bill is already closed." : "They aren't checked in.");
            // Leaving today, whatever was planned: a guest who goes early pays for the nights they stayed.
            if (!s.Visit) s.Depart = today;
            var (total, paid) = Sums(s, today);
            if (req.ExpectedTotal is decimal seen && R(seen) != total) return Results.Conflict($"The bill has changed: it is now {Invoicing.Money(total)}. Check it with the guest.");
            var pays = req.Payments ?? [];
            var due = total - paid;
            if (due >= 0 && pays.Sum(p => R(p.Amount)) != due) return Bad($"{Invoicing.Money(due)} is left to pay. The payments must add up to that.");
            if (due < 0 && pays.Count > 0) return Bad($"They have paid {Invoicing.Money(-due)} too much already.");
            if (pays.Count(p => p.Method == CreditAccounts.Method) > 1) return Bad("Put the khata part in one line.");
            CreditAccount? khata = null;
            if (user.Role() == Roles.FrontDesk && pays.Any(p => p.Method == CreditAccounts.Method)) return Bad("Ask a manager to put a bill on a khata.");
            var credit = pays.FirstOrDefault(p => p.Method == CreditAccounts.Method);
            if (credit is not null)
            {
                (khata, var khataError) = await CreditAccounts.ForBillAsync(db, outletId, req.CreditAccountId);
                if (khataError is not null || (khataError = CreditAccounts.Problem(khata!, R(credit.Amount))) is not null) return Bad(khataError);
            }
            if (pays.Where(p => p.Method == OwnQr.Method).GroupBy(p => OwnQr.CleanReference(p.Reference)).Any(x => x.Count() > 1)) return Bad("Each QR payment needs its own transaction number.");

            var room = s.Visit ? null : (await db.Rooms.FindAsync(s.RoomId!.Value))!;
            var typeName = s.Visit ? "" : (await db.RoomTypes.FindAsync(s.TypeId))!.Name;
            var nights = s.Visit ? 0 : NightsOf(s, today);
            if (nights * s.Rate > 0) Add(db, s, StayEntryKind.Nights, nights * s.Rate, NightsText(room!.Name, typeName), user.UserId(), now, nights);
            foreach (var p in pays) if (await PayAsync(db, o, s, p, back: false, creditAllowed: true, user.UserId(), now) is { } payError) return Bad(payError);
            if (due < 0 && await PayAsync(db, o, s, new StayMoney(-due, req.GiveBackMethod ?? ""), back: true, creditAllowed: false, user.UserId(), now) is { } backError) return Bad(backError);
            if (await MakeBillAsync(db, o, s, room?.Name, typeName, pays, req.BuyerName, req.BuyerAddress, Clean(req.BuyerTaxId, 15), req.FullInvoice, user, now, link) is { } billError) return Bad(billError);
            if (khata is not null)
            {
                var bill = (await db.Orders.IgnoreQueryFilters().SingleAsync(x => x.Id == s.BillOrderId))!;
                CreditAccounts.Charge(db, khata, bill, R(credit!.Amount), user.UserId(), now);
            }
            (s.Status, s.CheckedOutAt) = (StayStatus.CheckedOut, now);
            if (room is not null) (room.State, room.StateNote, room.StateAt) = (RoomState.Dirty, null, now);
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateConcurrencyException) { return Results.Conflict("This khata was used at the same moment somewhere else. Check its balance and try again."); }
            await tx.CommitAsync();
            http.AuditNote($"stay {s.Id}, {(room is null ? "no room" : $"room {room.Name}, {nights} nights")}, {total} {s.Currency}");
            return Results.Ok(await BuildAsync(db, o, id, now));
        });

        g.MapPost("/stays/{id:int}/cancel", async (int outletId, int id, CancelStay req, AppDb db, HttpContext http, TimeProvider clock, BillingLink link) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            if (Clean(req.Reason, 200) is not { } reason) return Bad("Say why it's cancelled.");
            var now = clock.GetUtcNow();
            await using var tx = await db.Database.BeginTransactionAsync();
            var s = await LockAsync(db, outletId, id);
            if (s is null) return Results.NotFound();
            if (s.Status != StayStatus.Booked) return Results.Conflict("Only a booking that hasn't checked in can be cancelled.");
            var paid = -s.Entries.Where(IsMoney).Sum(e => e.Amount);
            if (paid != 0 && !http.User.CanUseOutlet(outletId, Roles.Manager)) return Results.Forbid();
            var keep = R(req.Keep);
            if (keep < 0 || keep > paid) return Bad($"They paid {Invoicing.Money(paid)} in advance. Keep that much or less.");
            if (paid - keep > 0 && await PayAsync(db, o, s, new StayMoney(paid - keep, req.GiveBackMethod ?? ""), back: true, creditAllowed: false, http.User.UserId(), now) is { } backError) return Bad(backError);
            // What was arranged before arrival (a pickup, a discount) goes with the booking.
            foreach (var e in s.Entries.Where(e => e.Kind is StayEntryKind.Extra or StayEntryKind.Discount && e.VoidsId is null && s.Entries.All(x => x.VoidsId != e.Id)).ToList())
                Void(db, s, e, http.User.UserId(), now);
            await HotelBookings.CancelWithStayAsync(db, s.Id);
            if (keep > 0)
            {
                Add(db, s, StayEntryKind.CancelCharge, keep, "Cancellation charge", http.User.UserId(), now);
                if (await MakeBillAsync(db, o, s, null, "", [], req.BuyerName, req.BuyerAddress, Clean(req.BuyerTaxId, 15), false, http.User, now, link) is { } billError) return Bad(billError);
            }
            (s.Status, s.CancelReason) = (req.NoShow ? StayStatus.NoShow : StayStatus.Cancelled, reason);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            http.AuditNote($"stay {s.Id}{(paid == 0 ? "" : $", kept {keep} of {paid} paid in advance")}: {reason}");
            return Results.Ok(await BuildAsync(db, o, id, now));
        });

        // Money back after check-out, with a credit note when there was a tax invoice.
        manager.MapPost("/stays/{id:int}/refund", async (int outletId, int id, RefundStay req, AppDb db, RefundService refunds, HttpContext http, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            var s = await db.Stays.Include(x => x.Entries).SingleOrDefaultAsync(x => x.Id == id && x.OutletId == outletId);
            if (o is null || s is null) return Results.NotFound();
            if (s.BillOrderId is not int billId) return Results.Conflict("This stay has no bill yet. Change the open bill instead.");
            if (Clean(req.Reason, 200) is not { } reason) return Bad("Give a reason for the refund.");
            var onKhata = s.Entries.Any(e => e.Kind == StayEntryKind.Payment && e.Method == CreditAccounts.Method);
            if (!PaymentMethods(Countries.Get(o.CountryCode)).Contains(req.Method) && !(onKhata && req.Method == CreditAccounts.Method)) return Bad("Choose how the money is given back.");
            var bill = await db.Orders.IgnoreQueryFilters().SingleAsync(x => x.Id == billId);
            try { await refunds.RefundStayAsync(bill, req.Amount, req.Method, reason, http.User.UserId()); }
            catch (RefundException e) { return Results.Problem(e.Message, statusCode: e.Status); }
            http.AuditNote($"stay {s.Id}: {req.Amount} by {req.Method}, {reason}");
            db.ChangeTracker.Clear();
            return Results.Ok(await BuildAsync(db, (await db.Outlets.FindAsync(outletId))!, id, clock.GetUtcNow()));
        });
    }
}
