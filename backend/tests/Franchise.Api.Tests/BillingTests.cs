using Franchise.Api.Domain;

namespace Franchise.Api.Tests;

public class BillingTests
{
    [Fact]
    public void India_adds_five_percent_gst_on_top()
    {
        var b = Billing.Calculate(Countries.India, 400m);
        Assert.Equal(new BillTotals(400m, 20m, 420m), b);
    }

    [Fact]
    public void Nepal_menu_price_already_includes_thirteen_percent_vat()
    {
        var b = Billing.Calculate(Countries.Nepal, 565m);
        Assert.Equal(565m, b.Total);
        Assert.Equal(500m, b.Subtotal);
        Assert.Equal(65m, b.Tax);
    }

    [Fact]
    public void Nepal_tax_and_subtotal_always_add_up_to_the_menu_price()
    {
        foreach (var price in new[] { 1m, 99m, 340m, 1234.5m })
        {
            var b = Billing.Calculate(Countries.Nepal, price);
            Assert.Equal(price, b.Subtotal + b.Tax);
        }
    }

    [Fact]
    public void Npr_converts_to_inr_at_the_fixed_peg()
    {
        Assert.Equal(100m, Billing.ToInr(Countries.Nepal, 160m));
        Assert.Equal(160m, Billing.ToInr(Countries.India, 160m));
    }

    [Fact]
    public void Payment_methods_follow_the_country()
    {
        Assert.Contains("eSewa", Countries.Nepal.PaymentMethods);
        Assert.DoesNotContain("UPI", Countries.Nepal.PaymentMethods);
        Assert.Contains("UPI", Countries.India.PaymentMethods);
    }
}
