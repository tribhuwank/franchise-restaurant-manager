using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Franchise.Api.Data;
using Franchise.Api.Domain;
using Franchise.Api.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Franchise.Api.Tests;

[Collection("db")]
public class FranchiseSalesTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public async Task A_website_enquiry_goes_through_the_pipeline_pays_its_fee_into_the_books_and_opens_as_a_ready_outlet()
    {
        var web = factory.CreateClient();
        var enquiry = new { name = "Ramesh Karki", phone = "9851000001", email = "ramesh@example.com", countryCode = "NP", city = "Bhaktapur", area = "Durbar Square",
            investment = "80 lakh", experience = "Runs two cafés", message = "Interested in a dine-in outlet" };
        Assert.Equal(HttpStatusCode.BadRequest, (await web.PostAsJsonAsync("/api/shop/franchise-enquiry", enquiry with { phone = "12" }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, (await web.PostAsJsonAsync("/api/shop/franchise-enquiry", enquiry, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, (await web.PostAsJsonAsync("/api/shop/franchise-enquiry", enquiry with { message = "Any update?" }, Json)).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await (await factory.As("thamel.manager")).GetAsync("/api/franchise-leads")).StatusCode);
        var hq = await factory.As("hq");
        var page = (await hq.GetFromJsonAsync<LeadsPage>("/api/franchise-leads?q=9851000001", Json))!;
        var row = Assert.Single(page.Leads); // asking twice adds to the same lead
        Assert.Equal("New", row.Stage);
        Assert.Equal("Website", row.Source);
        Assert.True(page.NewThisMonth >= 1);
        var lead = (await hq.GetFromJsonAsync<LeadDto>($"/api/franchise-leads/{row.Id}", Json))!;
        Assert.Equal(2, lead.Events.Count);
        Assert.Contains("Any update?", lead.Events[1].Text);

        // Head office can't add the same person twice while the lead is open.
        Assert.Equal(HttpStatusCode.Conflict, (await hq.PostAsJsonAsync("/api/franchise-leads",
            new { name = "R K", phone = "9851000001", countryCode = "NP", city = "Bhaktapur", source = "Phone" }, Json)).StatusCode);

        async Task<HttpResponseMessage> Move(string stage, string? note = null) =>
            await hq.PostAsJsonAsync($"/api/franchise-leads/{row.Id}/stage", new { stage, note }, Json);
        (await Move("Qualified")).EnsureSuccessStatusCode();
        var refused = await (await Move("Agreement")).Content.ReadAsStringAsync();
        Assert.Contains("company name", refused);
        Assert.Contains("franchise fee", refused);

        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Asia/Kathmandu")).DateTime);
        object Save(DateOnly? signed) => new
        {
            name = "Ramesh Karki", phone = "9851000001", email = "ramesh@example.com", city = "Bhaktapur", area = "Durbar Square", investment = "80 lakh",
            experience = "Runs two cafés", companyName = "Karki Foods Pvt Ltd", ownerUserId = (int?)null, nextStep = "Visit the site", nextStepDue = (DateOnly?)today,
            franchiseFee = 500000m, royaltyRate = 0.05m, marketingRate = (decimal?)null, monthlyFee = (decimal?)null, agreementSignedOn = signed, targetOpenDate = (DateOnly?)null,
        };
        Assert.Equal(HttpStatusCode.BadRequest, (await hq.PutAsJsonAsync($"/api/franchise-leads/{row.Id}", new { name = "x", phone = "9851000001", city = "y", royaltyRate = 0.9m }, Json)).StatusCode);
        (await hq.PutAsJsonAsync($"/api/franchise-leads/{row.Id}", Save(null), Json)).EnsureSuccessStatusCode();
        Assert.Single((await hq.GetFromJsonAsync<LeadsPage>("/api/franchise-leads?stage=due", Json))!.Leads);
        (await Move("Agreement")).EnsureSuccessStatusCode();
        Assert.Contains("franchise fee paid", await (await Move("FitOut")).Content.ReadAsStringAsync());

        // Fee: 500,000 + 13% VAT (placeholder) received into head office's INR books at 1.6.
        lead = (await (await hq.PostAsJsonAsync($"/api/franchise-leads/{row.Id}/fee-paid", new { reference = "NIC-778", paidOn = today.AddDays(-2) }, Json)).Content.ReadFromJsonAsync<LeadDto>(Json))!;
        Assert.NotNull(lead.FeePaidAt);
        Assert.Equal(65000, lead.FeeTax);
        Assert.Equal(HttpStatusCode.Conflict, (await hq.PostAsJsonAsync($"/api/franchise-leads/{row.Id}/fee-paid", new { }, Json)).StatusCode);
        var j = (await hq.GetFromJsonAsync<List<JournalDto>>("/api/accounting/hq/journals", Json))!.Single(x => x.SourceKey == $"franchise-fee:{row.Id}");
        Assert.Equal(today.AddDays(-2), j.Date);
        Assert.Equal(353125, j.Lines.Single(l => l.AccountCode == "1010").Debit);
        Assert.Equal(312500, j.Lines.Single(l => l.AccountCode == "4510").Credit);
        Assert.Equal(40625, j.Lines.Single(l => l.AccountCode == "2100").Credit);
        Assert.Equal(312500, (await hq.GetFromJsonAsync<LeadsPage>("/api/franchise-leads", Json))!.FeesReceivedInr);

        (await hq.PutAsJsonAsync($"/api/franchise-leads/{row.Id}", Save(today), Json)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await hq.PostAsJsonAsync($"/api/franchise-leads/{row.Id}/open", new { name = "Bhaktapur", dailyTarget = 90000 }, Json)).StatusCode);
        (await Move("FitOut")).EnsureSuccessStatusCode();
        Assert.Contains("already an outlet", await (await hq.PostAsJsonAsync($"/api/franchise-leads/{row.Id}/open", new { name = "thamel", dailyTarget = 90000 }, Json)).Content.ReadAsStringAsync());
        var opened = await hq.PostAsJsonAsync($"/api/franchise-leads/{row.Id}/open",
            new { name = "Bhaktapur", region = "Bagmati", phone = "014610000", latitude = 27.672, longitude = 85.428, dailyTarget = 90000 }, Json);
        Assert.True(opened.IsSuccessStatusCode, await opened.Content.ReadAsStringAsync());
        lead = (await opened.Content.ReadFromJsonAsync<LeadDto>(Json))!;
        Assert.Equal("Opened", lead.Stage);
        Assert.Equal("Bhaktapur", lead.OutletName);
        Assert.Equal(HttpStatusCode.BadRequest, (await Move("Lost", "changed mind")).StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var o = await db.Outlets.SingleAsync(x => x.Id == lead.OutletId);
        Assert.Equal("NP", o.CountryCode);
        Assert.Equal("Karki Foods Pvt Ltd", o.LegalName);
        Assert.False(o.OnlineOrdering);
        Assert.False(o.AutoReorder);
        var thamelStock = await db.StockLevels.CountAsync(s => db.Outlets.Any(x => x.Id == s.OutletId && x.Name == "Thamel"));
        Assert.Equal(thamelStock, await db.StockLevels.CountAsync(s => s.OutletId == o.Id && s.Quantity == 0));
        Assert.Equal(8, await db.Tables.CountAsync(t => t.OutletId == o.Id));
        var a = await db.Agreements.SingleAsync(x => x.OutletId == o.Id);
        Assert.Equal(0.05m, a.RoyaltyRate);
        Assert.Equal(0.02m, a.MarketingRate);
        Assert.Equal(15000, a.MonthlyFee);
        Assert.Equal("Karki Foods Pvt Ltd", a.FranchiseeName);
        Assert.True(await db.OpsRuns.AnyAsync(r => r.OutletId == o.Id && r.Kind == OpsKind.Onboarding));
    }

    [Fact]
    public async Task A_lost_lead_needs_a_reason()
    {
        var hq = await factory.As("hq");
        var lead = (await (await hq.PostAsJsonAsync("/api/franchise-leads",
            new { name = "Priya Shah", phone = "9876500011", countryCode = "IN", city = "Pune", source = "Event" }, Json)).Content.ReadFromJsonAsync<LeadDto>(Json))!;
        Assert.Equal("Event", lead.Source);
        Assert.Equal(HttpStatusCode.BadRequest, (await hq.PostAsJsonAsync($"/api/franchise-leads/{lead.Id}/stage", new { stage = "Lost" }, Json)).StatusCode);
        lead = (await (await hq.PostAsJsonAsync($"/api/franchise-leads/{lead.Id}/stage", new { stage = "Lost", note = "Budget too small" }, Json)).Content.ReadFromJsonAsync<LeadDto>(Json))!;
        Assert.Equal("Budget too small", lead.LostReason);
        Assert.Equal(10000, lead.Defaults.MonthlyFee);
    }
}
