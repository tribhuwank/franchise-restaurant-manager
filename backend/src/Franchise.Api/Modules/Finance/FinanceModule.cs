using Franchise.Api.Domain;

namespace Franchise.Api.Modules.Finance;

/// <summary>Accounts and journals, royalties, wallets and gift cards.</summary>
public static class FinanceModule
{
    public static void AddServices(IServiceCollection s, IConfiguration config, bool hosted)
    {
        if (hosted) s.AddHostedService<AccountingSweeper>();
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        Royalties.Map(app);
        Accounting.Map(app);
        GiftCards.Map(app);
        Wallets.Map(app);
        CreditAccounts.Map(app);
    }
}
