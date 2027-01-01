using Franchise.Api.Hosting;
using Franchise.Api.Domain;

namespace Franchise.Api.Modules.Growth;

/// <summary>Offers and loyalty, campaigns, complaints and franchise sales.</summary>
public static class GrowthModule
{
    public static void AddServices(IServiceCollection s, IConfiguration config, bool hosted)
    {
        if (hosted) s.AddHostedService<CampaignSweeper>();
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        Loyalty.Map(app);
        Campaigns.Map(app);
        FranchiseSales.Map(app.In(Part.Franchise));
        Complaints.Map(app.In(Part.Regulars));
    }
}
