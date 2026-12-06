# Accounting periods and financial-statement foundations

## Context
- DERP has a single-company, single-currency GL, immutable posted journals, accounting dates, account types, and posted-only as-of trial balance/ledger reports.
- Fiscal periods and closing are explicitly deferred today. The goal is to introduce them as a foundation for balance sheets, profit & loss, and eventually cash flow statements.
- Balance sheet: financial position at a date. P&L: revenue and expenses over a date range. Cash flow: changes in cash over a date range, classified by business activity.
- The working tree contains substantial in-progress changes; preserve those changes and build on current code.

## Approach
- Own fiscal calendars/periods in DERP.GL, not generic configuration.
- Reuse existing GL posting guards, report queries, audit/concurrency, and thin Razor/CLI adapters.
- Confirmed scope: accounting-period foundation only; financial statements are a later change.
- Confirmed calendar: January–December fiscal years, each with twelve monthly periods.
- Confirmed controls: Open / Closed with explicit reopening; no permanent close or automatic retained-earnings journal.
- Closing must coordinate transactionally with every posting path, including READ COMMITTED purchase receiving; a status check alone would race with close.
- Closing may proceed with GL drafts present; display their count as a warning. Draft creation/editing remains allowed, but posting requires reopening.
- Both close and reopen require a reason and retained actor/time/transition history.
- Dru confirmed this is disposable development data: use fresh explicit year setup, not a legacy journal backfill project. Do not reset any database during planning; later prefer a new review database over deleting unrelated data.

## Domain and behavior
- Store twelve `AccountingPeriod` records per year in `gl.accounting_periods`: UUID, year, month, derived immutable inclusive start/end dates, Open/Closed, and common audit/version fields. The year is a grouping key, not a second independently closable lifecycle.
- Create a year explicitly and atomically, initially all Open. Validate supported DateOnly years; unique `(year, month)` and SQL date/month/status checks prevent duplicates, irregular periods and overlaps. No deletion, date changes, auto-creation on posting, special adjustment period, or requirement to close months in order.
- Resolve the posting period from `JournalEntry.AccountingDate`. Do not add a redundant journal period FK or rewrite posted journals: calendar boundaries are immutable, so attribution stays deterministic.
- Missing year and Closed period block new posting with an actionable error. Existing posted journals remain readable. Creating/editing drafts is allowed even outside configured years. Period close changes neither balances nor posted entries, and does not certify subledger reconciliation.
- `GlPeriodOperations` owns CreateYear, ClosePeriod, ReopenPeriod, read/history and advisory previews. Use resource authorization, expected versions, stable caller command UUIDs, versioned decision graphs, and atomic append-only receipts (including actor, timestamp, reason, before/after state and evaluated graph). Exact replay returns the existing result; conflicting reuse fails. Repeated close/reopen under a new command is blocked, not silently recorded as a transition.

## Transaction design
- Centralize posting eligibility in `GlDbContext.SaveChangesAsync`, for newly Posted journals regardless of source. `JournalEntry.Post` keeps its existing in-memory balance check; persistence is the authoritative period gate.
- Hold `FOR SHARE` on affected period rows in deterministic year/month order through posting commit. Close/reopen acquires `FOR UPDATE` on the same row and rechecks status/version after locking. This orders posting and close correctly at READ COMMITTED; SERIALIZABLE conflicts use existing whole-operation retries.
- When no transaction exists, wrap period lookup/locks and base SaveChanges in an owned explicit transaction using the EF execution strategy correctly; when a process already supplies a shared transaction, enlist without committing/disposal/retry of the caller transaction. Preserve sync SaveChanges behavior and discard failed units of work before retrying.
- Reject direct tracked status/calendar changes or forged/mutated/deleted history through normal SaveChanges outside the supported operation boundary. Like existing GL guards, arbitrary SQL/bulk updates remain outside the supported API; document that limit.
- `GlJournalOperations.ValidateAsync` reuses the read-only period eligibility rule without locks. It is advisory; execution always rechecks. Preserve all existing balance, account, source uniqueness and immutability protections.

## Files to modify
- **GL:** new `src/subsystems/fms/DERP.GL/Entities/AccountingPeriod.cs`, period receipt entity, `GlPeriodOperations.cs`, `GlPeriodDecisions.cs`, and a small shared period eligibility helper; update `EntityFramework/GlDbContext.cs`, `GlModelConfiguration.cs`, `GlServiceCollectionExtensions.cs`, and `GlJournalOperations.cs`.
- **Storage:** new accounting-period migration plus `src/hosts/DERP.Migrations/Migrations/GL/GlDbContextModelSnapshot.cs`. Keep existing migration history; no legacy-data backfill or automatic seed.
- **Web:** new `src/hosts/DERP.Web/Pages/Finance/Periods/Index.cshtml{,.cs}` and `Details.cshtml{,.cs}`; update `Pages/Finance/Index.cshtml`, `Pages/Shared/_Navigation.cshtml`, and `Program.cs` as needed for registration. Reuse journal posting-preview feedback.
- **CLI:** new `src/hosts/DERP.CLI/PeriodCommands.cs`, registered in `CliApp.cs`; update CLI usage documentation/output rendering only as needed.
- **Setup:** new `src/business-configuration/DERP.FunctionalDesign/Definitions/accounting-periods.md`; update `DesignPlanning.cs`, `FunctionalDesignOperations.cs`, and catalog registration in `DesignDocuments.cs` as needed for a live setup prerequisite.
- **Tests:** new focused period tests under `tests/DERP.GL.Tests/`, `tests/DERP.Accounting.Tests/`, `tests/DERP.CLI.Tests/`, `tests/DERP.Web.Tests/`, `tests/DERP.FunctionalDesign.Tests/`, and `tests/DERP.Migrations.Tests/`; update existing posting fixtures to create their required years.
- **Docs/demo:** `src/subsystems/fms/DERP.GL/README.md`, `src/hosts/DERP.CLI/README.md`, `docs/glossary.md`, `docs/database-migrations.md`, and `test-data/test-companies/v23/README.md`.

## Reuse
- `src/subsystems/fms/DERP.GL/GlReports.cs`: keep posted-only date-based trial balance and ledgers unchanged; closing must not change their totals.
- `src/subsystems/fms/DERP.GL/GlJournalOperations.cs`: manual journal boundary and posting preview.
- `src/subsystems/fms/DERP.GL/EntityFramework/GlDbContext.cs`: shared save-time posting protections used by process-owned journals too.

- `src/operations/DERP.PurchasingOperations/PurchasingAccounting.cs` and `PurchasingSession.cs`: shared process transactions, existing account locks and bounded whole-command retries. Sales uses the same shared-transaction principle; avoid duplicating period checks across coordinators.
- `src/platform/DERP.Abstractions/BusinessOperations.cs`: authorization, decision graphs and operation previews.
- `src/hosts/DERP.Web/Pages/WritePageModel.cs`: antiforgery-backed forms, stale-version responses and domain failure feedback.
- `src/hosts/DERP.CLI/CliApp.cs`: trusted-local-host connection/actor handling and JSON output.
- `DesignBindings` / `FunctionalDesignOperations`: whitelisted prerequisite checks and fresh reviewed-plan fingerprints; FDD does not own calendar data.

## User interface and setup
- Finance → Accounting periods: year selection, Create year, twelve monthly rows with dates/status and links to detail.
- Detail shows current state, GL draft warning/count and links, close/reopen reason form, and immutable operation history. Use business labels such as “January 2026”, not raw UUIDs. Explain that close locks accounting dates and reopening allows corrections; financial statements remain future work.
- CLI: `gl period list --year`, `create-year --year`, `close`, `reopen`, and `history`. Mutations use explicit actor, stable command ID and expected version where applicable; close/reopen require reason. Support human and `--json` output.
- Add an FDD v1 questionnaire with stable IDs for the fixed calendar decision and the year whose setup is being checked. Unsupported fiscal calendars are blockers, not silently converted. A typed live prerequisite verifies the requested year's twelve periods exist; missing setup links to Finance/Periods and gives the create-year command. Revalidate/fingerprint period identities and versions on apply. The interview records reviewed decisions only: it never creates years, opens/closes periods, or writes a pretend configuration setting. Exclude it from unrelated sales prerequisites/default configuration-key collection.
- Fresh databases begin with no configured year; first-post errors direct the operator to setup. Document explicit demo year setup and future-year creation. No reset is part of implementation by default.

## Steps
- [x] Add immutable calendar identities, state transitions, operation receipts, SQL constraints and migration.
- [x] Implement authorized/idempotent period operations, shared graph previews and transition history.
- [x] Add transaction-safe save-time posting eligibility and read-only journal validation feedback.
- [x] Update existing posting test fixtures with explicit year creation; do not weaken the missing-period rule.
- [x] Add Finance pages/navigation and CLI commands over the same operation boundary.
- [x] Add FDD prerequisite/questionnaire coverage and setup/domain documentation.
- [x] Run isolated checks, review generated migration SQL, and manually exercise posting → close → reject → reopen → post.

## Verification
- Unit tests: twelve months, leap-year February, December/January, date limits, immutable dates, invalid year/status, reason validation, allowed transitions and decision-graph parity.
- PostgreSQL tests: atomic year creation, concurrent duplicate setup, stale versions, idempotent replay/conflicting command reuse, history immutability, missing/closed period rejection, and draft creation while closed.
- Deterministic two-connection tests: posting wins and close waits; close wins and posting rejects after waiting; reopened period accepts posting; test READ COMMITTED and SERIALIZABLE behavior, transaction rollback and multiple-period lock order. Cover owned transactions, caller-owned shared transactions, sync saves, and failed-save recovery.
- Process tests: closed-period AR invoice/cash and AP invoice/payment/physical purchase receipt posting fail atomically, with no orphan GL, subledger, Stock or success receipts. Existing completed-command replay remains idempotent even after closing.
- UI/CLI tests: explicit year setup, history/reasons, missing-period errors, antiforgery, denied permissions, stale forms, draft warning, JSON/exit behavior. FDD tests: absent/present year, unsupported calendar, stale plan, no automatic calendar/configuration writes.
- Migration tests: fresh schema, snapshots current, repeat application/idempotent SQL and constraint enforcement. No destructive legacy migration scenario required for this development slice.
- Before/after close and reopen, existing `GlReports` trial balance/ledger totals are identical; drafts never contribute.
- After approval, run `mise run test tests/DERP.GL.Tests`, then the Accounting, CLI, Web, FunctionalDesign and Migrations projects through the same isolated wrapper; finish with `mise run test` where practical. Generate/review SQL via `mise run db:sql`.
- Manual check in a new disposable review database: create year; post a balanced journal; close its month with a reason despite a remaining draft; confirm another posting is rejected; reopen with a reason; post successfully; inspect history and unchanged historical balances.

## Implementation verification
- Added 28 tests across GL, accounting-process, CLI, Web, FDD and migration projects; existing posting fixtures explicitly create their accounting year.
- Final `mise run test`: **1,517 passed, 8 failed**. All eight failures reproduce on unchanged HEAD in a separate `/tmp` checkout: existing autofill, empty planning forms, purchase-to-pay browser flow, inventory workspace, scheduling preview, purchase action panel and purchase-proposal workbench tests. No unrelated fixes were made.
- GL: 31 passed; Accounting: 194; CLI: 191; FDD: 83; Migrations: 5; Web: 585 passed (including new period workflow), with the eight baseline failures above.
- Deterministic locking tests cover both posting/close orderings at READ COMMITTED and SERIALIZABLE, rollback, caller-owned transactions and multi-month saves. Failed history insertion rolls back both year creation and period transitions.
- Reviewed generated `artifacts/migrations/GlDbContext.sql` via `mise run db:sql`; fresh EF and idempotent-SQL migration checks pass. `git diff --check` passes.
- Fresh-database CLI walkthrough passed: post → close with draft → reject (exit 2) → reopen → post. Trial balances stay identical across close/reopen; reasons/history and draft counts match.
- Retained review database: `derp_period_review_1794801138`. The normal development database was not reset or migrated by this walkthrough.

## Explicitly deferred
Balance sheet, P&L, cash-flow reporting/classification, PDF/export, year-end retained-earnings entries, permanent close, adjustment periods, non-calendar fiscal years, subledger-specific closes, reconciliation certification, and multi-company/multi-currency support.
