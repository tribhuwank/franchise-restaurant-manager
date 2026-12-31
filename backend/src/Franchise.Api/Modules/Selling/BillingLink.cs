using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using Franchise.Api.Auth;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace Franchise.Api.Modules.Selling;

/// <param name="Reached">False when no answer came, so the billing server may or may not have done it. Asking again is safe.</param>
public class BillingLinkException(string message, bool reached) : Exception(message)
{
    public bool Reached => reached;
    public IResult Problem() => Results.Problem(Message, statusCode: reached ? 409 : 503);
}

public record BillingLinkDto(bool Available, bool On, string? Url, string? Branch, string? Company, string? Pan, int? Waiting, int? NotAccepted, string? Problem, int CreditNotesWaiting);
/// <param name="Key">Leave out to keep the saved one.</param>
public record SaveBillingLink(bool On, string? Key, string? Branch);

/// <summary>
/// Hands Nepal tax invoices to the separate billing program (the repository's billing/ folder), which runs on a server in Nepal and is the one that numbers,
/// keeps and prints them and sends them to the tax department. This app only keeps a copy for its own accounts. An outlet uses it once it has a key;
/// invoices made before that stay here. The address is the server owner's setting (NepalBilling:Url), so nobody can point it elsewhere from a screen.
/// </summary>
public sealed class BillingLink(IHttpClientFactory http, Secrets secrets, IConfiguration cfg, ILogger<BillingLink> log)
{
    public const string Client = "nepal-billing";
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public sealed record Bill(int Id, string Number, string FiscalYear, string Kind, string Status, DateTimeOffset IssuedAt, string SellerName, string? SellerAddress, string SellerPan,
        decimal Taxable, decimal Vat, decimal Total, int PrintCount, decimal? CancelledTotal, decimal? CancelledVat, string Text, string Qr);
    public sealed record Credit(string? Number, decimal Total, decimal Vat, DateTimeOffset? IssuedAt);
    public sealed record Branch(string Code, string Name, bool Active);
    public sealed record Sending(int Waiting, int Failing);
    public sealed record About(string Name, string Pan, IReadOnlyList<Branch> Branches, Sending Cbms);
    sealed record Found(int Id, string Number, string Status, DateTimeOffset IssuedAt);
    sealed record ErrorBody(string? Detail);

    public string? Url { get; } = cfg["NepalBilling:Url"]?.Trim().TrimEnd('/') is { Length: > 0 } u ? u : null;
    public bool Uses(Outlet o) => o.BillingOn && Url is not null;

    async Task<T> SendAsync<T>(HttpMethod method, string path, string? key, object? body, CancellationToken ct = default)
    {
        if (Url is null || string.IsNullOrEmpty(key)) throw new BillingLinkException("The billing server isn't set up here any more. Ask head office.", true);
        try
        {
            using var req = new HttpRequestMessage(method, $"{Url}/api/v1/{path}");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            if (body is not null) req.Content = JsonContent.Create(body, options: Json);
            using var res = await http.CreateClient(Client).SendAsync(req, ct);
            if (res.IsSuccessStatusCode) return (await res.Content.ReadFromJsonAsync<T>(Json, ct))!;
            if (res.StatusCode == HttpStatusCode.Unauthorized) throw new BillingLinkException("The billing server doesn't know this outlet's key. Make a new one there and save it under Tax books.", true);
            if ((int)res.StatusCode >= 500) throw new BillingLinkException(Down, false);
            string? why = null;
            try { why = (await res.Content.ReadFromJsonAsync<ErrorBody>(Json, ct))?.Detail; } catch (JsonException) { }
            throw new BillingLinkException(why ?? $"The billing server refused it ({(int)res.StatusCode}).", true);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException || e is TaskCanceledException && !ct.IsCancellationRequested)
        {
            log.LogWarning(e, "The billing server didn't answer {Method} {Path}", method, path);
            throw new BillingLinkException(Down, false);
        }
    }
    const string Down = "The tax billing server in Nepal can't be reached. The sale is saved: make its tax invoice when the connection is back.";

    string? Key(Outlet o) => secrets.Reveal(o.BillingKey);

    public Task<About> AboutAsync(string? key, CancellationToken ct = default) => SendAsync<About>(HttpMethod.Get, "about", key, null, ct);
    public Task<Bill> GetAsync(Outlet o, int id) => SendAsync<Bill>(HttpMethod.Get, $"bills/{id}", Key(o), null);
    public Task<Bill> PrintAsync(Outlet o, int id, string? by) => SendAsync<Bill>(HttpMethod.Post, $"bills/{id}/print", Key(o), new { by });
    public Task<Bill> CancelAsync(Outlet o, int id, string reason, string? by) => SendAsync<Bill>(HttpMethod.Post, $"bills/{id}/cancel", Key(o), new { reason, by });

    public Task<Credit> CreditAsync(Outlet o, int bill, Refund r, CancellationToken ct = default) => SendAsync<Credit>(HttpMethod.Post, $"bills/{bill}/credit-notes", Key(o),
        new { refundRef = $"{o.BillingRef}-refund-{r.Id}-{r.CreatedAt.ToUnixTimeSeconds()}", r.Amount, reason = string.IsNullOrWhiteSpace(r.Reason) ? "Refund" : r.Reason }, ct);

    /// <summary>
    /// The sale's own number at the billing server. The outlet's random part keeps two installations apart, and the time keeps apart sales that get the same
    /// number again after a backup is put back. A hotel bill goes by the stay, because checking out again after a failed try makes a new order.
    /// </summary>
    static string SaleRef(Outlet o, Order order) => order.Kind == OrderKind.StayBill ? $"{o.BillingRef}-stay-{order.StayId}" : $"{o.BillingRef}-order-{order.Id}-{order.CreatedAt.ToUnixTimeSeconds()}";

    /// <param name="before">What invoices this app made itself, before the outlet was connected, had taken back already.</param>
    public async Task<Bill> IssueAsync(AppDb db, Outlet o, Order order, CreditAmounts before, string? name, string? address, string? pan, bool full, string? by, DateTimeOffset now)
    {
        var lines = order.Lines.Select(l => new { l.Name, Quantity = (decimal)l.Quantity, l.UnitPrice }).ToList();
        if (order.DeliveryFee > 0) lines.Add(new { DeliveryCharge.Name, Quantity = 1m, UnitPrice = order.DeliveryFee });
        var discount = lines.Sum(l => l.Quantity * l.UnitPrice) - order.Total;
        var saleRef = SaleRef(o, order);
        var body = new
        {
            branch = o.BillingBranch, saleRef, lines, discount = discount + before.Total,
            discountLabel = before.Total > 0 ? string.Join(", ", new[] { order.DiscountLabel, "refunded before" }.OfType<string>()) : order.DiscountLabel,
            buyer = new { name, address, pan }, full, buyerHasNoPan = order.Kind == OrderKind.StayBill,
            paymentMethod = order.PaymentMethod == CreditAccounts.Method ? "Credit (khata)" : order.PaymentMethod, issuedBy = by, slip = order.Number.ToString(), vat = order.Tax - before.Tax,
            transactionId = await db.Payments.Where(p => p.OrderId == order.Id && p.Status == PaymentStatus.Paid).Select(p => p.TransactionId).FirstOrDefaultAsync(),
        };
        try { return await SendAsync<Bill>(HttpMethod.Post, "bills", Key(o), body); }
        catch (BillingLinkException e) when (e.Reached)
        {
            // An earlier try may have made the bill without its answer getting back here, and the buyer's details were changed since. Nobody was given
            // that bill, so cancel it and make the right one. Anything this app knows about, or older than a day, is left for a person to look at.
            var live = (await SendAsync<List<Found>>(HttpMethod.Get, $"bills?saleRef={Uri.EscapeDataString(saleRef)}", Key(o), null)).FirstOrDefault(b => b.Status == "Issued");
            if (live is null || now - live.IssuedAt > TimeSpan.FromDays(1) || await db.Invoices.AnyAsync(i => i.OutletId == o.Id && i.BillingId == live.Id)) throw;
            await CancelAsync(o, live.Id, "Made again: the first try didn't reach the till", by);
            log.LogWarning("Cancelled {Number}, which never reached the till", live.Number);
            return await SendAsync<Bill>(HttpMethod.Post, "bills", Key(o), body);
        }
    }

    /// <summary>Asks for the credit notes that couldn't be made when the money was given back. Returns how many invoices were looked at.</summary>
    public async Task<int> CatchUpAsync(AppDb db, DateTimeOffset now, CancellationToken ct = default)
    {
        var since = now.AddDays(-60);
        var waiting = await (from r in db.Refunds join i in db.Invoices on r.OrderId equals i.OrderId
            where r.CreditNoteNumber == null && r.Status == RefundStatus.Processed && r.CreatedAt >= since && i.BillingId != null && i.Status == InvoiceStatus.Issued
            select i.Id).Distinct().ToListAsync(ct);
        foreach (var id in waiting)
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var outlet = await db.Invoices.Where(i => i.Id == id).Select(i => i.OutletId).SingleAsync(ct);
            await CreditNotes.LockAsync(db, outlet, ct);
            var invoice = await db.Invoices.SingleAsync(i => i.Id == id, ct);
            await db.Entry(invoice).ReloadAsync(ct);
            if (invoice.Status != InvoiceStatus.Issued) continue;
            var reached = true;
            try { await CreditNotes.GiveAsync(db, invoice, Countries.Nepal, now, this, ct: ct); }
            catch (BillingLinkException e) { log.LogWarning("Credit notes for {Number} are waiting: {Why}", invoice.Number, e.Message); reached = e.Reached; }
            await tx.CommitAsync(ct);
            if (!reached) break;
        }
        return waiting.Count;
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/outlets/{outletId:int}/billing-link").WithTags("Tax books").ForOutlet(Roles.Manager);

        static async Task<BillingLinkDto> StateAsync(AppDb db, BillingLink link, Outlet o)
        {
            if (o.CountryCode != "NP" || link.Url is null) return new(false, false, null, null, null, null, null, null, null, 0);
            if (!o.BillingOn) return new(true, false, link.Url, o.BillingBranch, null, null, null, null, null, 0);
            var notes = await (from r in db.Refunds join i in db.Invoices on r.OrderId equals i.OrderId where r.OutletId == o.Id && r.CreditNoteNumber == null && r.Status == RefundStatus.Processed
                && i.BillingId != null && i.Status == InvoiceStatus.Issued && r.Amount <= i.Total select new { r.Id, i.Total, Given = db.Refunds.Where(x => x.CreditNoteFor == i.Number && x.OutletId == o.Id).Sum(x => x.CreditNoteTotal) })
                .CountAsync(x => (x.Given ?? 0) < x.Total);
            try
            {
                var a = await link.AboutAsync(link.Key(o));
                return new(true, true, link.Url, o.BillingBranch, a.Name, a.Pan, a.Cbms.Waiting, a.Cbms.Failing, null, notes);
            }
            catch (BillingLinkException e) { return new(true, true, link.Url, o.BillingBranch, null, null, null, null, e.Reached ? e.Message : "The billing server can't be reached right now.", notes); }
        }

        g.MapGet("/", async (int outletId, AppDb db, BillingLink link) => await db.Outlets.FindAsync(outletId) is { } o ? Results.Ok(await StateAsync(db, link, o)) : Results.NotFound());

        g.MapPut("/", async (int outletId, SaveBillingLink req, AppDb db, BillingLink link, Secrets secrets, HttpContext http) =>
        {
            var o = await db.Outlets.FindAsync(outletId);
            if (o is null) return Results.NotFound();
            if (req.On)
            {
                if (o.CountryCode != "NP") return Results.BadRequest("Only outlets in Nepal use the billing server.");
                if (link.Url is null) return Results.BadRequest("The billing server's address isn't set on this server yet (NepalBilling:Url).");
                if (string.IsNullOrWhiteSpace(o.TaxRegistration)) return Results.BadRequest("Head office must set this outlet's PAN first.");
                var key = string.IsNullOrWhiteSpace(req.Key) ? secrets.Reveal(o.BillingKey) : req.Key.Trim();
                if (key is null) return Results.BadRequest("Enter the key made on the billing server, under Settings, Connect other software.");
                About about;
                try { about = await link.AboutAsync(key); }
                catch (BillingLinkException e) { return Results.BadRequest(e.Reached ? "The billing server doesn't accept this key." : "The billing server can't be reached. Try again."); }
                if (about.Pan != o.TaxRegistration) return Results.BadRequest($"This key bills for PAN {about.Pan}, but this outlet's PAN is {o.TaxRegistration}.");
                var open = about.Branches.Where(b => b.Active).ToList();
                var branch = string.IsNullOrWhiteSpace(req.Branch)
                    ? (open.Count == 1 ? open[0] : null)
                    : open.FirstOrDefault(b => b.Code.Equals(req.Branch.Trim(), StringComparison.OrdinalIgnoreCase));
                if (branch is null) return Results.BadRequest($"Choose a branch this key may bill for: {string.Join(", ", open.Select(b => b.Code))}.");
                (o.BillingOn, o.BillingKey, o.BillingBranch) = (true, secrets.Protect(key), branch.Code);
                o.BillingRef ??= Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(5));
            }
            else o.BillingOn = false; // the key stays: invoices made there can still be printed, credited and cancelled
            await db.SaveChangesAsync();
            http.AuditNote($"tax invoices made {(o.BillingOn ? $"on the billing server, branch {o.BillingBranch}" : "in this app")}");
            return Results.Ok(await StateAsync(db, link, o));
        });
    }
}

/// <summary>Every minute, asks the billing server for credit notes it couldn't be asked for earlier (NepalBilling:RetrySeconds; 0 switches it off).</summary>
public class BillingLinkSweeper(IServiceScopeFactory scopes, Hosting.Restaurants restaurants, IConfiguration cfg, TimeProvider clock, BillingLink link, ILogger<BillingLinkSweeper> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var seconds = cfg.GetValue("NepalBilling:RetrySeconds", 60);
        if (seconds <= 0 || link.Url is null) return;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(seconds));
        while (await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                await restaurants.ForEachAsync("Credit notes for the billing server", async () =>
                {
                    using var scope = scopes.CreateScope();
                    await link.CatchUpAsync(scope.ServiceProvider.GetRequiredService<AppDb>(), clock.GetUtcNow(), ct);
                }, ct);
            }
            catch (Exception e) when (e is not OperationCanceledException) { log.LogWarning(e, "Credit notes for the billing server failed"); }
        }
    }
}
