using System.Globalization;
using System.Security.Claims;
using System.Text;
using System.Xml.Linq;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Finance;

public record LedgerAccountDto(int Id, string Code, string Name, string Type, bool System, bool Active);
public record SaveAccount(string Code, string Name, AccountType Type, bool Active = true);
public record JournalLineDto(string AccountCode, string Account, decimal Debit, decimal Credit, string? Note);
public record JournalDto(long Id, DateOnly Date, string Source, string? SourceKey, string Memo, string Currency, bool Reversed, IReadOnlyList<JournalLineDto> Lines);
public record ManualLine(string AccountCode, decimal Debit, decimal Credit, string? Note = null);
public record ManualJournal(DateOnly Date, string Memo, List<ManualLine> Lines);
public record BalanceRow(string Code, string Name, string Type, decimal Debit, decimal Credit, decimal Balance);
public record TrialBalance(string Book, string Currency, DateOnly From, DateOnly To, IReadOnlyList<BalanceRow> Rows, decimal Debit, decimal Credit);
public record PnlLine(string Code, string Name, decimal Amount);
public record ProfitAndLoss(string Book, string Currency, DateOnly From, DateOnly To, IReadOnlyList<PnlLine> Income, decimal TotalIncome,
    IReadOnlyList<PnlLine> Expenses, decimal TotalExpenses, decimal Profit, decimal? FoodCostShare, decimal? LabourShare);
public record BalanceSheet(string Book, string Currency, DateOnly At, IReadOnlyList<PnlLine> Assets, decimal TotalAssets, IReadOnlyList<PnlLine> Liabilities,
    decimal TotalLiabilities, IReadOnlyList<PnlLine> Equity, decimal TotalEquity, bool Balanced);
public record LedgerRow(long JournalId, DateOnly Date, string Source, string Memo, decimal Debit, decimal Credit, decimal Balance);
public record Ledger(string Book, string Currency, string Code, string Account, DateOnly From, DateOnly To, decimal Opening, IReadOnlyList<LedgerRow> Rows, decimal Closing);
public record TaxMonth(string Month, decimal TaxableSales, decimal OutputTax, decimal InputTax, decimal Net);
public record TaxReport(string Book, string Currency, string TaxName, DateOnly From, DateOnly To, IReadOnlyList<TaxMonth> Months, decimal OutputTax, decimal InputTax, decimal Net);
public record BookInfo(string Book, string Name, string Currency, DateOnly FiscalYearStart, DateOnly Today, string TaxName);
public record ConsolidatedRow(string Book, string Name, string Currency, decimal IncomeInr, decimal ExpensesInr, decimal ProfitInr);
public record Consolidated(DateOnly From, DateOnly To, IReadOnlyList<ConsolidatedRow> Books, decimal IncomeInr, decimal ExpensesInr, decimal ProfitInr, decimal IntercompanyInr);

/// <summary>
/// The app's own double-entry accounts. Every outlet keeps a book in its own currency and head office keeps one in rupees.
/// Journals are posted automatically from what already happens in the app (sales, refunds, received purchase orders,
/// final payroll and salary payments, royalty statements, rider payouts), once each, so the books always match the
/// operational data. Anything else (rent, bills, paying suppliers, money landing in the bank) is a manual journal.
/// Reports: trial balance, profit and loss, balance sheet, any account's ledger (the cash book is account 1000),
/// and VAT/GST by month. Exports: a journal CSV for ERPNext and day-book vouchers for Tally.
/// </summary>
public static class Accounting
{
    public const string HqBook = "hq";

    public static readonly (string Code, string Name, AccountType Type)[] Chart =
    [
        ("1000", "Cash in till", AccountType.Asset),
        ("1010", "Bank", AccountType.Asset),
        ("1020", "Card payments to settle", AccountType.Asset),
        ("1030", "Wallet and UPI payments to settle", AccountType.Asset),
        ("1040", "Delivery apps to pay us", AccountType.Asset),
        (CreditAccounts.Ledger, "Customers' khata (credit) to collect", AccountType.Asset),
        (Stays.Ledger, "Hotel guests' bills to collect (less advances)", AccountType.Asset),
        ("1100", "Input tax (VAT/GST paid)", AccountType.Asset),
        ("1200", "Staff advances", AccountType.Asset),
        ("1300", "Outlets to pay head office", AccountType.Asset),
        ("2000", "Suppliers to pay", AccountType.Liability),
        ("2100", "Output tax (VAT/GST collected)", AccountType.Liability),
        ("2200", "Salaries to pay", AccountType.Liability),
        ("2210", "Staff funds to pay (SSF/PF/ESI)", AccountType.Liability),
        ("2300", "Rider tips to pay", AccountType.Liability),
        ("2400", "Head office fees to pay", AccountType.Liability),
        ("2500", "Gift cards not yet spent", AccountType.Liability),
        ("2510", "Wallet balances owed to members", AccountType.Liability),
        ("2600", "Catering deposits (less balances due)", AccountType.Liability),
        ("3000", "Owner's capital", AccountType.Equity),
        ("3100", "Retained earnings", AccountType.Equity),
        ("4000", "Food sales", AccountType.Income),
        (Stays.Income, "Rooms and hotel services", AccountType.Income),
        ("4100", "Sales returns", AccountType.Income),
        ("4500", "Royalty income", AccountType.Income),
        ("4510", "Marketing and franchise fee income", AccountType.Income),
        ("4520", "Central kitchen supplies to outlets", AccountType.Income),
        ("4900", "Other income", AccountType.Income),
        ("5000", "Food purchases", AccountType.Expense),
        ("5100", "Delivery app commission", AccountType.Expense),
        ("6000", "Salaries and wages", AccountType.Expense),
        ("6010", "Employer fund contributions", AccountType.Expense),
        ("6020", "Rider pay", AccountType.Expense),
        ("6100", "Royalty fees", AccountType.Expense),
        ("6110", "Marketing and franchise fees", AccountType.Expense),
        ("6120", "Wallet cashback", AccountType.Expense),
        ("6130", "Complaint goodwill (wallet credit and gift cards)", AccountType.Expense),
        (CreditAccounts.BadDebts, "Khata written off", AccountType.Expense),
        ("6200", "Rent", AccountType.Expense),
        ("6210", "Electricity, water and gas", AccountType.Expense),
        ("6300", "Repairs and maintenance", AccountType.Expense),
        ("6900", "Other expenses", AccountType.Expense),
    ];

    /// <summary>Where money taken by each payment method sits until it's in the bank.</summary>
    public static string MoneyAccount(string method) => method switch
    {
        "Cash" => "1000",
        "Card" => "1020",
        "eSewa" or "Khalti" or "Fonepay" or "UPI" or OwnQr.Method => "1030",
        CreditAccounts.Method => CreditAccounts.Ledger,
        Stays.Method => Stays.Ledger,
        GiftCards.Method => "2500",
        Wallets.Method => "2510",
        Complaints.GoodwillMethod => "6130",
        _ => "1010",
    };

    /// <summary>One request at a time writes to the books by itself. Lasts until the transaction ends.</summary>
    static Task LockAsync(AppDb db, CancellationToken ct = default) => db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(8, 0)", ct);

    public static async Task EnsureChartAsync(AppDb db)
    {
        async Task<List<(string Code, string Name, AccountType Type)>> MissingAsync()
        {
            var have = await db.Accounts.Select(a => a.Code).ToListAsync();
            return [.. Chart.Where(c => !have.Contains(c.Code))];
        }
        if ((await MissingAsync()).Count == 0) return;
        // Two devices opening the books for the first time: the second waits for the first, then finds nothing missing.
        await using var tx = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync() : null;
        await LockAsync(db);
        db.Accounts.AddRange((await MissingAsync()).Select(c => new LedgerAccount { Code = c.Code, Name = c.Name, Type = c.Type, System = true }));
        await db.SaveChangesAsync();
        if (tx is not null) await tx.CommitAsync();
    }

    static DateOnly Local(DateTimeOffset at, CountryRules c) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, TimeZoneInfo.FindSystemTimeZoneById(c.TimeZone)).DateTime);

    static decimal R(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    /// <summary>Builds a journal from (account, debit, credit) lines, dropping zero lines. Null if nothing is left.</summary>
    static Journal? Make(Dictionary<string, int> ids, int? outletId, DateOnly date, string source, string key, string memo, string currency, DateTimeOffset now,
        params (string Code, decimal Debit, decimal Credit)[] lines)
    {
        var kept = lines.Select(l => (l.Code, Debit: R(l.Debit), Credit: R(l.Credit))).Where(l => l.Debit != 0 || l.Credit != 0).ToList();
        if (kept.Count == 0) return null;
        // Rounding can leave a paisa out: put it on the largest line so every journal balances.
        var diff = kept.Sum(l => l.Debit) - kept.Sum(l => l.Credit);
        if (diff != 0)
        {
            var i = kept.FindIndex(l => l.Credit == kept.Max(x => x.Credit));
            if (i >= 0 && kept[i].Credit > 0) kept[i] = (kept[i].Code, kept[i].Debit, kept[i].Credit + diff);
        }
        return new Journal
        {
            OutletId = outletId, Date = date, Source = source, SourceKey = key, Memo = memo.Length > 200 ? memo[..200] : memo, Currency = currency, CreatedAt = now,
            Lines = kept.Select(l => new JournalLine { AccountId = ids[l.Code], Debit = l.Debit, Credit = l.Credit }).ToList(),
        };
    }

    static readonly OrderStatus[] NotSales = [OrderStatus.Cancelled, OrderStatus.AwaitingPayment];

    /// <summary>
    /// Posts everything not yet in the books. Safe to run any time: each source is posted once (unique SourceKey), and one request posts at a time,
    /// so the others wait and then find the work done instead of clashing.
    /// </summary>
    public static async Task<int> PostAsync(AppDb db, TimeProvider clock, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockAsync(db, ct);
        await EnsureChartAsync(db);
        // Some postings follow others (a salary after its payroll run, a void after its sale), so go round again until nothing is left.
        // Read afresh each time: something that was already looked at can change meanwhile (a till that is closed right now), and remembered copies would hide that.
        var (posted, round, before) = (0, 0, db.ChangeTracker.QueryTrackingBehavior);
        db.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;
        try { while ((round = await PostRoundAsync(db, clock, ct)) > 0) posted += round; }
        finally { db.ChangeTracker.QueryTrackingBehavior = before; }
        await tx.CommitAsync(ct);
        return posted;
    }

    static async Task<int> PostRoundAsync(AppDb db, TimeProvider clock, CancellationToken ct)
    {
        var ids = await db.Accounts.ToDictionaryAsync(a => a.Code, a => a.Id, ct);
        var outlets = await db.Outlets.ToDictionaryAsync(o => o.Id, ct);
        var channels = await db.Channels.ToListAsync(ct);
        var now = clock.GetUtcNow();
        var made = new List<Journal>();

        // Sales. A sale that was posted and later cancelled gets a reversing journal.
        var sales = await db.Orders.Where(o => o.Kind != OrderKind.TabRound && !NotSales.Contains(o.Status)
            && !db.Journals.Any(j => j.SourceKey == "sale:" + o.Id.ToString())).Take(5000).ToListAsync(ct);
        foreach (var o in sales)
        {
            var outlet = outlets[o.OutletId];
            var c = Countries.Get(outlet.CountryCode);
            var memo = $"Sale #{o.Number}{(o.TableName is null ? "" : $", {o.TableName}")}";
            Journal? j;
            if (o.Channel is not null)
            {
                var ch = channels.FirstOrDefault(x => x.Code == o.Channel);
                var commTax = R(o.Commission * (ch?.CommissionTaxRate ?? 0));
                var byApp = o.TaxPaidByPlatform ? o.Tax : 0;
                j = Make(ids, o.OutletId, Local(o.CreatedAt, c), "sale", $"sale:{o.Id}", $"{memo} via {ch?.Name ?? o.Channel}", o.Currency, now,
                    ("1040", o.Total - byApp - o.Commission - commTax, 0), ("5100", o.Commission, 0), ("1100", commTax, 0),
                    ("4000", 0, o.Subtotal), ("2100", 0, o.TaxPaidByPlatform ? 0 : o.Tax));
            }
            else
                j = Make(ids, o.OutletId, Local(o.CreatedAt, c), "sale", $"sale:{o.Id}", $"{memo}, {o.PaymentMethod}", o.Currency, now,
                    (MoneyAccount(o.PaymentMethod), o.Total + o.Tip, 0), ("4000", 0, o.Subtotal), ("2100", 0, o.Tax), ("2300", 0, o.Tip));
            if (j is not null) made.Add(j);
        }
        var voided = await db.Orders.Where(o => o.Status == OrderStatus.Cancelled && db.Journals.Any(j => j.SourceKey == "sale:" + o.Id.ToString())
            && !db.Journals.Any(j => j.SourceKey == "void:" + o.Id.ToString())).ToListAsync(ct);
        foreach (var o in voided)
        {
            // A cancelled order ends up as if it never happened: undo the sale and any refunds already posted for it
            // (a paid order is cancelled by refunding it in full, and that refund isn't posted separately).
            var refundKeys = await db.Refunds.Where(r => r.OrderId == o.Id).Select(r => "refund:" + r.Id.ToString()).ToListAsync(ct);
            var undo = await db.Journals.Include(j => j.Lines).Where(j => j.SourceKey == $"sale:{o.Id}" || refundKeys.Contains(j.SourceKey!)).ToListAsync(ct);
            var lines = undo.SelectMany(j => j.Lines).GroupBy(l => l.AccountId).Select(g => (Id: g.Key, Net: g.Sum(l => l.Debit - l.Credit)))
                .Where(x => x.Net != 0).Select(x => new JournalLine { AccountId = x.Id, Debit = x.Net < 0 ? -x.Net : 0, Credit = x.Net > 0 ? x.Net : 0 }).ToList();
            if (lines.Count == 0) lines = [new JournalLine { AccountId = ids["1000"] }]; // already netted to nothing: keep a marker so it isn't looked at again
            made.Add(new Journal { OutletId = o.OutletId, Date = Local(o.UpdatedAt, Countries.Get(outlets[o.OutletId].CountryCode)), Source = "void", SourceKey = $"void:{o.Id}",
                Memo = $"Cancelled sale #{o.Number}", Currency = undo[0].Currency, CreatedAt = now, Lines = lines });
        }

        // Refunds paid back: the tax part comes off output tax.
        // Refunds on a cancelled order are left to the void above.
        var refunds = await db.Refunds.Where(r => r.Status == RefundStatus.Processed && !db.Journals.Any(j => j.SourceKey == "refund:" + r.Id.ToString())
            && !db.Orders.Any(o => o.Id == r.OrderId && o.Status == OrderStatus.Cancelled)).ToListAsync(ct);
        foreach (var r in refunds)
        {
            var o = await db.Orders.IgnoreQueryFilters().SingleOrDefaultAsync(x => x.Id == r.OrderId, ct);
            var c = Countries.Get(outlets[r.OutletId].CountryCode);
            var tax = r.CreditNoteTax;
            if (tax is null && o is { TaxPaidByPlatform: false })
            {
                // No credit note: the tax the earlier refunds of this sale haven't already taken back.
                var before = await db.Refunds.Where(x => x.OrderId == r.OrderId && x.Id < r.Id && x.Status == RefundStatus.Processed).OrderBy(x => x.Id).ToListAsync(ct);
                var soFar = new CreditAmounts(0, 0);
                CreditAmounts Next(Refund x) => x.CreditNoteTax is decimal t ? new(x.CreditNoteTotal ?? Math.Min(x.Amount, o.Total), t) : Billing.CreditNote(o.Total, o.Tax, soFar.Total, soFar.Tax, x.Amount);
                foreach (var x in before) { var n = Next(x); soFar = new(soFar.Total + n.Total, soFar.Tax + n.Tax); }
                tax = Next(r).Tax;
            }
            if (Make(ids, r.OutletId, Local(r.ProcessedAt ?? r.CreatedAt, c), "refund", $"refund:{r.Id}", $"Refund on sale #{o?.Number}: {r.Reason}", r.Currency, now,
                ("4100", r.Amount - (tax ?? 0), 0), ("2100", tax ?? 0, 0), (MoneyAccount(r.Method), 0, r.Amount)) is { } j) made.Add(j);
        }

        // Stock received from suppliers, at the price on the order.
        var received = await db.PurchaseOrders.Include(p => p.Ingredient).Include(p => p.Supplier)
            .Where(p => p.Status == PurchaseOrderStatus.Received && p.UnitPrice != null && !db.Journals.Any(j => j.SourceKey == "purchase:" + p.Id.ToString())).ToListAsync(ct);
        foreach (var p in received)
        {
            var c = Countries.Get(outlets[p.OutletId].CountryCode);
            var came = p.ReceivedQuantity ?? p.Quantity; // what came in, not what was ordered
            var amount = came * p.UnitPrice!.Value;
            if (Make(ids, p.OutletId, Local(p.ReceivedAt ?? p.OrderedAt, c), "purchase", $"purchase:{p.Id}",
                $"{came:0.###} {p.Ingredient?.Unit} {p.Ingredient?.Name} from {p.Supplier?.Name ?? "supplier"} (PO {p.Id})", c.Currency, now,
                ("5000", amount, 0), ("2000", 0, amount)) is { } j) made.Add(j);
        }

        // Payroll: the month's cost when the run is final, then each salary as it's paid.
        var runs = await db.PayRuns.Include(r => r.Lines).Where(r => r.Status == PayRunStatus.Final && !db.Journals.Any(j => j.SourceKey == "payroll:" + r.Id.ToString())).ToListAsync(ct);
        foreach (var r in runs)
        {
            decimal gross = r.Lines.Sum(l => l.Gross), ee = r.Lines.Sum(l => l.EmployeeContributions), er = r.Lines.Sum(l => l.EmployerContributions), adv = r.Lines.Sum(l => l.Advance);
            if (Make(ids, r.OutletId, r.Month.AddMonths(1).AddDays(-1), "payroll", $"payroll:{r.Id}", $"Payroll {r.Month:MMMM yyyy}", r.Currency, now,
                ("6000", gross, 0), ("6010", er, 0), ("2200", 0, gross - ee - adv), ("2210", 0, ee + er), ("1200", 0, adv)) is { } j) made.Add(j);
        }
        var paidLines = await db.PayLines.Where(l => l.PaidAt != null && db.Journals.Any(j => j.SourceKey == "payroll:" + l.PayRunId.ToString())
            && !db.Journals.Any(j => j.SourceKey == "salary:" + l.Id.ToString())).ToListAsync(ct);
        foreach (var l in paidLines)
        {
            var run = await db.PayRuns.FindAsync([l.PayRunId], ct);
            var c = Countries.Get(outlets[run!.OutletId].CountryCode);
            if (Make(ids, run.OutletId, Local(l.PaidAt!.Value, c), "salary-paid", $"salary:{l.Id}", $"Salary paid: {l.Name}, {run.Month:MMM yyyy}", run.Currency, now,
                ("2200", l.Net, 0), (MoneyAccount(l.PaidMethod ?? "Bank"), 0, l.Net)) is { } j) made.Add(j);
        }

        // Royalty statements: a cost in the outlet's book and income in head office's (in rupees).
        var issued = await db.RoyaltyStatements.Where(s => s.Status != StatementStatus.Draft && !db.Journals.Any(j => j.SourceKey == "royalty:" + s.Id.ToString())).ToListAsync(ct);
        foreach (var s in issued)
        {
            var c = Countries.Get(outlets[s.OutletId].CountryCode);
            var date = s.Month.AddMonths(1).AddDays(-1);
            var memo = $"Royalty and fees {s.Month:MMMM yyyy}, {outlets[s.OutletId].Name}";
            if (Make(ids, s.OutletId, date, "royalty", $"royalty:{s.Id}", memo, s.Currency, now,
                ("6100", s.Royalty, 0), ("6110", s.Marketing + s.Fee, 0), ("1100", s.Tax, 0), ("2400", 0, s.Total)) is { } a) made.Add(a);
            decimal Inr(decimal v) => Billing.ToInr(c, v);
            if (Make(ids, null, date, "royalty", $"royalty-hq:{s.Id}", memo, "INR", now,
                ("1300", Inr(s.Total), 0), ("4500", 0, Inr(s.Royalty)), ("4510", 0, Inr(s.Marketing + s.Fee)), ("2100", 0, Inr(s.Tax))) is { } b) made.Add(b);
        }
        var paidStatements = await db.RoyaltyStatements.Where(s => s.Status == StatementStatus.Paid && s.PaidAt != null
            && !db.Journals.Any(j => j.SourceKey == "royalty-paid:" + s.Id.ToString())).ToListAsync(ct);
        foreach (var s in paidStatements)
        {
            var c = Countries.Get(outlets[s.OutletId].CountryCode);
            var memo = $"Paid royalty and fees {s.Month:MMM yyyy}{(s.PaymentReference is null ? "" : $", ref {s.PaymentReference}")}";
            if (Make(ids, s.OutletId, Local(s.PaidAt!.Value, c), "royalty-paid", $"royalty-paid:{s.Id}", memo, s.Currency, now, ("2400", s.Total, 0), ("1010", 0, s.Total)) is { } a) made.Add(a);
            if (Make(ids, null, Local(s.PaidAt!.Value, Countries.India), "royalty-paid", $"royalty-paid-hq:{s.Id}", $"{memo}, {outlets[s.OutletId].Name}", "INR", now,
                ("1010", Billing.ToInr(c, s.Total), 0), ("1300", 0, Billing.ToInr(c, s.Total))) is { } b) made.Add(b);
        }

        // Rider payouts: pay is a cost; tips were collected for the rider and are passed on.
        var payouts = await db.RiderPayouts.Where(p => !db.Journals.Any(j => j.SourceKey == "rider:" + p.Id.ToString())).ToListAsync(ct);
        foreach (var p in payouts)
        {
            var c = Countries.Get(outlets[p.OutletId].CountryCode);
            if (Make(ids, p.OutletId, Local(p.PaidAt, c), "rider-pay", $"rider:{p.Id}", $"Rider pay: {p.RiderName}, {p.Deliveries} deliveries", p.Currency, now,
                ("6020", p.Pay, 0), ("2300", p.Tips, 0), (MoneyAccount(p.Method), 0, p.Total)) is { } j) made.Add(j);
        }

        // Gift cards: money taken for a card is owed to the holder until it's spent (spending is a sale paid from 2500), or handed back if the card is cancelled.
        var cardEntries = await db.GiftCardEntries.Where(e => (e.Kind == GiftCardEntryKind.Issued || e.Kind == GiftCardEntryKind.Voided)
            && !db.Journals.Any(j => j.SourceKey == "giftcard:" + e.Id.ToString())).ToListAsync(ct);
        foreach (var e in cardEntries)
        {
            var card = await db.GiftCards.FindAsync([e.GiftCardId], ct);
            var c = Countries.Get(outlets[e.OutletId].CountryCode);
            var money = MoneyAccount(e.Method ?? "Cash");
            var amount = Math.Abs(e.Amount);
            var isIssue = e.Kind == GiftCardEntryKind.Issued;
            if (Make(ids, e.OutletId, Local(e.At, c), isIssue ? "gift-card" : "gift-card-void", $"giftcard:{e.Id}",
                $"{(isIssue ? "Gift card sold" : "Gift card cancelled")} {card?.Code[..4]}…{card?.Code[^4..]}, {e.Method}", card?.Currency ?? c.Currency, now,
                isIssue ? new (string, decimal, decimal)[] { (money, amount, 0), ("2500", 0, amount) } : new (string, decimal, decimal)[] { ("2500", amount, 0), (money, 0, amount) }) is { } j) made.Add(j);
        }

        // Wallets: a top-up is money owed to the member until spent (spending is a sale paid from 2510); cashback is a cost that adds to what's owed.
        var walletEntries = await db.WalletEntries.Where(e => (e.Kind == WalletEntryKind.TopUp || e.Kind == WalletEntryKind.Cashback || e.Kind == WalletEntryKind.Goodwill) && e.OutletId != null
            && !db.Journals.Any(j => j.SourceKey == "wallet:" + e.Id.ToString())).ToListAsync(ct);
        foreach (var e in walletEntries)
        {
            var c = Countries.Get(outlets[e.OutletId!.Value].CountryCode);
            var top = e.Kind == WalletEntryKind.TopUp;
            var goodwill = e.Kind == WalletEntryKind.Goodwill;
            if (Make(ids, e.OutletId.Value, Local(e.At, c), top ? "wallet-top-up" : goodwill ? "wallet-goodwill" : "wallet-cashback", $"wallet:{e.Id}",
                top ? $"Wallet top-up, {e.Method}" : $"Wallet {(goodwill ? "goodwill credit" : "cashback")}{(e.Note is null ? "" : $", {e.Note}")}", e.Currency, now,
                (top ? MoneyAccount(e.Method ?? "Cash") : goodwill ? "6130" : "6120", e.Amount, 0), ("2510", 0, e.Amount)) is { } j) made.Add(j);
        }

        // Khata: a bill on credit is a sale paid from 1050. Payments bring it into the till or bank; what an account opened with was earned before these books.
        var khata = await db.CreditEntries.Where(e => (e.Kind == CreditEntryKind.Payment || e.Kind == CreditEntryKind.WrittenOff || e.Kind == CreditEntryKind.Opening)
            && !db.Journals.Any(j => j.SourceKey == "khata:" + e.Id.ToString())).ToListAsync(ct);
        foreach (var e in khata)
        {
            var name = (await db.CreditAccounts.FindAsync([e.AccountId], ct))!.Name;
            var amount = Math.Abs(e.Amount);
            var (source, memo, debit, credit) = e.Kind switch
            {
                CreditEntryKind.Payment => ("khata-paid", $"Khata payment from {name}, {e.Method}", MoneyAccount(e.Method ?? "Cash"), CreditAccounts.Ledger),
                CreditEntryKind.WrittenOff => ("khata-written-off", $"Khata written off for {name}: {e.Note}", CreditAccounts.BadDebts, CreditAccounts.Ledger),
                _ => ("khata-opening", $"Khata of {name} brought in", CreditAccounts.Ledger, "3100"),
            };
            if (Make(ids, e.OutletId, Local(e.At, Countries.Get(outlets[e.OutletId].CountryCode)), source, $"khata:{e.Id}", memo, e.Currency, now,
                (debit, amount, 0), (credit, 0, amount)) is { } j) made.Add(j);
        }

        // Hotel: food charged to a room is a sale above, owed by the guest (1060). Check-out adds the nights and extras; what guests pay, in advance or at the end, comes off.
        foreach (var x in await Stays.ToPostAsync(db, ct))
            if (Make(ids, x.OutletId, Local(x.At, Countries.Get(outlets[x.OutletId].CountryCode)), x.Source, x.Key, x.Memo, x.Currency, now,
                x.Method is null ? [(Stays.Ledger, x.Net + x.Tax, 0), (Stays.Income, 0, x.Net), ("2100", 0, x.Tax)]
                : x.Net > 0 ? [(MoneyAccount(x.Method), x.Net, 0), (Stays.Ledger, 0, x.Net)] : [(Stays.Ledger, -x.Net, 0), (MoneyAccount(x.Method), 0, -x.Net)]) is { } j) made.Add(j);

        // Central kitchens (head office): raw ingredients bought in are food purchases; a delivery received by an outlet is the
        // outlet's food purchase, owed to head office, and head office's income.
        var kitchens = await db.Kitchens.ToDictionaryAsync(k => k.Id, ct);
        var goodsIn = await db.KitchenGoodsIn.Where(g => !db.Journals.Any(j => j.SourceKey == "kitchen-in:" + g.Id.ToString())).ToListAsync(ct);
        var names = goodsIn.Count == 0 ? [] : await db.Ingredients.ToDictionaryAsync(i => i.Id, i => i.Name, ct);
        foreach (var g in goodsIn)
        {
            var k = kitchens[g.KitchenId];
            var c = Countries.Get(k.CountryCode);
            var v = Billing.ToInr(c, Math.Round(g.Quantity * g.UnitCost, 2, MidpointRounding.AwayFromZero));
            if (Make(ids, null, Local(g.At, c), "kitchen-in", $"kitchen-in:{g.Id}", $"{k.Name}: {g.Quantity:0.###} {names.GetValueOrDefault(g.IngredientId)}{(g.Supplier is null ? "" : $" from {g.Supplier}")}",
                "INR", now, ("5000", v, 0), ("2000", 0, v)) is { } j) made.Add(j);
        }
        var kitchenIn = await db.KitchenDeliveries.Include(d => d.Lines).Where(d => d.Status == KitchenDeliveryStatus.Received
            && !db.Journals.Any(j => j.SourceKey == "kitchen:" + d.Id.ToString())).ToListAsync(ct);
        foreach (var d in kitchenIn)
        {
            var c = Countries.Get(outlets[d.OutletId].CountryCode);
            var value = Math.Round(d.Lines.Sum(l => (l.ReceivedQuantity ?? l.Quantity) * l.UnitCost), 2, MidpointRounding.AwayFromZero);
            var memo = $"Central kitchen delivery {d.Id} from {kitchens[d.KitchenId].Name}";
            var date = Local(d.ReceivedAt ?? d.SentAt, c);
            if (Make(ids, d.OutletId, date, "kitchen", $"kitchen:{d.Id}", memo, d.Currency, now, ("5000", value, 0), ("2400", 0, value)) is { } a) made.Add(a);
            var inr = Billing.ToInr(c, value);
            if (Make(ids, null, date, "kitchen", $"kitchen-hq:{d.Id}", $"{memo} to {outlets[d.OutletId].Name}", "INR", now, ("1300", inr, 0), ("4520", 0, inr)) is { } b) made.Add(b);
        }

        var fees = await db.FranchiseLeads.Where(l => l.FeePaidAt != null && l.FranchiseFee != null
            && !db.Journals.Any(j => j.SourceKey == "franchise-fee:" + l.Id.ToString())).ToListAsync(ct);
        foreach (var l in fees)
        {
            var c = Countries.Get(l.CountryCode);
            var fee = l.FranchiseFee!.Value;
            // Rate fixed when the fee was recorded; older rows fall back to the usual VAT/GST rate.
            var tax = R(fee * (l.FeeTaxRate ?? (l.CountryCode == "NP" ? 0.13m : 0.18m)));
            if (Make(ids, null, Local(l.FeePaidAt!.Value, c), "franchise-fee", $"franchise-fee:{l.Id}", $"Franchise fee from {l.CompanyName ?? l.Name} ({l.City})", "INR", now,
                ("1010", Billing.ToInr(c, fee + tax), 0), ("4510", 0, Billing.ToInr(c, fee)), ("2100", 0, Billing.ToInr(c, tax))) is { } j) made.Add(j);
        }

        var repairs = await db.EquipmentJobs.Where(j => j.Status == EquipmentJobStatus.Fixed && j.Cost > 0
            && !db.Journals.Any(x => x.SourceKey == "repair:" + j.Id.ToString())).ToListAsync(ct);
        foreach (var r in repairs)
        {
            var c = Countries.Get(outlets[r.OutletId].CountryCode);
            var credit = r.PaidWith switch { "Cash" => "1000", "Bank" => "1010", _ => "2000" };
            if (Make(ids, r.OutletId, Local(r.FixedAt ?? r.ReportedAt, c), "repair", $"repair:{r.Id}",
                $"{(r.Kind == EquipmentJobKind.Service ? "Service" : "Repair")}: {r.Description}{(r.Vendor is null ? "" : $" ({r.Vendor})")}", r.Currency, now,
                ("6300", r.Cost!.Value, 0), (credit, 0, r.Cost!.Value)) is { } j) made.Add(j);
        }

        var cateringPays = await db.CateringPayments.Where(p => !db.Journals.Any(x => x.SourceKey == "catering-pay:" + p.Id.ToString()))
            .Join(db.CateringOrders, p => p.CateringOrderId, c => c.Id, (p, c) => new { p, c }).ToListAsync(ct);
        foreach (var x in cateringPays)
        {
            var c = Countries.Get(outlets[x.c.OutletId].CountryCode);
            if (Make(ids, x.c.OutletId, Local(x.p.At, c), "catering", $"catering-pay:{x.p.Id}", $"Catering payment from {x.c.CustomerName} for {x.c.EventDate:d MMM}",
                x.c.Currency, now, (MoneyAccount(x.p.Method), x.p.Amount, 0), ("2600", 0, x.p.Amount)) is { } j) made.Add(j);
        }
        var cateringDone = await db.CateringOrders.Where(o => o.DeliveredAt != null && !db.Journals.Any(x => x.SourceKey == "catering:" + o.Id.ToString())).ToListAsync(ct);
        foreach (var o in cateringDone)
        {
            var c = Countries.Get(outlets[o.OutletId].CountryCode);
            if (Make(ids, o.OutletId, Local(o.DeliveredAt!.Value, c), "catering", $"catering:{o.Id}", $"Catering for {o.CustomerName}, {o.Guests} guests",
                o.Currency, now, ("2600", o.Total, 0), ("4000", 0, o.Subtotal), ("2100", 0, o.Tax)) is { } j) made.Add(j);
        }

        // The cash drawer: money put in comes from the bank, money taken out is a small expense, and a count that doesn't match is written off.
        var moves = await db.TillMovements.Where(m => !db.Journals.Any(x => x.SourceKey == "till-move:" + m.Id.ToString()))
            .Join(db.TillSessions, m => m.TillSessionId, t => t.Id, (m, t) => new { m, t }).ToListAsync(ct);
        foreach (var x in moves)
        {
            var c = Countries.Get(outlets[x.t.OutletId].CountryCode);
            if (Make(ids, x.t.OutletId, Local(x.m.At, c), "till", $"till-move:{x.m.Id}", $"{(x.m.In ? "Cash put in till" : "Paid from till")}: {x.m.Reason}", x.t.Currency, now,
                x.m.In ? [("1000", x.m.Amount, 0), ("1010", 0, x.m.Amount)] : [("6900", x.m.Amount, 0), ("1000", 0, x.m.Amount)]) is { } j) made.Add(j);
        }
        var counts = await db.TillSessions.Where(t => t.ClosedAt != null && t.CountedCash != t.ExpectedCash
            && !db.Journals.Any(x => x.SourceKey == "till:" + t.Id.ToString())).ToListAsync(ct);
        foreach (var t in counts)
        {
            var c = Countries.Get(outlets[t.OutletId].CountryCode);
            var diff = t.CountedCash!.Value - t.ExpectedCash!.Value;
            if (Make(ids, t.OutletId, Local(t.ClosedAt!.Value, c), "till", $"till:{t.Id}", $"Till count {(diff > 0 ? "over" : "short")}{(t.Note is null ? "" : $": {t.Note}")}", t.Currency, now,
                diff > 0 ? [("1000", diff, 0), ("6900", 0, diff)] : [("6900", -diff, 0), ("1000", 0, -diff)]) is { } j) made.Add(j);
        }

        if (made.Count == 0) return 0;
        db.Journals.AddRange(made);
        await db.SaveChangesAsync(ct);
        return made.Count;
    }

    // ---- Books and access ----

    static async Task<(int? OutletId, string Name, CountryRules Country, IResult? Error)> BookAsync(AppDb db, string book, ClaimsPrincipal user)
    {
        var hqRole = Roles.IsHeadOffice(user.Role());
        if (book == HqBook) return hqRole ? (null, "Head office", Countries.India, null) : (null, "", Countries.India, Results.Forbid());
        if (!int.TryParse(book, out var id)) return (null, "", Countries.India, Results.NotFound());
        if (!hqRole && !(user.Role() == Roles.Manager && user.OutletId() == id)) return (null, "", Countries.India, Results.Forbid());
        var o = await db.Outlets.FindAsync(id);
        return o is null ? (null, "", Countries.India, Results.NotFound()) : (o.Id, o.Name, Countries.Get(o.CountryCode), null);
    }

    public static DateOnly FiscalYearStart(CountryRules c, DateOnly d) => c.Code == "NP"
        ? Invoicing.NepalFiscalYearStarts.LastOrDefault(y => y.Starts <= d).Starts is var s && s != default ? s : new DateOnly(d.Year, 7, 16)
        : new DateOnly(d.Month >= 4 ? d.Year : d.Year - 1, 4, 1);

    sealed record Sum(int AccountId, decimal Debit, decimal Credit);

    static async Task<Dictionary<int, (decimal Debit, decimal Credit)>> SumsAsync(AppDb db, int? outletId, DateOnly? from, DateOnly to)
    {
        var q = db.JournalLines.Join(db.Journals, l => l.JournalId, j => j.Id, (l, j) => new { l, j }).Where(x => x.j.OutletId == outletId && x.j.Date <= to);
        if (from is DateOnly f) q = q.Where(x => x.j.Date >= f);
        return (await q.GroupBy(x => x.l.AccountId).Select(g => new Sum(g.Key, g.Sum(x => x.l.Debit), g.Sum(x => x.l.Credit))).ToListAsync())
            .ToDictionary(s => s.AccountId, s => (s.Debit, s.Credit));
    }

    /// <summary>Balance in the account's natural direction: debit for assets and expenses, credit for the rest.</summary>
    static decimal Natural(AccountType t, decimal debit, decimal credit) => t is AccountType.Asset or AccountType.Expense ? debit - credit : credit - debit;

    public static async Task<ProfitAndLoss> PnlAsync(AppDb db, int? outletId, string name, CountryRules c, DateOnly from, DateOnly to)
    {
        var accounts = await db.Accounts.OrderBy(a => a.Code).ToListAsync();
        var sums = await SumsAsync(db, outletId, from, to);
        List<PnlLine> Lines(AccountType t) => accounts.Where(a => a.Type == t && sums.ContainsKey(a.Id))
            .Select(a => new PnlLine(a.Code, a.Name, Natural(t, sums[a.Id].Debit, sums[a.Id].Credit))).Where(l => l.Amount != 0).ToList();
        var income = Lines(AccountType.Income);
        var expenses = Lines(AccountType.Expense);
        var ti = income.Sum(l => l.Amount);
        var te = expenses.Sum(l => l.Amount);
        var sales = income.Where(l => l.Code is "4000" or "4100").Sum(l => l.Amount);
        decimal? Share(params string[] codes) => sales > 0 ? Math.Round(expenses.Where(l => codes.Contains(l.Code)).Sum(l => l.Amount) / sales, 3) : null;
        return new ProfitAndLoss(outletId?.ToString() ?? HqBook, outletId is null ? "INR" : c.Currency, from, to, income, ti, expenses, te, ti - te,
            Share("5000"), Share("6000", "6010", "6020"));
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/accounting").WithTags("Accounting").RequireAuthorization(p => p.RequireRole([.. Roles.HeadOfficeRoles, Roles.Manager]));

        g.MapGet("/accounts", async (AppDb db) =>
        {
            await EnsureChartAsync(db);
            return (await db.Accounts.OrderBy(a => a.Code).ToListAsync()).Select(a => new LedgerAccountDto(a.Id, a.Code, a.Name, a.Type.ToString(), a.System, a.Active));
        });

        g.MapPost("/accounts", async (SaveAccount req, AppDb db) =>
        {
            if (!System.Text.RegularExpressions.Regex.IsMatch(req.Code ?? "", "^[0-9]{4,6}$")) return Problem("Use a 4 to 6 digit code.");
            if (string.IsNullOrWhiteSpace(req.Name) || req.Name.Trim().Length > 80) return Problem("Give the account a name.");
            if (await db.Accounts.AnyAsync(a => a.Code == req.Code)) return Results.Conflict($"Account {req.Code} already exists.");
            var a = new LedgerAccount { Code = req.Code!, Name = req.Name.Trim(), Type = req.Type, Active = req.Active };
            db.Accounts.Add(a);
            await db.SaveChangesAsync();
            return Results.Created($"/api/accounting/accounts/{a.Id}", new LedgerAccountDto(a.Id, a.Code, a.Name, a.Type.ToString(), a.System, a.Active));
        }).RequireAuthorization(Access.HeadOfficePolicy);

        g.MapPut("/accounts/{id:int}", async (int id, SaveAccount req, AppDb db) =>
        {
            var a = await db.Accounts.FindAsync(id);
            if (a is null) return Results.NotFound();
            if (string.IsNullOrWhiteSpace(req.Name) || req.Name.Trim().Length > 80) return Problem("Give the account a name.");
            if (a.System && (req.Type != a.Type || !req.Active)) return Problem("The app posts to this account automatically: you can rename it, but not change its type or switch it off.");
            (a.Name, a.Type, a.Active) = (req.Name.Trim(), req.Type, req.Active);
            await db.SaveChangesAsync();
            return Results.Ok(new LedgerAccountDto(a.Id, a.Code, a.Name, a.Type.ToString(), a.System, a.Active));
        }).RequireAuthorization(Access.HeadOfficePolicy);

        g.MapPost("/post", async (AppDb db, TimeProvider clock) => Results.Ok(new { posted = await PostAsync(db, clock) })).RequireAuthorization(Access.HeadOfficePolicy);

        g.MapGet("/books", async (AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var now = clock.GetUtcNow();
            var list = new List<BookInfo>();
            if (Roles.IsHeadOffice(user.Role()))
            {
                var t = Local(now, Countries.India);
                list.Add(new BookInfo(HqBook, "Head office", "INR", FiscalYearStart(Countries.India, t), t, "GST"));
            }
            foreach (var o in await db.Outlets.OrderBy(o => o.Id).ToListAsync())
            {
                if (!Roles.IsHeadOffice(user.Role()) && !(user.Role() == Roles.Manager && user.OutletId() == o.Id)) continue;
                var c = Countries.Get(o.CountryCode);
                var t = Local(now, c);
                list.Add(new BookInfo(o.Id.ToString(), o.Name, c.Currency, FiscalYearStart(c, t), t, c.TaxName));
            }
            return Results.Ok(list);
        });

        g.MapGet("/{book}/trial-balance", async (string book, DateOnly? from, DateOnly? to, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var (outletId, _, c, error) = await BookAsync(db, book, user);
            if (error is not null) return error;
            await PostAsync(db, clock);
            var (f, t) = Range(c, from, to, clock);
            var accounts = await db.Accounts.OrderBy(a => a.Code).ToListAsync();
            // Balance-sheet accounts carry their history; income and expense accounts show the period.
            var all = await SumsAsync(db, outletId, null, t);
            var period = await SumsAsync(db, outletId, f, t);
            var rows = accounts.Select(a =>
            {
                var s = a.Type is AccountType.Income or AccountType.Expense ? period.GetValueOrDefault(a.Id) : all.GetValueOrDefault(a.Id);
                var net = s.Debit - s.Credit;
                return new BalanceRow(a.Code, a.Name, a.Type.ToString(), net > 0 ? net : 0, net < 0 ? -net : 0, Natural(a.Type, s.Debit, s.Credit));
            }).Where(r => r.Debit != 0 || r.Credit != 0).ToList();
            // Profit from before the period sits in retained earnings so the trial balance still balances.
            var earlier = accounts.Where(a => a.Type is AccountType.Income or AccountType.Expense)
                .Sum(a => all.GetValueOrDefault(a.Id).Credit - all.GetValueOrDefault(a.Id).Debit - (period.GetValueOrDefault(a.Id).Credit - period.GetValueOrDefault(a.Id).Debit));
            if (earlier != 0) rows.Add(new BalanceRow("3100", "Retained earnings (before this period)", "Equity", earlier < 0 ? -earlier : 0, earlier > 0 ? earlier : 0, earlier));
            rows = rows.OrderBy(r => r.Code).ToList();
            return Results.Ok(new TrialBalance(book, outletId is null ? "INR" : c.Currency, f, t, rows, rows.Sum(r => r.Debit), rows.Sum(r => r.Credit)));
        });

        g.MapGet("/{book}/pnl", async (string book, DateOnly? from, DateOnly? to, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var (outletId, name, c, error) = await BookAsync(db, book, user);
            if (error is not null) return error;
            await PostAsync(db, clock);
            var (f, t) = Range(c, from, to, clock);
            return Results.Ok(await PnlAsync(db, outletId, name, c, f, t));
        });

        g.MapGet("/{book}/balance-sheet", async (string book, DateOnly? at, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var (outletId, _, c, error) = await BookAsync(db, book, user);
            if (error is not null) return error;
            await PostAsync(db, clock);
            var day = at ?? Local(clock.GetUtcNow(), c);
            var accounts = await db.Accounts.OrderBy(a => a.Code).ToListAsync();
            var sums = await SumsAsync(db, outletId, null, day);
            List<PnlLine> Lines(AccountType t) => accounts.Where(a => a.Type == t && sums.ContainsKey(a.Id))
                .Select(a => new PnlLine(a.Code, a.Name, Natural(t, sums[a.Id].Debit, sums[a.Id].Credit))).Where(l => l.Amount != 0).ToList();
            var assets = Lines(AccountType.Asset);
            var liabilities = Lines(AccountType.Liability);
            var equity = Lines(AccountType.Equity);
            var profit = accounts.Where(a => a.Type is AccountType.Income or AccountType.Expense && sums.ContainsKey(a.Id)).Sum(a => sums[a.Id].Credit - sums[a.Id].Debit);
            if (profit != 0) equity.Add(new PnlLine("3100", "Profit to date (retained earnings)", profit));
            decimal ta = assets.Sum(l => l.Amount), tl = liabilities.Sum(l => l.Amount), te = equity.Sum(l => l.Amount);
            return Results.Ok(new BalanceSheet(book, outletId is null ? "INR" : c.Currency, day, assets, ta, liabilities, tl, equity, te, ta == tl + te));
        });

        // Any account's movements with a running balance. The cash book is account 1000.
        g.MapGet("/{book}/ledger", async (string book, string? account, DateOnly? from, DateOnly? to, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var (outletId, _, c, error) = await BookAsync(db, book, user);
            if (error is not null) return error;
            await PostAsync(db, clock);
            var a = await db.Accounts.SingleOrDefaultAsync(x => x.Code == (account ?? "1000"));
            if (a is null) return Results.NotFound();
            var (f, t) = Range(c, from, to, clock);
            var before = await db.JournalLines.Where(l => l.AccountId == a.Id && db.Journals.Any(j => j.Id == l.JournalId && j.OutletId == outletId && j.Date < f))
                .GroupBy(_ => 1).Select(x => new { D = x.Sum(l => l.Debit), C = x.Sum(l => l.Credit) }).FirstOrDefaultAsync();
            var opening = a.Type is AccountType.Income or AccountType.Expense ? 0 : Natural(a.Type, before?.D ?? 0, before?.C ?? 0);
            var lines = await db.JournalLines.Join(db.Journals, l => l.JournalId, j => j.Id, (l, j) => new { l, j })
                .Where(x => x.l.AccountId == a.Id && x.j.OutletId == outletId && x.j.Date >= f && x.j.Date <= t)
                .OrderBy(x => x.j.Date).ThenBy(x => x.j.Id).Take(5000).ToListAsync();
            var bal = opening;
            var rows = lines.Select(x => { bal += Natural(a.Type, x.l.Debit, x.l.Credit); return new LedgerRow(x.j.Id, x.j.Date, x.j.Source, x.j.Memo, x.l.Debit, x.l.Credit, bal); }).ToList();
            return Results.Ok(new Ledger(book, outletId is null ? "INR" : c.Currency, a.Code, a.Name, f, t, opening, rows, bal));
        });

        // VAT (Nepal) or GST (India) by month: tax collected on sales less refunds, tax paid on fees and commission, and what's left to pay.
        g.MapGet("/{book}/tax", async (string book, DateOnly? from, DateOnly? to, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var (outletId, _, c, error) = await BookAsync(db, book, user);
            if (error is not null) return error;
            await PostAsync(db, clock);
            var (f, t) = Range(c, from, to, clock);
            var ids = await db.Accounts.Where(a => a.Code == "4000" || a.Code == "4100" || a.Code == "2100" || a.Code == "1100").ToDictionaryAsync(a => a.Code, a => a.Id);
            var rows = await db.JournalLines.Join(db.Journals, l => l.JournalId, j => j.Id, (l, j) => new { l, j })
                .Where(x => x.j.OutletId == outletId && x.j.Date >= f && x.j.Date <= t && ids.Values.Contains(x.l.AccountId))
                .Select(x => new { x.j.Date, x.l.AccountId, x.l.Debit, x.l.Credit }).ToListAsync();
            var months = rows.GroupBy(r => new DateOnly(r.Date.Year, r.Date.Month, 1)).OrderBy(m => m.Key).Select(m =>
            {
                decimal Net(string code, bool credit) => m.Where(r => r.AccountId == ids[code]).Sum(r => credit ? r.Credit - r.Debit : r.Debit - r.Credit);
                var output = Net("2100", true);
                var input = Net("1100", false);
                return new TaxMonth(m.Key.ToString("MMM yyyy", CultureInfo.InvariantCulture), Net("4000", true) + Net("4100", true), output, input, output - input);
            }).ToList();
            return Results.Ok(new TaxReport(book, outletId is null ? "INR" : c.Currency, outletId is null ? "GST" : c.TaxName, f, t, months,
                months.Sum(m => m.OutputTax), months.Sum(m => m.InputTax), months.Sum(m => m.Net)));
        });

        g.MapGet("/{book}/journals", async (string book, DateOnly? from, DateOnly? to, string? source, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var (outletId, _, c, error) = await BookAsync(db, book, user);
            if (error is not null) return error;
            await PostAsync(db, clock);
            var (f, t) = Range(c, from, to, clock);
            var q = db.Journals.Include(j => j.Lines).Where(j => j.OutletId == outletId && j.Date >= f && j.Date <= t);
            if (!string.IsNullOrEmpty(source)) q = q.Where(j => j.Source == source);
            var list = await q.OrderByDescending(j => j.Date).ThenByDescending(j => j.Id).Take(500).ToListAsync();
            var accounts = await db.Accounts.ToDictionaryAsync(a => a.Id);
            return Results.Ok(list.Select(j => Dto(j, accounts)));
        });

        // A journal entered by hand: rent, bills, paying a supplier, card or wallet money landing in the bank, opening balances.
        g.MapPost("/{book}/journals", async (string book, ManualJournal req, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var (outletId, _, c, error) = await BookAsync(db, book, user);
            if (error is not null) return error;
            await EnsureChartAsync(db);
            if (string.IsNullOrWhiteSpace(req.Memo)) return Problem("Say what the journal is for.");
            var lines = req.Lines?.Where(l => l.Debit != 0 || l.Credit != 0).ToList() ?? [];
            if (lines.Count < 2) return Problem("A journal needs at least two lines.");
            if (lines.Any(l => l.Debit < 0 || l.Credit < 0 || (l.Debit > 0 && l.Credit > 0))) return Problem("Each line is either a debit or a credit, not negative.");
            if (lines.Sum(l => l.Debit) != lines.Sum(l => l.Credit)) return Problem($"Debits ({lines.Sum(l => l.Debit):0.00}) and credits ({lines.Sum(l => l.Credit):0.00}) must be equal.");
            var accounts = await db.Accounts.ToDictionaryAsync(a => a.Code);
            if (lines.FirstOrDefault(l => !accounts.TryGetValue(l.AccountCode, out var a) || !a.Active) is { } bad) return Problem($"No account {bad.AccountCode}.");
            if (Math.Abs(req.Date.DayNumber - Local(clock.GetUtcNow(), c).DayNumber) > 400) return Problem("Pick a date within the last year.");
            var j = new Journal
            {
                OutletId = outletId, Date = req.Date, Source = "manual", Memo = req.Memo.Trim()[..Math.Min(200, req.Memo.Trim().Length)], Currency = outletId is null ? "INR" : c.Currency,
                CreatedAt = clock.GetUtcNow(), CreatedByUserId = user.UserId(),
                Lines = lines.Select(l => new JournalLine { AccountId = accounts[l.AccountCode].Id, Debit = R(l.Debit), Credit = R(l.Credit), Note = l.Note?.Trim() is { Length: > 0 } n ? n[..Math.Min(200, n.Length)] : null }).ToList(),
            };
            db.Journals.Add(j);
            await db.SaveChangesAsync();
            return Results.Created($"/api/accounting/{book}/journals/{j.Id}", Dto(j, accounts.Values.ToDictionary(a => a.Id)));
        });

        // Journals are never edited or deleted: a mistake is put right by reversing it.
        g.MapPost("/{book}/journals/{id:long}/reverse", async (string book, long id, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var (outletId, _, c, error) = await BookAsync(db, book, user);
            if (error is not null) return error;
            var j = await db.Journals.Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == id && x.OutletId == outletId);
            if (j is null) return Results.NotFound();
            if (j.Source != "manual") return Problem("Automatic journals follow the sale, refund or payroll they came from. Change that instead.");
            if (j.ReversedById is not null) return Results.Conflict("Already reversed.");
            var r = new Journal { OutletId = outletId, Date = Local(clock.GetUtcNow(), c), Source = "manual", Memo = $"Reverses: {j.Memo}"[..Math.Min(200, j.Memo.Length + 10)],
                Currency = j.Currency, CreatedAt = clock.GetUtcNow(), CreatedByUserId = user.UserId(),
                Lines = j.Lines.Select(l => new JournalLine { AccountId = l.AccountId, Debit = l.Credit, Credit = l.Debit, Note = l.Note }).ToList() };
            db.Journals.Add(r);
            await db.SaveChangesAsync();
            j.ReversedById = r.Id;
            await db.SaveChangesAsync();
            var accounts = await db.Accounts.ToDictionaryAsync(a => a.Id);
            return Results.Ok(Dto(r, accounts));
        });

        // All books in rupees. Royalties are income at head office and a cost at the outlets, so they cancel out for the franchise as a whole.
        g.MapGet("/consolidated", async (DateOnly? from, DateOnly? to, AppDb db, TimeProvider clock) =>
        {
            await PostAsync(db, clock);
            var (f, t) = Range(Countries.India, from, to, clock);
            var rows = new List<ConsolidatedRow>();
            var hq = await PnlAsync(db, null, "Head office", Countries.India, f, t);
            rows.Add(new ConsolidatedRow(HqBook, "Head office", "INR", hq.TotalIncome, hq.TotalExpenses, hq.Profit));
            decimal intercompany = hq.Income.Where(l => l.Code is "4500" or "4510").Sum(l => l.Amount);
            foreach (var o in await db.Outlets.OrderBy(o => o.Id).ToListAsync())
            {
                var c = Countries.Get(o.CountryCode);
                var p = await PnlAsync(db, o.Id, o.Name, c, f, t);
                rows.Add(new ConsolidatedRow(o.Id.ToString(), o.Name, c.Currency, Billing.ToInr(c, p.TotalIncome), Billing.ToInr(c, p.TotalExpenses), Billing.ToInr(c, p.Profit)));
            }
            return Results.Ok(new Consolidated(f, t, rows, rows.Sum(r => r.IncomeInr) - intercompany, rows.Sum(r => r.ExpensesInr) - intercompany, rows.Sum(r => r.ProfitInr), intercompany));
        }).RequireAuthorization(Access.HeadOfficePolicy);

        // ---- Exports ----

        // Journal lines as CSV, laid out for ERPNext's Journal Entry import (one row per line, entries grouped by ID).
        g.MapGet("/{book}/export.csv", async (string book, DateOnly? from, DateOnly? to, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var (outletId, name, c, error) = await BookAsync(db, book, user);
            if (error is not null) return error;
            await PostAsync(db, clock);
            var (f, t) = Range(c, from, to, clock);
            var accounts = await db.Accounts.ToDictionaryAsync(a => a.Id);
            var list = await db.Journals.Include(j => j.Lines).Where(j => j.OutletId == outletId && j.Date >= f && j.Date <= t).OrderBy(j => j.Date).ThenBy(j => j.Id).ToListAsync();
            var sb = new StringBuilder("ID,Entry Type,Posting Date,User Remark,Account (Accounting Entries),Debit (Accounting Entries),Credit (Accounting Entries)\n");
            foreach (var j in list)
            {
                var first = true;
                foreach (var l in j.Lines)
                {
                    var a = accounts[l.AccountId];
                    sb.Append(string.Join(',', first ? $"NG-{j.Id}" : "", first ? "Journal Entry" : "", first ? j.Date.ToString("yyyy-MM-dd") : "", first ? Csv(j.Memo) : "",
                        Csv($"{a.Code} - {a.Name}"), l.Debit.ToString("0.00", CultureInfo.InvariantCulture), l.Credit.ToString("0.00", CultureInfo.InvariantCulture))).Append('\n');
                    first = false;
                }
            }
            return Results.File(Encoding.UTF8.GetBytes(sb.ToString()), "text/csv", $"journals-{Slug(name)}-{f:yyyy-MM-dd}-to-{t:yyyy-MM-dd}.csv");
        });

        // Journal vouchers in Tally's XML import format. Ledgers are named "code - name"; create them in Tally first or let Tally make them.
        g.MapGet("/{book}/export-tally.xml", async (string book, DateOnly? from, DateOnly? to, AppDb db, ClaimsPrincipal user, TimeProvider clock) =>
        {
            var (outletId, name, c, error) = await BookAsync(db, book, user);
            if (error is not null) return error;
            await PostAsync(db, clock);
            var (f, t) = Range(c, from, to, clock);
            var accounts = await db.Accounts.ToDictionaryAsync(a => a.Id);
            var list = await db.Journals.Include(j => j.Lines).Where(j => j.OutletId == outletId && j.Date >= f && j.Date <= t).OrderBy(j => j.Date).ThenBy(j => j.Id).ToListAsync();
            var messages = list.Select(j => new XElement("TALLYMESSAGE",
                new XElement("VOUCHER", new XAttribute("VCHTYPE", "Journal"), new XAttribute("ACTION", "Create"),
                    new XElement("DATE", j.Date.ToString("yyyyMMdd")), new XElement("VOUCHERTYPENAME", "Journal"), new XElement("VOUCHERNUMBER", $"NG-{j.Id}"),
                    new XElement("NARRATION", j.Memo),
                    j.Lines.Select(l => new XElement("ALLLEDGERENTRIES.LIST",
                        new XElement("LEDGERNAME", $"{accounts[l.AccountId].Code} - {accounts[l.AccountId].Name}"),
                        new XElement("ISDEEMEDPOSITIVE", l.Debit > 0 ? "Yes" : "No"),
                        // Tally signs debits negative and credits positive.
                        new XElement("AMOUNT", (l.Debit > 0 ? -l.Debit : l.Credit).ToString("0.00", CultureInfo.InvariantCulture)))))));
            var doc = new XDocument(new XElement("ENVELOPE",
                new XElement("HEADER", new XElement("TALLYREQUEST", "Import Data")),
                new XElement("BODY", new XElement("IMPORTDATA",
                    new XElement("REQUESTDESC", new XElement("REPORTNAME", "Vouchers")),
                    new XElement("REQUESTDATA", messages)))));
            return Results.File(Encoding.UTF8.GetBytes(doc.ToString()), "application/xml", $"tally-{Slug(name)}-{f:yyyy-MM-dd}-to-{t:yyyy-MM-dd}.xml");
        });
    }

    static JournalDto Dto(Journal j, Dictionary<int, LedgerAccount> accounts) =>
        new(j.Id, j.Date, j.Source, j.SourceKey, j.Memo, j.Currency, j.ReversedById is not null,
            j.Lines.Select(l => new JournalLineDto(accounts[l.AccountId].Code, accounts[l.AccountId].Name, l.Debit, l.Credit, l.Note)).ToList());

    static (DateOnly From, DateOnly To) Range(CountryRules c, DateOnly? from, DateOnly? to, TimeProvider clock)
    {
        var t = to ?? Local(clock.GetUtcNow(), c);
        return (from ?? FiscalYearStart(c, t), t);
    }

    static IResult Problem(string message) => Results.ValidationProblem(new Dictionary<string, string[]> { ["accounting"] = [message] });
    static string Csv(string s) => s.IndexOfAny([',', '"', '\n']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
    static string Slug(string s) => new string(s.ToLowerInvariant().Select(ch => char.IsLetterOrDigit(ch) ? ch : '-').ToArray());
}

/// <summary>Keeps the books up to date in the background, so reports open quickly.</summary>
public class AccountingSweeper(IServiceScopeFactory scopes, Hosting.Restaurants restaurants, IConfiguration cfg, TimeProvider clock, ILogger<AccountingSweeper> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var minutes = cfg.GetValue("Accounting:PostMinutes", 15);
        if (minutes <= 0) return;
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(minutes));
        do
        {
            try
            {
                await restaurants.ForEachAsync("Posting to the books", async () =>
                {
                    using var scope = scopes.CreateScope();
                    await Accounting.PostAsync(scope.ServiceProvider.GetRequiredService<AppDb>(), clock, ct);
                }, ct);
            }
            catch (Exception e) when (e is not OperationCanceledException) { log.LogWarning(e, "Posting to the books failed"); }
        } while (await timer.WaitForNextTickAsync(ct));
    }
}
