using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using NepalBilling.Data;
using NepalBilling.Rules;

namespace NepalBilling.Api;

public record CbmsState(bool On, string? User, DateTimeOffset? Since, int Sent, int Waiting, int Failing, string? LastError, DateTimeOffset? LastSentAt);

/// <summary>
/// Sends bills, sales returns and cancelled bills to the Inland Revenue Department's Central Billing Monitoring System. Billing never waits for it:
/// what can't be sent now is tried again, with longer and longer gaps. Written from the published description and only ever tried against a stand-in.
/// Two readings to confirm with the department: total_sales includes VAT, and a cancelled bill is sent as a return numbered "[bill]-R".
/// </summary>
public static class Cbms
{
    public const string Client = "cbms";
    static readonly TimeSpan RealTime = TimeSpan.FromMinutes(5);

    public sealed record Payload(
        [property: JsonPropertyName("username")] string Username,
        [property: JsonPropertyName("password")] string Password,
        [property: JsonPropertyName("seller_pan")] string SellerPan,
        [property: JsonPropertyName("buyer_pan")] string BuyerPan,
        [property: JsonPropertyName("fiscal_year")] string FiscalYear,
        [property: JsonPropertyName("buyer_name")] string BuyerName,
        [property: JsonPropertyName("invoice_number"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? InvoiceNumber,
        [property: JsonPropertyName("invoice_date"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? InvoiceDate,
        [property: JsonPropertyName("ref_invoice_number"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RefInvoiceNumber,
        [property: JsonPropertyName("credit_note_number"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CreditNoteNumber,
        [property: JsonPropertyName("credit_note_date"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CreditNoteDate,
        [property: JsonPropertyName("reason_for_return"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Reason,
        [property: JsonPropertyName("total_sales")] decimal TotalSales,
        [property: JsonPropertyName("taxable_sales_vat")] decimal Taxable,
        [property: JsonPropertyName("vat")] decimal Vat,
        [property: JsonPropertyName("isrealtime")] bool IsRealTime,
        [property: JsonPropertyName("datetimeClient")] DateTime At)
    {
        // This program only bills VAT at 13%: no excise, health tax, education fee, exports or exempt sales.
        [JsonPropertyName("excisable_amount")] public decimal Excisable => 0;
        [JsonPropertyName("excise")] public decimal Excise => 0;
        [JsonPropertyName("taxable_sales_hst")] public decimal TaxableHst => 0;
        [JsonPropertyName("hst")] public decimal Hst => 0;
        [JsonPropertyName("amount_for_esf")] public decimal AmountForEsf => 0;
        [JsonPropertyName("esf")] public decimal Esf => 0;
        [JsonPropertyName("export_sales")] public decimal Export => 0;
        [JsonPropertyName("tax_exempted_sales")] public decimal Exempt => 0;
    }

    static string Miti(DateTimeOffset at) => Nepal.Miti(at)?.Dotted ?? throw new InvalidOperationException($"No Nepali date for {at:yyyy-MM-dd}.");

    public static Payload Build(Bill b, CreditNote? c, Sending s, string user, string password, DateTimeOffset now)
    {
        var bill = s.Kind == SendKind.Bill;
        var (total, vat) = bill ? (b.Total, b.Vat) : c is null ? (b.CancelledTotal ?? b.Total, b.CancelledVat ?? b.Vat) : (c.Total, c.Vat);
        return new Payload(user, password, b.SellerPan, b.BuyerPan ?? "", FiscalYear.ForCbms(b.FiscalYear), b.BuyerName ?? "",
            bill ? b.Number : null, bill ? Miti(b.IssuedAt) : null,
            bill ? null : b.Number, bill ? null : c?.Number ?? $"{b.Number}-R", bill ? null : Miti(c?.IssuedAt ?? b.CancelledAt ?? now), bill ? null : c?.Reason ?? b.CancelReason,
            total, total - vat, vat, s.RealTime, Nepal.Local(now).DateTime);
    }

    /// <summary>What the department's answer code means. "Already there" counts as sent: an earlier try got through but its answer didn't.</summary>
    public static (bool Sent, string? Error) Read(SendKind kind, string body) => new string([.. body.Where(char.IsAsciiDigit)]) switch
    {
        "200" => (true, null),
        "100" => (false, "The tax department refused the CBMS user name or password."),
        "101" when kind == SendKind.Bill => (true, null),
        "101" or "105" => (false, "The tax department doesn't have the bill this return is for."),
        "102" => (false, "The tax department's system couldn't save it."),
        "104" => (false, "The tax department's system didn't accept the bill's details."),
        _ => (false, $"The tax department's system gave an unknown answer ({(body.Length > 60 ? body[..60] : body)})."),
    };

    public static void Queue(BillingDb db, SendKind kind, int bill, int? note, DateTimeOffset now) =>
        db.Sendings.Add(new Sending { Kind = kind, BillId = bill, CreditNoteId = note, CreatedAt = now, NextAt = now });

    public static string? StateText(Sending? s) => s is null ? null : s.SentAt is not null ? "Sent" : s.LastError is null ? "Waiting" : "Not sent";

    public static async Task<CbmsState> StateAsync(BillingDb db)
    {
        var c = await db.Companies.AsNoTracking().SingleAsync();
        var q = db.Sendings.AsNoTracking();
        return new(c.CbmsFrom is not null, c.CbmsUser, c.CbmsFrom, await q.CountAsync(s => s.SentAt != null), await q.CountAsync(s => s.SentAt == null && s.LastError == null),
            await q.CountAsync(s => s.SentAt == null && s.LastError != null), await q.Where(s => s.SentAt == null && s.LastError != null).OrderByDescending(s => s.Id).Select(s => s.LastError).FirstOrDefaultAsync(),
            await q.MaxAsync(s => s.SentAt));
    }

    /// <summary>Sends what's due for one company. Returns how many went through.</summary>
    public static async Task<int> SendDueAsync(BillingDb db, HttpClient http, Secrets secrets, TimeProvider clock, CancellationToken ct = default)
    {
        var company = await db.Companies.AsNoTracking().SingleAsync(ct);
        if (company.CbmsUser is null || company.CbmsFrom is null || secrets.Reveal(company.CbmsPassword) is not { } password) return 0;
        var (now, sent) = (clock.GetUtcNow(), 0);
        // Oldest first, and a return only after its bill has gone through.
        var due = await db.Sendings.Where(s => s.SentAt == null && s.NextAt <= now && (s.Kind == SendKind.Bill || db.Sendings.Any(b => b.BillId == s.BillId && b.Kind == SendKind.Bill && b.SentAt != null)))
            .OrderBy(s => s.Kind == SendKind.Bill ? 0 : 1).ThenBy(s => s.Id).Take(200).ToListAsync(ct);
        foreach (var s in due)
        {
            now = clock.GetUtcNow();
            var bill = await db.Bills.AsNoTracking().SingleAsync(b => b.Id == s.BillId, ct);
            var note = s.CreditNoteId is int n ? await db.CreditNotes.AsNoTracking().SingleAsync(c => c.Id == n, ct) : null;
            s.Attempts++;
            s.RealTime = now - s.CreatedAt < RealTime;
            var (ok, error, reached) = (false, (string?)"Couldn't reach the tax department's system.", false);
            try
            {
                using var res = await http.PostAsJsonAsync(s.Kind == SendKind.Bill ? "api/bill" : "api/billreturn", Build(bill, note, s, company.CbmsUser, password, now), ct);
                reached = res.IsSuccessStatusCode;
                (ok, error) = reached ? Read(s.Kind, await res.Content.ReadAsStringAsync(ct)) : (false, $"The tax department's system answered {(int)res.StatusCode}.");
            }
            catch (Exception e) when (e is HttpRequestException || e is TaskCanceledException && !ct.IsCancellationRequested) { }
            if (ok) { (s.SentAt, s.LastError) = (clock.GetUtcNow(), null); sent++; }
            else (s.LastError, s.NextAt) = (error, now + TimeSpan.FromMinutes(Math.Min(360, 2 * Math.Pow(2, Math.Min(s.Attempts, 8)))));
            await db.SaveChangesAsync(ct);
            if (!reached) break; // the line is down: the rest would only wait for the same time-out
        }
        return sent;
    }
}

/// <summary>Sends as soon as a bill is made, and looks for what's waiting every half minute (Cbms:SendSeconds; 0 switches it off).</summary>
public sealed class CbmsSender(Companies companies, IHttpClientFactory http, Secrets secrets, IConfiguration cfg, TimeProvider clock, ILogger<CbmsSender> log) : BackgroundService
{
    readonly SemaphoreSlim wake = new(0, 1);
    public void Wake() { try { wake.Release(); } catch (SemaphoreFullException) { } }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var seconds = cfg.GetValue("Cbms:SendSeconds", 30);
        if (seconds <= 0) return;
        while (!ct.IsCancellationRequested)
        {
            await wake.WaitAsync(TimeSpan.FromSeconds(seconds), ct);
            try
            {
                foreach (var c in await companies.AllAsync(ct))
                {
                    try { await using var db = companies.Open(c); await Cbms.SendDueAsync(db, http.CreateClient(Cbms.Client), secrets, clock, ct); }
                    catch (Exception e) when (e is not OperationCanceledException) { log.LogWarning(e, "Sending bills failed for {Company}", c); }
                }
            }
            catch (Exception e) when (e is not OperationCanceledException) { log.LogWarning(e, "Sending bills failed"); }
        }
    }
}
