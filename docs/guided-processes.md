# Guided processes: optional learning, independent execution

## Implemented: optional guides and document-attached walkthroughs

DERP has separate **business operations** and **guided process presentation**. A process can explain an operation; it is never required for that operation to exist.

| Layer | Implementation | Responsibility |
| --- | --- | --- |
| Subsystems | Existing OMS/PMS/WMS/IMS/FMS/MDM modules | Documents, persistence, domain capabilities and invariants |
| Business operations | `src/operations/DERP.SalesOperations`, `DERP.PurchasingOperations` | Existing atomic cross-module execution, authorization, validation, idempotency, decisions, postings and evidence |
| Guided processes | `src/processes/DERP.Processes`; host presentation adapters | Code-defined learning metadata, validated discovery, typed context/evaluation contracts, orientation and instructional widgets |

No subsystem or business operation references a guided process assembly. Warehouse execution still uses the sales operation's internal shared transaction/fulfillment boundary; Planning still uses the purchasing operation's reviewed conversion boundary. Those dependencies now point to operations rather than misleadingly named process assemblies.

### Compatibility and relocation

Execution source was relocated, not rewritten. `SalesAccounting`, `PurchasingAccounting`, their public DTOs and the `DERP.OrderToCash` / `DERP.ProcureToPay` namespaces remain source-compatible. Project/assembly identities are now `DERP.SalesOperations` / `DERP.PurchasingOperations`; compiled consumers must rebuild. Existing command IDs, decision graph IDs/versions, JSON command contracts, database schemas, transaction isolation/retry behavior and audit evidence are unchanged. There is no data migration or reset.

CLI, HTTP APIs, EDI, setup loaders, FDD and Web reference operation assemblies. The Web composition factory is `Operations/WebBusinessOperations.cs`; it constructs the existing coordinators and knows nothing about process sessions. Resource catalog owner metadata and module screen ownership use the new assembly identities.

Existing `/order-to-cash/...` and `/procure-to-pay/...` pages remain conventional operational interfaces, including order finance, invoices, receipts and payments. Their historical URLs do not make them optional wizard pages. Work queues, previews, decision failures, posting setup feedback, forms and authorization remain operational.

## Enablement

`src/hosts/DERP.Host/appsettings.yaml` defaults to:

```yaml
Processes:
  Enabled: false
  LearningMode: Assisted
```

Environment variables can override this with `Processes__Enabled=true` and `Processes__LearningMode=Assisted`. Presentation is resolved once per request; business commands never depend on it. No FDD business policy or durable business defaults are changed by these presentation switches.

- **Guided / Assisted:** process discovery, maps and instructional contributions are available when globally enabled. OTC/PTP have shared navigation-first walkthroughs. Embedded operation forms and different levels of instructional detail remain future work.
- **Independent:** suppresses process presentation even when globally enabled.
- **Disabled:** `/processes` and `/processes/{processKey}` return 404 before any subject lookup; its navigation entry, process drawers/scripts, workflow-hint partials and process widgets disappear. No process context is resolved, no process widget applicability/authorization/loader runs, and no process session is required.

Standard ERP teaching about required business controls, operation previews and terminal document summaries is not removed. Order next-action explanations are extracted into `OrderProcessHints`, shared by the walkthrough adapters and conventional pages using their already-loaded authorized facts. This pure presentation logic never approves or executes commands.

## Where to learn and start

Open **Documentation → Order to Cash (OTC)** or **Procure to Pay (PTP)**. They lead to independent reference pages at `/documentation/processes/order-to-cash` and `/documentation/processes/procure-to-pay`; `/documentation/processes` is the linked topic index. This read-only business process library remains available even when guided presentation is disabled or learning mode is Independent. It reuses the registered maps and objectives and resolves no business subjects.

Each process provides **Create sales order / Create purchase order** and **Open existing sales orders / Open existing purchase orders** links to the existing operational forms and workspaces. Expense bills have equivalent entry points. Opening a link neither creates a document nor starts a persisted learning session. The optional `/processes` learning area shares the same maps and entry points when enabled. OTC/PTP now provide **Start or resume guided walkthrough** links when enabled. RTR provides conceptual lessons and explicit capability limits, not return operations.

## Definitions, evaluation and discovery

`ProcessRegistry` is immutable, validated startup metadata. Definitions describe versions, objectives, lanes with explicit optional role identities, stages, transitions and optional steps. Validation checks keys, duplicates, references and bounded geometry. Cycles, alternatives and repeatable activities are allowed: transitions are not an execution gate.

`IGuidedProcess<TContext>` resolves authorized facts for a real `ProcessSubject` and evaluates steps without issuing commands. Register an implementation scoped and use the scoped `ProcessEvaluator<TContext>` to resolve/evaluate each subject once per request. Resolution errors, including denial, propagate rather than becoming fake progress. No authorization or entity context is cached across requests. Implementations must reuse authorized batched inquiries and avoid one query per step.

Readiness (`Available`, `Blocked`, `NotApplicable`, `Unavailable`) is separate from completion (`NotStarted`, `Partial`, `Completed`). Partial quantities, optional/repeated steps and multiple simultaneously available activities can be represented without a duplicate business lifecycle. Learning bookmarks and authoritative document state must remain distinct.

`GET /processes` discovers OTC/PTP/expense-bill orientation maps and the RTR learning definition, without loading business subjects. OTC/PTP and RTR lesson links use the shared walkthrough shell; only OTC/PTP have operational subject adapters. The shared diagram now derives rows/columns/canvas dimensions from its definition, uses explicit lane role metadata, supports backward/repeated edges and has process-owned notes. Current screen position is not a completed activity or a learning step. No generic BPM runtime was introduced.

## OTC/PTP walkthroughs

With guided presentation enabled:

- Open `/processes/order-to-cash` or `/processes/procure-to-pay`.
- Create an order through the existing form or attach by its exact business order number.
- Existing order, invoice, origin-linked cash and physical fulfillment/receiving screens provide **Continue guided walkthrough** links. They open a new tab to preserve unsaved operation-form input.
- Canonical step bookmarks use `/processes/{processKey}/steps/{stableStepKey}?subjectId={orderUuid}`. Reopen or refresh to resolve authorized current facts again; there is no persisted learning session.
- Select any lesson, including blocked/completed/optional activities. Previous/Next moves instructional focus only, never business state.
- Open the normal ERP screen for the selected activity. Wizard handlers implement no commands and create no business documents. Return afterward to refresh.

`SalesGuidedProcess` and `PurchasingGuidedProcess` implement typed context resolution/evaluation over existing authorized lineage, fulfillment, credit/funding, finance and lifecycle previews. Each projection is read once per request, sequentially; `ProcessEvaluator.Context` and `Evaluate` share the same request-local context. No step performs its own query. Denied order reads occur before the root entity query; related-document reads retain their operation-owned permission checks. Journal links require explicit journal-read permission.

The shared shell consumes generic metrics, evidence and typed page destinations supplied by `IProcessWizardSource`. Order-specific presentation/routing is in `OrderWizardPresentation`, not the shell or process core; a future subject can provide its own adapter. It shows objectives, department ownership, lesson/map focus, current facts, expected effects, actual documents/journal references, advisory lifecycle previews and suggested next activity. `Screen("processes.walkthrough")` uses the existing diagnostics pipeline: one `context.resolve` span and central SQL counts, without retaining subject IDs or partner names in trace tags.

Progress is evaluated from authoritative records, never a duplicate lifecycle. Physical/billing/schedule measures count fully processed **lines**, not invalid sums of mixed item UOMs. Partially processed lines still produce Partial progress. Cash measures count only origin-linked, assigned or applied cash for this order, not unrelated partner cash; bounded cash lists cannot prove completion. Prepayment funding is distinct from application. Posted invoices may be settled before all commercial quantities are invoiced, and closed orders may still have open balances. Viewing accounting evidence never records a completed reconciliation/review.

Available is navigation readiness, **not command approval**: selection-specific stock, execution-policy, date, account, concurrency and permission checks remain in normal operation previews and execution. These current inquiries are not an as-of report or a transactionally frozen multi-inquiry snapshot.

## RTR: Return to Refund (learning definition only)

Dru explicitly chose the learning-definition scope. `/documentation/processes/return-to-refund` is always-readable reference; `/processes/return-to-refund` provides the shared lesson shell when guided presentation is enabled.

Seven lessons cover request, RMA authorization, receipt, inspection, disposition, customer credit and credit application/refund. The map includes credit without physical return as an alternative. Every operation is **Unavailable** with a capability explanation; there is no subject attachment, command destination, fake completion or invented return record. Registry validation rejects unavailable steps that advertise executable destinations.

Customer/supplier return business capabilities, credit memos, credit applications, refunds and replacements remain unimplemented. `ReturnOrder` still means returning an approval for correction, not merchandise return. Inventory valuation/COGS reversal must be designed before corresponding return accounting; no costing behavior is fabricated.

## Instructional screen region

The existing customer, vendor, item and warehouse composed screens declare `instructional`. Screens do not reference a specific process implementation. The existing screen composer and `<screen-region>` render it; an empty region emits no element or spacing (the developer grid can still identify an empty declared region).

Initial process-owned adapters in `DERP.Web/Processes/ProcessInstructionalWidgets.cs` contribute:

- `processes.otc.orientation` to customer detail.
- `processes.ptp.orientation` to vendor detail.

These use the **already-resolved typed screen context**, authorize the owning record, apply only to active masters, and load no additional business data. They are orientation examples, not order evaluators. Multiple processes can contribute to the same declared region. Other educational modules can also target `instructional` without becoming guided processes.

A process widget declares `ProcessKey`, the required `processes` feature, a supported `instructional` region and an optional cheap typed applicability predicate. Registry validation prevents process-owned widgets from being required business controls or missing the global feature gate. Feature rejection precedes applicability, authorization and loading. Normal widgets do not acquire a process dependency.

Widgets use existing typed/versioned configuration, role/global layouts and placement visibility. Each contribution can be independently hidden/reconfigured in the existing owning-record layout editor; `ShowObjectives` configures the initial orientation widgets. Saved layouts still replace code defaults, so old saved layouts do not silently acquire new instructional content. Disabling processes also suppresses process widgets retained in saved layouts.

### Diagnostics

Existing composition decisions include contribution identity, owning process, region, feature, placement and inclusion/exclusion reason. `widget.applicability` measures the cheap context predicate. Existing `context.resolve`, `widget.load`, `widget.render`, SQL command metrics and request-cache hit/miss metrics remain the only diagnostic pipeline. `process.key` is sanitized bounded metadata, not a business identifier. The developer toolbar displays the owning process. Disabled contributions record `FeatureDisabled` without context predicate, authorization, loading or rendering spans.

## Verification and next phases

Architecture tests inspect actual project references transitively. Framework tests cover immutable registration, definition errors, cycles/repeats, existing-subject attachment, request-local reuse, concurrent available activities, partial progress, authorization failure and disabled/Independent behavior. Composition tests cover multiple contributions, early exclusion, empty markup and ownership diagnostics. Real HTTP diagnostic tests verify orientation adds zero business queries and disabled instruction emits no region markup.

The existing complete browser purchase-to-pay and order-to-cash regression runs with the feature **both disabled and enabled**, including prepayment, partial applications, command replay, document closure and balanced retained journals. No learning persistence is introduced.

Still deferred:

- Embedded reusable operation forms and richer per-process/per-user learning preferences (the navigation-first shell is implemented).
- Optional learning sessions/events; no `processes` schema exists yet.
- Customer/supplier returns, credits, refunds and their independent business capabilities.
- Further learning library and subprocess composition.

See [implementation plan](../plans/guided-process-architecture.md). Do not claim those later capabilities from the walkthroughs or RTR lessons or add mandatory learning state to business transactions.
