namespace Franchise.Api.Modules.Assistant;

/// <summary>
/// The AI assistant: answers about the business's own numbers, drafts of replies and messages, and advice about a guest. It's the only module
/// that talks to a language model, so it can be hosted on its own, near the model. Off until Ai:Url and Ai:Model are set.
/// </summary>
public static class AssistantModule
{
    public static void AddServices(IServiceCollection s, IConfiguration config, bool hosted)
    {
        // The model decides how long an answer takes; LanguageModel has its own time limit.
        s.AddHttpClient(LanguageModel.Client, c => c.Timeout = Timeout.InfiniteTimeSpan);
        s.AddSingleton<LanguageModel>();
    }

    public static void Map(IEndpointRouteBuilder app) => AssistantEndpoints.Map(app);
}
