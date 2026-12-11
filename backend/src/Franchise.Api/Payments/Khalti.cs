using System.Net.Http.Json;
using System.Text.Json;
using Franchise.Api.Domain;

namespace Franchise.Api.Payments;

/// <summary>
/// Khalti web checkout (KPG-2). We start a payment and show its link as a QR code; the lookup API confirms it.
/// Docs: https://docs.khalti.com/khalti-epayment
/// </summary>
public sealed class KhaltiGateway(HttpClient http, PaymentOptions options) : IPaymentGateway
{
    KhaltiOptions O => options.Khalti;
    public string Method => "Khalti";
    public bool IsConfigured => O.SecretKey != "" && options.PublicBaseUrl != "";

    /// <summary>Khalti counts in paisa and won't take less than Rs 10.</summary>
    public static long Paisa(decimal rupees) => (long)Math.Round(rupees * 100, MidpointRounding.AwayFromZero);

    HttpRequestMessage Request(string path, object body)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, O.BaseUrl.TrimEnd('/') + "/" + path) { Content = JsonContent.Create(body) };
        req.Headers.TryAddWithoutValidation("Authorization", $"Key {O.SecretKey}");
        return req;
    }

    public async Task<StartResult> StartAsync(Payment payment, Outlet outlet, Order order, CancellationToken ct = default)
    {
        var paisa = Paisa(payment.Amount);
        if (paisa < 1000) throw new PaymentException("Khalti needs at least Rs 10. Take this one in cash.");
        using var res = await http.SendAsync(Request("epayment/initiate/", new
        {
            return_url = options.Link("/pay/khalti/return"),
            website_url = options.PublicBaseUrl,
            amount = paisa,
            purchase_order_id = payment.PublicId.ToString(),
            purchase_order_name = $"Order {order.Number}, {outlet.Name}",
        }), ct);
        var body = await res.Content.ReadAsStringAsync(ct);
        if (!res.IsSuccessStatusCode) throw new PaymentException($"Khalti refused the payment ({(int)res.StatusCode}): {Trim(body)}");
        var json = JsonDocument.Parse(body).RootElement;
        return new StartResult(json.GetProperty("pidx").GetString()!, json.GetProperty("payment_url").GetString(), null);
    }

    public async Task<CheckResult> CheckAsync(Payment payment, CancellationToken ct = default)
    {
        using var res = await http.SendAsync(Request("epayment/lookup/", new { pidx = payment.ProviderReference }), ct);
        var body = await res.Content.ReadAsStringAsync(ct);
        JsonElement json;
        // Khalti answers 400 for expired and cancelled payments, with the status in the body.
        try { json = JsonDocument.Parse(body).RootElement; }
        catch (JsonException) { return new CheckResult(CheckState.Pending, Detail: $"Khalti answered {(int)res.StatusCode}."); }
        var status = json.TryGetProperty("status", out var s) ? s.GetString() : null;
        if (status == "Completed")
        {
            var total = json.TryGetProperty("total_amount", out var t) ? t.GetInt64() : -1;
            if (total != Paisa(payment.Amount)) return new CheckResult(CheckState.Failed, Detail: "Khalti reports a different amount.");
            return new CheckResult(CheckState.Paid, json.TryGetProperty("transaction_id", out var id) ? id.GetString() : null);
        }
        return status switch
        {
            "Pending" or "Initiated" or null => new CheckResult(CheckState.Pending),
            _ => new CheckResult(CheckState.Failed, Detail: $"Khalti status: {status}."),
        };
    }

    static string Trim(string s) => s.Length > 200 ? s[..200] : s;
}
