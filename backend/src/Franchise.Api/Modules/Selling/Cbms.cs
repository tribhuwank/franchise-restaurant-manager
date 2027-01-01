using System.Text.Json.Serialization;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Selling;

public record CbmsStateDto(bool Available, bool On, string? User, DateTimeOffset? Since, int Sent, int Waiting, int Failing, string? LastError, DateTimeOffset? LastSentAt);
/// <param name="Password">Leave out to keep the saved one.</param>
public record SaveCbms(bool On, string? User, string? Password);

/// <summary>
/// Sends Nepal tax invoices, sales returns and cancelled invoices to the Inland Revenue Department's Central Billing Monitoring System.
/// Off until a manager types in the outlet's CBMS user name and password. Billing never waits for it: bills queue up and are tried again
/// with longer and longer gaps. Written from the published API description and only ever tried against a stand-in, not the real service.
/// The software itself must also be listed with the department before an outlet may rely on it.
/// </summary>
public static class Cbms
{
    public const string Client = "cbms";
    /// <summary>A bill sent within this long of being issued counts as sent in real time.</summary>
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
        [property: JsonPropertyName("excisable_amount")] decimal Excisable,
        [property: JsonPropertyName("excise")] decimal Excise,
        [property: JsonPropertyName("taxable_sales_hst")] decimal TaxableHst,
        [property: JsonPropertyName("hst")] decimal Hst,
        [property: JsonPropertyName("amount_for_esf")] decimal AmountForEsf,
        [property: JsonPropertyName("esf")] decimal Esf,
        [property: JsonPropertyName("export_sales")] decimal Export,
        [property: JsonPropertyName("tax_exempted_sales")] decimal Exempt,
        [property: JsonPropertyName("isrealtime")] bool IsRealTime,
        [property: JsonPropertyName("datetimeClient")] DateTime At);

    static string Miti(DateTimeOffset at)
    {
        var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, TimeZoneInfo.FindSystemTimeZoneById(Countries.Nepal.TimeZone)).DateTime);
        return BikramSambat.TryFrom(day)?.Dotted ?? throw new InvalidOperationException($"No Nepali date for {day:yyyy-MM-dd}.");
    }

    /// <summary>"2083/84" as the department writes it: "2083.084".</summary>
    static string FiscalYear(string label) => $"{label[..4]}.0{label[^2..]}";

    public static Payload Build(Invoice i, TaxSync s, Refund? r, string user, string password, DateTimeOffset now)
    {
        var bill = s.Kind == TaxSyncKind.Bill;
        var total = bill ? i.Total : r is null ? i.CancelledTotal ?? i.Total : r.CreditNoteTotal ?? Math.Min(r.Amount, i.Total);
        var vat = bill ? i.Tax : r is null ? i.CancelledTax ?? i.Tax : r.CreditNoteTax ?? 0;
        var returnedAt = r?.CreditNoteAt ?? r?.CreatedAt ?? i.CancelledAt ?? now;
        return new Payload(user, password, i.SellerTaxId, i.BuyerTaxId ?? "", FiscalYear(i.FiscalYear), i.BuyerName ?? "",
            bill ? i.Number : null, bill ? Miti(i.IssuedAt) : null,
            bill ? null : i.Number, bill ? null : r?.CreditNoteNumber ?? $"{i.Number}-R", bill ? null : Miti(returnedAt), bill ? null : r?.Reason ?? i.CancelReason ?? "Cancelled",
            total, total - vat, vat, 0, 0, 0, 0, 0, 0, 0, 0, s.RealTime,
            TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(Countries.Nepal.TimeZone)).DateTime);
    }

    /// <summary>What the department's answer code means. "Already there" counts as sent: an earlier try got through but its answer didn't.</summary>
    public static (bool Sent, string? Error) Read(TaxSyncKind kind, string body)
    {
        var code = new string(body.Where(char.IsAsciiDigit).ToArray());
        return code switch
        {
            "200" => (true, null),
            "100" => (false, "The tax department refused the CBMS user name or password."),
            "101" when kind == TaxSyncKind.Bill => (true, null),
            "101" => (false, "The tax department doesn't have the bill this return is for."),
            "102" => (false, "The tax department's system couldn't save it."),
            "104" => (false, "The tax department's system didn't accept the bill's details."),
            "105" => (false, "The tax department doesn't have the bill this return is for."),
            _ => (false, $"The tax department's system gave an unknown answer ({(body.Length > 60 ? body[..60] : body)})."),
        };
    }

    /// <summary>Queues what's new, then sends what's due. Returns how many went through.</summary>
    public static async Task<int> SendDueAsync(AppDb db, IHttpClientFactory http, Secrets secrets, TimeProvider clock, CancellationToken ct = default)
    {
        var outlets = await db.Outlets.Where(o => o.CountryCode == "NP" && o.CbmsFrom != null).ToListAsync(ct);
        var sent = 0;
        foreach (var o in outlets)
        {
            if (o.CbmsUser is null || secrets.Reveal(o.CbmsPassword) is not { } password) continue;
            await QueueAsync(db, o, clock.GetUtcNow(), ct);
            var now = clock.GetUtcNow();
            // Oldest first, and a return only after the bill it's for has gone through.
            var due = await db.TaxSyncs.Where(s => s.OutletId == o.Id && s.SentAt == null && s.NextAt <= now
                    && (s.Kind == TaxSyncKind.Bill || db.TaxSyncs.Any(b => b.InvoiceId == s.InvoiceId && b.Kind == TaxSyncKind.Bill && b.SentAt != null)))
                .OrderBy(s => s.Kind == TaxSyncKind.Bill ? 0 : 1).ThenBy(s => s.Id).Take(200).ToListAsync(ct);
            foreach (var s in due)
            {
                var invoice = (await db.Invoices.FindAsync([s.InvoiceId], ct))!;
                var refund = s.RefundId is int id ? await db.Refunds.FindAsync([id], ct) : null;
                s.Attempts++;
                s.RealTime = s.Kind == TaxSyncKind.Bill ? now - invoice.IssuedAt < RealTime : now - s.CreatedAt < RealTime;
                bool ok, reached = true;
                string? error;
                try
                {
                    using var res = await http.CreateClient(Client).PostAsJsonAsync(s.Kind == TaxSyncKind.Bill ? "api/bill" : "api/billreturn",
                        Build(invoice, s, refund, o.CbmsUser, password, now), ct);
                    (ok, error) = res.IsSuccessStatusCode ? Read(s.Kind, await res.Content.ReadAsStringAsync(ct)) : (false, $"The tax department's system answered {(int)res.StatusCode}.");
                    reached = res.IsSuccessStatusCode;
                }
                catch (Exception e) when (e is HttpRequestException || e is TaskCanceledException && !ct.IsCancellationRequested)
                {
                    (ok, error, reached) = (false, "Couldn't reach the tax department's system.", false);
                }
                if (ok) { s.SentAt = clock.GetUtcNow(); s.LastError = null; sent++; }
                else
                {
                    s.LastError = error;
                    s.NextAt = now + TimeSpan.FromMinutes(Math.Min(360, 2 * Math.Pow(2, Math.Min(s.Attempts, 8))));
                }
                await db.SaveChangesAsync(ct);
                if (!reached) break; // the line is down: the rest would only wait for the same time-out
            }
        }
        return sent;
    }

    static async Task QueueAsync(AppDb db, Outlet o, DateTimeOffset now, CancellationToken ct)
    {
        var from = o.CbmsFrom!.Value;
        var bills = await db.Invoices.Where(i => i.OutletId == o.Id && i.IssuedAt >= from && i.BillingId == null && !db.TaxSyncs.Any(s => s.InvoiceId == i.Id && s.Kind == TaxSyncKind.Bill))
            .OrderBy(i => i.Id).Select(i => i.Id).Take(1000).ToListAsync(ct);
        db.TaxSyncs.AddRange(bills.Select(id => new TaxSync { OutletId = o.Id, Kind = TaxSyncKind.Bill, InvoiceId = id, CreatedAt = now, NextAt = now }));
        await db.SaveChangesAsync(ct);
        var cancelled = await db.Invoices.Where(i => i.OutletId == o.Id && i.Status == InvoiceStatus.Cancelled && i.CancelledTotal != 0 && db.TaxSyncs.Any(s => s.InvoiceId == i.Id && s.Kind == TaxSyncKind.Bill)
            && !db.TaxSyncs.Any(s => s.InvoiceId == i.Id && s.Kind == TaxSyncKind.Cancel)).Select(i => i.Id).ToListAsync(ct);
        db.TaxSyncs.AddRange(cancelled.Select(id => new TaxSync { OutletId = o.Id, Kind = TaxSyncKind.Cancel, InvoiceId = id, CreatedAt = now, NextAt = now }));
        var returns = await (from r in db.Refunds join i in db.Invoices on new { r.OutletId, Number = r.CreditNoteFor! } equals new { i.OutletId, i.Number }
            where r.OutletId == o.Id && r.CreditNoteNumber != null && r.Status == RefundStatus.Processed
                && db.TaxSyncs.Any(s => s.InvoiceId == i.Id && s.Kind == TaxSyncKind.Bill) && !db.TaxSyncs.Any(s => s.RefundId == r.Id)
            select new { RefundId = r.Id, InvoiceId = i.Id }).ToListAsync(ct);
        db.TaxSyncs.AddRange(returns.Select(x => new TaxSync { OutletId = o.Id, Kind = TaxSyncKind.Return, InvoiceId = x.InvoiceId, RefundId = x.RefundId, CreatedAt = now, NextAt = now }));
        await db.SaveChangesAsync(ct);
    }

    static async Task<CbmsStateDto> StateAsync(AppDb db, Outlet o)
    {
        var q = db.TaxSyncs.Where(s => s.OutletId == o.Id);
        return new CbmsStateDto(o.CountryCode == "NP", o.CbmsFrom is not null, o.CbmsUser, o.CbmsFrom, await q.CountAsync(s => s.SentAt != null),
            await q.CountAsync(s => s.SentAt == null && s.LastError == null), await q.CountAsync(s => s.SentAt == null && s.LastError != null),
            await q.Where(s => s.SentAt == null && s.LastError != null).OrderByDescending(s => s.Id).Select(s => s.LastError).FirstOrDefaultAsync(), await q.MaxAsync(s => s.SentAt));
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/outlets/{outletId:int}/cbms").WithTags("Tax books").ForOutlet(Roles.Manager);
        g.MapGet("/", async (int outletId, AppDb db) => await db.Outlets.FindAsync(outletId) is { } o ? Results.Ok(await StateAsync(db, o)) : Results.NotFound());

        g.MapPut("/", async (int outletId, SaveCbms req, AppDb db, Secrets secrets, HttpContext http, TimeProvider clock) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            if (o.CountryCode != "NP") return Results.BadRequest("Only outlets in Nepal send bills to the tax department.");
            if (req.On)
            {
                var user = req.User?.Trim();
                if (string.IsNullOrEmpty(user) || user.Length > 80) return Results.BadRequest("Enter the CBMS user name from the tax department.");
                if (string.IsNullOrEmpty(req.Password) && secrets.Reveal(o.CbmsPassword) is null) return Results.BadRequest("Enter the CBMS password from the tax department.");
                if (string.IsNullOrWhiteSpace(o.TaxRegistration)) return Results.BadRequest("Head office must set this outlet's PAN first.");
                o.CbmsUser = user;
                if (!string.IsNullOrEmpty(req.Password)) o.CbmsPassword = secrets.Protect(req.Password);
                o.CbmsFrom ??= clock.GetUtcNow();
                // New details: try what's stuck again now.
                foreach (var s in await db.TaxSyncs.Where(s => s.OutletId == outletId && s.SentAt == null).ToListAsync()) (s.NextAt, s.Attempts) = (clock.GetUtcNow(), 0);
            }
            else o.CbmsFrom = null;
            await db.SaveChangesAsync();
            http.AuditNote($"sending bills to the tax department {(req.On ? "on" : "off")}");
            return Results.Ok(await StateAsync(db, o));
        });
    }
}

/// <summary>Sends waiting bills every half minute (Cbms:SendSeconds; 0 switches it off).</summary>
public class CbmsSender(IServiceScopeFactory scopes, Hosting.Restaurants restaurants, IConfiguration cfg, TimeProvider clock, ILogger<CbmsSender> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var seconds = cfg.GetValue("Cbms:SendSeconds", 30);
        if (seconds <= 0) return;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(seconds));
        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                await restaurants.ForEachAsync("Sending bills to the tax department", async () =>
                {
                    using var scope = scopes.CreateScope();
                    var sp = scope.ServiceProvider;
                    await Cbms.SendDueAsync(sp.GetRequiredService<AppDb>(), sp.GetRequiredService<IHttpClientFactory>(), sp.GetRequiredService<Secrets>(), clock, ct);
                }, ct);
            }
            catch (Exception e) when (e is not OperationCanceledException) { log.LogWarning(e, "Sending bills to the tax department failed"); }
        }
    }
}
