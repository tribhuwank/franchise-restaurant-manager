using Franchise.Api.Domain;

namespace Franchise.Api.Modules.Selling;

/// <summary>What starting a payment gave back: where the customer pays.</summary>
public record StartResult(string ProviderReference, string? CheckoutUrl, string? QrImageUrl);

/// <summary>What the provider says about a payment now.</summary>
public enum CheckState { Paid, Pending, Failed }
public record CheckResult(CheckState State, string? TransactionId = null, string? Detail = null);

public enum RefundState { Processed, Pending, Failed }
/// <summary>What the provider said about a refund.</summary>
public record RefundResult(RefundState State, string? ProviderRefundId = null, string? Detail = null);

/// <summary>A wallet or UPI provider. Cash and card don't go through a gateway.</summary>
public interface IPaymentGateway
{
    /// <summary>The payment method name the cashier picks, e.g. "eSewa".</summary>
    string Method { get; }
    bool IsConfigured { get; }
    Task<StartResult> StartAsync(Payment payment, Outlet outlet, Order order, CancellationToken ct = default);
    Task<CheckResult> CheckAsync(Payment payment, CancellationToken ct = default);

    /// <summary>True when the money can be sent back through the provider's API. Otherwise staff refund it by hand.</summary>
    bool CanRefund => false;
    Task<RefundResult> RefundAsync(Payment payment, decimal amount, bool full, CancellationToken ct = default) =>
        throw new PaymentException($"{Method} refunds are made in the {Method} merchant portal.");
}

public class PaymentException(string message) : Exception(message);

public sealed class PaymentOptions
{
    /// <summary>The API's address as customers' phones reach it, used for return links. For example https://api.example.com</summary>
    public string PublicBaseUrl { get; set; } = "";
    public EsewaOptions Esewa { get; set; } = new();
    public KhaltiOptions Khalti { get; set; } = new();
    public FonepayOptions Fonepay { get; set; } = new();
    public RazorpayOptions Razorpay { get; set; } = new();
    /// <summary>How often the server checks open wallet payments itself. 0 turns it off.</summary>
    public int WatchSeconds { get; set; } = 15;

    /// <summary>
    /// A restaurant's payment settings. The first business uses "Payments"; another one uses only "Restaurants:Payments:&lt;code&gt;", so a restaurant
    /// without keys has online payment switched off and its customers can never pay into someone else's account. Provider addresses are shared.
    /// </summary>
    public static PaymentOptions For(Hosting.Restaurant r, IConfiguration config)
    {
        var main = config.GetSection("Payments").Get<PaymentOptions>() ?? new PaymentOptions();
        if (r.IsMain) return main;
        var own = new PaymentOptions
        {
            Esewa = new() { FormUrl = main.Esewa.FormUrl, StatusUrl = main.Esewa.StatusUrl },
            Khalti = new() { BaseUrl = main.Khalti.BaseUrl },
            Fonepay = new() { RequestUrl = main.Fonepay.RequestUrl },
            Razorpay = new() { QrMinutes = main.Razorpay.QrMinutes },
        };
        config.GetSection($"Restaurants:Payments:{r.Slug}").Bind(own);
        own.PublicBaseUrl = r.Site;
        return own;
    }

    public string Link(string path) => PublicBaseUrl.TrimEnd('/') + path;
}

public sealed class EsewaOptions
{
    public string ProductCode { get; set; } = "";
    public string SecretKey { get; set; } = "";
    /// <summary>Test: https://rc-epay.esewa.com.np/api/epay/main/v2/form. Live: https://epay.esewa.com.np/api/epay/main/v2/form</summary>
    public string FormUrl { get; set; } = "https://epay.esewa.com.np/api/epay/main/v2/form";
    /// <summary>Test: https://uat.esewa.com.np/api/epay/transaction/status/. Live: https://epay.esewa.com.np/api/epay/transaction/status/</summary>
    public string StatusUrl { get; set; } = "https://epay.esewa.com.np/api/epay/transaction/status/";
}

public sealed class KhaltiOptions
{
    public string SecretKey { get; set; } = "";
    /// <summary>Sandbox: https://dev.khalti.com/api/v2/. Live: https://khalti.com/api/v2/</summary>
    public string BaseUrl { get; set; } = "https://khalti.com/api/v2/";
}

public sealed class FonepayOptions
{
    public string MerchantCode { get; set; } = "";
    public string SecretKey { get; set; } = "";
    /// <summary>Sandbox: https://dev.fonepay.com/api/merchantRequest. Live: https://fonepay.com/api/merchantRequest</summary>
    public string RequestUrl { get; set; } = "https://fonepay.com/api/merchantRequest";
}

public sealed class RazorpayOptions
{
    public string KeyId { get; set; } = "";
    public string KeySecret { get; set; } = "";
    public string BaseUrl { get; set; } = "https://api.razorpay.com/v1/";
    /// <summary>How long a UPI QR code stays open. Razorpay caps single-use codes at 2 hours.</summary>
    public int QrMinutes { get; set; } = 30;
    /// <summary>The secret set on the webhook in the Razorpay dashboard. Webhooks are refused until it is set.</summary>
    public string WebhookSecret { get; set; } = "";
}
