using static Franchise.Money.Tests.Bills;

namespace Franchise.Money.Tests;

/// <summary>Splitting a table's bill by items: every item ends up on exactly one bill, at the price it was ordered at.</summary>
public class SplitTests
{
    static readonly Gen<List<SplitItem>> Table =
        (from id in Gen.Int[1, 6] from price in Paisa from quantity in Gen.Int[1, 8] select new SplitItem(id, $"Dish {id}", price.Rupees(), quantity))
        .List[1, 8].Select(l => l.DistinctBy(x => (x.MenuItemId, x.UnitPrice)).ToList()); // a price can change while guests sit, so one dish may have two

    static readonly Gen<List<List<SplitWant>?>> Asked =
        Gen.OneOf((from id in Gen.Int[1, 7] from quantity in Gen.Int[0, 5] select new SplitWant(id, quantity)).List[0, 4].Select(l => (List<SplitWant>?)l), Gen.Const((List<SplitWant>?)null))
        .List[1, 5];

    [Fact]
    public void Random_splits_hand_out_no_item_twice_and_give_each_bill_what_it_asked_for() =>
        Gen.Select(Table, Asked).Sample((table, asked) =>
        {
            var before = table.ToList();
            var (bills, error) = BillSplit.Divide(table, asked);
            Assert.Equal(before, table); // working it out changes nothing
            Assert.NotEqual(bills is null, error is null);
            if (bills is null) return;
            Assert.Equal(asked.Count, bills.Count);
            foreach (var item in table)
                Assert.InRange(bills.SelectMany(b => b).Where(l => (l.MenuItemId, l.UnitPrice) == (item.MenuItemId, item.UnitPrice)).Sum(l => l.Quantity), 0, item.Quantity);
            Assert.All(bills, b => Assert.NotEmpty(b));
            Assert.All(bills.SelectMany(b => b), l => Assert.True(l.Quantity > 0 && table.Any(t => (t.MenuItemId, t.Name, t.UnitPrice) == (l.MenuItemId, l.Name, l.UnitPrice))));
            foreach (var (want, got) in asked.Zip(bills))
                if (want is not null)
                    Assert.Equal(want.GroupBy(w => w.MenuItemId).ToDictionary(g => g.Key, g => g.Sum(w => w.Quantity)), got.GroupBy(l => l.MenuItemId).ToDictionary(g => g.Key, g => g.Sum(l => l.Quantity)));
            if (asked.Contains(null)) // someone pays for the rest, so nothing is left over
                Assert.Equal(table.Sum(t => t.UnitPrice * t.Quantity), bills.SelectMany(b => b).Sum(l => l.UnitPrice * l.Quantity));
        }, iter: Cases);

    /// <summary>A table shared out completely: each single item goes to one of the guests at random.</summary>
    static readonly Gen<(List<SplitItem> Table, List<List<SplitWant>?> Asked)> SharedOut =
        from table in Table.Select(t => t.DistinctBy(x => x.MenuItemId).ToList())
        let units = table.SelectMany(t => Enumerable.Repeat(t.MenuItemId, t.Quantity)).ToList()
        from guests in Gen.Int[1, 5]
        from who in Gen.Int[0, guests - 1].List[units.Count]
        select (table, units.Zip(who).GroupBy(x => x.Second).Select(g => (List<SplitWant>?)g.GroupBy(x => x.First).Select(i => new SplitWant(i.Key, i.Count())).ToList()).ToList());

    [Fact]
    public void In_nepal_a_fully_split_table_pays_exactly_the_whole_bill() =>
        SharedOut.Sample(x =>
        {
            var (bills, error) = BillSplit.Divide(x.Table, x.Asked);
            Assert.Null(error);
            var whole = Billing.Calculate(Countries.Nepal, x.Table.Sum(t => t.UnitPrice * t.Quantity));
            Assert.Equal(whole.Total, bills!.Sum(b => Billing.Calculate(Countries.Nepal, b.Sum(l => l.UnitPrice * l.Quantity)).Total));
        }, iter: Cases);

    [Fact] // GST is rounded on each bill, because each is a tax invoice of its own.
    public void In_india_a_fully_split_table_pays_the_whole_bill_give_or_take_half_a_paisa_a_bill() =>
        SharedOut.Sample(x =>
        {
            var bills = BillSplit.Divide(x.Table, x.Asked).Bills!;
            var whole = Billing.Calculate(Countries.India, x.Table.Sum(t => t.UnitPrice * t.Quantity));
            var split = bills.Sum(b => Billing.Calculate(Countries.India, b.Sum(l => l.UnitPrice * l.Quantity)).Total);
            Assert.True(Math.Abs(whole.Total - split) <= 0.005m * (bills.Count + 1), $"{whole.Total} against {split}");
        }, iter: Cases);

    static readonly List<SplitItem> Two = [new(1, "Momo", 200, 2), new(2, "Tea", 50, 1)];

    [Fact]
    public void Says_what_is_wrong()
    {
        Assert.Equal("Each bill needs items with quantities of at least 1.", BillSplit.Divide(Two, [[]]).Error);
        Assert.Equal("Each bill needs items with quantities of at least 1.", BillSplit.Divide(Two, [[new(1, 1), new(2, 0)]]).Error);
        Assert.Equal("There aren't 3 of Momo left to bill.", BillSplit.Divide(Two, [[new(1, 3)]]).Error);
        Assert.Equal("There aren't 1 of item 9 left to bill.", BillSplit.Divide(Two, [[new(9, 1)]]).Error);
        Assert.Equal("A bill would have nothing on it.", BillSplit.Divide(Two, [null, [new(1, 2), new(2, 1)]]).Error);
    }

    [Fact]
    public void The_rest_goes_to_the_bill_that_named_nothing_wherever_it_is_in_the_list()
    {
        var bills = BillSplit.Divide(Two, [null, [new(1, 1)]]).Bills!;
        Assert.Equal([new(1, "Momo", 200, 1), new(2, "Tea", 50, 1)], bills[0]);
        Assert.Equal([new(1, "Momo", 200, 1)], bills[1]);
    }
}
