/*
 The money rules, written so that Dafny (https://dafny.org) can prove they hold for every possible amount, not only the ones we thought to test.

 Amounts are whole paisa, so there are no fractions to lose. Everything named "...Holds" or marked "ensures" is proved each time the checks run.
 The C# that Dafny makes from this file is compared with the server's own C# on thousands of random bills (tests/Franchise.Money.Tests/ProofTests.cs).
 How to run it: docs/MONEY-CHECKS.md.
*/
module Money {

  // ---------- Rounding ----------

  // n / d to the nearest whole paisa, halves up.
  function Nearest(n: nat, d: nat): nat
    requires d > 0
  {
    (2 * n + d) / (2 * d)
  }

  // Never more than half a paisa out: |Nearest(n, d) - n / d| <= 1/2.
  lemma NearestIsCloseHolds(n: nat, d: nat)
    requires d > 0
    ensures 2 * n - d <= 2 * d * Nearest(n, d) <= 2 * n + d
  {
    var q := Nearest(n, d);
    assert 2 * n + d == (2 * d) * q + (2 * n + d) % (2 * d);
  }

  // q is the nearest exactly when it is within half; used to pin results down.
  lemma NearestAtLeast(n: nat, d: nat, k: nat)
    requires d > 0
    requires 2 * d * k <= 2 * n + d
    ensures k <= Nearest(n, d)
  {
    var q := Nearest(n, d);
    assert 2 * n + d == (2 * d) * q + (2 * n + d) % (2 * d);
    if k > q {
      assert (2 * d) * k >= (2 * d) * (q + 1) by { MulMono(2 * d, q + 1, k); }
      assert (2 * d) * (q + 1) == (2 * d) * q + 2 * d;
      assert false;
    }
  }

  lemma MulMono(a: nat, x: nat, y: nat)
    requires x <= y
    ensures a * x <= a * y
  {
    assert a * y - a * x == a * (y - x);
  }

  lemma NearestMono(a: nat, b: nat, d: nat)
    requires d > 0 && a <= b
    ensures Nearest(a, d) <= Nearest(b, d)
  {
    NearestIsCloseHolds(a, d);
    NearestAtLeast(b, d, Nearest(a, d));
  }

  lemma NearestWhole(k: nat, d: nat)
    requires d > 0
    ensures Nearest(k * d, d) == k
  {
    NearestAtLeast(k * d, d, k);
    NearestIsCloseHolds(k * d, d);
    var q := Nearest(k * d, d);
    if q > k {
      MulMono(2 * d, k + 1, q);
      assert (2 * d) * (k + 1) == 2 * (k * d) + 2 * d;
      assert false;
    }
  }

  // ---------- VAT and bill totals ----------

  datatype Bill = Bill(net: nat, tax: nat, total: nat)

  // Nepal: the menu price already has the tax inside it.
  function Inclusive(menu: nat, percent: nat): (b: Bill)
    ensures b.total == menu
    ensures b.net + b.tax == b.total
  {
    NearestWhole(menu, 100 + percent);
    NearestMono(menu * 100, menu * (100 + percent), 100 + percent);
    var net := Nearest(menu * 100, 100 + percent);
    Bill(net, menu - net, menu)
  }

  // India: the tax goes on top.
  function Exclusive(menu: nat, percent: nat): (b: Bill)
    ensures b.net == menu
    ensures b.net + b.tax == b.total
  {
    var tax := Nearest(menu * percent, 100);
    Bill(menu, tax, menu + tax)
  }

  // The tax is right to half a paisa: net x 113% is the price, net x 5% is the GST.
  lemma TaxIsRightHolds(menu: nat, percent: nat)
    ensures 2 * menu * 100 - (100 + percent) <= 2 * (100 + percent) * Inclusive(menu, percent).net <= 2 * menu * 100 + (100 + percent)
    ensures 2 * menu * percent - 100 <= 200 * Exclusive(menu, percent).tax <= 2 * menu * percent + 100
  {
    NearestIsCloseHolds(menu * 100, 100 + percent);
    NearestIsCloseHolds(menu * percent, 100);
  }

  // A bigger bill never costs less.
  lemma BiggerBillHolds(a: nat, b: nat, percent: nat)
    requires a <= b
    ensures Inclusive(a, percent).net <= Inclusive(b, percent).net
    ensures Exclusive(a, percent).tax <= Exclusive(b, percent).tax
    ensures Exclusive(a, percent).total <= Exclusive(b, percent).total
  {
    NearestMono(a * 100, b * 100, 100 + percent);
    MulMono(percent, a, b);
    NearestMono(a * percent, b * percent, 100);
  }

  // ---------- Splitting a bill ----------

  function Sum(xs: seq<nat>): nat
  {
    if |xs| == 0 then 0 else xs[0] + Sum(xs[1..])
  }

  function InclusiveTotals(parts: seq<nat>, percent: nat): nat
  {
    if |parts| == 0 then 0 else Inclusive(parts[0], percent).total + InclusiveTotals(parts[1..], percent)
  }

  function ExclusiveTotals(parts: seq<nat>, percent: nat): nat
  {
    if |parts| == 0 then 0 else Exclusive(parts[0], percent).total + ExclusiveTotals(parts[1..], percent)
  }

  // Nepal: however a bill is cut up, the parts come to exactly the whole.
  lemma SplitInNepalHolds(parts: seq<nat>, percent: nat)
    ensures InclusiveTotals(parts, percent) == Inclusive(Sum(parts), percent).total
  {
    if |parts| > 0 { SplitInNepalHolds(parts[1..], percent); }
  }

  // India: each part is a tax invoice of its own with its own rounding, so n parts can differ from the whole by at most (n + 1) / 2 paisa.
  lemma SplitInIndiaHolds(parts: seq<nat>, percent: nat)
    ensures var whole := Exclusive(Sum(parts), percent).total; var split := ExclusiveTotals(parts, percent);
            2 * whole - (|parts| + 1) <= 2 * split <= 2 * whole + (|parts| + 1)
  {
    IndiaParts(parts, percent);
    var sum, tax, split := Sum(parts), Nearest(Sum(parts) * percent, 100), ExclusiveTotals(parts, percent);
    NearestIsCloseHolds(sum * percent, 100);
    assert sum * (100 + percent) == 100 * sum + sum * percent;
    HalfPaisaEach(sum * percent, sum, tax, split, |parts|);
  }

  lemma HalfPaisaEach(exactTax: nat, sum: nat, tax: nat, split: nat, n: nat)
    requires 2 * exactTax - 100 <= 200 * tax <= 2 * exactTax + 100
    requires 2 * (100 * sum + exactTax) - 100 * n <= 200 * split <= 2 * (100 * sum + exactTax) + 100 * n
    ensures 2 * (sum + tax) - (n + 1) <= 2 * split <= 2 * (sum + tax) + (n + 1)
  {
  }

  lemma IndiaParts(parts: seq<nat>, percent: nat)
    ensures var exact := Sum(parts) * (100 + percent);
            2 * exact - 100 * |parts| <= 200 * ExclusiveTotals(parts, percent) <= 2 * exact + 100 * |parts|
  {
    if |parts| > 0 {
      IndiaParts(parts[1..], percent);
      NearestIsCloseHolds(parts[0] * percent, 100);
      assert Sum(parts) * (100 + percent) == parts[0] * 100 + parts[0] * percent + Sum(parts[1..]) * (100 + percent);
    }
  }

  // Taking items off a table for one bill. Rows are the dishes left (one dish has two rows if its price changed while the guests sat).
  // "taken" is what the bill gets from each row; "short" is how many the table didn't have.
  function Take(ids: seq<int>, left: seq<nat>, id: int, need: nat): (r: (seq<nat>, nat))
    requires |ids| == |left|
    ensures |r.0| == |left|
    ensures forall i :: 0 <= i < |left| ==> r.0[i] <= left[i]                         // never more than is there
    ensures forall i :: 0 <= i < |left| && ids[i] != id ==> r.0[i] == 0               // never the wrong dish
    ensures Sum(r.0) + r.1 == need                                                   // exactly what was asked for, or said to be short
    ensures r.1 > 0 ==> forall i :: 0 <= i < |left| && ids[i] == id ==> r.0[i] == left[i] // short only when the dish has run out
  {
    if |left| == 0 then ([], need)
    else
      var here := if ids[0] != id then 0 else if need <= left[0] then need else left[0];
      var rest := Take(ids[1..], left[1..], id, need - here);
      ([here] + rest.0, rest.1)
  }

  // ---------- Invoice lines ----------

  // Puts a rounding difference on the last line, or further up when that line is too small. "lines" is last line first.
  function Settle(lines: seq<nat>, target: nat): (r: seq<nat>)
    requires |lines| > 0
    ensures |r| == |lines|
    ensures Sum(r) == target          // the lines add up to the invoice, and as they are nat none is negative
  {
    var rest := Sum(lines[1..]);
    if target >= rest then [target - rest] + lines[1..]
    else (
      assert |lines| > 1;
      [0] + Settle(lines[1..], target)
    )
  }

  // ---------- Refunds and credit notes ----------

  datatype Credit = Credit(total: nat, tax: nat)

  function Min(a: nat, b: nat): nat { if a <= b then a else b }

  // What one refund takes back off an invoice, after what earlier credit notes took.
  function CreditNote(total: nat, tax: nat, before: Credit, refund: nat): Credit
    requires before.total <= total
  {
    var credited := Min(refund, total - before.total);
    if credited == 0 then Credit(0, 0)
    else
      var soFar := Nearest((before.total + credited) * tax, total);
      Credit(credited, if soFar <= before.tax then 0 else Min(soFar - before.tax, credited))
  }

  // The tax taken back is the fair share of what has been credited.
  ghost predicate Fair(total: nat, tax: nat, c: Credit)
  {
    c.total <= total && (total > 0 ==> c.tax == Nearest(c.total * tax, total)) && (total == 0 ==> c.tax == 0)
  }

  lemma ShareGrowsNoFaster(total: nat, tax: nat, a: nat, b: nat)
    requires total > 0 && tax <= total && a <= b
    ensures Nearest(a * tax, total) <= Nearest(b * tax, total) <= Nearest(a * tax, total) + (b - a)
  {
    MulMono(tax, a, b);
    NearestMono(a * tax, b * tax, total);
    // b x tax <= a x tax + (b - a) x total, and adding a whole number of totals adds exactly that whole number.
    assert b * tax <= a * tax + (b - a) * total by {
      assert b * tax == a * tax + (b - a) * tax;
      MulMono(b - a, tax, total);
    }
    NearestMono(b * tax, a * tax + (b - a) * total, total);
    NearestShift(a * tax, b - a, total);
  }

  lemma NearestShift(n: nat, k: nat, d: nat)
    requires d > 0
    ensures Nearest(n + k * d, d) == Nearest(n, d) + k
  {
    var q := Nearest(n, d);
    NearestIsCloseHolds(n, d);
    assert 2 * n + d == (2 * d) * q + (2 * n + d) % (2 * d);
    assert 2 * d * (q + k) == 2 * d * q + 2 * (k * d);
    NearestAtLeast(n + k * d, d, q + k);
    NearestIsCloseHolds(n + k * d, d);
    var p := Nearest(n + k * d, d);
    if p > q + k {
      MulMono(2 * d, q + k + 1, p);
      assert 2 * d * (q + k + 1) == 2 * d * q + 2 * (k * d) + 2 * d;
      assert 2 * d * p <= 2 * (n + k * d) + d;
      assert false;
    }
  }

  lemma CreditNoteStaysFair(total: nat, tax: nat, before: Credit, refund: nat)
    requires tax <= total && Fair(total, tax, before)
    ensures var c := CreditNote(total, tax, before, refund);
            && c.tax <= c.total <= refund
            && Fair(total, tax, Credit(before.total + c.total, before.tax + c.tax))
  {
    var credited := Min(refund, total - before.total);
    if credited > 0 { ShareGrowsNoFaster(total, tax, before.total, before.total + credited); }
  }

  function AllCredited(total: nat, tax: nat, before: Credit, refunds: seq<nat>): Credit
    requires before.total <= total
    decreases |refunds|
  {
    if |refunds| == 0 then before
    else
      var c := CreditNote(total, tax, before, refunds[0]);
      AllCredited(total, tax, Credit(before.total + c.total, before.tax + c.tax), refunds[1..])
  }

  // Refund a bill in any pieces, with or without a tip on top: once it has all gone back, so has exactly the tax that was charged.
  lemma RefundsInPiecesHolds(total: nat, tax: nat, refunds: seq<nat>)
    requires tax <= total
    requires Sum(refunds) >= total
    ensures AllCredited(total, tax, Credit(0, 0), refunds) == Credit(total, tax)
  {
    if total > 0 { NearestWhole(0, total); assert Fair(total, tax, Credit(0, 0)); }
    PiecesFrom(total, tax, Credit(0, 0), refunds);
  }

  // And at no point along the way has more been taken back than was charged.
  lemma PiecesFrom(total: nat, tax: nat, before: Credit, refunds: seq<nat>)
    requires tax <= total && Fair(total, tax, before)
    ensures var c := AllCredited(total, tax, before, refunds);
            Fair(total, tax, c) && c.total <= total && c.tax <= tax && (before.total + Sum(refunds) >= total ==> c == Credit(total, tax))
    decreases |refunds|
  {
    if |refunds| == 0 {
      if total > 0 {
        assert total * tax == tax * total;
        NearestWhole(tax, total);
        MulMono(tax, before.total, total);
        NearestMono(before.total * tax, total * tax, total);
      }
    } else {
      CreditNoteStaysFair(total, tax, before, refunds[0]);
      var c := CreditNote(total, tax, before, refunds[0]);
      PiecesFrom(total, tax, Credit(before.total + c.total, before.tax + c.tax), refunds[1..]);
    }
  }

  // What is left of an invoice after its credit notes: cancelling it takes back this much, and a new invoice for the same sale is for this much.
  function Remaining(total: nat, tax: nat, credited: Credit): Credit
  {
    var left := if total <= credited.total then 0 else total - credited.total;
    Credit(left, if tax <= credited.tax then 0 else Min(tax - credited.tax, left))
  }

  // Refund part of an invoice, cancel it, invoice the sale again and refund the rest. After the cancellation the tax books are at exactly zero,
  // the new invoice is a sound one, and once the rest has gone back too, both invoices together have credited exactly what the sale was.
  lemma CancelAndInvoiceAgainHolds(total: nat, tax: nat, refunds: seq<nat>, later: seq<nat>)
    requires tax <= total
    ensures var credited := AllCredited(total, tax, Credit(0, 0), refunds);
            var left := Remaining(total, tax, credited);
            && credited.total + left.total == total && credited.tax + left.tax == tax
            && left.tax <= left.total
            && (Sum(later) >= left.total ==>
                  var rest := AllCredited(left.total, left.tax, Credit(0, 0), later);
                  credited.total + rest.total == total && credited.tax + rest.tax == tax)
  {
    if total > 0 { NearestWhole(0, total); }
    PiecesFrom(total, tax, Credit(0, 0), refunds);
    var credited := AllCredited(total, tax, Credit(0, 0), refunds);
    if total > 0 {
      ShareGrowsNoFaster(total, tax, credited.total, total);
      assert total * tax == tax * total;
      NearestWhole(tax, total);
    }
    var left := Remaining(total, tax, credited);
    if Sum(later) >= left.total { RefundsInPiecesHolds(left.total, left.tax, later); }
  }

  // ---------- Khata ----------

  datatype Entry = Charge(amount: nat) | Payment(amount: nat) | WriteOff(amount: nat) | Refund(amount: nat)

  // The balance can go below zero only by a refund of a bill that was already paid: then the customer is in credit.
  datatype Khata = Khata(balance: int, limit: nat, entries: seq<Entry>)

  function Signed(e: Entry): int { if e.Charge? then e.amount else -(e.amount as int) }

  function Owed(entries: seq<Entry>): int
  {
    if |entries| == 0 then 0 else Owed(entries[..|entries| - 1]) + Signed(entries[|entries| - 1])
  }

  predicate Allowed(k: Khata, e: Entry)
  {
    match e
    case Charge(a) => k.balance + a <= k.limit
    case Payment(a) => 0 < a <= k.balance
    case WriteOff(a) => 0 < a <= k.balance
    case Refund(a) => true
  }

  function Write(k: Khata, e: Entry): Khata
  {
    if Allowed(k, e) then Khata(k.balance + Signed(e), k.limit, k.entries + [e]) else k
  }

  // The balance is always the sum of the lines; a bill never takes it over the limit; money paid in or written off never takes it below zero.
  lemma KhataHolds(k: Khata, e: Entry)
    requires k.balance == Owed(k.entries)
    ensures var n := Write(k, e);
            && n.balance == Owed(n.entries)
            && (n != k && e.Charge? ==> n.balance <= n.limit)
            && (n != k && (e.Payment? || e.WriteOff?) ==> 0 <= n.balance < k.balance)
            && k.entries <= n.entries
  {
    if Allowed(k, e) { assert (k.entries + [e])[..|k.entries|] == k.entries; }
  }

  // ---------- Loyalty points ----------

  // What points take off a bill. A point is worth "worth" ten-thousandths of a rupee, so a hundredth of a paisa.
  function PointsOff(points: nat, worth: nat): nat { Nearest(points * worth, 100) }

  // Points that fit the bill never take off more than the bill.
  lemma PointsHolds(points: nat, worth: nat, bill: nat)
    requires points * worth <= bill * 100
    ensures PointsOff(points, worth) <= bill
  {
    NearestMono(points * worth, bill * 100, 100);
    NearestWhole(bill, 100);
  }
}
