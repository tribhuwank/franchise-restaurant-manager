using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Franchise.Api.Domain;

namespace Franchise.Api.Modules.Selling;

/// <summary>
/// UPI in India through a Razorpay single-use QR code for the exact amount. The customer scans it with any UPI app.
/// Razorpay must enable UPI QR codes on the account. Docs: https://razorpay.com/docs/api/qr-codes/create
/// </summary>
public sealed class RazorpayUpiGateway(HttpClient http, PaymentOptions options, TimeProvider clock) : IPaymentGateway
{
    RazorpayOptions O => options.Razorpay;
    public string Method => "UPI";
    public bool IsConfigured => O.KeyId != "" && O.KeySecret != "";

    public static long Paise(decimal rupees) => (long)Math.Round(rupees * 100, MidpointRounding.AwayFromZero);

    HttpRequestMessage Request(HttpMethod method, string path, object? body = null)
    {
        var req = new HttpRequestMessage(method, O.BaseUrl.TrimEnd('/') + "/" + path);
        req.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{O.KeyId}:{O.KeySecret}")));
        if (body is not null) req.Content = JsonContent.Create(body);
        return req;
    }

    public async Task<StartResult> StartAsync(Payment payment, Outlet outlet, Order order, CancellationToken ct = default)
    {
        using var res = await http.SendAsync(Request(HttpMethod.Post, "payments/qr_codes", new
        {
            type = "upi_qr",
            name = outlet.Name,
            usage = "single_use",
            fixed_amount = true,
            payment_amount = Paise(payment.Amount),
            description = $"Order {order.Number}",
            close_by = clock.GetUtcNow().AddMinutes(Math.Clamp(O.QrMinutes, 3, 120)).ToUnixTimeSeconds(),
            notes = new { payment = payment.PublicId.ToString() },
        }), ct);
        var body = await res.Content.ReadAsStringAsync(ct);
        if (!res.IsSuccessStatusCode) throw new PaymentException($"Razorpay refused the QR code ({(int)res.StatusCode}).");
        var json = JsonDocument.Parse(body).RootElement;
        return new StartResult(json.GetProperty("id").GetString()!, null, json.GetProperty("image_url").GetString());
    }

    public async Task<CheckResult> CheckAsync(Payment payment, CancellationToken ct = default)
    {
        using var res = await http.SendAsync(Request(HttpMethod.Get, $"payments/qr_codes/{payment.ProviderReference}"), ct);
        if (!res.IsSuccessStatusCode) return new CheckResult(CheckState.Pending, Detail: $"Razorpay answered {(int)res.StatusCode}.");
        var json = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct)).RootElement;
        var received = json.TryGetProperty("payments_amount_received", out var r) ? r.GetInt64() : 0;
        if (received >= Paise(payment.Amount)) return new CheckResult(CheckState.Paid, await PaymentIdAsync(payment.ProviderReference!, ct) ?? payment.ProviderReference);
        var status = json.TryGetProperty("status", out var s) ? s.GetString() : null;
        return status == "closed" ? new CheckResult(CheckState.Failed, Detail: "The UPI QR code closed without a payment.") : new CheckResult(CheckState.Pending);
    }

    /// <summary>The Razorpay payment (pay_...) made on a QR code. Refunds need it.</summary>
    async Task<string?> PaymentIdAsync(string qrId, CancellationToken ct)
    {
        using var res = await http.SendAsync(Request(HttpMethod.Get, $"payments/qr_codes/{qrId}/payments"), ct);
        if (!res.IsSuccessStatusCode) return null;
        var json = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct)).RootElement;
        return json.TryGetProperty("items", out var items)
            ? items.EnumerateArray().Where(i => i.TryGetProperty("status", out var st) && st.GetString() == "captured")
                .Select(i => i.GetProperty("id").GetString()).FirstOrDefault()
            : null;
    }

    public bool CanRefund => IsConfigured;

    /// <summary>Refunds a captured UPI payment. Razorpay finishes it later and tells us by webhook (refund.processed). Docs: https://razorpay.com/docs/api/refunds/</summary>
    public async Task<RefundResult> RefundAsync(Payment payment, decimal amount, bool full, CancellationToken ct = default)
    {
        if (payment.TransactionId is null || !payment.TransactionId.StartsWith("pay_"))
            throw new PaymentException("Razorpay payment id is missing, so refund this one in the Razorpay dashboard.");
        using var res = await http.SendAsync(Request(HttpMethod.Post, $"payments/{payment.TransactionId}/refund",
            new { amount = Paise(amount), notes = new { payment = payment.PublicId.ToString() } }), ct);
        var body = await res.Content.ReadAsStringAsync(ct);
        if (!res.IsSuccessStatusCode) return new RefundResult(RefundState.Failed, Detail: $"Razorpay refused the refund ({(int)res.StatusCode}).");
        var json = JsonDocument.Parse(body).RootElement;
        var status = json.TryGetProperty("status", out var s) ? s.GetString() : null;
        return new RefundResult(status == "processed" ? RefundState.Processed : status == "failed" ? RefundState.Failed : RefundState.Pending,
            json.GetProperty("id").GetString());
    }

    /// <summary>Checks a webhook's X-Razorpay-Signature: hex HMAC-SHA256 of the raw body with the webhook secret.</summary>
    public static bool ValidSignature(string body, string? signature, string secret)
    {
        if (string.IsNullOrEmpty(secret) || string.IsNullOrEmpty(signature)) return false;
        var mac = System.Security.Cryptography.HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(body));
        var expected = Convert.ToHexStringLower(mac);
        return System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(signature.Trim().ToLowerInvariant()));
    }
}
