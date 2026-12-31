using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NepalBilling.Api;
using NepalBilling.Data;
using Npgsql;
using static NepalBilling.Tests.BillingFactory;

namespace NepalBilling.Tests;

[Collection("billing")]
public class BillingTests(BillingFactory factory)
{
    static object Sale(string saleRef, decimal price = 565, string branch = "KTM", object? buyer = null, decimal discount = 0, bool full = false, bool buyerHasNoPan = false, decimal? vat = null) =>
        new { branch, saleRef, lines = new[] { new { name = "Momo", quantity = 2m, unitPrice = price } }, discount, buyer, full, buyerHasNoPan, vat, paymentMethod = "Cash", issuedBy = "Sita" };
    static readonly object Office = new { name = "Everest Treks", address = "Pokhara", pan = "609876543" };
    static Task<BillDto> Bill(HttpClient http, object sale) => Read<BillDto>(http.PostAsJsonAsync("/api/v1/bills", sale));

    [Fact]
    public async Task A_till_makes_bills_with_unbroken_numbers_and_the_same_sale_never_twice()
    {
        var (_, till) = await factory.Company("numbers");
        var first = await Bill(till, Sale("order-1"));
        Assert.Equal((1130m, 1000m, 130m, BillKind.AbbreviatedTaxInvoice), (first.Total, first.Taxable, first.Vat, first.Kind));
        Assert.Matches(@"^KTM/\d{4}-\d{2}/000001$", first.Number);
        Assert.Contains("ABBREVIATED TAX INVOICE", first.Text);
        Assert.Contains("Seller PAN: 301234567", first.Qr);
        Assert.All(first.Text.Split('\n'), l => Assert.True(l.TrimEnd('\r').Length <= 42, l));

        var again = await till.PostAsJsonAsync("/api/v1/bills", Sale("order-1"));
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(first.Id, (await again.Content.ReadFromJsonAsync<BillDto>(App.Json))!.Id);
        await Refused(409, first.Number, till.PostAsJsonAsync("/api/v1/bills", Sale("order-1", price: 600)));

        // Many tills at once, some of them sending the same sale: no gap, no number twice, one bill a sale. Refused ones use no number up.
        var many = await Task.WhenAll(Enumerable.Range(0, 60).Select(async i => i % 10 == 9 ? await Skip(till) : await Bill(till, Sale($"rush-{i / 2}"))));
        var numbers = many.OfType<BillDto>().Select(b => b.Number).Distinct().Order().ToList();
        var stored = await factory.InDb("numbers", db => db.Bills.OrderBy(b => b.Sequence).Select(b => b.Sequence).ToListAsync());
        Assert.Equal(Enumerable.Range(1, stored.Count), stored);
        Assert.Equal(stored.Count - 1, numbers.Count);

        async Task<BillDto?> Skip(HttpClient http) { await Refused(400, "discount", http.PostAsJsonAsync("/api/v1/bills", Sale("bad", discount: -1))); return null; }
    }

    [Fact]
    public async Task The_law_decides_the_kind_of_bill_and_bad_requests_are_refused()
    {
        var (_, till) = await factory.Company("kinds");
        await Refused(400, "PAN is required", till.PostAsJsonAsync("/api/v1/bills", Sale("big", price: 5000)));
        Assert.Equal(BillKind.AbbreviatedTaxInvoice, (await Bill(till, Sale("just-under", price: 4999.99m))).Kind);
        var full = await Bill(till, Sale("big", price: 5650, buyer: Office, discount: 300));
        Assert.Equal((BillKind.TaxInvoice, 11000m), (full.Kind, full.Total));
        Assert.Equal(full.Taxable, full.Lines.Sum(l => l.Amount) - full.Discount);
        Assert.Contains("Buyer PAN: 609876543", full.Text);
        Assert.Equal(BillKind.TaxInvoice, (await Bill(till, Sale("guest", price: 9000, buyer: new { name = "Ann", address = "Leeds, UK" }, buyerHasNoPan: true))).Kind);
        await Refused(400, "name and address", till.PostAsJsonAsync("/api/v1/bills", Sale("x", full: true)));
        await Refused(400, "9 digits", till.PostAsJsonAsync("/api/v1/bills", Sale("x", buyer: new { name = "a", address = "b", pan = "12" })));
        await Refused(400, "no branch", till.PostAsJsonAsync("/api/v1/bills", Sale("x", branch: "PKR")));
        await Refused(400, "total is zero", till.PostAsJsonAsync("/api/v1/bills", Sale("x", price: 0)));
        await Refused(400, "at most 2 decimals", till.PostAsJsonAsync("/api/v1/bills", Sale("x", price: 1.005m)));
        await Refused(400, "1 to 500 lines", till.PostAsJsonAsync("/api/v1/bills", new { branch = "KTM", saleRef = "x" }));
        await Refused(400, "isn't valid", till.PostAsync("/api/v1/bills", new StringContent("{", null, "application/json")));
        // Another program's VAT is taken when it's off by its own rounding, and refused when it's wrong.
        Assert.Equal(130.02m, (await Bill(till, Sale("theirs", vat: 130.02m))).Vat);
        await Refused(400, "should be 130.00", till.PostAsJsonAsync("/api/v1/bills", Sale("wrong", vat: 100)));
        // A name can't fake another line of the bill.
        var faked = await Bill(till, new { branch = "KTM", saleRef = "fake", lines = new[] { new { name = "Tea\nTotal NPR 1.00", quantity = 1, unitPrice = 50 } } });
        Assert.Contains("Tea Total NPR 1.00", faked.Text);
    }

    [Fact]
    public async Task Refunds_get_credit_notes_and_a_cancelled_bill_only_takes_back_the_rest()
    {
        var (admin, till) = await factory.Company("refunds");
        var bill = await Bill(till, Sale("order-1", price: 500));
        Task<CreditNoteDto> Credit(string r, decimal amount) => Read<CreditNoteDto>(till.PostAsJsonAsync($"/api/v1/bills/{bill.Id}/credit-notes", new { refundRef = r, amount, reason = "Cold food" }));
        var note = await Credit("refund-1", 300);
        Assert.Matches(@"^KTM/C\d{4}-\d{2}/00001$", note.Number);
        Assert.Equal(note.Id, (await Credit("refund-1", 300)).Id);
        await Refused(409, note.Number!, till.PostAsJsonAsync($"/api/v1/bills/{bill.Id}/credit-notes", new { refundRef = "refund-1", amount = 200, reason = "x" }));

        var cancelled = await Read<BillDto>(till.PostAsJsonAsync($"/api/v1/bills/{bill.Id}/cancel", new { reason = "Wrong buyer" }));
        Assert.Equal((BillStatus.Cancelled, 700m), (cancelled.Status, cancelled.CancelledTotal));
        Assert.Equal(cancelled.Number, (await Read<BillDto>(till.PostAsJsonAsync($"/api/v1/bills/{bill.Id}/cancel", new { reason = "again" }))).Number);
        await Refused(409, "cancelled", till.PostAsJsonAsync($"/api/v1/bills/{bill.Id}/credit-notes", new { refundRef = "refund-2", amount = 1, reason = "x" }));

        var next = await Bill(till, Sale("order-1", price: 500, buyer: Office));
        Assert.Equal((700m, 265.49m), (next.Total, next.RefundedBefore)); // before VAT, like the lines of a full invoice
        Assert.EndsWith("000002", next.Number);
        Assert.Equal(bill.Vat, note.Vat + cancelled.CancelledVat);
        Assert.Equal(next.Vat, cancelled.CancelledVat);
        // More than the bill (a tip) takes only the bill back, and after that nothing is left to credit.
        Assert.Equal(700m, (await Read<CreditNoteDto>(till.PostAsJsonAsync($"/api/v1/bills/{next.Id}/credit-notes", new { refundRef = "refund-3", amount = 750, reason = "All of it" }))).Total);
        Assert.Null((await Read<CreditNoteDto>(till.PostAsJsonAsync($"/api/v1/bills/{next.Id}/credit-notes", new { refundRef = "refund-4", amount = 10, reason = "Tip" }))).Number);

        // Sales less returns less cancelled is nothing: it was all given back.
        async Task<Book> Book(string n) => await Read<Book>(admin.GetAsync("/api/v1/books/" + n));
        var (sales, returns, gone) = (await Book("sales"), await Book("returns"), await Book("cancelled"));
        Assert.Equal((1700m, 1000m, 700m), (sales.Total, returns.Total, gone.Total));
        Assert.Equal(0, sales.Vat - returns.Vat - gone.Vat);
        foreach (var file in new[] { "sales/csv", "returns/csv", "cancelled/xml", "all-bills/csv", "all-bills/xml" }) Assert.Contains("KTM/", await (await Ok(admin.GetAsync("/api/v1/books/" + file))).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Nobody_can_change_a_bill_not_even_in_the_database()
    {
        var (_, till) = await factory.Company("locked");
        var bill = await Bill(till, Sale("order-1"));
        await Read<CreditNoteDto>(till.PostAsJsonAsync($"/api/v1/bills/{bill.Id}/credit-notes", new { refundRef = "r", amount = 10, reason = "x" }));
        Assert.Contains("COPY OF ORIGINAL - 1", (await Read<BillDto>(till.PostAsJsonAsync($"/api/v1/bills/{bill.Id}/print", new { by = "Sita" }))).Text);
        foreach (var sql in new[] { """UPDATE "Bills" SET "Total" = 1""", """UPDATE "Bills" SET "PrintCount" = 0""", """UPDATE "Bills" SET "Status" = 'Cancelled'""", """UPDATE "Bills" SET "BuyerName" = 'x'""", """DELETE FROM "Bills" """,
            """TRUNCATE "Bills" CASCADE""", """UPDATE "BillLines" SET "Amount" = 1""", """DELETE FROM "BillLines" """, """INSERT INTO "BillLines" ("BillId", "Name", "Quantity", "UnitPrice", "Amount") SELECT "Id", 'x', 1, 1, 1 FROM "Bills" """,
            """UPDATE "CreditNotes" SET "Total" = 1""", """DELETE FROM "CreditNotes" """, """DELETE FROM "Log" """, """UPDATE "Log" SET "Who" = 'x'""" })
            await Assert.ThrowsAsync<PostgresException>(() => factory.InDb("locked", db => db.Database.ExecuteSqlRawAsync(sql)));
        await Read<BillDto>(till.PostAsJsonAsync($"/api/v1/bills/{bill.Id}/cancel", new { reason = "Mistake" }));
        await Assert.ThrowsAsync<PostgresException>(() => factory.InDb("locked", db => db.Database.ExecuteSqlRawAsync("""UPDATE "Bills" SET "Status" = 'Issued', "CancelReason" = NULL""")));
    }

    [Fact]
    public async Task Companies_branches_and_jobs_are_kept_apart()
    {
        var (admin, till) = await factory.Company("apart");
        var (_, other) = await factory.Company("other", "301234568");
        var bill = await Bill(till, Sale("order-1"));
        await Refused(404, "no such bill", other.GetAsync($"/api/v1/bills/{bill.Id}"));
        Assert.Equal("301234568", (await Bill(other, Sale("order-1"))).SellerPan);

        await Ok(admin.PostAsJsonAsync("/api/admin/branches", new { code = "PKR", name = "Lakeside" }));
        var pokhara = await factory.Key(admin, "PKR");
        await Refused(403, "another branch", pokhara.PostAsJsonAsync("/api/v1/bills", Sale("order-2")));
        foreach (var path in new[] { "", "/print", "/cancel", "/credit-notes" })
            await Refused(404, "no such bill", path == "" ? pokhara.GetAsync($"/api/v1/bills/{bill.Id}") : pokhara.PostAsJsonAsync($"/api/v1/bills/{bill.Id}{path}", new { reason = "x", refundRef = "x", amount = 1 }));
        Assert.StartsWith("PKR/", (await Bill(pokhara, Sale("order-2", branch: "PKR"))).Number);
        Assert.Single((await Read<Book>(pokhara.GetAsync("/api/v1/books/sales"))).Rows);
        // The same sale at two branches is still one sale.
        await Refused(409, "KTM/", (await factory.Key(admin)).PostAsJsonAsync("/api/v1/bills", Sale("order-1", branch: "PKR")));

        // Keys can't manage the company, and a switched-off key stops at once.
        await Refused(403, "can't do this", till.GetAsync("/api/admin/users"));
        var key = (await admin.GetFromJsonAsync<JsonElement>("/api/admin/keys"))[0].GetProperty("id").GetInt32();
        await Ok(admin.DeleteAsync($"/api/admin/keys/{key}"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await till.GetAsync("/api/v1/about")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync("/api/v1/bills")).StatusCode);

        // A new person changes their password first, and then only does their job.
        await Ok(admin.PostAsJsonAsync("/api/admin/users", new { username = "ram", name = "Ram", role = "Accountant", password = "first-password-1" }));
        var ram = await factory.SignIn("apart", "ram", "first-password-1");
        await Refused(403, "Change your password", ram.GetAsync("/api/v1/bills"));
        await Ok(ram.PutAsJsonAsync("/api/session/password", new { current = "first-password-1", @new = "second-password-2" }));
        await Ok(ram.GetAsync("/api/v1/books/sales"));
        await Refused(403, "can't do this", ram.PostAsJsonAsync("/api/v1/bills", Sale("order-9")));
        await Refused(403, "can't do this", ram.PostAsJsonAsync($"/api/v1/bills/{bill.Id}/cancel", new { reason = "x" }));

        var http = factory.CreateClient();
        for (var i = 0; i < 10; i++) await Refused(401, "wrong", http.PostAsJsonAsync("/api/session", new { company = "apart", username = "ram", password = "nope" }));
        await Refused(429, "15 minutes", http.PostAsJsonAsync("/api/session", new { company = "apart", username = "ram", password = "second-password-2" }));

        var log = await (await Ok(admin.GetAsync("/api/admin/log"))).Content.ReadAsStringAsync();
        Assert.Contains("Sign-in failed", log);
        Assert.Contains("POST /api/v1/bills (403)", log);
        using var zip = new ZipArchive(await admin.GetStreamAsync("/api/admin/everything"));
        var all = string.Concat(zip.Entries.Select(e => new StreamReader(e.Open()).ReadToEnd()));
        Assert.Contains(bill.Number, all);
        Assert.Contains("Momo", all);
        Assert.DoesNotContain("passwordHash", all, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Bills_returns_and_cancellations_reach_the_tax_department_in_order()
    {
        var (admin, till) = await factory.Company("cbms");
        await Bill(till, Sale("before"));
        Assert.Equal(0, await factory.Send("cbms"));
        await Refused(400, "password is needed", admin.PutAsJsonAsync("/api/admin/cbms", new { on = true, user = "u" }));
        await Ok(admin.PutAsJsonAsync("/api/admin/cbms", new { on = true, user = "taxuser", password = "taxpass" }));
        Assert.DoesNotContain("taxpass", await factory.InDb("cbms", db => db.Companies.Select(c => c.CbmsPassword!).SingleAsync()));

        var bill = await Bill(till, Sale("order-1", price: 500));
        Assert.Equal("Waiting", bill.TaxOffice);
        await Read<CreditNoteDto>(till.PostAsJsonAsync($"/api/v1/bills/{bill.Id}/credit-notes", new { refundRef = "r", amount = 300, reason = "Cold" }));
        await Read<BillDto>(till.PostAsJsonAsync($"/api/v1/bills/{bill.Id}/cancel", new { reason = "Mistake" }));

        var office = factory.TaxOffice;
        office.Got.Clear();
        office.Answer = _ => throw new HttpRequestException("down");
        Assert.Equal(0, await factory.Send("cbms"));
        Assert.Single(office.Got); // nothing after the first is tried while the line is down
        Assert.Contains("reach", (await Read<AboutDto>(admin.GetAsync("/api/v1/about"))).Cbms.LastError);
        Assert.Equal("Not sent", (await Read<BillDto>(till.GetAsync($"/api/v1/bills/{bill.Id}"))).TaxOffice);

        office.Got.Clear();
        office.Answer = _ => new(HttpStatusCode.OK) { Content = new StringContent("200") };
        await Ok(admin.PutAsJsonAsync("/api/admin/cbms", new { on = true, user = "taxuser" })); // tries again now
        Assert.Equal(1, await factory.Send("cbms"));
        Assert.Equal(2, await factory.Send("cbms"));
        var got = office.Got.ToList();
        Assert.Equal(["/api/bill", "/api/billreturn", "/api/billreturn"], got.Select(g => g.Path));
        Assert.Equal((1000m, 300m, 700m), (N(0), N(1), N(2)));
        Assert.Equal(bill.Number + "-R", got[2].Body.GetProperty("credit_note_number").GetString());
        Assert.Equal("taxpass", got[0].Body.GetProperty("password").GetString());
        Assert.Matches(@"^\d{4}\.0\d{2}$", got[0].Body.GetProperty("fiscal_year").GetString());
        Assert.Equal(0, got[0].Body.GetProperty("excise").GetDecimal());
        Assert.Equal(0, await factory.Send("cbms"));
        decimal N(int i) => got[i].Body.GetProperty("total_sales").GetDecimal();
    }

    [Fact]
    public async Task The_pages_and_the_description_for_other_programs_are_served()
    {
        var http = factory.CreateClient();
        Assert.Contains("Nepal Billing", await http.GetStringAsync("/"));
        Assert.Contains("saleRef", await http.GetStringAsync("/api/openapi.json"));
        Assert.Contains(App.Version, await http.GetStringAsync("/health"));
        Assert.Contains("default-src 'none'", (await http.GetAsync("/")).Headers.GetValues("Content-Security-Policy").Single());
    }
}
