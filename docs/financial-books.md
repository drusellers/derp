# Financial books

Status: Mature Ledger ownership and governed journals are implemented. See [governed journals](governed-journals.md) for validation, cancellation, compensating reversals and transactional lifecycle facts. [Period controls](period-controls.md), including Future/Restricted/PermanentlyClosed and explicit opening, are implemented. [Optional dimensions](financial-dimensions.md), [balance projections and statements](financial-reporting.md), and the [General Accounting workspace](general-accounting.md) are implemented.

## Ownership

`DERP.GL` owns LegalEntity, Ledger, ChartOfAccounts, FiscalCalendar, FiscalYear, FiscalPeriod and LedgerPeriod. One active legal entity per database and one primary ledger per entity are supported. USD/two-decimal accrual books only; accounting policy is a descriptive label, not a compliance certification. Secondary representations, multi-company operations and foreign currency are unavailable.

Initialization atomically creates legal entity, primary ledger, chart and calendar plus an actor-bound operation receipt. It creates **no accounts, fiscal years, open periods or balances**. Definitions are retained/immutable in this slice. Period definitions are separate from ledger-specific posting state; for storage/source compatibility LedgerPeriod still maps to `gl.accounting_periods` and the existing period command family remains `gl period`.

Account numbers are unique within the chart. Accounts carry ChartOfAccountsId, journals LedgerId/ChartOfAccountsId, and postings ChartOfAccountsId. PostgreSQL composite ownership FKs prevent a posting from connecting an account and journal from different charts. Existing callers may resolve the sole explicitly configured primary ledger; missing setup and conflicting explicit ledger/chart IDs fail closed. No command silently creates books.

Customer/vendor financial settings also retain LedgerId; their default-setting triggers use the configured primary ledger. Masters may exist before books: no misleading financial default is created then. Explicit financial-setting commands supply missing settings once books exist. Financial documents and GL still commit together through SalesAccounting/PurchasingAccounting; purchase receipts still produce exactly one Inventory/GRNI journal. This change does not move posting onto asynchronous delivery.

## Setup interfaces

- UI: `/finance/books`; configured ledger detail: `/finance/ledgers/{id}`.
- CLI: `gl ledger show`, `gl ledger database-company`, `gl ledger initialize --file books.json --actor <actor> --connection <connection> --json`.
- HTTP: GET `/api/fms/gl/books`, GET `/api/fms/gl/ledgers`, GET `/api/fms/gl/ledgers/{id}`, POST `/api/fms/gl/books` with normal antiforgery. Host APIs wrap the same owner operations; route identities are not query-string page selectors.
- Programmatic: FinancialBooksOperations.Get/Initialize. FinancialBooksDetail.Context exposes legal entity, ledger, chart, calendar and currency identities; it grants no permission.

Initialization JSON requires stable nonempty `commandId`, `legalEntityId`, `ledgerId`, `chartOfAccountsId`, `fiscalCalendarId` and business labels `legalEntityName`, `ledgerName`, `chartName`, `calendarName`. Optional `currency`, `accountingBasis`, `accountingPolicy` default to USD, Accrual, US GAAP. Reusing the command with different normalized content or actor is rejected. Replays are reauthorized; a second initialization never rebinds the database.

When onboarding's persisted database-company binding exists, the legal entity ID must match it. Web and CLI share a host-only association adapter; GL references only the optional Abstractions contract, not Onboarding. Standalone GL does not require onboarding tables, sessions or processes. In the composed deployment, reciprocal identity guards use a GL-owned technical snapshot-fence row so concurrent SERIALIZABLE initialization cannot pass a stale check after waiting for a lock. This row is not a balance, business record or permission. The explicit company starter adopts an existing active financial identity or refuses conflicts, rather than silently creating a competing identity.

Continue with account and fiscal year setup. CreateYear creates twelve Future months; explicitly Open required months. Restricted accepts authorized adjustment-intent journals, Closed requires Reopen, and PermanentlyClosed has no outgoing transition. These posting controls do not certify financial close.

FDD `accounting-periods` version 4 reviews actual books, supported currency/basis/calendar, an explicitly configured year and human opening-period notes. It fingerprints owner identities/versions and writes no configuration, balances or fiscal state. Earlier questionnaire versions are preserved unchanged.

## Deployment and demonstration data

Use a new explicitly selected database. FinancialBaselineGuard runs before module changes and inside the GL foundation migration; populated pre-foundation financial databases are rejected with migration guidance. There is no automatic reset, conversion, invented opening balance or historical cost reconstruction. New migrations preserve the original migration chain; a populated book-definition downgrade is refused.

Subledger setting migrations can attach settings to an **already configured unambiguous primary ledger** when replaying historical module migrations inside that new baseline; without a ledger they fail. This is identity-only setup, not a legacy financial transaction migration. The deployment preflight continues to reject populated pre-foundation databases.

`mise run starter:v23` explicitly initializes company identity and terms, then books through the CLI, then fiscal year and directory data. Existing books are preserved. `data-load validate` remains offline structural validation; database preview/run require explicit books first. `company.json` remains descriptive metadata and cannot implicitly create books. Demo Stock is still quantity-only; FIFO/COGS is not implemented here.

See [implementation evidence](fms-evolution-progress.md) for tests and transaction/lock audit.
