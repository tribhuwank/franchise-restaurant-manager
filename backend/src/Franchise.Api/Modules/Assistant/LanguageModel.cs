using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Franchise.Api.Modules.Assistant;

public enum ModelProblem { None, Busy, Unreachable }
public sealed record ModelReply(string Text, int TokensIn, int TokensOut, ModelProblem Problem = ModelProblem.None);

/// <summary>
/// Talks to any server that speaks the common /v1/chat/completions format: Ollama, llama.cpp, vLLM (all free and open source).
/// <c>Ai:Url</c> is its address ending in /v1, <c>Ai:Model</c> the model's name and <c>Ai:Key</c> its key, if it asks for one.
/// </summary>
public sealed partial class LanguageModel(IConfiguration config, IHttpClientFactory http, Hosting.Restaurants restaurants, ILogger<LanguageModel> log)
{
    public const string Client = "language-model";

    readonly string url = (config["Ai:Url"] is { Length: > 0 } u ? u
        : config["Ai:OllamaUrl"] is { Length: > 0 } old ? old.TrimEnd('/') + "/v1" : "").TrimEnd('/'); // Ai:OllamaUrl is the setting's older name
    readonly TimeSpan timeout = TimeSpan.FromSeconds(Math.Clamp(config.GetValue("Ai:TimeoutSeconds", 180), 5, 300));
    readonly TimeSpan maxWait = TimeSpan.FromSeconds(Math.Clamp(config.GetValue("Ai:WaitSeconds", 30), 0, 50));
    // A small computer answers one question at a time. Each restaurant gets one place in the queue, so a busy one can't keep the others out.
    readonly SemaphoreSlim slots = new(Math.Clamp(config.GetValue("Ai:AtOnce", 1), 1, 64));
    readonly ConcurrentDictionary<string, SemaphoreSlim> perRestaurant = new();

    public string Model { get; } = config["Ai:Model"]?.Trim() ?? "";
    public bool On => url != "" && Model != "";

    [GeneratedRegex(@"^\s*<think>.*?</think>", RegexOptions.Singleline)] private static partial Regex Thinking();

    sealed record Message([property: JsonPropertyName("content")] string? Content);
    sealed record Choice([property: JsonPropertyName("message")] Message? Message);
    sealed record Usage([property: JsonPropertyName("prompt_tokens")] int In, [property: JsonPropertyName("completion_tokens")] int Out);
    sealed record Completion([property: JsonPropertyName("choices")] List<Choice>? Choices, [property: JsonPropertyName("usage")] Usage? Usage);

    public async Task<ModelReply> AskAsync(string instructions, string question, int maxTokens, CancellationToken ct)
    {
        var mine = perRestaurant.GetOrAdd(restaurants.Current.Slug, _ => new SemaphoreSlim(1));
        var started = Environment.TickCount64;
        if (!await mine.WaitAsync(maxWait, ct)) return new("", 0, 0, ModelProblem.Busy);
        try
        {
            var left = maxWait - TimeSpan.FromMilliseconds(Environment.TickCount64 - started);
            if (!await slots.WaitAsync(left > TimeSpan.Zero ? left : TimeSpan.Zero, ct)) return new("", 0, 0, ModelProblem.Busy);
            try { return await SendAsync(instructions, question, maxTokens, ct); }
            finally { slots.Release(); }
        }
        finally { mine.Release(); }
    }

    async Task<ModelReply> SendAsync(string instructions, string question, int maxTokens, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(timeout);
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, url + "/chat/completions")
            {
                Content = JsonContent.Create(new
                {
                    model = Model,
                    messages = new[] { new { role = "system", content = instructions }, new { role = "user", content = question } },
                    max_tokens = maxTokens,
                    temperature = 0.3,
                    stream = false,
                    // Thinking out loud takes minutes on an ordinary computer. Ollama reads the first setting, llama.cpp and vLLM the second.
                    reasoning_effort = "none",
                    chat_template_kwargs = new { enable_thinking = false },
                }),
            };
            if (config["Ai:Key"] is { Length: > 0 } key) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            using var res = await http.CreateClient(Client).SendAsync(req, limit.Token);
            if (!res.IsSuccessStatusCode)
            {
                log.LogWarning("The language model answered {Status}", (int)res.StatusCode);
                return new("", 0, 0, ModelProblem.Unreachable);
            }
            var body = await res.Content.ReadFromJsonAsync<Completion>(limit.Token);
            var text = Thinking().Replace(body?.Choices?.FirstOrDefault()?.Message?.Content ?? "", "").Trim();
            return new(text, body?.Usage?.In ?? 0, body?.Usage?.Out ?? 0, text == "" ? ModelProblem.Unreachable : ModelProblem.None);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or NotSupportedException || e is OperationCanceledException && !ct.IsCancellationRequested)
        {
            log.LogWarning("The language model didn't answer: {Message}", e.Message);
            return new("", 0, 0, ModelProblem.Unreachable);
        }
    }
}
