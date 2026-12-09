# FMS evolution — reconciliation and implementation plan

## Context
Evolve the existing financial capabilities into a ledger-centered FMS, consuming the platform Event Bus rather than rebuilding messaging. Preserve working transactions, history and application surfaces.

## Initial findings
- Actual ownership uses `src/subsystems/fms/DERP.GL`, `DERP.Receivables`, `DERP.Payables`, and `DERP.PaymentTerms`; retain these names rather than copying the proposed conceptual filesystem.
- Event Management and its independent Worker already exist. Verify actual contracts before specifying subscribers.
- Existing SalesAccounting/PurchasingAccounting coordinators atomically post financial documents and GL; purchase receipts already accrue inventory/GRNI. Migration must prevent duplicate accounting and preserve the WMS dispatch transaction boundary.
- Processes are currently optional learning presentation, not persisted business orchestration. R2R must reconcile with this boundary.
- The working tree contains unrelated documentation/UI changes; leave them untouched.

## Confirmed planning decisions
- Produce a full roadmap, with Mature Ledger implementation-ready.
- A fresh-database baseline is acceptable. Do not reset existing databases; document that they are unsupported until a separate migration is supplied.
- Preserve immediate atomic financial document + GL posting. Event delivery is not a replacement for existing command transactions.
- One active legal entity per database; explicit ledger ownership is not multi-company or production tenancy support.
- First-class fiscal definitions, initially calendar-month periods only.
- R2R starts as an optional guided close; durable task instances/assignments remain deferred.
- FIFO explicitly supersedes the prior moving-average runtime plan; keep existing pure arithmetic/tests intact.

## Further findings
- `GlDbContext.SaveCore` already enforces balanced journals, active accounts, append-only postings and posted-journal immutability for manual and coordinator-owned writes.
- `GlPeriodEligibility.LockAndValidate` takes ordered `FOR SHARE` period locks; `GlPeriodOperations` takes `FOR UPDATE` for close/reopen. Extend this proven barrier, do not replace it with a status-only check.
- Current journals have Draft/Posted only; reversal, cancellation and durable validation are absent.
- `GlReports` already computes posted-only trial balance and account activity in repeatable-read snapshots. Its `AccountBalance` is a DTO, not a stored projection.
- `plans/inventory-costing-and-cogs.md` previously selected moving average; only pure arithmetic is implemented. FIFO supersedes its unimplemented runtime direction.
- Actual Stock events are `derp.wms.stock.received.v1`, `issued.v1`, `adjusted.v1`, `transferred.v1`, not the illustrative inventory/shipped names.
- Event handlers already receive an active transaction: consumer effects and fenced completion commit together. EventScope currently rejects nonlocal legal-entity/tenant scopes; keep local transport scope and explicitly authorize financial ownership through referenced resources.
- GL source uniqueness currently allows one journal per `(SourceModule, SourceDocumentId)`; add a distinct financial-effect identity before supporting reversals/multiple accounting effects.
- Manual journal maintenance forbids source-managed journal edits. Preserve this command boundary: reversing a source journal directly must not silently disagree with AR/AP.
- Existing Finance Razor routes, `gl` CLI and public operation inventories should be extended, not replaced by a new command framework. Both current Web and CLI manual writes already call `JournalMaintenance`; reuse that convergence.
- Purchasing already takes ordered account `FOR SHARE` locks in `PurchasingAccounting`, `VendorInvoicing` and `ExpenseBills`. Preserve these protections while centralizing GL validation; account locking is not a greenfield mechanism.
- A persisted onboarding database/company binding exists, but does not constitute a financial legal-entity master. DataLoader company metadata is currently descriptive only.

## Approach
Deliver the six-initiative roadmap below, but authorize implementation of **Phase 1 only** through this plan. Later phases require their own detailed plans against the then-current code. Preserve current project names, schemas, source identifiers, canonical routes and shared transaction boundaries. No generic FMS shared domain, messaging infrastructure or placeholder projects.

### Phase 1 design — Mature Ledger

**Financial setup and ownership**
- Keep financial setup owned by `DERP.GL`: new `LegalEntity`, `Ledger`, `ChartOfAccounts`, `FiscalCalendar`, `FiscalYear`, `FiscalPeriod`, `LedgerPeriod` entities. LegalEntity represents financial ownership, not a replacement for onboarding state or an organization-wide master platform.
- Enforce one active legal entity per database and one primary ledger for that entity with PostgreSQL uniqueness. Ledger references its chart/calendar and stores functional currency, accrual basis and descriptive accounting-policy metadata. V1 supports USD/two-decimal books only; reject unsupported currencies/bases rather than implying FX, cash-basis accounting or GAAP certification.
- Fresh setup creates no implicit opening balances or open periods. Offer explicit initialization through the same owner operations in CLI/UI/API and starter fixtures.
- Freeze ledger currency/chart/calendar and used fiscal definitions after activity. Scope account-number uniqueness to chart. Journal owns LedgerId; composite ownership constraints prevent cross-chart postings and cross-ledger period/dimension references.
- Separate immutable calendar-month definitions from mutable ledger period state. Initially twelve calendar months per year; no custom periods, 4-4-5 calendars or year-end adjustment period.
- Introduce explicit financial context resolved by host/programmatic callers. Single-ledger compatibility adapters may resolve the sole configured ledger, never silently create setup. Reject missing/conflicting context. Propagate ledger identity into AR/AP financial settings and posting requests without extracting existing operation coordinators.
- Reconcile the host's persisted onboarding company binding with financial setup when present. Do not make GL reference Onboarding or require a guided setup session. Add a small identity/resolver contract in Abstractions only where genuinely shared.

**Journals and corrections**
- Retain `Posting` as the existing CLR entity; UI/domain vocabulary stays journal entry composed of postings. Add JournalSource registration and immutable source/effect reference, occurrence date, accounting date and system recording timestamp. Occurrence date is explicitly supplied or defaults to accounting date for manual entries; never derive it from recording time.
- Lifecycle: Draft → Validated → Posted; Draft/Validated → Cancelled; draft changes invalidate validation. Validation is a convenience, never posting authorization: post always repeats all current checks. Keep existing direct Draft → Posted commands compatible by validating within the command.
- Keep originals **Posted forever**. A unique reversal relation plus a new opposite journal produces the displayed Reversed state, rather than modifying original postings/header. Reversal has explicit accounting date/reason/actor, identical original accounts/dimensions/currency and swapped amounts. It uses an eligible period; never reopens a closed period implicitly. One full reversal per original in V1; reversal-of-reversal and partial reversals are deferred.
- Permit standalone manual GL reversal only for manual journals. Source-owned journals remain correctable only through their module command, because reversing GL alone would break AR/AP reconciliation. Provide a transaction-aware GL reversal primitive for future source-module correction commands, not a public bypass.
- Replace the one-journal-per-document assumption with ledger/source/document/effect uniqueness, preserving the original effect's uniqueness and allowing explicitly separate reversal effects. Stable command receipts retain request/actor identity, expected version, reason and resulting journal. Replays reauthorize and return the recorded result; conflicting reuse fails.
- Centralize posting through a GL-owned transaction-aware boundary. Both manual commands and current coordinator-created journals must use it, with save-time guards retained as defense in depth. It must enlist in caller transactions without committing them; standalone commands own fresh contexts and bounded whole-command retries.

**Integrity, dimensions and concurrency**
- Extend `GlDbContext.SaveCore` and PostgreSQL constraints/guards: balanced nonzero two-sided entry, decimal precision, existing valid owned accounts, valid optional dimension sets, configured ledger/currency, eligible period and unique effect reference. Do not use rounding to silently fix an unbalanced entry.
- Preserve account and period lock ordering consistently across GL and coordinators. Lock active account/configuration reads against concurrent deactivation; reuse existing coordinator lock order after auditing it. Multi-ledger operations are not exposed.
- Add `FinancialDimension`, `FinancialDimensionValue`, canonical immutable `DimensionSet` and member records, scoped to financial ownership. One value per dimension, stable normalized identity, active values on new posting; deactivation retains history. Optional dimensions only; no mandatory-dimension policy editor. An unchanged reversal can reference retained inactive original classifications/accounts under the authorized reversal path, not a general inactive-account bypass.
- Extend ordered `FOR SHARE` posting versus `FOR UPDATE` period-transition locking to LedgerPeriod. States: Future, Open, Restricted, Closed, PermanentlyClosed. Explicit open/restrict/close/reopen/permanent-close commands use CAS, reason, audit receipt and versioned decision graphs. Restricted accepts only adjustment-intent postings with separate authorization; no caller-controlled boolean bypass. PermanentlyClosed has no outgoing transition.
- Add deployment-owned immutability guards for posted journal content/postings, retained reversal/command history and used dimension sets. Enforce relational checks/FKs/unique references in PostgreSQL; add deferred balanced-entry enforcement for committed posted entries. No public SQL/EF CRUD surface bypasses the owning command.

**Balances and reporting**
- Keep current posted-only queries as the source-of-truth reconciliation path. Add a stored balance projection under a distinct CLR name (for example `LedgerAccountBalance`) to avoid colliding with today's `AccountBalance` DTO.
- Projection grain: ledger, fiscal period, account and canonical dimension set; use an explicit canonical empty set for undimensioned lines so uniqueness/upserts are reliable (not nullable-key duplicates). USD currency is ledger-defined. Update debit/credit movement totals atomically with posting and reversal using deterministic row ordering/upserts. Draft/validated/cancelled journals never contribute.
- Rebuild with a ledger-scoped barrier also honored by posting, replacing projection totals atomically; fail/rollback leaves prior projection intact. Reports read a consistent repeatable-read snapshot, not a partly rebuilt cache. Verify cached totals against direct postings.
- Extend GlReports for ledger/dimension context, general-ledger detail and account activity; implement trial balance, income statement (from/to) and balance sheet (as-of). Classify using existing AccountType initially, not a configurable reporting DSL.
- Balance sheet includes explicitly labeled current fiscal-year earnings and unclosed prior-year earnings in equity so it balances before year-end rollforward exists. Do not double-count posted closing entries. Automated retained-earnings rollforward and comparative/consolidated statements remain deferred.
- Every total drills into the exact filtered posting set and then its journal/source. Bound/page detail queries; authorize underlying records independently. Explain that a manual journal has no upstream accounting trace.

**Surfaces and learning**
- Extend existing Finance routes and `gl` CLI; add ledger setup, fiscal definitions, dimensions, journal validate/cancel/reverse, period states and statement inquiries through the same application operations. HTTP remains under `/api/fms`, preserving current conventions rather than adding the illustrative `derp fms` command hierarchy.
- Add a General Accounting workspace using existing typed widgets for real balances, journals and period state. Do not show sample totals or Accounting Engine/Cost/Cash widgets before those capabilities exist.
- Use canonical resource path routes for details, statements and workspace pages. Query strings carry ledger/date/dimension filters only. Test direct URLs and unknown IDs.
- Include module operation/resource/permission inventory, DI composition, owner-registered GL lifecycle event contracts, host surfaces and FDD questions/prerequisites in each slice. Publish facts in the existing posting transaction using local EventScope and typed financial references. Facts are not an accounting subscriber that posts the same journal again.
- Feature/learning enablement may hide complexity, never bypass setup/ownership/balance/period checks. Maintain glossary and Rebecca/Jeff teaching conventions.

### Posting migration contract — applies to later phases
Preserve current immediate document + GL atomicity. The Accounting Engine will expose a transaction-aware synchronous application interface for AR/AP and existing purchase accrual commands, using registered typed financial facts without requiring Event Bus delivery first. Persist trace/result and publish the fact in the same transaction. A later delivery with the same financial-effect identity must return the existing accounting result, not post again.

For genuinely asynchronous facts (notably new Cost consumers), business exceptions are retained and delivery completed in the handler's transaction; transient failures roll back and use platform retries. Automatic versus Review applies to generated entries; **review-gated AR/AP documents must remain drafts/prepared until approval can commit document + GL together**. This plan does not authorize a posted-but-unaccounted AR/AP state. Finalize the approval/exception UX in Phase 2.

### Full roadmap and exit gates
| Phase | Usable slices and reuse | Exit gate |
| --- | --- | --- |
| 1. Mature Ledger | Setup → periods → governed journals/reversal → dimensions → projections/statements → General Accounting workspace | A user completes independent bookkeeping without OMS/WMS/Purchasing; current purchase/sales transactions still commit atomically |
| 2. Accounting Engine | New owner project/schema; typed versioned rules, role registry/mappings, deterministic determination, retained event/entry/exception/trace and source links; synchronous AR/AP integration first, then event subscriber adapters; automatic/review, exception repair/reprocess | AR/AP use engine instead of duplicated hard-coded account construction; one effect per identity across synchronous calls and delivery; controller can explain every generated line |
| 3. Cost Management | New FMS owner project/schema; FIFO cost books/profiles/scopes/layers, receipt/issue/adjustment/transfer, valuation and GL reconciliation; then GRNI matching/price-difference allocation, landed costs | Every supported financially relevant Stock fact is either valued or durably exceptional, traceable to layers and reconciled to GL without duplicate purchase accruals |
| 4. Cash Management (parallel with 3 after 2) | New FMS owner project/schema; bank accounts distinct from GL accounts, cash records and AR/AP linkage, CSV import/manual reconciliation, transfers/fees and processor clearing/settlement | Application is distinct from cash movement; import does not blindly post; adjustments post before finalization; settlement never recollects AR or recognizes revenue again |
| 5. Record to Report | Extend existing DERP.Processes with optional `record-to-report` definition/evaluator; reuse instructional regions and ordinary FMS screens; add owner close-check registrations and GL enforcement | Guided and independent close enforce identical checks; disabling processes never disables finance; no durable task/assignment platform in this scope |
| 6. Integrated experience | Incremental Financial Overview/Controller/AR/AP/Cost/Cash/Accounting Operations/Close templates and owner widgets; shared financial context and statement → posting → trace → financial record → physical document links | Authorized drill-through and independent navigation work across enabled modules; no layout-based execution grants |

**Cost boundaries to settle in its detailed plan:**
- Consume actual `derp.wms.stock.*` contracts, extending owner contracts only where immutable acquisition/source facts are insufficient. No FMS reference to operational implementation assemblies just to obtain event payload types; use existing owner contract-registration conventions and dependency-light payload contracts.
- FIFO sequencing is not guaranteed by Event Bus arrival or by taking a lock alone. Serialize by cost book/scope/item and retain source order/predecessor evidence; delay an issue with missing receipt/value facts. Start with no negative valuation and explicit exceptions for backdated activity requiring recosting; never silently consume a future layer. Define transfer cross-scope ordering/locks and adjustment rounding/full depletion.
- A valuation scope is a financial boundary, not automatically a bin. Same-scope bin moves produce no accounting. Cost quantities represent layer evidence only, not a second authoritative physical stock system.
- Existing PO receipts already debit Inventory/credit GRNI. Cut over exactly one accounting owner per source/effect; import/link existing effects where applicable, never post them a second time. Define atomic synchronous purchase-receipt handoff versus later valuation reconciliation before enabling subscribers. Legacy quantity-only opening valuation remains a separate explicit migration, not inferred cost history.

**Cash boundaries to settle in its detailed plan:**
- Select exactly one financial owner/effect for customer receipts and vendor disbursements, retaining existing receipt/payment UUID lineage. Payment applications stay GL-neutral. Allow unallocated cash and processor-clearing funds explicitly rather than assuming invoice application equals bank movement.
- Reconciliation freezes a statement/cutoff, enforces bank-account/currency ownership, retains matches/outstanding items and requires posted adjustment journals. Concurrency protects against duplicate imports, overlapping finalization and reused match amounts.

**Close barrier gate for Phases 2–5:**
- Phase 1 guarantees posting/period-transition exclusion only; it does not certify async completeness. Extend with owner checks and a source intake cutoff before claiming financial-close completeness.
- Drain-to-zero or timestamp checks are insufficient. Define a retained source visibility/watermark plus a ledger intake barrier, process all pre-cutoff relevant facts through valuation/accounting, and prove no concurrent pre-cutoff writer can escape certification. Recheck within close commit; late/backdated facts become visible exceptions and cannot post into the closed period. Do not infer that EventScope/local or Event Explorer counts implement this protocol.

## Files to modify
Existing critical paths (implementation only; preserve unrelated working-tree changes):

| Area | Paths |
| --- | --- |
| GL ownership/model | `src/subsystems/fms/DERP.GL/Entities/`, `EntityFramework/GlDbContext.cs`, `GlModelConfiguration.cs`, `PeriodModelConfiguration.cs`, `GlServiceCollectionExtensions.cs` |
| GL application | `AccountCreation.cs`, `AccountMasterOperations.cs`, `JournalMaintenance.cs`, `GlJournalOperations.cs`, `GlPeriodOperations.cs`, `GlPeriodEligibility.cs`, `GlPeriodDecisions.cs`, `GlReports.cs` under the GL project |
| New GL slices | GL-owned `Ledgers/`, `FiscalCalendars/`, `Dimensions/`, `Balances/`, `Reporting/` plus entity/mapping/operation/receipt files; avoid moving unrelated existing files |
| Discovery | GL `GLModule.cs`, `GLPublicSurface.cs`, `GLResources.cs`, `GLProjections.cs`; `src/integrations/DERP.ApplicationComposition/`; minimal shared financial contracts in `src/platform/DERP.Abstractions/` |
| Existing integrations | `src/operations/DERP.SalesOperations/{AccountingSession,SalesAccounting,SalesPostingPolicy,SalesPostingSettingsOperations}.cs`; `src/operations/DERP.PurchasingOperations/{PurchasingSession,PurchaseReceiving,VendorInvoicing,VendorSettlement,ExpenseBills,PurchasePostingPolicy,PurchasePostingSettingsOperations}.cs`; FMS AR/AP context/settings mappings |
| Schema deployment | `src/hosts/DERP.Migrations/Migrations/GL/`, affected AR/AP snapshots/migrations and migration runner ordering; add migrations, do not rewrite historical migrations |
| CLI | `src/hosts/DERP.CLI/CliApp.cs`, `AccountCommands.cs`, `JournalCommands.cs`, `PeriodCommands.cs`, `MasterCliHelpers.cs` and new ledger/dimension/report command partials |
| Web | `src/hosts/DERP.Web/Pages/Finance/`, `Api/DerpApiEndpoints.cs` and new thin GL command/report adapters; `Program.cs`; existing UI host widget/record registration; `src/platform/DERP.UserInterfaceManagement/Navigation/NavigationRegistry.cs` |
| Setup | `src/business-configuration/DERP.FunctionalDesign/` definitions/bindings; GL `Onboarding/`; Web onboarding GL reference adapters and company-binding consistency check; `src/integrations/DERP.DataLoader/`; `test-data/test-companies/v23/` and starter setup |
| Tests/docs | `tests/DERP.GL.Tests/`, `tests/AccountingPeriodTestSetup.cs`, `tests/DERP.Accounting.Tests/`, `tests/DERP.Migrations.Tests/`, `tests/DERP.CLI.Tests/`, `tests/DERP.Web.Tests/`, `tests/DERP.FunctionalDesign.Tests/`, affected DataLoader/Onboarding/WMS tests; `src/README.md`, `docs/web-routes.md`, glossary/financial setup docs and older costing plan |

New AccountingEngine/CostManagement/CashManagement/FinancialReporting projects are later-phase decisions, not Phase 1 scaffolding. Keep Phase 1 reports GL-owned; extract a reporting module later only with a concrete ownership boundary.

## Reuse
- `GlDbContext.SaveCore`, `JournalEntry.ValidateBalance`, `GlJournalOperations.ValidateAsync`: shared posting protections and preview, expanded rather than bypassed.
- `GlPeriodEligibility.LockAndValidate`, `GlPeriodOperations.Run/Previous`, `GlPeriodDecisions`: ordered locks, fresh transactional retries, idempotent audited transitions and decision evidence.
- `GlReports.TrialBalanceAsync/LedgerAsync`: consistent posted-only report truth and account drill-through.
- `AccountingSession`, `PurchasingSession.Open/Attach`: caller-owned shared-connection transactions. Preserve WMS dispatch's trusted attachment path and Stock quantity locks.
- `DERP.Abstractions` OperationPreview/authorization and existing event contracts; EventManagement transactional publisher and fenced consumer completion, not a second inbox/outbox engine.
- `DERP.UserInterfaceManagement` registries/composition, existing workspace stores and host typed widget loaders. Presentation visibility never substitutes for authorization.
- `WritePageModel`, existing CLI host/JSON/error conventions and FDD reviewed prerequisite/apply patterns.
- `LocalCompanyBinding`: existing persisted onboarding association; integrate by host composition rather than moving financial ownership into onboarding.

## Steps — Phase 1 executable checklist
- [x] Reconcile existing behavior and resolve scope, baseline, atomic posting, company/calendar, FIFO and R2R decisions.
- [x] **1. Baseline and deployment gate:** record focused test results and existing failures; audit every journal constructor/writer and coordinator lock order. Add a deployment preflight rejecting existing financial rows for the fresh-baseline-only change. Never auto-reset; keep historical migration chain. Update setup/test helpers to create explicit financial configuration, then periods.
- [x] **2. Independent books slice:** add legal entity/primary ledger/chart/calendar/year/period ownership, constraints and setup operations. Adapt account/setup resolution and all existing callers/fixtures. Deliver setup CLI/API/UI and versioned FDD prerequisites. Confirm an ordinary manual journal and purchase/AR/AP flow still work with explicit context before continuing.
- [x] **3. Governed journals slice:** centralize transaction-aware posting, source/effect identity and timestamps; add lifecycle/receipts, cancellation and manual compensating reversal, authorization and DB immutability/balance guards. Keep source-managed reversal blocked outside its owner. Publish lifecycle events through existing transactional publisher.
- [x] **4. Period controls slice:** migrate implementation to fiscal definitions plus ledger status, extend transitions/decision evidence and restricted-adjustment permissions. Retain old CLI verbs as compatible operations where meaningful; new future periods require explicit opening. Add deterministic post-versus-close tests across standalone/shared transactions.
- [x] **5. Dimensions slice:** deliver optional dimension/value/set maintenance, canonical set identity, ownership and activation validation, posting editor/read surfaces and report filters. Test historical display and reversal after deactivation.
- [x] **6. Balance/reporting slice:** add synchronous rebuildable projections with rebuild barrier/reconciliation, balance sheet/earnings treatment, income statement and bounded GL detail; expose shared authorized inquiries through CLI/API/UI and drill-through.
- [x] **7. General Accounting experience:** register real-data widgets and default workspace; complete canonical routes, unknown-ID tests, context propagation, setup guidance and documentation. Amend old costing plan to explicitly mark FIFO supersession without deleting arithmetic/history.
- [x] **8. Verification/review:** run the suites below, inspect migration SQL/diff and demo independent bookkeeping plus unchanged OTC/PTP/WMS behavior. Record results and known limitations. Do not start Phase 2 on this approval alone.

## Implementation evidence
Phase 1 is complete: the final full run passed 2,213 .NET tests across 28 projects plus 20 v23 Node tests. No development database changes or Phase 2 implementation. See `docs/fms-evolution-progress.md` for baseline results, the journal-writer/lock audit, deployment guard behavior and focused checks. Step 1 includes the additive financial setup definitions required by the explicit fixture helper; account/journal ownership and host surfaces remain Step 2.

## Verification
Commands below are for implementation after approval; none run during planning:
- Focused: `mise run test tests/DERP.GL.Tests`, then the Accounting, Migrations, CLI, Web, FunctionalDesign, DataLoader and relevant Onboarding/WMS projects via the same disposable-database wrapper.
- Full: `mise run test`; `mise run db:sql` to generate/review migration SQL; `git diff --check`. No runtime migration or reset of the development database. Use the repo's PostgreSQL 18 integration tests, not an in-memory/provider-portability substitute.

Required cases:
1. Fresh setup with no operational modules: create legal entity/books, calendar/year, explicitly open period, create accounts, post/reverse journals and produce all five report types. Missing setup fails clearly; conflicting onboarding binding is rejected without requiring onboarding to run.
2. Enforce one active entity/primary ledger, chart ownership, unsupported currency/basis, duplicate effect references, monetary limits/rounding, invalid/inactive account/dimension, cancelled/invalid journal and all period states. Authorization tests include ledger/resource reads, post/adjust/reverse/period actions and replay.
3. Immutability via domain/EF and deployment guards; original remains Posted and appears alongside reversal in reports. Same command replay is stable; conflicting content/actor and concurrent double reversal fail. Source-owned manual reversal is blocked.
4. Deterministic two-connection races: posting versus close in both orders; restricted/permanent-close; account/dimension deactivation versus posting; duplicate effects; draft edit versus post; balance rebuild versus posting; rollback after projection/event/receipt insert failure. Cover READ COMMITTED and SERIALIZABLE shared callers, not timing/sleep-based tests.
5. Projection equals direct posting sums after every successful commit, reversal and rebuild; failed rebuild changes nothing. Reports cover opening/movement/closing totals, zero activity, multiple fiscal years, signed/contra balances, earnings equity and identical date/dimension filters through drill-through.
6. Current AR invoice/payment, AP invoice/payment, standalone bill and purchase receipt retain all-or-nothing GL/document/Stock/evidence/event effects, stable replay and reconciliations. WMS dispatch still preserves its documented stock/grant/commercial transaction guarantees. No duplicate purchase Inventory/GRNI journals.
7. Migration chain/idempotent SQL works on disposable fresh databases; populated legacy baseline is rejected before partial changes with actionable guidance. No historical migration edits, invented backfills or automatic resets. Explicit setup supports V23/starter/DataLoader and current test fixtures.
8. Web/CLI/API parity: antiforgery, stale versions, stable UUIDs, reasons, safe errors/JSON and unknown identities. Direct loads of setup/journal/statement/workspace routes work; disabled processes and hidden layouts never weaken financial invariants.

### Later end-to-end acceptance gate
After Phases 2–6, execute the supplied 100 × $25 purchase, 10 × $40 sale, 3% processor-fee scenario: inventory $2,250; AR/AP/GRNI/clearing zero; net cash movement −$2,112; income $138. Seed sufficient cash **with an explicit balanced opening funding journal** and compare cash movement separately from ending cash. Exercise duplicate delivery, receipt/issue reordering, missing mapping, closed period, worker crash/fenced retry, rollback and coordinated source reversals. Prove source → value → rule/mapping version → journal → statement trace, and certified close with delayed delivery. These are future integration gates, not claims that Phase 1 delivers inventory costing or cash settlement.
