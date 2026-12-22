# How the money rules are checked

VAT and GST, bill totals, split bills, offers, points, refunds and khata are checked in four ways. Everything used is free and open source.

| Check | What it does | Where |
|---|---|---|
| **Proof** ([Dafny](https://dafny.org)) | Shows a rule holds for every possible amount, not only the ones we tried | `backend/proofs/Money.dfy` |
| **Random cases** ([CsCheck](https://github.com/AnthonyLloyd/CsCheck)) | 10,000 made-up cases for each rule. A failure is cut down to the smallest one that still fails | `backend/tests/Franchise.Money.Tests` |
| **Random use of the whole server** | Random orders, splits, payments, refunds and khata through the real API and database, and thousands of requests from one outlet or restaurant for another's data | `RandomMoneyTests`, `OutletIsolationTests` and `RestaurantTests` in `backend/tests/Franchise.Api.Tests` |
| **Testing the tests** ([Stryker](https://stryker-mutator.io)) | Breaks the money code in small ways, one at a time, and checks that a test notices | `backend/mutation` |

## What is proved

- Rounding is never more than half a paisa out.
- Amount before tax plus tax is exactly the bill, and a bigger menu total never makes a smaller bill.
- Nepal: the parts of a split bill add up exactly to the whole bill.
- India: each part is rounded on its own, so the parts can differ from the whole bill, by at most half a paisa for each part plus another half. Five parts can be 3 paisa out, no more. This comes from adding GST on top of the menu price; it isn't a mistake.
- Dividing dishes between bills never loses or invents any.
- Refunds, however many pieces they come in, never credit more than the invoice or its tax. Once the whole invoice is refunded, all of its tax has been credited, to the paisa.
- A khata balance is always what was charged less what was paid, and a new bill never takes it over the limit.
- Points never take off more than the bill.

## What this does not show

- **The proof is about the rules, not the server's own C#.** Dafny also turns the rules into C#, and the tests compare the two on 10,000 random cases each. That is strong evidence, not proof, that the server follows them.
- **It doesn't show that a rule is the right one in law.** The rates and invoice rules come from [NEPAL.md](NEPAL.md) and the tax guides. An accountant should confirm them.
- **Not covered:** screens, printing, live payment services, payroll and stock.
- **A known gap.** If an invoice that already has a credit note is cancelled and no new invoice is made for the bill, the cancelled book takes off the whole invoice and the returns book takes off the refund as well. Making the new invoice puts it right.

## Running them

```bash
cd backend
dotnet test tests/Franchise.Money.Tests     # random cases and the comparison with the proved rules; no database
proofs/check.sh                             # the proofs; downloads Dafny the first time (Linux x64, needs the .NET 8 runtime)
dotnet tool restore                         # once
(cd mutation/Tests && dotnet stryker)       # tests the tests, 2 to 3 minutes
```

- **Changed a money rule?** Change it in `proofs/Money.dfy` too, then run `proofs/check.sh --update`.
- **A random test failed?** CsCheck prints a seed: set `CsCheck_Seed` to it to get the same case again. The tests that look for crossed data print a number for `FRANCHISE_TEST_SEED`.
- **Stryker** fails below 85%. It uses the two small projects in `backend/mutation`, which hold only the money files, because building the whole server for each round takes too long. Some changes it makes can't be noticed by any test, so 100% isn't the aim.

CI runs all of this on every pull request.
