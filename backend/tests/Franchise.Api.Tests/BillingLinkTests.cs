extern alias billing;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using billing::NepalBilling;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Db = billing::NepalBilling.Data;

namespace Franchise.Api.Tests;

/// <summary>The billing program itself, running in this process with databases of its own.</summary>
public class BillingProgram : WebApplicationFactory<billing::Program>
{
    static string Root => new NpgsqlConnectionStringBuilder(ApiFactory.ConnectionString) is var b && (b.Database += "_billing") is not null ? b.ConnectionString : "";
    protected override void ConfigureWebHost(IWebHostBuilder b)
    {
        b.UseEnvironment("Testing");
        b.UseSetting("ConnectionStrings:Default", Root);
        b.UseSetting("Billing:SecretKey", "test-only-billing-key-0123456789-abcdef");
        b.UseSetting("Billing:SignInsPerMinute", "10000");
        b.UseSetting("Cbms:SendSeconds", "0");
    }

    /// <summary>Drops what an earlier run left, then makes one company with the branch THM and a key.</summary>
    public async Task<string> StartAsync()
    {
        var name = new NpgsqlConnectionStringBuilder(Root).Database!;
        await using (var con = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(Root) { Database = "postgres" }.ConnectionString))
        {
            await con.OpenAsync();
            foreach (var d in new[] { name, name + "_c_grains" }) await new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{d}\" WITH (FORCE)", con).ExecuteNonQueryAsync();
            await new NpgsqlCommand($"CREATE DATABASE \"{name}\"", con).ExecuteNonQueryAsync();
        }
        Environment.SetEnvironmentVariable("ADMIN_PASSWORD", "a-long-test-password");
        Assert.Equal(0, await Setup.CreateCompanyAsync(Services, ["grains", "Thamel Foods Pvt Ltd", "600000001", "Thamel", "asha"], TextReader.Null, TextWriter.Null));
        var admin = CreateClient();
        (await admin.PostAsJsonAsync("/api/session", new { company = "grains", username = "asha", password = "a-long-test-password" })).EnsureSuccessStatusCode();
        (await admin.PostAsJsonAsync("/api/admin/branches", new { code = "THM", name = "Thamel" })).EnsureSuccessStatusCode();
        return (await (await admin.PostAsJsonAsync("/api/admin/keys", new { name = "Nepali Grains" })).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("key").GetString()!;
    }

    public async Task<List<Db.Bill>> Bills()
    {
        await using var db = Services.GetRequiredService<Companies>().Open("grains");
        return await db.Bills.Include(b => b.CreditNotes).OrderBy(b => b.Id).ToListAsync();
    }
}

/// <summary>The restaurant app connected to the real billing program, over a line the test can cut.</summary>
public class LinkedFactory : ApiFactory
{
    public enum Line { Up, Down, AnswersGetLost }
    public BillingProgram Billing { get; } = new();
    public Line State { get; set; }
    Task<string>? key;
    public Task<string> Key => key ??= Billing.StartAsync();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("NepalBilling:Url", "https://billing.test");
        builder.ConfigureTestServices(s => s.AddHttpClient(BillingLink.Client).ConfigurePrimaryHttpMessageHandler(() => new Cable(this, Billing.Server.CreateHandler())));
    }

    sealed class Cable(LinkedFactory f, HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            if (f.State == Line.Down) throw new HttpRequestException("cut");
            var res = await base.SendAsync(r, ct);
            return f.State == Line.AnswersGetLost ? throw new HttpRequestException("answer lost") : res;
        }
    }
}

[Collection("db")]
public class BillingLinkTests(LinkedFactory factory) : IClassFixture<LinkedFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    HttpClient cashier = null!, manager = null!;
    int outlet, pizza;

    static async Task<T> Read<T>(Task<HttpResponseMessage> sent)
    {
        var res = await sent;
        Assert.True(res.IsSuccessStatusCode, $"{(int)res.StatusCode} {await res.Content.ReadAsStringAsync()}");
        return (await res.Content.ReadFromJsonAsync<T>(Json))!;
    }
    static async Task Refused(HttpStatusCode status, string words, Task<HttpResponseMessage> call)
    {
        var res = await call;
        var text = await res.Content.ReadAsStringAsync();
        Assert.True(res.StatusCode == status && text.Contains(words), $"{(int)res.StatusCode} {text}");
    }
    async Task<T> InDb<T>(Func<AppDb, IServiceProvider, Task<T>> work)
    {
        using var scope = factory.Services.CreateScope();
        return await work(scope.ServiceProvider.GetRequiredService<AppDb>(), scope.ServiceProvider);
    }

    string LinkUrl => $"/api/outlets/{outlet}/billing-link";
    string Url(int order, string rest = "") => $"/api/outlets/{outlet}/orders/{order}/invoice{rest}";
    Task<OrderDto> Sale(int quantity = 1) => Read<OrderDto>(cashier.PostAsJsonAsync($"/api/outlets/{outlet}/orders", new { type = "Takeaway", paymentMethod = "Cash", lines = new[] { new { menuItemId = pizza, quantity } } }, Json));
    Task<HttpResponseMessage> Invoice(int order, object? buyer = null) => cashier.PostAsJsonAsync(Url(order), buyer ?? new { }, Json);
    Task<RefundDto> Refund(int order, decimal amount) => Read<RefundDto>(manager.PostAsJsonAsync($"/api/outlets/{outlet}/orders/{order}/refunds", new { amount, reason = "Late" }));
    Task<int> CatchUp() => InDb((db, sp) => sp.GetRequiredService<BillingLink>().CatchUpAsync(db, DateTimeOffset.UtcNow));

    async Task Connect(bool on = true)
    {
        factory.State = LinkedFactory.Line.Up;
        (cashier, manager) = (await factory.As("thamel.cashier"), await factory.As("thamel.manager"));
        outlet = (await cashier.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single().Id;
        pizza = (await cashier.GetFromJsonAsync<List<OutletMenuItemDto>>($"/api/outlets/{outlet}/menu", Json))!.First(m => m.Name == "Margherita pizza").Id;
        await InDb((db, _) => db.Outlets.Where(o => o.Id == outlet).ExecuteUpdateAsync(s => s.SetProperty(o => o.TaxRegistration, "600000001").SetProperty(o => o.LegalName, "Thamel Foods Pvt Ltd")));
        var state = await Read<BillingLinkDto>(manager.PutAsJsonAsync(LinkUrl, new { on, key = on ? await factory.Key : null, branch = "thm" }));
        if (on) Assert.Equal((true, "THM", "Thamel Foods Pvt Ltd", null), (state.On, state.Branch, state.Company, state.Problem));
    }

    [Fact]
    public async Task Only_a_manager_connects_and_only_to_the_outlets_own_company()
    {
        await Connect(on: false);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.GetAsync(LinkUrl)).StatusCode);
        await Refused(HttpStatusCode.BadRequest, "doesn't accept this key", manager.PutAsJsonAsync(LinkUrl, new { on = true, key = "nb_grains_wrong", branch = "THM" }));
        await Refused(HttpStatusCode.BadRequest, "Choose a branch", manager.PutAsJsonAsync(LinkUrl, new { on = true, key = await factory.Key, branch = "PKR" }));
        await InDb((db, _) => db.Outlets.Where(o => o.Id == outlet).ExecuteUpdateAsync(s => s.SetProperty(o => o.TaxRegistration, "600000002")));
        await Refused(HttpStatusCode.BadRequest, "PAN is 600000002", manager.PutAsJsonAsync(LinkUrl, new { on = true, key = await factory.Key, branch = "THM" }));
        await Connect();
        var only = await Read<BillingLinkDto>(manager.PutAsJsonAsync(LinkUrl, new { on = true, key = await factory.Key, branch = "" }));
        Assert.Equal("THM", only.Branch); // the company's one branch needs no typing
        Assert.DoesNotContain("nb_grains", await InDb((db, _) => db.Outlets.Where(o => o.Id == outlet).Select(o => o.BillingKey!).SingleAsync()));
        var india = await factory.As("owner");
        var other = (await india.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.First(o => o.CountryCode == "IN").Id;
        Assert.False((await india.GetFromJsonAsync<BillingLinkDto>($"/api/outlets/{other}/billing-link", Json))!.Available);
    }

    [Fact]
    public async Task Invoices_refunds_and_cancellations_are_made_there_and_copied_here()
    {
        // One made before connecting stays this app's own, start to end.
        await Connect(on: false);
        var old = await Sale();
        var own = await Read<InvoiceDto>(Invoice(old.Id));
        Assert.StartsWith($"{outlet}/", own.Number);
        await Connect();
        Assert.Contains("COPY OF ORIGINAL - 1", (await Read<InvoiceDto>(cashier.PostAsync(Url(old.Id, "/print"), null))).Text);
        // Its re-made invoice comes from there, and leaves out what this app's own credit note took back.
        await Refund(old.Id, 100);
        await Read<InvoiceDto>(manager.PostAsJsonAsync(Url(old.Id, "/cancel"), new { reason = "Wrong buyer" }));
        var remade = await Read<InvoiceDto>(Invoice(old.Id));
        Assert.StartsWith("THM/", remade.Number);
        Assert.Equal(own.Total - 100, remade.Total);

        var order = await Sale(2);
        var inv = await Read<InvoiceDto>(Invoice(order.Id, new { buyerName = "Everest Treks", buyerAddress = "Pokhara", buyerTaxId = "609876543" }));
        var there = (await factory.Billing.Bills()).Single(b => b.Number == inv.Number);
        Assert.Equal((order.Total, order.Tax, "609876543"), (there.Total, there.Vat, there.BuyerPan));
        Assert.Equal((there.Total, there.Vat), (inv.Total, inv.Taxes.Single().Amount));
        Assert.Contains("Thamel Foods Pvt Ltd", inv.Text);
        Assert.Equal(inv.Number, (await Read<InvoiceDto>(Invoice(order.Id))).Number);
        Assert.Equal(inv.Text, (await Read<InvoiceDto>(cashier.GetAsync(Url(order.Id)))).Text);
        Assert.Contains("COPY OF ORIGINAL - 1", (await Read<InvoiceDto>(cashier.PostAsync(Url(order.Id, "/print"), null))).Text);

        var refund = await Refund(order.Id, 300);
        Assert.Matches(@"^THM/C", refund.CreditNoteNumber!);
        var cancelled = await Read<InvoiceDto>(manager.PostAsJsonAsync(Url(order.Id, "/cancel"), new { reason = "Mistake" }));
        Assert.Equal(order.Total - 300, cancelled.CancelledTotal);
        there = (await factory.Billing.Bills()).Single(b => b.Number == inv.Number);
        Assert.Equal(order.Total - 300, there.CancelledTotal);
        Assert.Equal(refund.CreditNoteTax, there.CreditNotes.Single().Vat);
        Assert.Equal(order.Tax, there.CancelledVat + there.CreditNotes.Single().Vat);
        Assert.Equal(order.Total - 300, (await Read<InvoiceDto>(Invoice(order.Id))).Total);

        // Refunded before its invoice was made: a full invoice and its credit note, as before.
        var early = await Sale(2);
        Assert.Null((await Refund(early.Id, 200)).CreditNoteNumber);
        var late = await Read<InvoiceDto>(Invoice(early.Id));
        Assert.Equal((early.Total, 200m), (late.Total, (await factory.Billing.Bills()).Single(b => b.Number == late.Number).CreditNotes.Single().Total));

        // Both sets of books say the same for what was billed there.
        var here = (await manager.GetFromJsonAsync<TaxBook>($"/api/outlets/{outlet}/tax-books/sales", Json))!.Rows.Where(r => r.Number.StartsWith("THM/")).ToDictionary(r => r.Number, r => (r.Total, r.Tax));
        var bills = await factory.Billing.Bills();
        Assert.All(here, r => Assert.Equal(r.Value, bills.Where(b => b.Number == r.Key).Select(b => (b.Total, b.Vat)).Single()));
        await Refused(HttpStatusCode.Conflict, "billing server", manager.GetAsync($"/api/outlets/{outlet}/tax-books/all-bills/csv"));
        // This app doesn't send them to the tax department a second time.
        Assert.Equal(0, await InDb((db, _) => db.TaxSyncs.CountAsync(s => db.Invoices.Any(i => i.Id == s.InvoiceId && i.BillingId != null))));
    }

    [Fact]
    public async Task A_broken_line_never_loses_or_doubles_a_bill()
    {
        await Connect();
        var (a, b, c) = (await Sale(), await Sale(), await Sale(2));
        var before = (await factory.Billing.Bills()).Count;

        factory.State = LinkedFactory.Line.Down;
        await Refused(HttpStatusCode.ServiceUnavailable, "The sale is saved", Invoice(a.Id));
        Assert.Contains("can't be reached", (await Read<BillingLinkDto>(manager.GetAsync(LinkUrl))).Problem);

        // The bill was made but the answer never came. Trying again finds the same one.
        factory.State = LinkedFactory.Line.AnswersGetLost;
        await Refused(HttpStatusCode.ServiceUnavailable, "The sale is saved", Invoice(a.Id));
        await Refused(HttpStatusCode.ServiceUnavailable, "The sale is saved", Invoice(b.Id));
        Assert.Equal(before + 2, (await factory.Billing.Bills()).Count);
        factory.State = LinkedFactory.Line.Up;
        var one = await Read<InvoiceDto>(Invoice(a.Id));
        Assert.Equal(before + 2, (await factory.Billing.Bills()).Count);
        Assert.Equal((await factory.Billing.Bills())[before].Number, one.Number);

        // Tried again with other buyer details: the one nobody got is cancelled, and the sale has one live bill.
        var two = await Read<InvoiceDto>(Invoice(b.Id, new { buyerName = "Everest Treks", buyerAddress = "Pokhara", buyerTaxId = "609876543" }));
        var bills = await factory.Billing.Bills();
        Assert.Equal((before + 3, Db.BillStatus.Cancelled, two.Number), (bills.Count, bills[before + 1].Status, bills[^1].Number));

        // Money given back while the line is down: the refund goes through and its credit note follows, once.
        var three = await Read<InvoiceDto>(Invoice(c.Id));
        factory.State = LinkedFactory.Line.Down;
        Assert.Null((await Refund(c.Id, 300)).CreditNoteNumber);
        Assert.Equal(three.Number, (await Read<InvoiceDto>(cashier.GetAsync(Url(c.Id)))).Number); // still shown from the copy
        await Refused(HttpStatusCode.ServiceUnavailable, "", manager.PostAsJsonAsync(Url(c.Id, "/cancel"), new { reason = "x" }));
        await CatchUp();
        factory.State = LinkedFactory.Line.AnswersGetLost;
        await CatchUp();
        factory.State = LinkedFactory.Line.Up;
        Assert.Equal(1, (await Read<BillingLinkDto>(manager.GetAsync(LinkUrl))).CreditNotesWaiting);
        await CatchUp();
        await CatchUp();
        Assert.Equal(0, (await Read<BillingLinkDto>(manager.GetAsync(LinkUrl))).CreditNotesWaiting);
        var note = (await factory.Billing.Bills()).Single(x => x.Number == three.Number).CreditNotes.Single();
        Assert.Equal((note.Number, 300m, (decimal?)note.Vat), await InDb(async (db, _) => { var r = await db.Refunds.SingleAsync(x => x.OrderId == c.Id); return (r.CreditNoteNumber!, r.CreditNoteTotal!.Value, r.CreditNoteTax); }));
    }

    [Fact]
    public async Task A_guest_can_check_out_while_the_line_is_down_and_get_the_invoice_afterwards()
    {
        await Connect();
        var hotel = $"/api/outlets/{outlet}/hotel";
        (await manager.PutAsJsonAsync($"{hotel}/settings", new { on = true, checkIn = "14:00", checkOut = "12:00", consent = true })).EnsureSuccessStatusCode();
        var type = await Read<RoomTypeDto>(manager.PostAsJsonAsync($"{hotel}/types", new { name = "Deluxe", sleeps = 2, rate = 2260 }));
        var today = Pos.Today(Countries.Nepal, DateTimeOffset.UtcNow);
        async Task<int> CheckOut(string name)
        {
            var room = (await Read<JsonElement>(manager.PostAsJsonAsync($"{hotel}/rooms", new { name, typeId = type.Id }))).GetProperty("id").GetInt32();
            var s = await Read<StayDto>(manager.PostAsJsonAsync($"{hotel}/stays", new { typeId = type.Id, arrive = today, depart = today.AddDays(1), adults = 1, guestName = "Hari Shrestha", phone = "9841000050" }));
            await Read<GuestDto>(cashier.PostAsJsonAsync($"{hotel}/stays/{s.Stay.Id}/guests", new { name = "Hari Shrestha", nationality = "NP", idType = "Citizenship", idNumber = "27-01-70-01234", phone = "9841000050", address = "Ilam" }));
            await Read<StayDto>(cashier.PostAsJsonAsync($"{hotel}/stays/{s.Stay.Id}/check-in", new { roomId = room }));
            s = await Read<StayDto>(cashier.GetAsync($"{hotel}/stays/{s.Stay.Id}"));
            await Read<StayDto>(cashier.PostAsJsonAsync($"{hotel}/stays/{s.Stay.Id}/check-out", new { payments = new[] { new { amount = s.TotalToday, method = "Cash" } } }));
            return await InDb((db, _) => db.Stays.Where(x => x.Id == s.Stay.Id).Select(x => x.BillOrderId!.Value).SingleAsync());
        }
        var bill = await CheckOut("901");
        Assert.StartsWith("THM/", (await Read<InvoiceDto>(cashier.GetAsync(Url(bill)))).Number);

        factory.State = LinkedFactory.Line.AnswersGetLost;
        bill = await CheckOut("902");
        Assert.Equal(HttpStatusCode.NotFound, (await cashier.GetAsync(Url(bill))).StatusCode);
        factory.State = LinkedFactory.Line.Up;
        var later = await Read<InvoiceDto>(Invoice(bill));
        Assert.Single(await factory.Billing.Bills(), b => b.Status == Db.BillStatus.Issued && b.Number == later.Number);
        Assert.Equal(2260, later.Total);
    }
}
