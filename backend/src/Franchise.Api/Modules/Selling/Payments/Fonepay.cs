using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Franchise.Api.Domain;

namespace Franchise.Api.Modules.Selling;

/// <summary>
/// Fonepay web payment. The customer's phone opens our /pay/fonepay/{id} link, which forwards to Fonepay with a
/// signed request; Fonepay sends them back to /pay/fonepay/return with a signed result.
/// Fonepay's in-store dynamic QR API needs Fonepay's merchant documentation; this uses the web flow until then.
/// </summary>
public sealed class FonepayGateway(PaymentOptions options) : IPaymentGateway
{
    FonepayOptions O => options.Fonepay;
    public string Method => "Fonepay";
    public bool IsConfigured => O.MerchantCode != "" && O.SecretKey != "" && options.PublicBaseUrl != "";

    static string Amount(decimal v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    public static string Sign(string secret, string message) =>
        Convert.ToHexStringLower(HMACSHA512.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(message)));

    public Task<StartResult> StartAsync(Payment payment, Outlet outlet, Order order, CancellationToken ct = default) =>
        Task.FromResult(new StartResult("P" + payment.PublicId.ToString("N")[..24], options.Link($"/pay/fonepay/{payment.PublicId}"), null));

    /// <summary>The signed Fonepay link for this payment.</summary>
    public string RedirectUrl(Payment payment, Order order, DateTimeOffset now)
    {
        var date = TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById("Asia/Kathmandu")).ToString("MM/dd/yyyy", CultureInfo.InvariantCulture);
        var f = new (string Key, string Value)[]
        {
            ("PID", O.MerchantCode), ("MD", "P"), ("PRN", payment.ProviderReference!), ("AMT", Amount(payment.Amount)), ("CRN", "NPR"),
            ("DT", date), ("R1", $"Order {order.Number}"), ("R2", "N/A"), ("RU", options.Link("/pay/fonepay/return")),
        };
        var dv = Sign(O.SecretKey, string.Join(",", f.Select(x => x.Value)));
        return O.RequestUrl + "?" + string.Join("&", f.Append((Key: "DV", Value: dv)).Select(x => $"{x.Key}={Uri.EscapeDataString(x.Value)}"));
    }

    /// <summary>Checks the signed result on the return link. Null if the signature is wrong.</summary>
    public FonepayResult? ReadReturn(Func<string, string?> query)
    {
        string Q(string k) => query(k) ?? "";
        var message = string.Join(",", new[] { "PRN", "PID", "PS", "RC", "UID", "BC", "INI", "P_AMT", "R_AMT" }.Select(Q));
        var expected = Sign(O.SecretKey, message).ToUpperInvariant();
        var given = Q("DV").ToUpperInvariant();
        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(given))) return null;
        if (Q("PID") != O.MerchantCode) return null;
        return new FonepayResult(Q("PRN"), Q("PS").Equals("success", StringComparison.OrdinalIgnoreCase), Q("UID"), Q("P_AMT"));
    }

    /// <summary>Fonepay confirms through the signed return link, so there's nothing more to ask.</summary>
    public Task<CheckResult> CheckAsync(Payment payment, CancellationToken ct = default) =>
        Task.FromResult(new CheckResult(CheckState.Pending, Detail: "Waiting for the customer to finish in Fonepay."));
}

public record FonepayResult(string Prn, bool Success, string TransactionId, string PaidAmount);
