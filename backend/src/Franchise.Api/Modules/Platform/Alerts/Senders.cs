using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Lib.Net.Http.WebPush;
using Lib.Net.Http.WebPush.Authentication;

namespace Franchise.Api.Modules.Platform;

public record SendResult(bool Sent, string? Error = null, bool Gone = false);

/// <summary>Push to staff phones through Expo's free push service (https://exp.host). An access token is optional.</summary>
public interface IPushSender { Task<IReadOnlyList<SendResult>> SendAsync(IReadOnlyList<string> tokens, string title, string body, string? url, CancellationToken ct); }

/// <summary>Standard Web Push to a customer's browser, signed with the franchise's own VAPID keys. No account or fee.</summary>
public interface IWebPushSender
{
    bool Configured { get; }
    string? PublicKey { get; }
    Task<SendResult> SendAsync(string endpoint, string p256dh, string auth, string title, string body, string? url, CancellationToken ct);
}

/// <summary>Text messages through an Android phone running the open-source SMS Gateway for Android app (Apache 2.0).</summary>
public interface ISmsSender { Task<SendResult> SendAsync(string gatewayUrl, string user, string password, string e164, string text, CancellationToken ct); }

public class ExpoPushSender(HttpClient http, IConfiguration cfg) : IPushSender
{
    public async Task<IReadOnlyList<SendResult>> SendAsync(IReadOnlyList<string> tokens, string title, string body, string? url, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, cfg["Alerts:Expo:Url"] ?? "https://exp.host/--/api/v2/push/send")
        {
            Content = JsonContent.Create(tokens.Select(t => new { to = t, title, body, sound = "default", data = new { url } })),
        };
        if (cfg["Alerts:Expo:AccessToken"] is { Length: > 0 } token) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        try
        {
            using var res = await http.SendAsync(req, ct);
            var text = await res.Content.ReadAsStringAsync(ct);
            if (!res.IsSuccessStatusCode) return tokens.Select(_ => new SendResult(false, $"Expo {(int)res.StatusCode}")).ToList();
            using var doc = JsonDocument.Parse(text);
            return doc.RootElement.GetProperty("data").EnumerateArray().Select(t =>
                t.GetProperty("status").GetString() == "ok" ? new SendResult(true)
                    : new SendResult(false, t.TryGetProperty("message", out var m) ? m.GetString() : "error",
                        t.TryGetProperty("details", out var d) && d.TryGetProperty("error", out var e) && e.GetString() == "DeviceNotRegistered")).ToList();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException)
        {
            return tokens.Select(_ => new SendResult(false, ex.Message)).ToList();
        }
    }
}

public class VapidWebPushSender(HttpClient http, IConfiguration cfg) : IWebPushSender
{
    public string? PublicKey => cfg["Alerts:WebPush:PublicKey"];
    string? PrivateKey => cfg["Alerts:WebPush:PrivateKey"];
    public bool Configured => !string.IsNullOrEmpty(PublicKey) && !string.IsNullOrEmpty(PrivateKey);

    public async Task<SendResult> SendAsync(string endpoint, string p256dh, string auth, string title, string body, string? url, CancellationToken ct)
    {
        if (!Configured) return new(false, "Web Push keys aren't set.");
        var client = new PushServiceClient(http)
        {
            DefaultAuthentication = new VapidAuthentication(PublicKey, PrivateKey) { Subject = cfg["Alerts:WebPush:Subject"] ?? "mailto:alerts@example.com" },
        };
        var sub = new PushSubscription { Endpoint = endpoint };
        sub.SetKey(PushEncryptionKeyName.P256DH, p256dh);
        sub.SetKey(PushEncryptionKeyName.Auth, auth);
        try
        {
            await client.RequestPushMessageDeliveryAsync(sub, new PushMessage(JsonSerializer.Serialize(new { title, body, url })) { TimeToLive = 3600 }, ct);
            return new(true);
        }
        catch (PushServiceClientException ex)
        {
            return new(false, $"{(int)ex.StatusCode} {ex.Message}", ex.StatusCode is System.Net.HttpStatusCode.Gone or System.Net.HttpStatusCode.NotFound);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return new(false, ex.Message); }
    }

    /// <summary>A new VAPID key pair (P-256), base64url, for Alerts:WebPush. Generate once and keep it: changing it drops every subscription.</summary>
    public static (string PublicKey, string PrivateKey) NewKeys()
    {
        using var ec = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
        var p = ec.ExportParameters(true);
        static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return (B64([0x04, .. p.Q.X!, .. p.Q.Y!]), B64(p.D!));
    }
}

public class SmsGatewaySender(HttpClient http) : ISmsSender
{
    public async Task<SendResult> SendAsync(string gatewayUrl, string user, string password, string e164, string text, CancellationToken ct)
    {
        var url = gatewayUrl.TrimEnd('/');
        if (!url.EndsWith("/message")) url += "/message";
        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(new { textMessage = new { text }, phoneNumbers = new[] { e164 } }),
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:{password}")));
        try
        {
            using var res = await http.SendAsync(req, ct);
            return res.IsSuccessStatusCode ? new(true) : new(false, $"Gateway answered {(int)res.StatusCode}");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return new(false, $"Couldn't reach the SMS phone: {ex.Message}"); }
    }
}
