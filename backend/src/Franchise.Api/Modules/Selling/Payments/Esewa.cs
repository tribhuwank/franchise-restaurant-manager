using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Franchise.Api.Domain;

namespace Franchise.Api.Modules.Selling;

/// <summary>
/// eSewa ePay v2. The customer's phone opens our /pay/esewa/{id} page, which posts a signed form to eSewa.
/// eSewa sends the customer back to /pay/esewa/return with a signed result, and the status API confirms it.
/// Docs: https://developer.esewa.com.np/pages/Epay-V2
/// </summary>
public sealed class EsewaGateway(HttpClient http, PaymentOptions options, TimeProvider clock) : IPaymentGateway
{
    EsewaOptions O => options.Esewa;
    public string Method => "eSewa";
    public bool IsConfigured => O.ProductCode != "" && O.SecretKey != "" && options.PublicBaseUrl != "";

    static string Amount(decimal v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    public static string Sign(string secret, string message) =>
        Convert.ToBase64String(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(message)));

    public Task<StartResult> StartAsync(Payment payment, Outlet outlet, Order order, CancellationToken ct = default) =>
        Task.FromResult(new StartResult(payment.PublicId.ToString(), options.Link($"/pay/esewa/{payment.PublicId}"), null));

    /// <summary>The fields of the form that sends the customer to eSewa, signed.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> FormFields(Payment payment, Order order)
    {
        // Nepal menu prices include VAT, so the total splits into the taxable amount and the VAT.
        var amount = Amount(payment.Amount - order.Tax);
        var total = Amount(payment.Amount);
        var uuid = payment.ProviderReference ?? payment.PublicId.ToString();
        var signed = "total_amount,transaction_uuid,product_code";
        return
        [
            new("amount", amount), new("tax_amount", Amount(order.Tax)), new("product_service_charge", "0"), new("product_delivery_charge", "0"),
            new("total_amount", total), new("transaction_uuid", uuid), new("product_code", O.ProductCode),
            new("success_url", options.Link("/pay/esewa/return")), new("failure_url", options.Link($"/pay/esewa/failed/{payment.PublicId}")),
            new("signed_field_names", signed),
            new("signature", Sign(O.SecretKey, $"total_amount={total},transaction_uuid={uuid},product_code={O.ProductCode}")),
        ];
    }

    /// <summary>Reads and checks the signed result eSewa adds to the return link. Null if it doesn't check out.</summary>
    public EsewaResult? ReadReturn(string base64Data)
    {
        try
        {
            var json = JsonDocument.Parse(Convert.FromBase64String(base64Data)).RootElement;
            string Field(string name) => json.TryGetProperty(name, out var v) ? (v.ValueKind == JsonValueKind.String ? v.GetString()! : v.GetRawText()) : "";
            var names = Field("signed_field_names").Split(',', StringSplitOptions.RemoveEmptyEntries);
            var message = string.Join(",", names.Select(n => $"{n}={Field(n)}"));
            var expected = Sign(O.SecretKey, message);
            if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(Field("signature")))) return null;
            if (Field("product_code") != O.ProductCode) return null;
            return new EsewaResult(Field("transaction_uuid"), Field("status"), Field("transaction_code"), Field("total_amount"));
        }
        catch (Exception e) when (e is FormatException or JsonException) { return null; }
    }

    public async Task<CheckResult> CheckAsync(Payment payment, CancellationToken ct = default)
    {
        var url = $"{O.StatusUrl}?product_code={Uri.EscapeDataString(O.ProductCode)}&total_amount={Amount(payment.Amount)}&transaction_uuid={Uri.EscapeDataString(payment.ProviderReference!)}";
        using var res = await http.GetAsync(url, ct);
        var body = await res.Content.ReadAsStringAsync(ct);
        string status;
        try { status = JsonDocument.Parse(body).RootElement.GetProperty("status").GetString() ?? ""; }
        catch (Exception e) when (e is JsonException or KeyNotFoundException) { return new CheckResult(CheckState.Pending, Detail: $"eSewa answered {(int)res.StatusCode}."); }
        var root = JsonDocument.Parse(body).RootElement;
        return status switch
        {
            "COMPLETE" => new CheckResult(CheckState.Paid, root.TryGetProperty("ref_id", out var r) || root.TryGetProperty("refId", out r) ? r.ToString() : null),
            "PENDING" or "AMBIGUOUS" => new CheckResult(CheckState.Pending),
            // eSewa knows nothing yet: the customer probably hasn't paid. Give up after the checkout would have expired.
            "NOT_FOUND" => clock.GetUtcNow() - payment.CreatedAt > TimeSpan.FromMinutes(30)
                ? new CheckResult(CheckState.Failed, Detail: "eSewa has no record of this payment.") : new CheckResult(CheckState.Pending),
            _ => new CheckResult(CheckState.Failed, Detail: $"eSewa status {status}."),
        };
    }
}

public record EsewaResult(string TransactionUuid, string Status, string TransactionCode, string TotalAmount);
