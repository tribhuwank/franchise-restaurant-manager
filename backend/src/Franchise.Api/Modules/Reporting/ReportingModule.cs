using Franchise.Api.Hosting;
using Franchise.Api.Domain;

namespace Franchise.Api.Modules.Reporting;

/// <summary>Read-only reports across every module: today, sales, owner insights, franchise operations. Owns no tables.</summary>
public static class ReportingModule
{
    public static void AddServices(IServiceCollection s, IConfiguration config, bool hosted)
    {
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        Reports.Map(app);
        SalesReport.Map(app);
        Insights.Map(app);
        FranchiseOps.Map(app.In(Part.Franchise));
        OutletDashboard.Map(app);
        OutletCustomersReport.Map(app);
        OutletMoney.Map(app);
        LabourPlan.Map(app.In(Part.Staff));
        DataExport.Map(app);
    }
}
