# Durable EDI — increment 2 implementation report

> Historical increment-2 report. See [increment 3 / final delivery](edi-increment-3-report.md)
> and the [current workflow](edi-sales-order-import.md) for completed reference resolution and workspace support.

## Delivery

Retained 005010 850 transactions now support explicit business preview, draft creation through Sales,
association of unchanged business retransmissions, retained processing history and source/order navigation.
**The full iteration is not complete:** cross-references, location resolution and the operational workspace
experience remain increment 3. See the [current workflow](edi-sales-order-import.md).

## Implementation and boundaries

- `IInboundEdiProcessor` and registered `Inbound850Processor` provide the initial code-owned boundary.
- `Inbound850Operations` remains the single resolver/validator. Its shared source-check seam now locks
  and re-resolves partner/customer/item dependencies inside the caller's actual PostgreSQL transaction.
- `SalesAccounting.CreateImportedDraft` is reused **without changing Sales implementation or receipts**.
  No second order-creation mechanism and no Sales → EDI dependency were introduced.
- `EdiProcessingOperations.Preview/Process/Retry` is shared by all hosts, independent of HTTP/session state.
  The explicitly supplied Sales operation follows the existing host convention, rather than inventing
  another financial-setup service.
- Existing typed 850/version/units/value restrictions remain. New review metadata covers partner,
  customer and item versions, original source identity, processor identity/version and resolved values.

### Processing and integrity

Preview is an authorized write, retaining evidence and an actor-bound 30-minute review. Processing requires
explicit confirmation and the fingerprint of that review. Stale, expired or other-actor approvals are rejected.
A stale command does not erase another reviewer's newer approval.

A PostgreSQL transaction-scoped advisory gate serializes the exact partner/PO business identity. A separate
short transaction commits Started attempt evidence. For new orders, source revalidation, EDI processed state,
result linkage, attempt completion and publication enlist in Sales' existing transaction. The outer gate holds
a lock only; there is no distributed business commit or transaction coordinator.

Failures roll back provisional success state and the processed event, then complete failure history separately.
Lost invocation recovery runs under the exclusive business gate and fences attempt UUID/state. Completed
attempts and processed transaction evidence are immutable. An uncertain/lost commit reply re-reads committed
state before recording failure; an unresolvable outcome reports `processing-outcome-unknown` for inspection.
No automatic retry, worker job, order approval, allocation, fulfillment, invoice or posting was enabled.

### Business identity and legacy receipts

The original deterministic partner/PO command UUID is unchanged. New durable imports use a versioned
business fingerprint excluding transport envelopes while retaining every meaningful body segment and
resolved customer/item/unit/value identity. Equivalent decimals and redundant trailing empty elements
normalize. Informational delivery/contact/reference changes still participate and conflict.

Unchanged retransmissions associate the existing order, even if edited or cancelled, without mutating Sales
or replaying another actor's Sales command. Changed content produces `business-content-conflict`.

Legacy canonical source hashes and command actor ownership are not rewritten. Initial legacy association
must prove the exact original canonical source plus original resolved request. An unproven changed envelope
remains a reviewable conflict. Associating the original first establishes the business fingerprint for later
unchanged re-envelopes. This is a deliberate compatibility limit, not a weaker hash comparison.

## Database changes

`src/hosts/DERP.Migrations/Migrations/Edi/20261211190157_ReviewedInboundProcessing.cs`:

- Adds `review_fingerprint`, `review_expires_at` and `reviewed_by` to `edi.transactions`.
- Adds review-state consistency checking and result-resource lookup indexing.
- Adds a PostgreSQL guard against modifying completed processed-transaction evidence.
- Updates the Edi model snapshot/designer. No new tables or parallel queue are introduced in this increment.

Only disposable test databases were migrated. Apply company migrations explicitly before using these operations.

## Operations, permissions and hosts

New module operations:

- `edi-integration.transactions.preview` — command; persists review evidence.
- `edi-integration.transactions.process` — command; explicit reviewed execution.
- `edi-integration.transactions.retry` — command; same fresh-review/confirmation rules.
- `edi-integration.documents.for-sales-order` — authorized source-link query.

New permissions: `PreviewEdiTransaction`, `ProcessEdiTransaction`, `ReadEdiOrderSources`. Existing partner,
customer, item and import permissions remain; new Sales creation still enforces Sales command permissions.

The transaction entity screen now displays the partner, interpreted data, customer, resolved lines, supported
units/prices, notices, diagnostics, review confirmation, attempts and resulting order. Canonical Sales records
link back through authorized source queries contributed by the host, not an EDI dependency in Sales.
Existing generic `/edi/upload` remains view-only.

CLI: `edi transaction preview <id>`, `process <id> --review <fingerprint> --confirm`, and equivalent `retry`.
Preview requires an actor because it persists evidence. Existing database-independent utilities are unchanged.
The generated CLI reference and resource discovery were updated.

API: POST `/api/oms/edi/transactions/{id}/preview`, `/process` and `/retry`; processing accepts
`{ "reviewFingerprint": "...", "confirmed": true }`. Shared antiforgery and authorization apply. Processing
errors use Problem Details with stable type/code; CLI and UI also expose stable diagnostic codes.
No operational widgets or new composed-layout framework were introduced; those remain increment 3.

## Events and architectural adjustment

Published through the existing native PostgreSQL CloudEvents publisher, with no raw source payload:

- `derp.edi.document-received.v1` — committed original receipt before parsing.
- `derp.edi.transaction-processed.v1` — committed creation/association, including the duplicate flag.
- `derp.edi.transaction-failed.v1` — committed failed/recovered-interrupted attempt and diagnostic code.

**All three are Integration-classified.** The existing platform explicitly prohibits durable publication of
Domain-classified contracts. This adapts the proposed receipt/failure classifications rather than changing
Event Management semantics. No events are consumed and EDI publishes no Sales-owned lifecycle events.

## Verification

- EDI integration suite: **62 passed**, including real PostgreSQL atomicity/concurrency tests.
- Focused EDI/resource/navigation/screen-template web suite: **44 passed**.
- Web CLI-reference tests: **2 passed**.
- Focused CLI EDI/reference tests: **6 passed**.
- Event Management suite: **39 passed**.
- Protocol EDI suite: **38 passed**.
- Module Management suite: **16 passed, 1 existing unrelated failure**, the missing public-surface declaration
  `DERP.ProcureToPay.PurchasingAccounting.ReceivingInquiry(System.DateOnly)`. It was not suppressed or patched
  as part of EDI work.
- Web/CLI builds succeeded; existing nullable warnings remain outside the new integration code.
- EF pending-model check: **no pending changes**. `git diff --check`: clean.

New tests exercise explicit confirmation, draft-only creation, bidirectional navigation, cross-host behavior,
new-envelope/identical retransmissions, changed business/delivery instructions, normalized decimal spellings,
concurrent processing, legacy receipt adoption and conservative conflicts, cancelled orders, partner/item
changes, commit-time source revalidation, actor-bound/expired reviews, rollback of state/link/event, transient
retry, abandoned attempt recovery, lost commit replies, processed evidence immutability and event payload safety.
Existing original-byte, malformed/unsupported, authorization and company-isolation tests continue to pass.

Web tests use the repository's current `-p:UseRazorSourceGenerator=false` compilation workaround. The entire
repository suite was not run; the listed checks are the executed scope.

## Remaining work / next increment

Implement increment 3: retain all supplied product identifier pairs; explicit VP/BP/UP/VN item mappings;
customer-owned ship-to/bill-to references and address ownership validation; versioned mapping maintenance;
explicit unknown/ambiguous partner resolution; actionable attention queues, persisted-data widgets and the
ACME shirt-business exception-resolution demonstration. These capabilities are not claimed complete.

Known limits: current item resolution still requires exact VP-to-item-number compatibility; addresses remain
manual and their original instructions are shown/retained, not applied. Lists/history/source links are bounded
without full pagination. Outbound creation and transport remain absent. The business gate and Sales execution
use an additional local connection: future Quartz fan-out must use bounded concurrency rather than exhausting
connection pools. No automatic worker processing is enabled.
