using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Franchise.Api.Domain;

namespace Franchise.Api.Payments;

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
        if (received >= Paise(payment.Amount)) return new CheckResult(CheckState.Paid, payment.ProviderReference);
        var status = json.TryGetProperty("status", out var s) ? s.GetString() : null;
        return status == "closed" ? new CheckResult(CheckState.Failed, Detail: "The UPI QR code closed without a payment.") : new CheckResult(CheckState.Pending);
    }
}
