using Franchise.Api.Domain;

namespace Franchise.Api.Modules.Platform;

/// <summary>Sign-in, outlets, settings, audit log and alerts (push, web push, SMS). Everyone else builds on it.</summary>
public static class PlatformModule
{
    public static void AddServices(IServiceCollection s, IConfiguration config, bool hosted)
    {
        s.AddSingleton<Settings>();
        s.AddSingleton<Secrets>();
        s.AddSingleton<AlertQueue>();
        s.AddSingleton<AlertInterceptor>();
        // Alerts with free tools only: Expo push (staff phones), Web Push (customer browsers), SMS Gateway for Android (texts).
        s.AddHttpClient<IPushSender, ExpoPushSender>(c => c.Timeout = TimeSpan.FromSeconds(15));
        s.AddHttpClient<IWebPushSender, VapidWebPushSender>(c => c.Timeout = TimeSpan.FromSeconds(15));
        s.AddHttpClient<ISmsSender, SmsGatewaySender>(c => c.Timeout = TimeSpan.FromSeconds(20));
        s.AddScoped<AlertSender>();
        // In every service, hosted here or not: alerts wait in memory in the service that saved the order, so that service sends them.
        s.AddHostedService<AlertWorker>();
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        AuthEndpoints.Map(app);
        TwoStep.Map(app);
        ProgramKeys.Map(app);
        Outlets.Map(app);
        Audit.Map(app);
        AlertEndpoints.Map(app);
        SettingsEndpoints.Map(app);
        Branding.Map(app);
        Notices.Map(app);
    }
}
