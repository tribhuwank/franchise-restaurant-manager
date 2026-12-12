using System.Collections.Concurrent;
using Franchise.Api.Alerts;

namespace Franchise.Api.Tests;

/// <summary>Records alerts instead of sending them. Tokens or endpoints listed in Gone answer as unregistered.</summary>
public class FakeAlerts : IPushSender, IWebPushSender, ISmsSender
{
    public record Sent(string Channel, string To, string Text);
    public ConcurrentQueue<Sent> All { get; } = new();
    public HashSet<string> Gone { get; } = [];
    public bool SmsFails { get; set; }
    public bool Configured => true;
    public string? PublicKey => "BTestPublicKey";

    public Task<IReadOnlyList<SendResult>> SendAsync(IReadOnlyList<string> tokens, string title, string body, string? url, CancellationToken ct)
    {
        foreach (var t in tokens) All.Enqueue(new("push", t, $"{title}. {body}"));
        return Task.FromResult<IReadOnlyList<SendResult>>(tokens.Select(t => Gone.Contains(t) ? new SendResult(false, "DeviceNotRegistered", true) : new SendResult(true)).ToList());
    }

    public Task<SendResult> SendAsync(string endpoint, string p256dh, string auth, string title, string body, string? url, CancellationToken ct)
    {
        All.Enqueue(new("web", endpoint, $"{title}. {body}"));
        return Task.FromResult(Gone.Contains(endpoint) ? new SendResult(false, "410", true) : new SendResult(true));
    }

    public Task<SendResult> SendAsync(string gatewayUrl, string user, string password, string e164, string text, CancellationToken ct)
    {
        All.Enqueue(new("sms", e164, text));
        return Task.FromResult(SmsFails ? new SendResult(false, "Couldn't reach the SMS phone") : new SendResult(true));
    }

    public List<Sent> To(string to) => All.Where(s => s.To == to).ToList();
}
