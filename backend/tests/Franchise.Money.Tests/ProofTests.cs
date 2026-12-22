using System.Numerics;
using Dafny;
using Franchise.Api.Modules.Finance;
using Franchise.Api.Modules.Growth;
using static Franchise.Money.Tests.Bills;
using Proven = global::Money.__default;
using ProvenCredit = global::Money.Credit;
using ProvenEntry = global::Money.Entry;
using ProvenKhata = global::Money.Khata;

namespace Franchise.Money.Tests;

/// <summary>
/// The rules in proofs/Money.dfy are proved for every amount. These tests tie the server to them: on every random case the server's C# has to give the
/// same answer, to the paisa, as the C# that Dafny makes from the proved rules.
/// </summary>
public class ProofTests
{
    static BigInteger InPaisa(decimal rupees) => rupees.Whole() ? new BigInteger(rupees * 100) : throw new ArgumentException($"{rupees} has a fraction of a paisa");
    static decimal Back(BigInteger paisa) => (decimal)paisa / 100;
    static ISequence<BigInteger> Seq(IEnumerable<BigInteger> xs) => Sequence<BigInteger>.FromArray([.. xs]);

    [Fact]
    public void Bill_totals_match_the_proved_rule() =>
        Gen.Select(Country, Paisa).Sample((c, p) =>
        {
            var percent = new BigInteger(c.TaxRate * 100);
            var proved = c.TaxMode == TaxMode.Inclusive ? Proven.Inclusive(p, percent) : Proven.Exclusive(p, percent);
            Assert.Equal(new BillTotals(Back(proved.dtor_net), Back(proved.dtor_tax), Back(proved.dtor_total)), Billing.Calculate(c, p.Rupees()));
        }, iter: Cases);

    static readonly Gen<(long Total, long Tax, long Refund, long Before)> Credits =
        from total in Paisa from tax in Gen.Long[0, total] from before in Gen.Long[0, total] from refund in Paisa select (total, tax, refund, before);

    [Fact]
    public void Credit_notes_match_the_proved_rule() =>
        Credits.Sample(x =>
        {
            var first = Proven.CreditNote(x.Total, x.Tax, ProvenCredit.create(0, 0), x.Before);
            var second = Proven.CreditNote(x.Total, x.Tax, first, x.Refund);
            var got = Billing.CreditNote(x.Total.Rupees(), x.Tax.Rupees(), Back(first.dtor_total), Back(first.dtor_tax), x.Refund.Rupees());
            Assert.Equal(new CreditAmounts(Back(second.dtor_total), Back(second.dtor_tax)), got);
        }, iter: Cases);

    [Fact]
    public void Invoice_lines_match_the_proved_rule() =>
        Paisa.Array[1, 30].Sample(lines =>
        {
            var taxable = Billing.Calculate(Countries.Nepal, lines.Sum().Rupees()).Subtotal;
            var rounded = lines.Select(l => Proven.Nearest(new BigInteger(l) * 100, 113)).Reverse();
            var proved = Proven.Settle(Seq(rounded), InPaisa(taxable)).CloneAsArray().Reverse().Select(Back);
            Assert.Equal(proved, Invoicing.TaxableLines([.. lines.Select(l => l.Rupees())], 0.13m, taxable));
        }, iter: Cases);

    static readonly Gen<List<(int Id, int Quantity)>> Rows = (from id in Gen.Int[1, 4] from quantity in Gen.Int[1, 8] select (id, quantity)).List[1, 8];

    [Fact]
    public void Splitting_a_table_matches_the_proved_rule() =>
        Gen.Select(Rows, Gen.Int[1, 5], Gen.Int[1, 12]).Sample((rows, id, need) =>
        {
            var table = rows.Select((r, i) => new SplitItem(r.Id, "Dish", i + 1, r.Quantity)).ToList(); // the price tells the rows apart
            var proved = Proven.Take(Seq(rows.Select(r => new BigInteger(r.Id))), Seq(rows.Select(r => new BigInteger(r.Quantity))), id, need);
            var (bills, error) = BillSplit.Divide(table, [[new SplitWant(id, need)]]);
            Assert.Equal(proved.dtor__1 > 0, error is not null);
            if (bills is not null)
                Assert.Equal(proved.dtor__0.CloneAsArray().Select((q, i) => (Price: (decimal)i + 1, Quantity: (int)q)).Where(x => x.Quantity > 0), bills[0].Select(l => (l.UnitPrice, l.Quantity)));
        }, iter: Cases);

    [Fact]
    public void Points_match_the_proved_rule() =>
        Gen.Select(Gen.Int[0, 100_000], Gen.Int[100, 10_000_000]).Sample((points, worth) =>
            Assert.Equal(Back(Proven.PointsOff(points, worth)), new LoyaltyRules(100, worth / 10_000m, 1).Worth(points)), iter: Cases);

    [Fact]
    public void The_khata_limit_matches_the_proved_rule() =>
        Gen.Select(Gen.Long[-100_000, 1_000_000], Gen.Long[0, 1_000_000], Paisa).Sample((balance, limit, bill) =>
        {
            var khata = ProvenKhata.create(balance, limit, Sequence<global::Money._IEntry>.Empty);
            var account = new CreditAccount { Name = "Test", Phone = "", Balance = balance.Rupees(), Limit = limit.Rupees() };
            Assert.Equal(Proven.Allowed(khata, ProvenEntry.create_Charge(bill)), CreditAccounts.Problem(account, bill.Rupees()) is null);
        }, iter: Cases);
}
