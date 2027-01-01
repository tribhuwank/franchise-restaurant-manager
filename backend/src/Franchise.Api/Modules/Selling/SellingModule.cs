using Franchise.Api.Hosting;
using Franchise.Api.Domain;

namespace Franchise.Api.Modules.Selling;

/// <summary>Orders, payments, refunds, invoices, tables, bookings, delivery and riders, the customer website and catering.</summary>
public static class SellingModule
{
    public static void AddServices(IServiceCollection s, IConfiguration config, bool hosted)
    {
        // Payments: wallets and UPI. Each gateway stays switched off until its keys are set.
        // Each restaurant is paid into its own merchant accounts, so the keys are chosen per request.
        s.AddScoped(sp => PaymentOptions.For(sp.GetRequiredService<Hosting.Restaurants>().Current, config));
        s.AddHttpClient<EsewaGateway>(c => c.Timeout = TimeSpan.FromSeconds(15));
        s.AddHttpClient<KhaltiGateway>(c => c.Timeout = TimeSpan.FromSeconds(15));
        s.AddHttpClient<RazorpayUpiGateway>(c => c.Timeout = TimeSpan.FromSeconds(15));
        s.AddTransient<FonepayGateway>();
        s.AddTransient<IPaymentGateway>(sp => sp.GetRequiredService<EsewaGateway>());
        s.AddTransient<IPaymentGateway>(sp => sp.GetRequiredService<KhaltiGateway>());
        s.AddTransient<IPaymentGateway>(sp => sp.GetRequiredService<RazorpayUpiGateway>());
        s.AddTransient<IPaymentGateway>(sp => sp.GetRequiredService<FonepayGateway>());
        s.AddScoped<PaymentService>();
        s.AddScoped<RefundService>();
        s.AddSingleton<PaymentWatcher>();
        if (hosted) s.AddHostedService(sp => sp.GetRequiredService<PaymentWatcher>());
        if (hosted) s.AddHostedService<DispatchSweeper>();
        if (hosted) s.AddHostedService<BookingSweeper>();
        if (hosted) s.AddHostedService<RefundReminderSweeper>();
        if (hosted) s.AddHostedService<OldDataSweeper>();
        // Nepal's tax department. Off for every outlet until a manager enters its CBMS sign-in.
        s.AddHttpClient(Cbms.Client, c => { c.BaseAddress = new Uri(config["Cbms:BaseUrl"] ?? "https://cbapi.ird.gov.np/"); c.Timeout = TimeSpan.FromSeconds(20); });
        if (hosted) s.AddHostedService<CbmsSender>();
        // The separate billing program on a server in Nepal, for outlets connected to it.
        s.AddHttpClient(BillingLink.Client, c => c.Timeout = TimeSpan.FromSeconds(10));
        s.AddSingleton<BillingLink>();
        if (hosted) s.AddHostedService<BillingLinkSweeper>();
    }

    public static void Map(IEndpointRouteBuilder app)
    {
        Orders.Map(app);
        Receipts.Map(app);
        PaymentEndpoints.Map(app);
        OwnQr.Map(app);
        Invoices.Map(app);
        TaxBooks.Map(app);
        Cbms.Map(app);
        BillingLink.Map(app);
        CustomerData.Map(app);
        Refunds.Map(app);
        Tables.Map(app);
        Delivery.Map(app);
        OwnDelivery.Map(app.In(Part.Online));
        Shop.Map(app);
        Dispatcher.Map(app.In(Part.Online));
        Customers.Map(app);
        RiderPay.Map(app.In(Part.Online));
        KitchenLink.Map(app);
        Catering.Map(app.In(Part.Online));
        TableQr.Map(app);
        Bookings.Map(app);
        Pos.Map(app);
        Crm.Map(app);
        Refunds.MapWebhooks(app);
        app.MapHub<KitchenHub>("/hubs/kitchen");
    }
}
