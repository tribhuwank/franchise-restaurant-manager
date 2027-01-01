using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NepalBilling.Api;
using NepalBilling.Data;
using NepalBilling.Rules;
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
        await Ok(admin.PostAsJsonAsync("/api/admin/users", new { username = "ram", name = "Ram", role = "Accountant", password = "lent-for-the-visit-1" }));
        var ram = await factory.SignIn("apart", "ram", "lent-for-the-visit-1");
        await Refused(403, "Change your password", ram.GetAsync("/api/v1/bills"));
        await Ok(ram.PutAsJsonAsync("/api/session/password", new { current = "lent-for-the-visit-1", @new = "second-password-2" }));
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
    public async Task Supplier_bills_fill_the_purchase_books_once_and_never_change()
    {
        var (admin, till) = await factory.Company("buying");
        var day = Nepal.Day(DateTimeOffset.UtcNow);
        object Buy(string number, decimal taxable = 1000, decimal vat = 130, decimal exempt = 0, string? pan = "501234567", decimal import = 0, DateOnly? date = null) => new { date = date ?? day, number, supplierName = "Kalimati Traders", supplierPan = pan, exempt, taxable, taxableImport = import, vat };
        Task<PurchaseDto> Enter(object p) => Read<PurchaseDto>(admin.PostAsJsonAsync("/api/v1/purchases", p));
        var rice = await Enter(Buy("K-1", exempt: 200));
        Assert.Equal((1330m, 1330m), (rice.Total, rice.Left));
        await Enter(Buy("K-2", taxable: 333.33m, vat: 44)); // the supplier rounded up
        await Enter(Buy("IMP-9", taxable: 0, import: 2000, vat: 260, pan: null));
        await Refused(409, "in the book already", admin.PostAsJsonAsync("/api/v1/purchases", Buy("k-1")));
        await Refused(400, "is 130.00, not 13.00", admin.PostAsJsonAsync("/api/v1/purchases", Buy("K-3", vat: 13)));
        await Refused(400, "supplier's PAN", admin.PostAsJsonAsync("/api/v1/purchases", Buy("K-3", pan: null)));
        await Refused(400, "hasn't come yet", admin.PostAsJsonAsync("/api/v1/purchases", Buy("K-3", date: day.AddDays(2))));
        await Refused(400, "before VAT", admin.PostAsJsonAsync("/api/v1/purchases", Buy("K-3", taxable: 0, vat: 0)));
        await Refused(400, "zero or more", admin.PostAsJsonAsync("/api/v1/purchases", Buy("K-3", taxable: -5)));

        object Back(decimal taxable, decimal vat, decimal exempt = 0) => new { date = day, number = "D-1", reason = "Bad rice", taxable, vat, exempt };
        var url = $"/api/v1/purchases/{rice.Id}/returns";
        await Ok(admin.PostAsJsonAsync(url, Back(400, 52)));
        await Refused(409, "more than what's left", admin.PostAsJsonAsync(url, Back(700, 91)));
        await Ok(admin.PostAsJsonAsync(url, Back(600, 78, 200)));
        await Enter(Buy("K-1")); // all of the first one was taken back, so it can be entered again, correctly

        var (bought, back) = (await Read<Book>(admin.GetAsync("/api/v1/books/purchases")), await Read<Book>(admin.GetAsync("/api/v1/books/purchase-returns")));
        Assert.Equal((4, 564m), (bought.Rows.Count, bought.Vat));
        Assert.Equal((2, 130m, "K-1"), (back.Rows.Count, back.Vat, back.Rows[0].AgainstNumber));
        Assert.Contains("Kalimati Traders", await (await Ok(admin.GetAsync("/api/v1/books/purchases/csv"))).Content.ReadAsStringAsync());
        foreach (var sql in new[] { """UPDATE "Purchases" SET "Vat" = 999""", """DELETE FROM "Purchases" """, """TRUNCATE "Purchases" CASCADE""" })
            await Assert.ThrowsAsync<PostgresException>(() => factory.InDb("buying", db => db.Database.ExecuteSqlRawAsync(sql)));
        // Twenty people entering the same bill at once: one gets through.
        var rush = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => till.PostAsJsonAsync("/api/v1/purchases", Buy("RUSH"))));
        Assert.Equal(1, rush.Count(r => r.IsSuccessStatusCode));
    }

    [Fact]
    public async Task A_tax_officer_sees_everything_and_changes_nothing()
    {
        var (admin, till) = await factory.Company("visit");
        var bill = await Bill(till, new { branch = "KTM", saleRef = "s1", slip = "KOT-17", transactionId = "ES123", lines = new[] { new { name = "Soap", quantity = 1, unitPrice = 113, hsCode = "3401.11" } } });
        Assert.Contains("KOT-17", bill.Text);
        Assert.Contains("Soap (HS 3401.11)", bill.Text);
        var note = await Read<CreditNoteDto>(till.PostAsJsonAsync($"/api/v1/bills/{bill.Id}/credit-notes", new { refundRef = "r", amount = 50, reason = "Torn" }));
        Assert.Contains(bill.Number, note.Text);
        Assert.All(note.Text.Split('\n'), l => Assert.True(l.TrimEnd('\r').Length <= 42, l));

        await Ok(admin.PostAsJsonAsync("/api/admin/users", new { username = "officer", name = "Tax officer", role = "Auditor", password = "lent-for-the-visit-1" }));
        var first = await factory.SignIn("visit", "officer", "lent-for-the-visit-1");
        await Ok(first.PutAsJsonAsync("/api/session/password", new { current = "lent-for-the-visit-1", @new = "monsoon-ledger-42" }));
        var officer = await factory.SignIn("visit", "officer", "monsoon-ledger-42");
        foreach (var path in new[] { "/api/v1/bills", $"/api/v1/bills/{bill.Id}", "/api/v1/books/sales", "/api/v1/books/purchases/xlsx", "/api/v1/purchases", "/api/admin/log", "/api/admin/log.xlsx" }) await Ok(officer.GetAsync(path));
        foreach (var (path, body) in new (string, object)[] { ("/api/v1/bills", Sale("x")), ($"/api/v1/bills/{bill.Id}/print", new { }), ($"/api/v1/bills/{bill.Id}/cancel", new { reason = "x" }), ("/api/v1/purchases", new { }), ("/api/admin/keys", new { name = "x" }) })
            Assert.Equal(HttpStatusCode.Forbidden, (await officer.PostAsJsonAsync(path, body)).StatusCode);

        // The log can be searched, and shows what was refused too.
        var refused = await Read<List<LogEntry>>(officer.GetAsync("/api/admin/log?search=officer"));
        Assert.Contains(refused, l => l.What.Contains("(403)"));
        Assert.DoesNotContain(await Read<List<LogEntry>>(officer.GetAsync("/api/admin/log?search=credit-notes")), l => !l.What.Contains("credit-notes"));
        Assert.Empty(await Read<List<LogEntry>>(officer.GetAsync("/api/admin/log?to=2020-01-01")));
    }

    [Fact]
    public async Task The_excel_file_keeps_numbers_as_numbers_and_never_runs_what_a_customer_typed()
    {
        var (admin, till) = await factory.Company("excel");
        await Bill(till, Sale("s1", buyer: new { name = "=HYPERLINK(\"x\")<b>", address = "काठमाडौँ", pan = "012345678" }));
        using var zip = new System.IO.Compression.ZipArchive(await (await Ok(admin.GetAsync("/api/v1/books/sales/xlsx"))).Content.ReadAsStreamAsync());
        System.Xml.Linq.XNamespace n = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        var cells = System.Xml.Linq.XDocument.Load(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open()).Descendants(n + "row").Last().Elements(n + "c").ToList();
        Assert.Contains(cells, c => c.Element(n + "v")?.Value == "1130.00");
        Assert.Contains(cells, c => c.Element(n + "is")?.Value == "012345678");
        Assert.Contains(cells, c => c.Element(n + "is")?.Value == "=HYPERLINK(\"x\")<b>");
        Assert.DoesNotContain(cells, c => c.Element(n + "f") is not null);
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
