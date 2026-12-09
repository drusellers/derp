# Governed journals

The General Ledger now has manual journal lifecycle commands, compensating reversals and transactional lifecycle facts. This is the third Mature Ledger slice, not the Accounting Engine or financial-close certification.

## Lifecycle and ownership

- Draft → Validated → Posted. Existing direct Draft → Posted commands remain supported and validate before posting.
- Draft/Validated → Cancelled. Cancellation retains the journal and an actor/reason receipt; it never affects balances.
- Appending a posting to a Validated journal returns it to Draft and clears its validation stamp.
- Validation is a current eligibility check, **not approval**. Posting rechecks balance, accounts, ownership and period eligibility in the posting transaction.
- Posted originals stay Posted forever. The derived **Reversed** display state comes from a unique link to a new opposite journal. Reports include both posted entries by their own accounting dates.

Manual reversal takes a stable command UUID, original expected version, distinct new journal UUID, explicit accounting date and reason. V1 supports one full reversal per original, no partial reversals or reversal chains. It copies original accounts and swaps every debit/credit. Retained inactive accounts are allowed only for this exact compensation, never as a general inactive-account posting override. A closed or missing target period blocks reversal; no period is implicitly reopened.

Source-managed journals cannot be created, edited, cancelled or reversed through manual commands. AR/AP still own their financial documents and corrections. The existing trusted Sales/Purchasing coordinators can use GL's internal transaction-aware correction seam in a future document-correction feature; this does not implement credits/refunds/returns or expose a source-override flag.

## One posting boundary

`GlPosting.PostInTransaction` owns journal posting validation/publication and never commits or retries its caller's transaction. SalesAccounting and PurchasingAccounting now use it for invoices, receipts, receipt accruals and vendor disbursements. Their existing document/Stock/GL/command-evidence transaction boundaries remain intact. Purchase accruals are not posted a second time.

`JournalMaintenance` owns standalone manual commands with fresh audited contexts, caller-bound command receipts and bounded whole-command retries. When explicitly enlisted in a caller-owned transaction, that caller remains responsible for its commit/retry. Authorization precedes connection/database work, and replay reauthorizes access before returning the retained result.

Fresh units prefer the host-owned NpgsqlDataSource. They must not copy the connection string from an opened DbConnection: Npgsql intentionally strips its password. Legacy manually constructed hosts can use the original EF connection options instead. No credentials are placed in receipts or diagnostics.

`JournalSources` registers the currently supported origins in C#. Each source journal retains ledger/source/document/effect identity. The original effect defaults to `original`; a compensation uses `reversal:<original journal UUID>`, allowing distinct document effects without colliding with each other's reversals.

Each journal distinguishes business occurrence date, accounting date and system recording time (the immutable CreatedAt audit timestamp). Current AR/AP writers pass actual invoice/receipt/payment dates; receipt accrual retains its existing receipt/accounting date. These are not interchangeable.

## Receipts and decision evidence

`gl.journal_operations` retains command ID, input, actor, time, reason, resulting journal/version/status and the actual versioned lifecycle decision evaluation. Create, Append, Validate, Post, Cancel and Reverse share code-owned `GlJournalDecisions` definitions with graph export. Same command/input/actor replays without another effect; conflicting reuse fails. Stale versions fail unless replay matches a completed command.

New Validate/Cancel/Reverse operations return immutable receipts. The compatible Create/Append interfaces return the current journal with the same retained result identity; their original result status/version remains available in history. Posted journal results themselves are immutable.

UI/API use explicit command UUIDs. Legacy CLI create/append/post invocations may still generate an ID once per invocation to preserve existing behavior; callers requiring replay across invocations must retain stable IDs **and the original expected version**, rather than resolving a new version for each retry. Draft JSON accepts `id`, `ledgerId` and `occurrenceDate`. API writes require nonempty command and expected-version UUIDs.

## Interfaces

UI: existing `/finance/journals` and `/finance/journals/{id}`. Detail shows date distinctions, validation/cancellation, manual reversal, original/compensation links and the latest 20 receipts. Validated manual journals remain in Accounting open work and period unposted warnings. Cancelled journals leave those queues. Unknown identities return not-found.

CLI additions:

```text
gl journal mark-validated <id> --version <UUID> --command-id <UUID>
gl journal post <id> [--version <UUID>] [--command-id <UUID>]
gl journal add-line <id> --account <number> --debit <amount> [--version <UUID>] [--command-id <UUID>]
gl journal cancel <id> --version <UUID> --command-id <UUID> --reason <text>
gl journal reverse <id> --version <UUID> --command-id <UUID> --reversal-id <UUID> --date <yyyy-MM-dd> --reason <text>
gl journal history <id> [--limit <1–200>] [--offset <n>]
```

The existing `gl journal validate <id>` remains a **read-only preview**, not a state change. New `mark-validated` records the state transition explicitly. All writes retain the normal connection/actor requirements.

HTTP under `/api/fms/gl`: journal create/detail, append postings, posting-preview, validate, post, cancel, reverse and bounded history. These adapters use the same owner operations and standard antiforgery/error handling; no journal/posting CRUD or manual source override exists. No new configurable accounting policy was introduced: these integrity rules cannot be disabled through FDD or learning flags.

## PostgreSQL and events

Deployment guards enforce retained headers/postings/history, one compensating relation, exact reversal amounts/accounts, finite numeric amounts, balanced committed posted entries, active accounts for ordinary posting, and open ledger periods. Ordered account share locks hold eligibility through commit; posting/period share locks continue to exclude close/reopen races.

A private shadow `posted_transaction` xid8 field identifies the top-level posting transaction. It permits initial posted header/line insertion through EF savepoints but rejects appending to a committed posted journal. Comparing xmin to the top-level XID would be incorrect under EF subtransactions. This field is technical concurrency metadata, not a financial identifier or an application request field.

GL publishes `derp.fms.gl.journal-posted.v1`, `journal-reversed.v1` and `journal-cancelled.v1` through the existing platform transactional publisher, local CloudEvents scope and typed journal/ledger/legal-entity references. Reversal publishes a new-journal posted fact plus a compensation fact. No subscriber posts these journals again. Missing publisher composition fails closed. Journal state, facts and command receipts roll back together on failure; Event Management still owns delivery/retry infrastructure.

Use the deployment migration chain, not EnsureCreated, for database trigger protection. Domain/EF guards remain defense in depth for low-level tests; direct entity/EF/SQL writes are not supported business posting interfaces and do not replace the transactional publisher boundary. Database credentials/DDL privileges are not a production authorization model.

## Migration and limits

The additive migration preserves existing financial IDs, versions, amounts and source references. Existing occurrence dates use an explicit **legacy accounting-date fallback**, not reconstructed invoice history. Existing posting validation stamps use their retained posting timestamp/actor. No historical command receipts or events are fabricated. Unbalanced legacy posted entries cause a transactional migration failure with no automatic correction; populated downgrade is prohibited.

[Period controls](period-controls.md) now provide explicit Future opening, Restricted adjustment authorization and terminal permanent close. Optional dimensions, synchronous balance projections and financial statements are implemented. Automatic subledger correction commands, approvals and the Accounting Engine remain separate work.
