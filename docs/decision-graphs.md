# Explainable business operations and decision graphs

Reusable implementation/review prompt: [reinforce the decision-graph pattern](prompts/decision-graph-pattern.md).

## Decision

DERP models business processing as **named commands over module-owned documents**, with explicit, versioned decision graphs for their workflow gates. The graph used to explain an operation is the graph used to evaluate it—not a separately maintained drawing.

This approach is inspired by [Liberator's decision graph](https://clojure-liberator.github.io/liberator/tutorial/decision-graph.html). Liberator makes the decisions leading to an HTTP response visible. DERP applies the idea to business operations: why can an order be accepted, why is posting blocked, and what can happen next?

The goal is **explainable business operations**, not a generic workflow designer. Prefer small typed C# definitions and module-specific facts. Do not introduce database-authored flowcharts, scripts, a message bus, or a generic orchestration engine merely to draw diagrams.

## Visualization goals

A person should be able to answer:

1. **What can happen?** Discover verbs, allowed paths, and document boundaries.
2. **Why can't I do this?** See the failed decision and its explanation, not just a disabled button.
3. **What would happen now?** Preview an operation against current facts without executing its effects.
4. **What actually happened?** Inspect the recorded path, actor, time, definition version, and retained evidence.
5. **Where did this document go?** Follow source-document links into invoices, receipts/applications, and journals.

These are complementary views, not one giant graph:

| View | Contents | Meaning |
| --- | --- | --- |
| Process/lifecycle map | Documents, durable states, verbs, module boundaries | Possible business flow |
| Operation decision graph | Named decisions and labeled branches to outcomes | Why one command is allowed, blocked, or rejected |
| Current evaluation overlay | Passed, failed, unknown, and not-evaluated decisions | A preview against current facts |
| Execution-history overlay | Recorded command outcomes and paths | What happened at the time, not a re-evaluation today |
| Document lineage | Actual source documents, downstream documents, applications, journal links | Provenance, not workflow state |

A future UI should show business-readable labels, yes/no edge labels, and selected-path highlighting. Do not rely on color alone. Distinguish an unvisited node from a failed node, and a dependency error from a business rejection. Show preview time and document version. Link a failed decision to a useful explanation; do not expose confidential credit, security, or accounting evidence to unauthorized users.

Mermaid is an initial export format, not the domain model. Consumers can render the neutral nodes/edges as SVG or an interactive pan/zoom graph later. There is no graphical UI or business HTTP API in this slice.

## Four separate concepts

### Durable document lifecycle

An order has a small lifecycle: `Draft`, `PendingApproval`, `Accepted`, `Rejected`, `Cancelled`, `Closed`. See [order approval](order-approvals.md) for the current human-review requirement.

- `CreateOrder` creates a draft.
- `AddOrderLine` and `ChangeOrderLine` edit drafts.
- `SubmitOrder` validates and freezes the draft in PendingApproval; invalid submissions remain Draft.
- `ApproveOrder` rechecks current policy and explicitly accepts the pending revision.
- `ReturnOrder` requires a reason and returns pending content for changes; `WithdrawOrder` returns it to Draft.
- `ReviseOrder` explicitly returns a rejected order to draft before editing.
- `CancelOrder` withdraws draft/rejected/accepted intent, provided no non-cancelled invoices or posted shipments exist.
- `CloseOrder` finishes an accepted order when all quantities have been posted to invoices and shipped, and no draft invoice remains. Payment is not required.

Submission now genuinely waits for human review, so PendingApproval is persisted. Earlier graph definitions retain their immediate accept/reject meaning for historical receipts. Self-approval is allowed; the shared Web development actor is not proof of a second reviewer.

### Decision outcome

These meanings must not collapse into one status:

- **Rejected:** business policy declined an otherwise valid submission; the order becomes rejected.
- **Blocked:** an operation's state or business preconditions do not hold; no business transition occurs.
- **Denied:** the actor lacks permission; do not disclose document details or prior command receipts.
- **Error/unknown:** evaluation could not establish the facts, for example a dependency failed. Never interpret this as acceptance or ordinary policy rejection.
- **Cancelled:** someone explicitly withdrew intent, with a reason.

Submission currently short-circuits at the first failed decision. Later nodes are `NotEvaluated`, not assumed passed/failed. If we later collect independent validation failures, represent that evaluation mode explicitly rather than pretending all nodes were traversed sequentially.

### Progress projections

Billing, fulfillment, and settlement are not all order lifecycle states. An accepted order may be partially invoiced while a posted invoice is partially settled.

Derive quantity progress from retained document lines. Draft invoices reserve quantities; posted invoices represent posted billing; cancelled drafts release reservations. Derive settlement from immutable receipt applications rather than mutable balance fields or an order `Paid` flag. Avoid combinatorial enums such as `AcceptedPartiallyInvoicedPartiallyPaid`.

### Document lineage

An order does not disappear into Receivables or GL. Each module retains its own documents and stable source references. One order may have several invoices, and an invoice may have several receipt applications. A receipt may pay several invoices.

Preparing an invoice has no accounting effect. Posting it atomically creates the receivable and its posted GL journal. Applying a receipt allocates settlement and creates no additional GL journal. There is no independently fallible “send posted invoice to GL” step in this single-database design.

## Implementation shape

### Contracts and definitions

`src/platform/DERP.Abstractions/BusinessOperations.cs` contains:

- `IOperationAuthorizer`: host-supplied, resource-aware permission checks, separate from auditing identity.
- `DecisionGraph`, `DecisionNode`, `DecisionOutcome`: neutral, versioned definitions with explicit branches.
- `DecisionEvaluation`, `DecisionStep`, `DecisionState`: execution/preview results. Evaluations stamp their actual `GraphId` and `DefinitionVersion`.
- `OperationPreview`: the common Sales/Purchasing inspection envelope, carrying `ResourceId`, `Version`, `EvaluatedAt`, `Operation`, graph identity/version and evaluation; `RelatedVersions` identifies additional documents for multi-document previews.
- `DecisionEvaluationException`: an unknown decision trace plus the underlying evaluator failure.

`SalesOrder.SubmissionGraph` lives with Sales acceptance behavior. `SalesAccounting.OrderGraph` and `OperationGraph` describe orchestration gates. `SalesAccounting.Operations` supplies discoverable verbs, source/target descriptions, effects, and graph definitions.

The branch structure drives both `Evaluate` and `ToMermaid`. Module-specific code supplies named typed facts. This is not an attempt to infer graphs from arbitrary `if` statements or reflect over application code.

Graphs describe workflow gates; constructors, entity invariants, database constraints, and concurrency protections remain essential. A graph is not a replacement for precision/range validation, referential integrity, balanced journals, or posted immutability. Request-shape errors and infrastructure failures need not be business outcome nodes.

### Facts, decisions, effects

Keep these stages distinct:

```text
Authorize the operation/resource
        ↓
Load current facts within the transaction
        ↓
Evaluate the named decision graph
        ↓
Apply permitted domain changes
        ↓
Persist documents and command receipt atomically
        ↓
Return outcome, trace, and document references
```

Decision predicates must not mutate documents, post journals, send email, reserve stock, or call unbounded scripts. Load facts explicitly and reuse them rather than performing repeated hidden reads inside each predicate. Typed, bounded dependencies are preferable to arbitrary context bags.

Current order and invoice previews share evaluation logic with execution. A preview is advisory: it does not reserve anything, grant permission, or guarantee later execution. Commands authorize and evaluate again in their own transaction. Dependency failures propagate as errors; they never silently become business rejections. Cancellation requests propagate rather than being converted into rejection traces.

Sales and Purchasing inspection returns `OperationPreview`. Read permission is required before disclosing the document. If a reader lacks command permission, return a `denied` evaluation at the first permission gate, with downstream nodes `NotEvaluated`; do not fetch protected downstream facts. Actual denied commands still throw before business effects/history. Secondary Stock/receipt/payment permissions are part of authorization, not ordinary business rejection.

`OrderActions` exposes current lifecycle choices in both flows. Receiving and vendor matching require selections/dates/invoice numbers, so use their dedicated parameterized previews rather than inventing facts for action discovery. Successful evaluations name the predicted business outcome (`received`, `prepared`, `posted`, etc.), not generic `ready`; the preview envelope distinguishes prediction from execution. Errors identify the exact verb. Preview, discovery and lineage queries use ordinary consistent reads, not command `FOR UPDATE` or posting-account `FOR SHARE` row locks. Keep those locks for execution.

### History, evidence, and retries

`sales.order_operations` retains order-related command receipts with:

- Stable caller command ID, verb, canonical request, and actor.
- Database-generated sequence for deterministic history order; timestamps alone may tie.
- Timestamp and before/after lifecycle states.
- Definition version, resulting order version, outcome, and decision trace.
- Customer/order-line identity, quantity, and price evidence snapshots.

Submission, revision, cancellation, close, creation, editing, scheduling, shipping, invoice preparation/posting, draft cancellation, and applications record order-related receipts. Receipt creation/posting also retain their existing document audit/posting metadata and are reached through application lineage; they do not currently have a separate persisted decision-receipt history.

Retried commands with the same ID must match the original request/actor; they return the original receipt, not a fresh evaluation. To try again after correcting facts, use a new command ID. Authorization is checked even on retries. Invoice preparation distinguishes “all remaining quantities” from an explicit selection and canonicalizes selection ordering/decimal formatting.

Business changes and their order command receipt commit together. A history-write failure rolls back the business change. Immutable receipts are not event sourcing: current documents remain the authoritative state model.

A recorded trace is not recomputed using today's customer/item master data. Preserve definition versions when changing rule meaning or branch structure; bump versions for semantic changes. New evidence derives its version from the evaluated definition and rejects missing/mismatched identity/version metadata; do not hardcode 1 or look up today's current definition when writing old evaluation evidence.

Both accounting boundaries support `OperationGraph(verb, version)`; omit the version for the current definition. Purchasing retains its original v1/v2 definitions and selects newer operation-specific versions as features evolve: standalone expense bill preparation v1, vendor invoice posting v4, vendor payment posting v3 and payment application v3. Receipt preparation retains v3 for freight/tax. Earlier definitions remain available verbatim for historical rendering. Sales remains version 1. Unknown versions throw; never silently render history against the current graph. Preserve the in-code archived definitions unchanged across deployments; these are versioned code definitions, not a database-configurable policy engine.

Legacy trace JSON may lack the newly stamped graph metadata. Its retained receipt `Operation` and `DefinitionVersion` remain the authoritative lookup keys; missing legacy fields must not cause history to be relabeled. No existing receipts or posted allocations are rewritten.

Denied operations throw before reading/disclosing business data and do not write order receipts. Invalid accounting operations return an `OperationBlockedException` with their trace, but failed accounting attempts are not currently persisted as receipts. Infrastructure failures roll back rather than leaving a misleading successful business receipt. Security/operational logging is a separate concern.

### Transactions and concurrency

`DERP.OrderToCash` and `DERP.ProcureToPay` coordinate fresh module contexts on one shared transaction, with the existing bounded whole-operation retry policy. Sales and non-receiving Purchasing operations use SERIALIZABLE; Purchasing receiving uses READ COMMITTED with explicit PO/Stock locks as explained in [purchase-to-pay](purchase-to-pay.md). Inspection does not take command row locks. Never retry one failed `SaveChanges` against stale tracked state.

Sales persistence guards freeze non-draft content, validate lifecycle transitions, retain non-draft orders, and touch the parent order's concurrency token on line edits. Receivables preserves cancelled invoices and freezes cancelled/posted content. Normal EF guards are application protections; raw SQL, bulk writes, or direct domain construction can bypass workflow checks and must not be exposed as business APIs.

Keep atomic posting: a posted invoice/receipt and its posted journal either both commit or neither commits. Keep existing source-key uniqueness and idempotency checks. A diagram does not provide locking or an atomicity guarantee by itself.

## Using the views

Given a configured `SalesAccounting` with an explicit `IOperationAuthorizer`:

```csharp
// Static definition: no document access or effects.
var operations = SalesAccounting.Operations;
var mermaid = SalesAccounting.OperationGraph("SubmitOrder").ToMermaid();

// Current facts: advisory, permission-filtered, and side-effect free.
var actions = await accounting.OrderActions(orderId);
var preview = await accounting.ExplainOrder(orderId, "SubmitOrder");
var billingPreview = await accounting.ExplainPreparation(orderId);
var postingPreview = await accounting.ExplainInvoice(invoiceId, "PostInvoice");

// Actual command: retain this caller-generated UUID for retries.
var result = await accounting.SubmitOrder(commandId, orderId);

// Actual history and document lineage; not another preview.
var history = await accounting.OrderHistory(orderId);
var lineage = await accounting.OrderLineage(orderId);
```

Current lineage reports current billing/settlement progress, not an accounting-date report; `Statement` and `Reconcile` remain the as-of accounting views. Lineage requires access to the linked invoices/receipts; reading an order must not implicitly grant visibility into all downstream accounting data.

Keep web exposure in the common PGRest/business-operation boundary. Do not implement transitions as unrestricted `PATCH status`, expose evaluator nodes as remote steps, or let a browser choose and execute private domain methods based on an old preview. The command owns branching and effects.

## Purchase-order adoption

Purchase orders now adopt the **pattern**, not Sales's states, rules, tables or accounting assumptions. See [purchase-to-pay](purchase-to-pay.md) for the implemented flow and boundaries.

The purchasing flow is:

```text
CreatePurchaseOrder → edit → SubmitPurchaseOrder → PendingApproval
                                  ├─ ApprovePurchaseOrder → Accepted
                                  ├─ ReturnPurchaseOrder → Rejected → RevisePurchaseOrder → Draft
                                  └─ WithdrawPurchaseOrder → Draft
Accepted PO → ReceivePurchaseOrder → PrepareVendorInvoice → PostVendorInvoice
                                                        └─ posted Payables + GL
RecordVendorPayment → PostVendorPayment → ApplyVendorPayment
```

These verbs are implemented by `PurchasingAccounting`. Physical receiving posts Stock and receipt-accrual GL atomically; vendor invoices match retained receipt quantities/costs. Full inventory costing remains deferred. Human order approval is implemented separately from physical receiving and invoice posting; see [order approval](order-approvals.md). Do not assume the untaxed service-sales accounting model applies.

Possible PO decisions include:

- Is the actor authorized to submit/approve this PO?
- Is the vendor active for new commitments?
- Are there valid lines and an agreed cost?
- Is approval required by spend/category policy?
- Is the requested receipt quantity within the remaining permitted quantity?
- Does a vendor bill satisfy the applicable order/receipt matching policy?

The adoption checklist remains:

1. Name intent-level verbs and define real document ownership first.
2. Keep PO lifecycle, receiving progress, billing progress, and settlement separate.
3. Define a small typed graph in the owning module with stable IDs and explicit outcomes.
4. Load bounded facts; separate decision evaluation from receiving/posting effects.
5. Reuse the definition for execution, previews, and graph export.
6. Persist versioned command receipts/evidence in Purchasing or Payables, not Sales tables.
7. Retain PO-line → receipt-line → vendor-bill-line → journal references as applicable.
8. Specify transaction, concurrency, request-idempotency, and authorization boundaries before wiring endpoints.
9. Add tests for each branch, preview non-mutation, historical evidence, retries, rollback, and competing commands.
10. Extract only the shared contracts/rendering/evaluation behavior demonstrated by both modules. Do not force all ERP workflows into one universal aggregate or status enum.

## Scope and follow-up

The subsequent [fulfillment/planning slice](fulfillment-and-planning.md) adds quantity-only shipments and separate mutable schedules. Close/Cancel now execute v2, retaining v1 definitions for old traces. It does not add inventory costing/COGS. The original Sales lifecycle slice did not add credit policy, fiscal-period rules, human approvals, a graphical UI, or HTTP business endpoints; subsequent slices add some of these capabilities, including explicit order approval. Purchasing now integrates physical receipts/Stock and receipt accruals as described separately. It does not add credit memos, posted reversals, or unapplication: **posted corrections remain prohibited until explicit linked corrective-document workflows exist**. Never implement those corrections by editing/deleting posted content or cancelling a posted invoice.

The lifecycle migration leaves pre-existing orders as drafts. It does not silently accept historical orders. Existing invoices remain retained; reconcile and explicitly transition legacy orders under an approved migration policy before attempting new billing. Apply migrations through the standalone runner; deployment migration tests cover both EF application and idempotent SQL.
