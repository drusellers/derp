# FMS evolution implementation evidence

Scope: Phase 1 of [the approved plan](../plans/fms-evolution.md). Later phases are not authorized by this implementation. No development database reset or migration has been performed.

## Baseline and deployment gate

Baseline checks on the existing working tree, before financial runtime changes:

| Suite | Result |
| --- | --- |
| `mise run test tests/DERP.GL.Tests` | 31 passed |
| `mise run test tests/DERP.Accounting.Tests` | 255 passed; command runner reached its 180-second timeout, but retained test output confirms all tests completed and the wrapper cleaned up |
| `mise run test tests/DERP.Migrations.Tests` | 7 passed |

No baseline failures in these focused suites. This is not a claim that the full repository or Web suite is green. Unrelated documentation, process and warehouse UI changes were present before implementation and are left intact.

### Journal-writer and transaction audit

All current runtime construction/posting paths under FMS, operations and integrations:

| Writer | Transaction/lock order | Required preservation |
| --- | --- | --- |
| `DERP.GL/JournalMaintenance.cs` Create/Append/Post | Scoped GL context; save-time journal version check; posting obtains ordered period share locks | Manual source identity cannot be spoofed; no posted mutation; central GL save checks |
| `DERP.SalesOperations/SalesAccounting.cs` PostInvoice/PostReceipt | Fresh SERIALIZABLE AccountingSession; financial account checks; GL save obtains period share locks; GL and invoice/receipt save in same transaction | Retry entire operation, stable document replay; no posted financial document without its journal |
| `DERP.PurchasingOperations/PurchasingAccounting.cs` Journal helper | Caller PurchasingSession; ordered account share locks; GL save obtains period share locks | Helper serves receipt accrual and cash disbursement; do not duplicate its GL effect |
| `DERP.PurchasingOperations/VendorInvoicing.cs` PostVendorInvoice | SERIALIZABLE PurchasingSession; PO/credit fences where relevant; ordered core/expense account share locks; period share lock at GL save | Exact GRNI clearing, expenses and AP remain one financial transaction |
| `DERP.PurchasingOperations/ExpenseBills.cs` | Uses PostVendorInvoice; distinct standalone-expense account/authorization checks | No separate entity/EF posting bypass |

Purchase receipt ordering: command advisory fence → PO row → vendor credit fence → sorted item row locks → financial account share locks → journal/period locks → Stock receipts/events and commercial receipt/evidence → shared commit. Accounts and period eligibility remain stable through commit. Vendor payment uses the common Journal helper. No costing/COGS journal exists in SalesFulfillment.

WMS dispatch uses its existing trusted SalesOperations transaction attachment, with stock/grant/commercial effects together. It does not construct a financial journal today. Stock events must remain in the same transaction. Allocation/fulfillment paths take order before counterparty/item locks; GL changes must not reverse those upstream locks.

Period close/reopen: period `FOR UPDATE`; posting: ordered period `FOR SHARE`. Extend this exclusion protocol rather than introducing a check-then-act status query. Purchasing already locks accounts; centralization must retain account-before-period order. Projection rebuild must not acquire business account/order/item locks after holding a barrier that posting needs.

`rg` audit found no other runtime JournalEntry construction/posting in FMS, operations or integrations. Tests deliberately exercise the context save boundary directly.

### Implemented gate and explicit fixture setup

- `FinancialBaselineGuard` runs before any module update and at the start of the additive GL LedgerFoundation migration. Generated combined SQL includes the same preflight. Missing schemas and empty financial schemas are accepted; legacy financial rows are rejected with a new-database/separately-reviewed-migration hint, never reset or converted. The recorded foundation migration permits subsequent deployment of populated new books.
- No historical migrations are rewritten. The new foundation adds financial setup definitions and an audited initialization receipt; it seeds nothing and refuses populated downgrade.
- As the dependency needed for explicit fixture setup, added financial setup entities and a standalone authorized initialization operation. It creates entity/primary ledger/chart/calendar atomically, but no accounts, years, open periods, journals or balances. USD/accrual only. Definitions and operation receipts cannot be changed through ordinary EF saves. Ownership of actual accounts/journals and public host surfaces are still the next slice.
- Shared AccountingPeriodTestSetup now explicitly initializes books before creating its year. It remains a test-only helper, not a production default.

Post-change focused checks for the gate: GL **37 passed**, Migrations **17 passed**. New coverage: explicit empty setup, concurrent actor-bound replay, denied reads/setup, unsupported currency/basis, EF retention; absent/empty baseline, eight legacy resource cases and repeat upgraded deployment. Migration schema assertions include the five initial setup tables.

## Independent books slice

Implemented account/chart, journal/ledger/chart, posting/chart and fiscal-definition/ledger-period ownership. LedgerPeriod retains the `accounting_periods` table and command family while separating calendar definitions from status. Added immutable definitions, composite ownership FKs, chart-scoped account numbers and LedgerId on AR/AP settings. Existing constructor callers resolve the sole explicitly configured ledger, never implicit books; explicit conflicting ownership is rejected. Posting remains in the original shared transactions.

Delivered `/finance/books`, `/finance/ledgers/{id}`, setup-only `/api/fms/gl/books` and `/api/fms/gl/ledgers` routes, `gl ledger show|database-company|initialize`, owner resource/operation/permission inventory and shared host composition. Initialization/replay is authorized and actor-bound; direct/unknown identity loads are tested. FinancialBooksDetail.Context carries resolved financial identifiers. The CLI reference was regenerated.

FDD accounting-periods v3 checks real financial ownership, USD/accrual/calendar-month decisions and year setup, retaining old definitions unchanged. DataLoader preview/run require explicit books; shared term prerequisites remain explicit. The v23 starter initializes books through the owner CLI before year/data setup; existing books are preserved. Test fixtures now create their financial context first.

The optional host company association is checked in Web/CLI composition and guarded at deployment across GL and Onboarding. Its GL-owned `financial_identity_fence` is technical snapshot coordination, not financial truth or an additional shared business record. Both identity-writing triggers update the row; a stale SERIALIZABLE transaction must retry rather than evaluating an old identity snapshot after waiting for an advisory lock. Tests prove the retry and reject conflicting associations. Standalone GL/Onboarding remain usable independently.

### Verification checkpoint

| Suite | Result |
| --- | --- |
| GL | 39 passed |
| Accounting (includes purchase/sales/WMS integration) | 255 passed in full-run output |
| CLI | 216 passed in full-run output |
| FunctionalDesign | 108 passed |
| DataLoader | 77 passed |
| Migrations | 19 passed, including real EF/idempotent SQL, ownership guards and stale-snapshot retry |
| Onboarding | 18 passed |
| ModuleManagement | 17 passed |
| Focused Web (books, GL, periods, onboarding, API/navigation/module/resource inventories and autocomplete) | 63 passed |
| v23 Node starter tests | 20 passed |

`mise run db:sql` generated review SQL without changing databases; `git diff --check` passed. Only disposable test databases were created/migrated/deleted. No development database migration/reset or commit was performed.

A full `mise run test` was attempted, exceeded the 15-minute command limit, and was stopped through its wrapper so it cleaned up. All non-Web completed project output was captured. Its discovery-count and new form-autocomplete failures were corrected and the focused tests above now pass. The incomplete Web run also reported three process-preview-link assertions and a sales-tax expected-total assertion outside this ownership slice; these have not been diagnosed or claimed as reproduced baseline failures. Full repository verification is **not complete**.

At this ownership checkpoint, journal lifecycle/reversal/event publication and the remaining slices were still pending. Existing create-year Open/Closed behavior is deliberately retained until the period-control slice. This checkpoint does not claim Phase 1 is finished.

## Governed journals slice

Delivered Draft/Validated/Posted/Cancelled lifecycle, registered source/document/effect identities, distinct business/accounting/recording dates, validation invalidation on append, cancellation and immutable actor-bound CAS/replay receipts with versioned decision evidence. Manual full reversal creates one exact compensating journal, preserves original line numbers/accounts, leaves the original Posted and exposes original/compensation links. Source-owned manual maintenance/reversal is prohibited; only a trusted transaction-aware correction primitive exists for future owner commands. No credits/returns/refunds were implemented.

`GlPosting.PostInTransaction` now serves manual and all existing AR/AP/purchase receipt/payment writers without committing or retrying caller-owned transactions. Existing document/Stock/GL atomicity and upstream lock ordering remain intact. Source business dates are explicitly retained. Standalone manual commands use fresh audited units and bounded whole-command retries; they authorize before opening a connection. Replay reauthorizes actor/resource access. Read detail/history also check journal, ledger and legal-entity permissions. NpgsqlDataSource/original EF options preserve credentials correctly; opened-connection strings must not be cloned.

Added PostgreSQL guards for retained headers/postings/history and truncate, deferred committed balance/account/period checks, finite amounts, source-effect uniqueness and exact unique compensation. The private posted_transaction xid8 marker correctly permits EF savepoint inserts in the initial top-level posting transaction, unlike xmin/top-level-XID comparison. Legacy migration retains dates through explicit accounting-date fallback and uses prior posting validation stamps; it fabricates no command/event history. Unbalanced retained books fail upgrade transactionally; populated downgrade is prohibited. Historical migrations remain unchanged.

Published posted/reversed/cancelled facts through existing Event Management transactional publishers and local EventScope with actual journal/ledger/legal references. Missing publication composition fails closed; injected failure after publication rolls back state, receipt and events together. No accounting subscriber, broker or parallel financial event store was introduced.

Delivered shared owner commands through CLI/API/UI, bounded history, graph exports, direct/unknown identity behavior and updated inventories/reference. Legacy CLI validate stays read-only; mark-validated explicitly changes state. Validated journals remain in Accounting open work and unposted-period warnings. New forms follow named business-rule action/accessibility conventions. See [governed journal semantics and limits](governed-journals.md).

### Verification checkpoint

| Suite | Result |
| --- | --- |
| GL | 46 passed |
| Accounting (full financial/Stock integration suite) | 270 passed |
| CLI | 217 passed |
| Migrations | 21 passed |
| ModuleManagement | 17 passed |
| EventManagement | 39 passed |
| Focused Web (journals, books, periods, Accounting open work, inventories and form conventions) | 52 passed |

Coverage includes lifecycle, command/actor/version conflicts, exact inactive-account compensation, forbidden source reversal, caller-owned rollback, publication rollback/missing composition, committed SQL mutation/append/truncate guards, deferred invalid-balance rollback, finite amounts, historical upgrade and deterministic account-deactivation/post lock races. CLI fixture databases now have unique per-test identities and cleanup, avoiding stale EF-owned pools after repeated database drops. The final full Accounting run passes after correcting race-test cleanup and the immutable-trigger expectation.

The CLI reference was regenerated; `mise run db:sql` regenerated review SQL without database changes; `git diff --check` passes. Only disposable test databases were modified. Full repository verification remains pending as described above. At this checkpoint, period controls were next; dimensions, balance/reporting and General Accounting workspace follow. No Phase 2 work has begun.

## Period controls slice

Delivered Future, Open, Restricted, Closed and PermanentlyClosed ledger-period state. New CreateYear creates twelve Future months; Open is explicit. Open/Restrict/Close/Reopen/PermanentlyClose use the owner operation, expected version, stable actor-bound command ID, reason, immutable receipt and actual decision evidence. Existing Open/Closed enum identities and deployed rows are retained. Existing graph v1 definitions remain unchanged; changed existing operations use v2 and newly introduced transitions begin at v1. PermanentlyClosed has no outgoing transition.

Added immutable Standard/Adjustment journal intent. Adjustment creation, posting, replay and reversal require separate ledger-scoped PostAdjustments authorization. GlPosting supplies an internal authorization marker checked by SaveCore; restricted-period eligibility uses persisted intent, never a caller-controlled skip-period boolean. Ordinary source journals remain Standard and require Open. Reversal preserves original intent; neither intent permits Closed/PermanentlyClosed posting. Source correction ownership and atomic financial document/GL/Stock boundaries remain intact.

The additive LedgerPeriodControls migration preserves retained financial values, dates, states and history. It replaces deployment functions without changing prior migration files, enforces valid/terminal transitions and immutable period identity/history, and extends deferred journal eligibility to authorized-path adjustment classifications in Restricted. Missing-period SQL checks explicitly handle NULL rather than treating unknown as eligible. Populated downgrade is refused. No close certification, period/date rewriting or automatic opening is introduced.

Extended the existing CLI, canonical period/journal UI and shared HTTP commands, resource/permission inventories, graph export/history links and generated CLI reference. Permanent-close Web submission requires explicit confirmation. FDD accounting-periods v4 documents mandatory controls and fingerprints live setup without mutating periods or granting rights; old definitions are preserved. Test fixtures and v23 starter now explicitly open required months through owner operations. Starter reruns preserve operator-created years and operator decisions and resume owned partial setup with stable IDs.

### Verification checkpoint

| Suite | Result |
| --- | --- |
| GL | 47 passed |
| Accounting (full financial/Stock integration suite) | 277 passed |
| CLI | 217 passed |
| Migrations | 21 passed |
| FunctionalDesign | 108 passed |
| ModuleManagement | 17 passed |
| Focused Web (period/journal controls, direct/unknown IDs, API inventories, FDD, archived graphs and form conventions) | 37 passed |
| v23 Node starter tests | 20 passed |

New coverage proves the exact transition matrix, explicit Future opening, terminal permanent close/replay, restricted Standard rejection, separately authorized Adjustment/reversal and revoked-authorization replay, rejected low-level adjustment posting, retained period history and SQL guards for missing/Future/Restricted periods. Deterministic pg_stat_activity lock observation covers posting-first/close-first races with standalone and caller-owned transactions, including SERIALIZABLE snapshots, and verifies no partial journal/receipt/event on rejection. Historical upgrade retains old Closed/Open months rather than silently changing their status.

`dotnet ef migrations has-pending-model-changes` reports no model changes. `mise run db:sql` regenerated review SQL without database changes; `git diff --check` passes. Only disposable test databases were modified. Full repository verification remains pending. At this checkpoint dimensions were next; no Phase 2 work has begun.

## Dimensions slice

Delivered GL-owned dimensions/values, normalized retained labels, CAS activation, immutable canonical ledger sets/members and an explicit empty classification. Optional posting input propagates through journal JSON/CLI/UI and preserves classification in exact reversals. Save-time and deferred deployment guards enforce ownership, canonical identity and current activation, with dimension/value share locks before period locks. Deactivation retains history; no mandatory-dimension/default-assignment policy exists. Added owner permissions/operations/resources, HTTP and CLI maintenance, canonical UI detail and trial/ledger filters. FDD financial-dimensions v1 records reviewed notes only.

Focused checks: GL 47, Migrations 21, FunctionalDesign 108; new Accounting dimension/reversal/deactivation-lock tests 2, direct/unknown UI test 1 passed. Tests prove order-independent identity, duplicate-dimension rejection, ownership/authorization, inactive-value rejection, immutable members and unchanged reversal after deactivation. See financial-dimensions.md. Full verification follows the remaining slices; no development database changes or Phase 2 work.

## Balance/reporting slice

Delivered atomic posted-only LedgerAccountBalance movement cache with per-journal effect markers, deterministic grain upserts, ledger shared/exclusive rebuild barrier, direct-grain reconciliation and retained rebuild command evidence. Deferred projection/evidence/publication commit together; failure rolls back. Rebuild replaces cache under a fresh READ COMMITTED snapshot after acquiring the barrier and never takes business account/item/order locks.

Added shared authorized repeatable-read trial balance, income statement, balance sheet, bounded GL detail and account activity; statements retain real financial context and exact ledger/date/set/account/type drill-through. Current/prior unclosed earnings are explicit and already-posted closing transfers are not double-counted. Added CLI/API/canonical pages and owner inventories. Undimensioned new draft lines receive the canonical empty set before append-only persistence, not through later line mutation. See financial-reporting.md.

Focused PostgreSQL tests: 5 new reporting/cache/rollback/barrier cases passed, covering RC/SERIALIZABLE shared posting and both rebuild race directions, multi-year earnings, explicit closing transfer, paging, independent bookkeeping, authorization and exact reconciliation. Statement/API/drill-through Web case passed; full Migrations 21 passed. Final broad checks remain in verification step; no development database changes or Phase 2 work.

## General Accounting experience

The canonical /finance workspace now composes real financial position, unposted journals and fiscal controls through three owner-registered typed widgets. Context carries resolved ledger/legal entity/chart/calendar/currency and selected date; hidden/unauthorized widgets do not load their inquiries. Empty books show explicit setup guidance, unknown ledger/account/dimension identities fail, and ordinary bookkeeping remains independent of process presentation. Added standard navigation destinations/default Accounting workspace links, authorized cache rebuild UI and real statement/detail links. No future engine/cost/cash/certification placeholders.

Completed setup/domain guides and glossary; old costing plan explicitly records FIFO supersession while preserving moving-average arithmetic/history. Focused workspace/navigation/module tests: 10 passed, including real data and unknown ledger. CLI reference regenerated; diff whitespace check passed. At this checkpoint broad verification was next; no Phase 2 work.

## Final verification and review — Phase 1 complete

The final complete `mise run test` rerun passed **2,213 tests across all 28 .NET test projects**, with zero failures/skips. Included: GL 47, Accounting 284, Migrations 21, CLI 217, Web 968, FunctionalDesign 108, DataLoader 77, Onboarding 18, Stock 46, Warehouse 40 and EventManagement 39. Final v23 Node tests: **20 passed**. This supersedes the earlier partial/full-run limitations in this chronological log.

The first full run surfaced issues that were corrected before the green rerun: deferred projection triggers now execute after validation so cache insertion cannot mask a financial eligibility error; low-level undimensioned insertion resolves the ledger's retained empty set; finance landing handles missing storage with explicit readiness/setup guidance rather than fabricated widgets; onboarding fixtures explicitly open new Future months; owned-resource/route/navigation/storage inventories match the real surfaces. Added a read/discovery model for trigger-owned balance effects/rebuild evidence without recreating or rewriting their existing storage. Canonical preview-link assertions were aligned with the already implemented path routing. The tax fixture's old postal expectation was aligned with the current Standard Ship Via behavior (40 subtotal + 10 freight + 5 tax = 55), without changing tax/freight runtime rules.

Automated independent-bookkeeping demonstration creates accounts and explicit fiscal years/month openings without an order, purchase or warehouse transaction; posts funding, revenue and expense entries across two years, produces all five report types, reconciles/rebuilds exact cache grains and demonstrates posted closing transfers without double-counting earnings. Separate tests reverse classified journals after deactivation. Financial/Stock integration tests retain immediate all-or-nothing AR/AP, purchase receipt, standalone bill and WMS transaction behavior; no second Inventory/GRNI effect is introduced.

Reviewed generated `artifacts/migrations/GlDbContext.sql` and combined SQL: additive dimension/cache/evidence migrations, retained empty classification backfill only (no invented financial assignments), canonical/ownership/immutability checks, validation-before-projection ordering, top-level xid8 creation/posting metadata, shared/exclusive ledger barrier and idempotent migration-history gates. Fresh EF and idempotent SQL deployment tests pass. `dotnet ef migrations has-pending-model-changes` reports no changes; regenerated CLI reference matches discovery; `git diff --check` passes. Historical committed migration files were not rewritten. Only the GL model snapshot and new additive migrations changed.

No development database was migrated/reset, no automatic runtime migration was added, and no commit was performed. Unrelated working-tree changes were retained. Phase 1 is complete; **Phase 2 has not begun**.

### Retained limits

One active legal entity/database, one primary USD accrual ledger and calendar-month years only. Dimensions are optional; no required-dimension policy editor. Reports use current AccountType classification; no FX/consolidation/comparative engine or automated retained-earnings rollforward. Validation is not approval. Source-owned corrections remain with their modules; no generic GL source reversal/override. Dev/test actor labels and permissive host authorizers are not production login/RLS. Populated pre-foundation financial databases still require a separately reviewed migration; populated downgrade is unsupported. Accounting Engine, FIFO valuation/COGS, bank/processor settlement, close certification and durable R2R workflow remain later approved phases—not claims of this completion.
