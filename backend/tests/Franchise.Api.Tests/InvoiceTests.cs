using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Domain;
using Franchise.Api.Features;

namespace Franchise.Api.Tests;

public class InvoicingRuleTests
{
    [Theory]
    [InlineData(2027, 3, 31, "2026-27", "2627")]
    [InlineData(2027, 4, 1, "2027-28", "2728")]
    [InlineData(2026, 12, 11, "2026-27", "2627")]
    public void India_fiscal_year_runs_april_to_march(int y, int m, int d, string label, string code)
    {
        var fy = Invoicing.FiscalYearOf(Countries.India, new DateOnly(y, m, d));
        Assert.Equal(label, fy.Label);
        Assert.Equal(code, fy.Code);
    }

    [Theory]
    [InlineData(2026, 7, 16, "2082/83")]
    [InlineData(2026, 7, 17, "2083/84")]
    [InlineData(2026, 12, 11, "2083/84")]
    public void Nepal_fiscal_year_starts_on_shrawan_1(int y, int m, int d, string label) =>
        Assert.Equal(label, Invoicing.FiscalYearOf(Countries.Nepal, new DateOnly(y, m, d)).Label);

    [Fact]
    public void Nepal_fiscal_year_not_yet_set_up_is_an_error_not_a_guess() =>
        Assert.Throws<InvalidOperationException>(() => Invoicing.FiscalYearOf(Countries.Nepal, new DateOnly(2027, 8, 1)));

    [Fact]
    public void India_invoice_numbers_fit_16_characters()
    {
        var n = Invoicing.Number(9999, Invoicing.FiscalYearOf(Countries.India, new DateOnly(2026, 12, 11)), 999_999);
        Assert.Equal("9999/2627/999999", n);
        Assert.True(n.Length <= 16);
    }

    [Theory]
    [InlineData(714, "INR", "Rupees Seven Hundred Fourteen Only")]
    [InlineData(123456.5, "INR", "Rupees One Lakh Twenty Three Thousand Four Hundred Fifty Six and Fifty Paise Only")]
    [InlineData(25000000, "NPR", "Nepalese Rupees Two Crore Fifty Lakh Only")]
    [InlineData(0.05, "NPR", "Nepalese Rupees Zero and Five Paisa Only")]
    public void Amount_in_words_uses_lakh_and_crore(double amount, string currency, string words) =>
        Assert.Equal(words, Invoicing.InWords((decimal)amount, currency));

    [Theory]
    [InlineData("29ABCDE1234F1Z5", true)]
    [InlineData("29ABCDE1234F1X5", false)]
    [InlineData("ABCDE1234F", false)]
    public void Gstin_format(string id, bool ok) => Assert.Equal(ok, Invoicing.IsValidTaxId(Countries.India, id));

    [Fact]
    public void Taxable_lines_add_up_to_the_bill()
    {
        var bill = Billing.Calculate(Countries.Nepal, 340 + 340 + 225);
        var lines = Invoicing.TaxableLines([340m, 340m, 225m], 0.13m, bill.Subtotal);
        Assert.Equal(bill.Subtotal, lines.Sum());
    }

    [Theory]
    [InlineData(680, null, false, InvoiceKind.AbbreviatedTaxInvoice, false)]
    [InlineData(680, null, true, InvoiceKind.TaxInvoice, true)]      // full invoice asked for, but no name and address
    [InlineData(12000, null, false, InvoiceKind.TaxInvoice, true)]   // PAN needed from NPR 10,000
    [InlineData(12000, "600000001", false, InvoiceKind.TaxInvoice, true)] // still needs name and address
    [InlineData(680, "60000", false, InvoiceKind.TaxInvoice, true)]  // PAN must be 9 digits
    public void Nepal_buyer_rules(double total, string? pan, bool full, InvoiceKind kind, bool error)
    {
        var (k, e) = Invoices.Decide(Countries.Nepal, (decimal)total, null, null, pan, null, full);
        Assert.Equal(error, e is not null);
        if (!error) Assert.Equal(kind, k);
    }

    [Fact]
    public void India_big_bill_needs_buyer_details()
    {
        Assert.NotNull(Invoices.Decide(Countries.India, 52_500, null, null, null, null, false).Error);
        Assert.Null(Invoices.Decide(Countries.India, 52_500, "A Buyer", "MG Road, Bengaluru", null, "Karnataka", false).Error);
        Assert.Null(Invoices.Decide(Countries.India, 714, null, null, null, null, false).Error);
    }
}

[Collection("db")]
public class InvoiceApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    async Task<(HttpClient Http, OutletDto Outlet, OrderDto Order)> PaidOrder(string slug, string method = "Cash", int quantity = 1)
    {
        var http = await factory.As($"{slug}.cashier");
        var outlet = (await http.GetFromJsonAsync<List<OutletDto>>("/api/outlets", Json))!.Single();
        var item = (await http.GetFromJsonAsync<List<OutletMenuItemDto>>($"/api/outlets/{outlet.Id}/menu", Json))!.First(m => m.Available);
        var res = await http.PostAsJsonAsync($"/api/outlets/{outlet.Id}/orders",
            new { type = "DineIn", paymentMethod = method, lines = new[] { new { menuItemId = item.Id, quantity } } }, Json);
        res.EnsureSuccessStatusCode();
        return (http, outlet, (await res.Content.ReadFromJsonAsync<OrderDto>(Json))!);
    }

    async Task SetTaxId(int outletId, string taxId)
    {
        var hq = await factory.As("hq");
        (await hq.PutAsJsonAsync($"/api/outlets/{outletId}/details", new { legalName = "Sample Foods Pvt Ltd", address = "Main Road", taxRegistration = taxId })).EnsureSuccessStatusCode();
    }

    static string Url(OutletDto o, OrderDto order, string rest = "") => $"/api/outlets/{o.Id}/orders/{order.Id}/invoice{rest}";

    [Fact]
    public async Task Nepal_small_bill_gets_an_abbreviated_invoice_numbered_in_the_bs_fiscal_year()
    {
        var (http, outlet, order) = await PaidOrder("thamel");
        var noPan = await http.PostAsJsonAsync(Url(outlet, order), new { }, Json);
        Assert.Equal(HttpStatusCode.Conflict, noPan.StatusCode);

        await SetTaxId(outlet.Id, "600000000");
        var res = await http.PostAsJsonAsync(Url(outlet, order), new { }, Json);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var inv = (await res.Content.ReadFromJsonAsync<InvoiceDto>(Json))!;
        Assert.Equal(InvoiceKind.AbbreviatedTaxInvoice, inv.Kind);
        Assert.Equal($"{outlet.Id}/2083-84/000001", inv.Number);
        Assert.Equal("2083/84", inv.FiscalYear);
        Assert.Equal(order.Total, inv.Total);
        Assert.Contains("ABBREVIATED TAX INVOICE", inv.Text);
        Assert.Contains("PAN: 600000000", inv.Text);
        Assert.All(inv.Text.Split('\n'), l => Assert.True(l.TrimEnd('\r').Length <= Receipts.Width, $"Too wide: '{l}'"));

        // Asking again gives the same invoice, not a new number.
        var again = (await (await http.PostAsJsonAsync(Url(outlet, order), new { }, Json)).Content.ReadFromJsonAsync<InvoiceDto>(Json))!;
        Assert.Equal(inv.Number, again.Number);

        var copy = (await (await http.PostAsync(Url(outlet, order, "/print"), null)).Content.ReadFromJsonAsync<InvoiceDto>(Json))!;
        Assert.Contains("COPY OF ORIGINAL - 1", copy.Text);
    }

    [Fact]
    public async Task Nepal_full_invoice_shows_values_before_vat_and_buyer_pan()
    {
        var (http, outlet, order) = await PaidOrder("lakeside", quantity: 3);
        await SetTaxId(outlet.Id, "600000002");
        var bad = await http.PostAsJsonAsync(Url(outlet, order), new { buyerTaxId = "12345" }, Json);
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);

        var inv = (await (await http.PostAsJsonAsync(Url(outlet, order),
            new { buyerName = "Himal Traders", buyerAddress = "Pokhara-8", buyerTaxId = "301234567" }, Json)).Content.ReadFromJsonAsync<InvoiceDto>(Json))!;
        Assert.Equal(InvoiceKind.TaxInvoice, inv.Kind);
        Assert.Equal(order.Subtotal, inv.Lines.Sum(l => l.Amount));
        Assert.Equal(order.Tax, inv.Taxes.Single(t => t.Label == "VAT").Amount);
        Assert.Contains("Buyer PAN: 301234567", inv.Text);
        Assert.Contains("Authorised signatory", inv.Text);
    }

    [Fact]
    public async Task India_invoice_splits_gst_and_numbers_never_repeat_after_a_cancel()
    {
        var (http, outlet, order) = await PaidOrder("koramangala");
        await SetTaxId(outlet.Id, "29ABCDE1234F1Z5");
        var first = (await (await http.PostAsJsonAsync(Url(outlet, order),
            new { buyerName = "Acme Pvt Ltd", buyerAddress = "MG Road, Bengaluru", buyerTaxId = "29aaaaa1111a1z1" }, Json)).Content.ReadFromJsonAsync<InvoiceDto>(Json))!;
        Assert.Equal("Karnataka", first.PlaceOfSupply);
        Assert.Equal("996331", first.Sac);
        Assert.Equal("29AAAAA1111A1Z1", first.BuyerTaxId);
        Assert.Equal(order.Tax, first.Taxes.Sum(t => t.Amount));
        Assert.Equal(["CGST", "SGST"], first.Taxes.Select(t => t.Label));
        Assert.Contains("NEPALI GRAINS", first.Text);
        Assert.Contains("CGST 2.5%", first.Text);
        Assert.True(first.Number.Length <= 16);

        // Only a manager can cancel, with a reason.
        Assert.Equal(HttpStatusCode.Forbidden, (await http.PostAsJsonAsync(Url(outlet, order, "/cancel"), new { reason = "Wrong GSTIN" })).StatusCode);
        var manager = await factory.As("koramangala.manager");
        var cancelled = (await (await manager.PostAsJsonAsync(Url(outlet, order, "/cancel"), new { reason = "Wrong GSTIN" })).Content.ReadFromJsonAsync<InvoiceDto>(Json))!;
        Assert.Equal(InvoiceStatus.Cancelled, cancelled.Status);
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync(Url(outlet, order))).StatusCode);

        var second = (await (await http.PostAsJsonAsync(Url(outlet, order),
            new { buyerName = "Acme Pvt Ltd", buyerAddress = "MG Road, Bengaluru", buyerTaxId = "29BBBBB2222B1Z2" }, Json)).Content.ReadFromJsonAsync<InvoiceDto>(Json))!;
        Assert.NotEqual(first.Number, second.Number);
        Assert.EndsWith("000002", second.Number);

        var register = await manager.GetFromJsonAsync<List<JsonElement>>($"/api/outlets/{outlet.Id}/invoices", Json);
        Assert.Equal(2, register!.Count);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.GetAsync($"/api/outlets/{outlet.Id}/invoices")).StatusCode);
    }

    [Fact]
    public async Task Unpaid_orders_get_no_invoice_and_cooks_cannot_issue_one()
    {
        var (http, outlet, order) = await PaidOrder("connaughtplace", method: "UPI");
        Assert.Equal("AwaitingPayment", order.Status);
        await SetTaxId(outlet.Id, "07ABCDE1234F1Z5");
        Assert.Equal(HttpStatusCode.Conflict, (await http.PostAsJsonAsync(Url(outlet, order), new { }, Json)).StatusCode);
        var cook = await factory.As("connaughtplace.cook");
        Assert.Equal(HttpStatusCode.Forbidden, (await cook.PostAsJsonAsync(Url(outlet, order), new { }, Json)).StatusCode);
    }
}
