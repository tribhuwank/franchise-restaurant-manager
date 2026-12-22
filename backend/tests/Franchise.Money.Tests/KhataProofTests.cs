using Dafny;
using Franchise.Api.Modules.Finance;
using static Franchise.Money.Tests.Bills;
using Proven = global::Money.__default;
using ProvenEntry = global::Money.Entry;
using ProvenKhata = global::Money.Khata;

namespace Franchise.Money.Tests;

/// <summary>The khata limit against the proved rule. RandomMoneyTests in Franchise.Api.Tests checks whole khatas through the API.</summary>
public class KhataProofTests
{
    [Fact]
    public void The_khata_limit_matches_the_proved_rule() =>
        Gen.Select(Gen.Long[-100_000, 1_000_000], Gen.Long[0, 1_000_000], Paisa).Sample((balance, limit, bill) =>
        {
            var khata = ProvenKhata.create(balance, limit, Sequence<global::Money._IEntry>.Empty);
            var account = new CreditAccount { Name = "Test", Phone = "", Balance = balance.Rupees(), Limit = limit.Rupees() };
            Assert.Equal(Proven.Allowed(khata, ProvenEntry.create_Charge(bill)), CreditAccounts.Problem(account, bill.Rupees()) is null);
        }, iter: Cases);
}
