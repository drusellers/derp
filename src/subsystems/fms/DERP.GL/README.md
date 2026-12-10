# DERP.GL — General Ledger

Financial bookkeeping in PostgreSQL schema `gl`. Mature Ledger ownership and governed journal slices provide explicit books, lifecycle commands and transactional facts; five-state period controls are implemented; optional dimensions, synchronous rebuildable balances, five financial inquiries and the typed General Accounting workspace are implemented. See [General Accounting](../../../../docs/general-accounting.md). See [financial books](../../../../docs/financial-books.md).

## Model

- `accounts`: the chart of accounts. Unique account number, name, type (Asset, Liability, Equity, Revenue, Expense), active flag.
- `journal_entries`: business/accounting dates, immutable system recording time, ledger/source/document/effect identity, Draft/Validated/Posted/Cancelled state and compensating reversal links.
- `journal_operations`: immutable actor-bound command receipts with resulting state/version and versioned lifecycle decision evidence.
- `postings`: journal ID, line number, account ID, debit and credit. A journal contains multiple postings; each posting references one account.

LegalEntity, Ledger, ChartOfAccounts and FiscalCalendar are first-class retained setup. FiscalYear/FiscalPeriod define immutable calendar months; LedgerPeriod owns ledger-specific status (using the retained `accounting_periods` table). One active legal entity per database, one primary ledger and USD accrual accounting are supported. Account numbers are chart-scoped; journals/postings retain financial ownership enforced by composite database FKs. Setup seeds no accounts, years, open periods or balances. Example accounts (not automatically seeded):

| Number | Name | Type |
| --- | --- | --- |
| 1000 | Cash | Asset |
| 1100 | Accounts Receivable | Asset |
| 2100 | Sales Tax Payable | Liability |
| 3000 | Retained Earnings | Equity |
| 4000 | Sales Revenue | Revenue |
| 5000 | Cost of Goods Sold | Expense |
| 6000 | Operating Expenses | Expense |

The starter follows a common US numbering convention (not a legal requirement):
1000–1999 Assets (normally debit), 2000–2999 Liabilities (credit), 3000–3999 Equity
(credit), 4000–4999 Revenue (credit), 5000–5999 COGS (debit), 6000–6999 Operating
Expenses (debit), 7000–7999 Other Income / Expenses (mixed), 8000–8999 Taxes /
Non-operating Expenses (debit), and 9000–9999 Miscellaneous / Special Accounts (mixed).
The later ranges vary by company and remain reserved in the starter until needed.
COGS and operating expenses both use `AccountType.Expense`; other income uses Revenue
and other expenses use Expense according to their meaning. Numbering is not enforced
and does not determine an account's type. Contra accounts may have the opposite normal
balance. Adding a COGS account does not enable automatic inventory costing or COGS posting.

Accounts are deactivated rather than soft-deleted. Account numbers remain reserved, and foreign keys prevent deleting referenced accounts.

## Posting rules

Drafts may be empty or unbalanced. Lines are append-only; adding one invalidates prior validation. Draft/Validated journals can be cancelled, never deleted. Validation is an eligibility snapshot, not approval, and does not change balances.

To post:

- At least two postings.
- Equal total debits and credits.
- Exactly one positive debit or credit per line; the other must be zero.
- Existing active accounts.
- Explicit posting actor and timestamp.

Amounts use decimal / PostgreSQL numeric(19,2); the domain rejects excess precision rather than silently rounding. This is a two-decimal functional-currency assumption, not a universal currency model.

JournalEntry.Post validates the aggregate balance. GlDbContext.SaveChanges validates account eligibility, persisted posted state and aggregate concurrency. New lines update the parent journal's version so concurrent editing/posting cannot silently merge. Common DERP audit/concurrency conventions apply.

Posted journals and their lines are immutable through domain/EF guards and deployed PostgreSQL triggers. Historical accounts can be deactivated without invalidating existing journals. A manual full reversal creates one exact opposite journal with an explicit date/reason; the original remains Posted. The Reversed display label comes from that relationship. Source-managed corrections remain with their financial document owner. See [governed journals](../../../../docs/governed-journals.md).

## Usage

```csharp
// Host composition supplies actor/authorization, NpgsqlDataSource and the platform publisher.
// Initialize financial books, accounts and accounting year 2026 explicitly first.
var commands = scope.ServiceProvider.GetRequiredService<JournalMaintenance>();
var createId = Guid.NewGuid(); // Retain caller IDs across retries.
var postId = Guid.NewGuid();
var journal = await commands.Create(new(createId, new DateOnly(2026, 1, 15), "Manual sale",
    Lines: [new("1000", 100m, 0m), new("4000", 0m, 100m)],
    OccurrenceDate: new DateOnly(2026, 1, 14)));
await commands.Post(new(journal.Id, journal.Version, postId));
```

Use JournalMaintenance for manual commands and GlPosting.PostInTransaction for trusted integration in an existing transaction. Source coordinators retain their whole-operation retries and atomic document/Stock/GL commits. Low-level entity/EF access is not a business posting API and does not replace platform publication. Do not share contexts across threads or replay stale tracked state.

Balances are derived from postings belonging to **Posted** journals through the reporting accounting date. Debit-minus-credit is a useful signed movement, not every account's display convention: liabilities, equity and revenue normally have credit balances. No mutable balance cache is maintained.

## Accounting periods

Create a calendar year explicitly at `/finance/periods` or with `gl period create-year`
before posting. Each year has twelve immutable calendar months, initially Future. Explicitly Open each required month.
No year is automatically seeded or inferred from a journal date. The accounting date,
not the posting timestamp, chooses the month.

Close and reopen require a reason, actor, expected version and stable command UUID.
Their append-only history retains the versioned decision trace. Closing may proceed with
unposted drafts; those drafts remain editable but cannot post until reopened. Closing is
a posting lock, not reconciliation certification or a retained-earnings transfer. Restricted accepts only authorized adjustment-intent journals; PermanentlyClosed has no outgoing transition. See [period controls](../../../../docs/period-controls.md).

All supported manual and process postings recheck the period in GlDbContext and hold a
shared period row lock through commit; close/reopen takes an exclusive lock. Caller-owned
process transactions remain atomic and are never committed by GL. A failed standalone
posting unit of work must be discarded/reloaded, not replayed with stale tracked state.
Calendar identities, valid state edges, terminal permanent state and retained history are protected by deployed PostgreSQL guards as well as SaveChanges. SQL/EF bulk writes are not supported business APIs. Adjustment posting requires an authorized GlPosting boundary, not a caller-controlled period bypass.

Existing trial balances and ledgers remain posted-only date-based inquiries. Close/reopen
does not change totals. The accounting-periods FDD checks existing year setup without
creating periods, changing states or writing configuration. Version 2 adds an explicit
human-reviewed opening-period policy question. Version 3 adds live financial book identity prerequisites and supported currency/basis decisions. Version 4 documents Future/Restricted/PermanentlyClosed and explicit opening without changing state or permissions; earlier versions remain unchanged.

The explicit [v23 starter](../../../../test-data/test-companies/v23/README.md) creates the
current UTC calendar year and closes elapsed empty opening months through normal period
commands before loading setup/stock. In November 2026, January–October are closed and
November–December open. It creates no opening journals/balances, preserves operator-created
years and manual period decisions, and anchors reruns to the original creation receipt.
This is demo initialization, not an automatic monthly close or an FDD apply effect.

## Persistence boundaries and limits

PostgreSQL enforces ownership FKs, chart-scoped account numbers, unique journal lines/source effects/reversal links, valid states and finite monetary amounts. Deployed triggers enforce committed balance, account/period eligibility, exact compensation and retained posted headers/postings/history. Account share locks stabilize eligibility through commit. EF savepoints use a private top-level posted_transaction xid8 marker, not xmin comparison. SQL/EF bulk writes are not business APIs; database credentials/DDL privileges are not a production authorization model.

Initial deployment migrations and the shared runner live in `DERP.Migrations`; see [database migrations](../../../../docs/database-migrations.md) to review SQL and apply all module schemas together. Tests still use EnsureCreated in an isolated database. Do not apply initial migrations over existing EnsureCreated tables without a baseline plan.

Not implemented yet: automatic year-end closing entries, multiple companies or currencies, account hierarchies/segments, control-account restrictions, source-document correction commands, journal numbers/batches, approval workflows or later Accounting Engine/Cost/Cash capabilities. [DERP.OrderToCash](../../../operations/DERP.SalesOperations/README.md) now coordinates Sales/Receivables invoice and receipt posting with this GL context, including atomic transactions and as-of AR reconciliation.

## CLI and inquiry

[DERP.CLI](../../../hosts/DERP.CLI/README.md) exposes `gl ledger`, `gl account`, `gl journal`, `gl period` and `gl trial-balance` commands using System.CommandLine and Spectre.Console. It requires an explicit database connection and audit actor for writes, and never creates or migrates databases.

`Account.Rename` and `Account.Activate` support account maintenance alongside deactivation. `GlJournalOperations.ValidateAsync` provides a read-only posting preview using the same balance validation as posting. `GlReports` supplies posted-only as-of balances, trial balances and account ledgers with repeatable-read snapshots and decimal arithmetic. Reports use inclusive accounting dates; signed balances are debit minus credit, with separate debit/credit balance columns. Manual linked reversals and command/history HTTP operations are implemented; authorized statement/reporting endpoints are implemented under /api/fms/gl.

## Web inquiry

The [Web host](../../../hosts/DERP.Web/README.md) supplies local dev/test Razor Pages under `/finance`:
chart of accounts and posted account ledgers, draft/posted journal inquiry, and as-of trial balance.
It reuses `GlReports` and `GlJournalOperations`. Browser forms support creating/renaming/deactivating accounts,
creating manual draft journals, appending lines and posting. Existing account numbers/types stay fixed.
Version checks and the existing GL save guards remain enforced; process-owned journals cannot be edited
through the manual editor. GL JSON endpoints under `/api/fms/gl` expose books/ledgers and the same governed manual journal commands/history. Dimensions, authorized reports, reconciliation and rebuild endpoints share their owner services. The host requires [local authentication](../../../../docs/authentication.md); browser writes use verified user UUIDs. Authenticated business permissions remain permissive. Keep this learning host local.

## Tests

```bash
docker compose up -d postgres
dotnet test tests/DERP.GL.Tests
```

Integration tests recreate dedicated database `derp_gl_test` on localhost:54329, user/password `derp`. Override with DERP_GL_TEST_POSTGRES_CONNECTION_STRING, pointing **only at a disposable test database**.

See [the accounting flow](../../../../docs/accounting-flow.md) for Sales → Receivables → GL.
