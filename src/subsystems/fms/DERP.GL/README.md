# DERP.GL — General Ledger

Initial accounting foundation in PostgreSQL schema `gl`. No module-specific HTTP API is added.

## Model

- `accounts`: the chart of accounts. Unique account number, name, type (Asset, Liability, Equity, Revenue, Expense), active flag.
- `journal_entries`: accounting date, description, optional source module/document ID, Draft/Posted state, posting timestamp and actor.
- `postings`: journal ID, line number, account ID, debit and credit. A journal contains multiple postings; each posting references one account.

There is one chart of accounts and one functional currency for this initial, single-company model. No separate ChartOfAccounts entity is needed yet. Example accounts (not automatically seeded):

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

Drafts may be empty or unbalanced. Lines are append-only even in drafts; corrections currently require a replacement draft. No draft cancellation or deletion workflow is supplied yet.

To post:

- At least two postings.
- Equal total debits and credits.
- Exactly one positive debit or credit per line; the other must be zero.
- Existing active accounts.
- Explicit posting actor and timestamp.

Amounts use decimal / PostgreSQL numeric(19,2); the domain rejects excess precision rather than silently rounding. This is a two-decimal functional-currency assumption, not a universal currency model.

JournalEntry.Post validates the aggregate balance. GlDbContext.SaveChanges validates account eligibility, persisted posted state and aggregate concurrency. New lines update the parent journal's version so concurrent editing/posting cannot silently merge. Common DERP audit/concurrency conventions apply.

Posted journals and their lines cannot be changed or deleted through normal GL SaveChanges. Historical accounts can be deactivated without invalidating existing journals. Correct accounting through a new offsetting entry; a linked reversal workflow is still future work.

## Usage

```csharp
services.AddDerpGl(options => options.ConnectionString = connectionString);

// First create accounting year 2026 through GlPeriodOperations (or the Web/CLI).
// Resolve GlDbContext within a scope; shared audit services are registered.
var ar = new Account("1100", "Accounts Receivable", AccountType.Asset);
var revenue = new Account("4000", "Sales Revenue", AccountType.Revenue);
db.Accounts.AddRange(ar, revenue);

var journal = new JournalEntry(
    new DateOnly(2026, 1, 15), "Invoice INV-100", "receivables", "INV-100");
journal.AddPosting(ar.Id, 100m, 0m);
journal.AddPosting(revenue.Id, 0m, 100m);
journal.Post(timeProvider.GetUtcNow(), currentActor.ActorId!);
db.JournalEntries.Add(journal);
await db.SaveChangesAsync();
```

Load existing journals with Include(j => j.Postings) before calling Post or appending lines. Do not share a DbContext across threads; discard/reload a failed unit of work before retrying.

Balances are derived from postings belonging to **Posted** journals through the reporting accounting date. Debit-minus-credit is a useful signed movement, not every account's display convention: liabilities, equity and revenue normally have credit balances. No mutable balance cache is maintained.

## Accounting periods

Create a calendar year explicitly at `/finance/periods` or with `gl period create-year`
before posting. Each year has twelve immutable calendar months, initially Open.
No year is automatically seeded or inferred from a journal date. The accounting date,
not the posting timestamp, chooses the month.

Close and reopen require a reason, actor, expected version and stable command UUID.
Their append-only history retains the versioned decision trace. Closing may proceed with
unposted drafts; those drafts remain editable but cannot post until reopened. Closing is
a posting lock, not reconciliation certification, a permanent lock or a retained-earnings transfer.

All supported manual and process postings recheck the period in GlDbContext and hold a
shared period row lock through commit; close/reopen takes an exclusive lock. Caller-owned
process transactions remain atomic and are never committed by GL. A failed standalone
posting unit of work must be discarded/reloaded, not replayed with stale tracked state.
Calendar identities and history are protected through normal SaveChanges; raw SQL and EF
bulk writes bypass these application guards and are not supported business APIs.

Existing trial balances and ledgers remain posted-only date-based inquiries. Close/reopen
does not change totals. The accounting-periods FDD checks existing year setup without
creating periods, changing states or writing configuration. Version 2 adds an explicit
human-reviewed opening-period policy question; version 1 remains unchanged.

The explicit [v23 starter](../../../../test-data/test-companies/v23/README.md) creates the
current UTC calendar year and closes elapsed empty opening months through normal period
commands before loading setup/stock. In November 2026, January–October are closed and
November–December open. It creates no opening journals/balances, preserves operator-created
years and manual period decisions, and anchors reruns to the original creation receipt.
This is demo initialization, not an automatic monthly close or an FDD apply effect.

## Persistence boundaries and limits

PostgreSQL enforces foreign keys, unique account numbers, unique journal line numbers, unique source document keys, valid types/states and per-row amount constraints. Cross-row balancing, active-account checks and posted immutability are application-level guards, **not database triggers**. Raw SQL and EF bulk updates/deletes bypass those guards and must not be exposed as posting APIs. Account activation checks are not serialized against concurrent deactivation.

Initial deployment migrations and the shared runner live in `DERP.Migrations`; see [database migrations](../../../../docs/database-migrations.md) to review SQL and apply all module schemas together. Tests still use EnsureCreated in an isolated database. Do not apply initial migrations over existing EnsureCreated tables without a baseline plan.

Not implemented yet: financial statements, year-end closing entries, permanent close, multiple companies or currencies, account hierarchies/segments, control-account restrictions, linked reversals, journal numbers/batches, approval workflows, balances/reporting endpoints. [DERP.OrderToCash](../../../operations/DERP.SalesOperations/README.md) now coordinates Sales/Receivables invoice and receipt posting with this GL context, including atomic transactions and as-of AR reconciliation.

## CLI and inquiry

[DERP.CLI](../../../hosts/DERP.CLI/README.md) exposes `gl account`, `gl journal` and `gl trial-balance` commands using System.CommandLine and Spectre.Console. It requires an explicit database connection and audit actor for writes, and never creates or migrates databases.

`Account.Rename` and `Account.Activate` support account maintenance alongside deactivation. `GlJournalOperations.ValidateAsync` provides a read-only posting preview using the same balance validation as posting. `GlReports` supplies posted-only as-of balances, trial balances and account ledgers with repeatable-read snapshots and decimal arithmetic. Reports use inclusive accounting dates; signed balances are debit minus credit, with separate debit/credit balance columns. HTTP reporting endpoints and linked reversals remain deferred.

## Web inquiry

The [Web host](../../../hosts/DERP.Web/README.md) supplies local dev/test Razor Pages under `/finance`:
chart of accounts and posted account ledgers, draft/posted journal inquiry, and as-of trial balance.
It reuses `GlReports` and `GlJournalOperations`. Browser forms support creating/renaming/deactivating accounts,
creating manual draft journals, appending lines and posting. Existing account numbers/types stay fixed.
Version checks and the existing GL save guards remain enforced; process-owned journals cannot be edited
through the manual editor. No GL JSON API is introduced. Login is intentionally deferred; browser writes
are audited as `web-dev`. Keep this learning host local.

## Tests

```bash
docker compose up -d postgres
dotnet test tests/DERP.GL.Tests
```

Integration tests recreate dedicated database `derp_gl_test` on localhost:54329, user/password `derp`. Override with DERP_GL_TEST_POSTGRES_CONNECTION_STRING, pointing **only at a disposable test database**.

See [the accounting flow](../../../../docs/accounting-flow.md) for Sales → Receivables → GL.
