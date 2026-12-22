using Franchise.Api.Modules.Growth;
using static Franchise.Money.Tests.Bills;

namespace Franchise.Money.Tests;

public class OfferTests
{
    static readonly Gen<Discount> Offer =
        from kind in Gen.OneOfConst(DiscountKind.Percent, DiscountKind.Amount)
        from value in Gen.Long[1, 10_000]
        from min in Gen.OneOf(Gen.Const(0L), Paisa)
        from cap in Gen.OneOf(Gen.Const(0L), Paisa)
        select new Discount { Name = "Test offer", Kind = kind, Value = value.Rupees(), MinSpend = min.Rupees(), MaxAmount = cap.Rupees() };

    [Fact]
    public void An_offer_never_takes_off_more_than_the_bill_its_cap_or_its_value() =>
        Gen.Select(Offer, Paisa).Sample((d, p) =>
        {
            var menu = p.Rupees();
            var (off, error) = Loyalty.Apply(d, menu);
            Assert.Equal(menu < d.MinSpend, error is not null);
            if (error is not null)
            {
                Assert.Equal(0, off);
                Assert.Equal($"Test offer needs a bill of at least {Invoicing.Money(d.MinSpend)}.", error);
                return;
            }
            Assert.True(off >= 0 && off <= menu && off.Whole());
            var full = d.Kind == DiscountKind.Amount ? d.Value : Nearest(p * (long)(d.Value * 100), 10_000).Rupees();
            var capped = d.Kind == DiscountKind.Percent && d.MaxAmount > 0 && d.MaxAmount < full ? d.MaxAmount : full;
            Assert.Equal(capped < menu ? capped : menu, off);
        }, iter: Cases);

    /// <summary>What head office can set: each point worth 0.01 to 1000 rupees, to four decimals.</summary>
    static readonly Gen<LoyaltyRules> Rules =
        from per in Gen.Long[100, 1_000_000]
        from worth in Gen.OneOf(Gen.Long[100, 20_000], Gen.Long[100, 10_000_000])
        select new LoyaltyRules(per.Rupees(), worth / 10_000m, 1);

    [Fact]
    public void Points_take_whole_paisa_off_and_never_more_than_the_bill() =>
        Gen.Select(Rules, Paisa, Gen.Double[0, 1]).Sample((rules, p, share) =>
        {
            var menu = p.Rupees();
            var most = rules.MostFor(menu);
            Assert.True(most * rules.PointValue <= menu && (most + 1) * rules.PointValue > menu);
            var points = (int)(most * share);
            var off = rules.Worth(points);
            Assert.True(off.Whole(), $"{points} points at {rules.PointValue} came to {off}");
            Assert.True(off >= 0 && off <= menu);
            Assert.True(Math.Abs(off - points * rules.PointValue) <= 0.005m);
        }, iter: Cases);

    [Fact]
    public void Points_earned_are_the_whole_steps_paid() =>
        Gen.Select(Rules, Paisa).Sample((rules, p) =>
        {
            var points = rules.PointsFor(p.Rupees());
            Assert.True(points * rules.EarnPer <= p.Rupees() && (points + 1) * rules.EarnPer > p.Rupees());
        }, iter: Cases);

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Nothing_paid_earns_nothing(decimal paid) => Assert.Equal(0, new LoyaltyRules(100, 1, 100).PointsFor(paid));
}
