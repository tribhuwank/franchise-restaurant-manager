using System.Net;
using System.Text;
using System.Text.Json;
using Franchise.Api.Domain;
using Franchise.Api.Payments;

namespace Franchise.Api.Tests;

public class PaymentGatewayTests
{
    static readonly PaymentOptions Options = new()
    {
        PublicBaseUrl = "https://api.test",
        Esewa = { ProductCode = "EPAYTEST", SecretKey = "8gBm/:&EnhH.1/q(" },
        Khalti = { SecretKey = "test-secret", BaseUrl = "https://khalti.test/api/v2/" },
        Fonepay = { MerchantCode = "M1", SecretKey = "fonepay-secret", RequestUrl = "https://fonepay.test/api/merchantRequest" },
        Razorpay = { KeyId = "rzp_test", KeySecret = "s" },
    };

    static Payment Pay(decimal amount, string method, string? reference = null) => new()
    {
        Method = method, Amount = amount, Currency = "NPR", Status = PaymentStatus.Pending, ProviderReference = reference, CreatedAt = DateTimeOffset.UtcNow,
    };

    /// <summary>Answers every request with one canned response, and remembers the last request.</summary>
    sealed class Canned(HttpStatusCode code, string body) : HttpMessageHandler
    {
        public HttpRequestMessage? Last;
        public string? LastBody;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Last = request;
            LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            return new HttpResponseMessage(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    [Fact]
    public void Esewa_form_signs_total_uuid_and_product_code()
    {
        var esewa = new EsewaGateway(new HttpClient(), Options, TimeProvider.System);
        var p = Pay(565m, "eSewa", Guid.NewGuid().ToString());
        var fields = esewa.FormFields(p, new Order { PaymentMethod = "eSewa", Currency = "NPR", Tax = 65m, Total = 565m }).ToDictionary(f => f.Key, f => f.Value);
        Assert.Equal("500", fields["amount"]);
        Assert.Equal("65", fields["tax_amount"]);
        Assert.Equal("565", fields["total_amount"]);
        Assert.Equal(EsewaGateway.Sign("8gBm/:&EnhH.1/q(", $"total_amount=565,transaction_uuid={p.ProviderReference},product_code=EPAYTEST"), fields["signature"]);
    }

    [Fact]
    public void Esewa_return_is_accepted_only_with_a_valid_signature()
    {
        var esewa = new EsewaGateway(new HttpClient(), Options, TimeProvider.System);
        var uuid = Guid.NewGuid().ToString();
        string Data(string signature) => Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["transaction_code"] = "000AWEO", ["status"] = "COMPLETE", ["total_amount"] = "565.0", ["transaction_uuid"] = uuid, ["product_code"] = "EPAYTEST",
            ["signed_field_names"] = "transaction_code,status,total_amount,transaction_uuid,product_code,signed_field_names", ["signature"] = signature,
        })));
        var good = EsewaGateway.Sign("8gBm/:&EnhH.1/q(",
            $"transaction_code=000AWEO,status=COMPLETE,total_amount=565.0,transaction_uuid={uuid},product_code=EPAYTEST,signed_field_names=transaction_code,status,total_amount,transaction_uuid,product_code,signed_field_names");
        var ok = esewa.ReadReturn(Data(good));
        Assert.NotNull(ok);
        Assert.Equal("COMPLETE", ok!.Status);
        Assert.Null(esewa.ReadReturn(Data("forged")));
        Assert.Null(esewa.ReadReturn("not base64!"));
    }

    [Theory]
    [InlineData("""{"status":"COMPLETE","ref_id":"R1"}""", CheckState.Paid)]
    [InlineData("""{"status":"PENDING"}""", CheckState.Pending)]
    [InlineData("""{"status":"CANCELED"}""", CheckState.Failed)]
    public async Task Esewa_status_api_decides_the_payment(string body, CheckState expected)
    {
        var handler = new Canned(HttpStatusCode.OK, body);
        var esewa = new EsewaGateway(new HttpClient(handler), Options, TimeProvider.System);
        var r = await esewa.CheckAsync(Pay(565m, "eSewa", "abc-123"));
        Assert.Equal(expected, r.State);
        Assert.Contains("total_amount=565", handler.Last!.RequestUri!.Query);
    }

    [Fact]
    public async Task Khalti_starts_in_paisa_with_the_key_header()
    {
        var handler = new Canned(HttpStatusCode.OK, """{"pidx":"PX1","payment_url":"https://pay.khalti.com/?pidx=PX1","expires_in":1800}""");
        var khalti = new KhaltiGateway(new HttpClient(handler), Options);
        var started = await khalti.StartAsync(Pay(565m, "Khalti"), new Outlet { Name = "Thamel", City = "Kathmandu", CountryCode = "NP" },
            new Order { Number = 1001, PaymentMethod = "Khalti", Currency = "NPR" });
        Assert.Equal("PX1", started.ProviderReference);
        Assert.Equal("Key test-secret", handler.Last!.Headers.GetValues("Authorization").Single());
        Assert.Contains("\"amount\":56500", handler.LastBody);
        Assert.Contains("https://api.test/pay/khalti/return", handler.LastBody);
    }

    [Fact]
    public async Task Khalti_refuses_less_than_ten_rupees()
    {
        var khalti = new KhaltiGateway(new HttpClient(new Canned(HttpStatusCode.OK, "{}")), Options);
        await Assert.ThrowsAsync<PaymentException>(() => khalti.StartAsync(Pay(9m, "Khalti"), new Outlet { Name = "T", City = "K", CountryCode = "NP" },
            new Order { PaymentMethod = "Khalti", Currency = "NPR" }));
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, """{"status":"Completed","total_amount":56500,"transaction_id":"T9"}""", CheckState.Paid)]
    [InlineData(HttpStatusCode.OK, """{"status":"Completed","total_amount":100,"transaction_id":"T9"}""", CheckState.Failed)]
    [InlineData(HttpStatusCode.OK, """{"status":"Pending"}""", CheckState.Pending)]
    [InlineData(HttpStatusCode.BadRequest, """{"status":"User canceled"}""", CheckState.Failed)]
    [InlineData(HttpStatusCode.BadGateway, "<html>", CheckState.Pending)]
    public async Task Khalti_lookup_decides_the_payment(HttpStatusCode code, string body, CheckState expected)
    {
        var khalti = new KhaltiGateway(new HttpClient(new Canned(code, body)), Options);
        Assert.Equal(expected, (await khalti.CheckAsync(Pay(565m, "Khalti", "PX1"))).State);
    }

    [Fact]
    public void Fonepay_link_is_signed_and_the_return_is_checked()
    {
        var fonepay = new FonepayGateway(Options);
        var p = Pay(565m, "Fonepay", "P0123456789abcdef01234567");
        var url = new Uri(fonepay.RedirectUrl(p, new Order { Number = 7, PaymentMethod = "Fonepay", Currency = "NPR" }, new DateTimeOffset(2026, 12, 11, 20, 0, 0, TimeSpan.Zero)));
        var q = System.Web.HttpUtility.ParseQueryString(url.Query);
        Assert.Equal("12/12/2026", q["DT"]); // already the 12th in Kathmandu
        var message = string.Join(",", new[] { "PID", "MD", "PRN", "AMT", "CRN", "DT", "R1", "R2", "RU" }.Select(k => q[k]));
        Assert.Equal(FonepayGateway.Sign("fonepay-secret", message), q["DV"]);

        var back = new Dictionary<string, string> { ["PRN"] = p.ProviderReference!, ["PID"] = "M1", ["PS"] = "success", ["RC"] = "successful", ["UID"] = "U5",
            ["BC"] = "B", ["INI"] = "I", ["P_AMT"] = "565.0", ["R_AMT"] = "565.0" };
        back["DV"] = FonepayGateway.Sign("fonepay-secret", string.Join(",", new[] { "PRN", "PID", "PS", "RC", "UID", "BC", "INI", "P_AMT", "R_AMT" }.Select(k => back[k]))).ToUpperInvariant();
        var r = fonepay.ReadReturn(k => back.GetValueOrDefault(k));
        Assert.True(r!.Success);
        back["P_AMT"] = "1.0";
        Assert.Null(fonepay.ReadReturn(k => back.GetValueOrDefault(k)));
    }

    [Theory]
    [InlineData("""{"id":"qr_1","status":"active","payments_amount_received":42000}""", CheckState.Paid)]
    [InlineData("""{"id":"qr_1","status":"active","payments_amount_received":0}""", CheckState.Pending)]
    [InlineData("""{"id":"qr_1","status":"closed","payments_amount_received":0}""", CheckState.Failed)]
    public async Task Razorpay_qr_code_decides_the_payment(string body, CheckState expected)
    {
        var handler = new Canned(HttpStatusCode.OK, body);
        var upi = new RazorpayUpiGateway(new HttpClient(handler), Options, TimeProvider.System);
        Assert.Equal(expected, (await upi.CheckAsync(Pay(420m, "UPI", "qr_1"))).State);
        Assert.Equal("Basic", handler.Last!.Headers.Authorization!.Scheme);
    }

    [Fact]
    public async Task Khalti_partial_refund_posts_paisa_to_the_merchant_transaction()
    {
        var handler = new Canned(HttpStatusCode.OK, """{"detail":"Transaction refund successful."}""");
        var khalti = new KhaltiGateway(new HttpClient(handler), Options);
        var p = Pay(565m, "Khalti", "pidx1");
        p.TransactionId = "GFq9PFS7b2iYvL8Lir9oXe";
        var r = await khalti.RefundAsync(p, 100m, full: false);
        Assert.Equal(RefundState.Processed, r.State);
        Assert.Equal("https://khalti.test/api/merchant-transaction/GFq9PFS7b2iYvL8Lir9oXe/refund/", handler.Last!.RequestUri!.ToString());
        Assert.Equal(HttpMethod.Post, handler.Last.Method);
        Assert.Equal("Key test-secret", handler.Last.Headers.GetValues("Authorization").Single());
        Assert.Equal(10000, JsonDocument.Parse(handler.LastBody!).RootElement.GetProperty("amount").GetInt64());
    }

    [Fact]
    public async Task Razorpay_refund_sends_paise_and_reads_the_refund_status()
    {
        var handler = new Canned(HttpStatusCode.OK, """{"id":"rfnd_1","status":"pending"}""");
        var rzp = new RazorpayUpiGateway(new HttpClient(handler), Options, TimeProvider.System);
        var p = Pay(714m, "UPI", "qr_1");
        p.TransactionId = "pay_29QQoUBi66xm2f";
        var r = await rzp.RefundAsync(p, 714m, full: true);
        Assert.Equal(new RefundResult(RefundState.Pending, "rfnd_1"), r);
        Assert.EndsWith("/payments/pay_29QQoUBi66xm2f/refund", handler.Last!.RequestUri!.ToString());
        Assert.Equal(71400, JsonDocument.Parse(handler.LastBody!).RootElement.GetProperty("amount").GetInt64());
    }
}
