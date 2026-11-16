# Purchase invoice charges — implemented

## Agreed scope

- Receive the vendor's invoice in the existing Accounts payable handoff after physical goods receiving.
- Capture actual vendor-billed freight and nonrecoverable tax, not calculated sales tax or outbound freight estimates.
- Save a receipt-matched draft, review goods/charges/total, post explicitly, then apply payment separately.
- Expense freight and tax to separate active Expense accounts; no landed-cost allocation, recoverable tax or price variances.
- Dedicated `/settings/purchase-invoices` and `purchase-invoice-charges` FDD v1 share owner validation and configuration persistence.

## Accounting and compatibility

Goods clear retained receipt accrual exactly. Charges increase AP but do not change goods receipt values,
Stock, PO agreed costs or its PREPAY funding requirement. Invoice total/balances/settlement include charges.
Charges default to zero; zero-charge canonical retry requests and historical graphs v1/v2 remain compatible.
Preparation/posting execute graph v3 and retain charge evidence. Nonzero charges require eligible expense mappings.

Payables migration `20261106010942_VendorInvoiceCharges` adds zero-defaulted header columns and constraints;
it does not change historical totals/evidence or seed settings. Downgrade refuses to discard nonzero charges.
**Not applied to the running application database.** Apply migrations to the intended checkout database
(`mise run db:migrate`), restart the web host and configure the two Expense accounts before posting charged bills.

## Verification

- Solution builds successfully.
- 88 purchasing accounting tests passed; two additional migration upgrade/retention tests passed afterward.
- 77 FDD tests passed, including settings/FDD stale-snapshot interoperability.
- Four migration tests passed (model snapshots, fresh/idempotent scripts and legacy cash upgrade).
- 185 CLI tests passed; the additional vendor-charge CLI integration test also passed afterward.
- 19 focused web tests passed (charge settings/entry/review, operation field isolation and order workspace).
- `git diff --check` passed.

A broader web run was not green: 532/547 passed. The new invoice-field contract expectation was
updated and passed on the focused rerun. Other failures involve autofill on customer addresses,
planning/proposal rendering/diagnostic expectations, earlier purchase progression expectations
(logistics hidden before release), and Setup navigation's EDI expectation. They are not claimed
as verified pre-existing failures and were not swept into this charge implementation.
