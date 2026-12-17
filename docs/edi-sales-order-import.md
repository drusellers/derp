# Durable customer EDI purchase orders → draft sales orders

The three bounded increments are implemented: durable receipt/inspection, explicitly reviewed 850 processing,
and exact item/location references with operational exception resolution. This is a working inbound channel,
not a certified implementation guide, live transport platform or automatic order approval workflow.

**Start at `/edi/receive`, not `/edi/upload`.** The generic upload viewer remains view-only and unretained.
See the [ACME shirt demonstration](edi-shirt-demo.md) for the complete receive → resolve → review → draft →
retransmit → conflict scenario, and the [implementation report](edi-increment-3-report.md) for verification.

## Setup and workflow

1. Apply company migrations through DERP.Migrations. EdiDbContext includes `DurableEdiDocuments`
   (`20261211183029`), `ReviewedInboundProcessing` (`20261211190157`) and `PartnerCrossReferences`
   (`20261211195530`). Inventory and Customers migrate before EDI because references use restrictive FKs.
   Runtime hosts never install extensions, migrate or seed operational metrics.
2. At `/edi/partners`, enroll an active customer-linked partner. Agree exact inbound ISA/GS identifiers,
   versions 00501 / 005010, usage and the 850 allowlist. Maintain existing items and customer-owned addresses
   through Inventory/Customers, not by inventing them while interpreting EDI.
3. Receive an original interchange (1–256,000 bytes). Exact `bytea`, SHA-256, source/filename, actor/time and
   receipt event commit before parsing. Invalid UTF-8 and malformed/unsupported X12 remain inspectable.
4. Open `/edi/inbox` → `/edi/documents/{id}` → `/edi/transactions/{id}`. The original-byte download and existing
   segment viewer preserve the source. Initial receipt diagnostics remain historical evidence; current
   resolutions and business status belong to the transaction and its immutable attempts.
5. Unknown/ambiguous trading partners require explicit selection and agreement validation, never guessing.
   Generate a processing preview. Stable structured diagnostics identify unknown items/locations and carry
   qualifier, external identifier, role and line number where applicable. The UI links to prefilled mapping forms.
6. Save the exact item/location reference to an existing target. Mapping UUID/identity is retained, updates use
   the expected version, and deactivation replaces deletion. Return to the transaction and generate a **fresh**
   preview. No source bytes are edited, no item/address is automatically created, and no order is created yet.
7. Review customer, PO/date, quantities, units, agreed prices, resolved customer addresses and all notices.
   Explicitly confirm the actor-bound 30-minute review. Creation uses the existing Sales import operation;
   unchanged business retransmissions associate the original order instead of modifying or recreating it.
8. Navigate to `/sales/orders/{id}` and back through authorized EDI source links. Review normal delivery/tax,
   payment, approval and fulfillment requirements separately. EDI creates **only a draft** and may capture reviewed
   addresses, but never calculates tax, quotes freight, approves, allocates, ships, invoices or posts it.
9. Inspect retained attempts. Failed/interrupted execution requires a fresh review and explicit retry.
   Changed business content creates a reviewable conflict, not an automatic Sales edit.

FDD `edi-partner-enrollment` **v4** documents partner, item and location decisions using the existing review-note
binding. It records reviewed intent only; it does not save mappings, attest to prerequisites or execute imports.
Versions 1–3 remain unchanged historical definitions and are not silently upgraded.

## Module ownership

- **DERP.EDI:** dependency-free text codec, envelope validation and bounded typed 850 interpretation. It retains
  every supplied PO1 product identifier pair and header ST/BT identifiers/address segments; it knows no ERP IDs.
- **DERP.EdiIntegration:** enrollment, evidence, exact references, resolution, review/processing, diagnostics and
  EDI-owned Integration events. `Inbound850Processor` delegates to the shared `Inbound850Operations` resolver.
- **Sales / OMS:** owns order validation, creation, snapshots and lifecycle. The existing `CreateImportedDraft`
  operation has a neutral optional reviewed-address overload; its original no-address signature/receipt format
  remain compatible. Sales has no X12 or EDI dependency.
- **Hosts:** UI/CLI/API and future worker adapters supply actor/authorization/company context and call these same
  application operations. There is no HTTP/session requirement in processing and no separate host-specific mapper.

## Documents, transactions and attempts

`edi.documents` is one physical receipt, including identical retransmissions, with immutable original bytes/hash,
receipt provenance and envelope metadata. SHA-256 includes BOM/line breaks; the physical hash is indexed, not
unique. Identical-receipt links are independently authorized and company-local.

`edi.transactions` is one ST/SE identity, unique by document UUID + 1-based ordinal. A valid interchange retains
all sets/groups even when only a single 850 can be interpreted. Partner/direction/ISA/GS/ST controls are indexed
lookup identity, **not globally unique forever**. Business reference/fingerprint, reviewed state and result links
are separate. Processed transaction evidence is immutable.

`edi.processing_attempts` retains numbered actor/processor/version/start/completion/outcome/JSONB evidence.
Completed attempts cannot be edited or deleted; at most one unfinished attempt exists per transaction. Inspection,
preview, partner resolution, rejected review, association, success, failure and recovered interruption remain visible.
PostgreSQL guards and restrictive FKs enforce retention beyond EF; archive/configuration downgrades refuse to
silently discard retained data. This is not tamper-proof storage against administrators able to alter/drop objects.

## Exact reference resolution

### Items — `edi.partner_item_references`

Identity: partner + qualifier + exact external identifier; UUID, target ItemId, active flag and common actor/time/
version stamps are retained. Initial mapped qualifiers are **VP, BP, UP, VN**. Identifiers preserve case and spaces;
only nonblank printable ASCII up to 48 characters is accepted. There is no fuzzy matching or item creation.

For every line:

1. Inspect **all** supplied pairs. An explicit mapping takes priority for its exact pair.
2. If no VP mapping exists, VP may match the exact DERP item number for compatibility. Other qualifiers never
   assume internal numbering. An inactive explicit mapping blocks processing and suppresses fallback.
3. All known references must resolve to the same item; otherwise report `conflicting-item-references`.
4. At least one supported pair must resolve. Unknown secondary identifiers remain visible as notices and retained
   typed/source data, but do not override a known unambiguous result. Unsupported-only qualifiers block processing.
5. Authorize/read the resolved item and require exact stocking-unit compatibility (M→MR, L→LT aliases only).
   Quantities/prices fit numeric(19,4) without rounding; there are no UOM conversions or standard-price substitutions.

Parent-partner locks fence mapping updates and absent-reference inserts during committing source validation.
Mapping and item versions participate in review integrity, including a newly added mapping resolving to the same item.

### Locations — `edi.partner_location_references`

Identity: partner + **ST/BT** role + qualifier + exact external identifier (nonblank printable ASCII, at most 80
characters). The qualifier is 1–2 uppercase alphanumeric characters, e.g. `92`. Role-specific ShipToId/BillToId and
CustomerId use composite restrictive FKs to the existing Customers address tables. A PostgreSQL guard additionally
requires the enrolled customer relationship; location ownership cannot be reassigned.

`N1*ST*ACME STORE 42*92*0042~` selects an existing customer ship-to through its mapping. BT similarly selects an
existing customer bill-to. The target must be active and belong to the linked customer. Absent locations remain
unselected; bill-to-only is supported without inventing a ship-to. Sales captures approved current snapshots and
versions atomically on creation. Later retransmissions never overwrite edited/cancelled orders or their snapshots.

One header ST and one header BT are supported, before PO1. Supplied N3/N4 postal instructions must agree exactly
with the reviewed customer address (an omitted N4 country uses the already-mapped address, not a new inferred
address). Extra N2 or repeated/unsupported postal instructions block as `conflicting-location-instructions` rather
than being discarded. A different N1 party label is retained and explicitly shown as a notice alongside the reviewed
master name. Line-level/split destinations are unsupported. Other party/contact/reference/description data remains
view-only, retained in source and included in business-content comparison.

## Review, duplicate identity and atomicity

Business identity is **partner UUID + exact customer PO**, using the original deterministic command UUID. PO case
is not folded. `850-business-v1` fingerprints all meaningful non-envelope segments plus resolved customer/item/unit/
value identities and, when selected, address identity/postal snapshots. Transport controls/timestamps and text layout
are excluded; equivalent decimal spellings and redundant trailing empty elements normalize. No-address hashes remain
byte-compatible with increment 2. Mapping/address audit versions fence review, not business-content identity by themselves.

The review binds transaction/document UUIDs, physical source hash, processor key/version, partner/customer/item/
mapping/address dependencies, resolved values, reviewer and expiry. Current dependencies are locked/re-resolved inside
Sales' committing transaction. A stale command cannot erase another reviewer's newer approval. No approval comes from
layout visibility, a guessed partner, a supplied serialized preview or an agent's assertion.

A transaction-scoped PostgreSQL advisory gate serializes the business PO. A short independent commit retains Started
attempt evidence. New draft, successful EDI state/result, completed attempt and processed event share Sales' existing
PostgreSQL transaction through the trusted source callback. The outer gate holds only a lock, not a second business
commit. Failure rolls back provisional success/link/event and completes failure history separately. Lost replies re-read
committed state before recording failure; uncertain outcomes require inspection, never blind recreation. Recovered
attempt UUID/state fencing prevents abandoned work from overwriting a newer attempt. No distributed coordinator exists.

Unchanged physical/business retransmissions associate the existing order after review, even after editing/cancellation.
Changed raw business instructions conflict before unresolved-master-data prompts can obscure an already processed PO;
changed resolved identities/postal meaning also conflict. Associations do not replay or rewrite another actor's Sales
command. Reprocessing an already processed transaction returns its authorized result without another success event.

**Legacy receipts:** original canonical hashes, actors and requests are never rewritten. Initial association must prove
that exact canonical source and original resolved request. Without the original, a changed envelope cannot prove that
unretained informational instructions were unchanged. Associate the exact original first when compatible, then later
unchanged envelopes can use its retained business fingerprint. Older view-only delivery imports may conservatively
conflict once current mappings would capture different address semantics; they are not silently upgraded or overwritten.

## Lifecycle and diagnostics

Envelope status is Received/Valid/Invalid. Malformed documents have document-level diagnostics, not invented ST rows.
Transaction states are Received, Validated (reserved), ReadyForReview, NeedsAttention, Processing, Processed, Failed,
Invalid (reserved) and Unsupported. Only application operations transition them; no status-edit endpoint exists.

Stable codes include `unknown-trading-partner`, `ambiguous-trading-partner`, `trading-partner-agreement-mismatch`,
`unsupported-transaction-set`, `unsupported-850-content`, `unsupported-item-qualifier`, `unknown-item-reference`,
`inactive-item-reference`, `conflicting-item-references`, `unknown-ship-to-reference`, `unknown-bill-to-reference`,
`conflicting-location-instructions`, `unit-of-measure-mismatch`, `duplicate-business-transaction`,
`business-content-conflict`, `stale-processing-review`, `processing-confirmation-required`, `processing-interrupted`,
`processing-attempt-superseded`, `transient-processing-failure`, `invalid-business-data`, `sales-operation-conflict`
and `processing-outcome-unknown`. Reference diagnostics carry structured qualifier/identifier/role/line context.
Explicit partner resolution applies only to unresolved transactions and retains actor/decision evidence; known/processed
relationships are not reassigned. Correct master data or integration configuration, not archived payloads.

## UI/workspace and authorization

`/edi` is semantic screen **edi.management.workspace**. The code-owned **EDI Management** starter workspace uses
existing navigation/Work as infrastructure, not an IAM role. Nine read-only registered widgets show committed data.
Two compact summary bars show today's receipts (UTC), processing states and reference exceptions. Recent processing
activity and transaction volume by type sit side by side when space permits. No synthetic data is seeded. Failed is
included in Needs attention; reference exception counts describe the latest retained blockers, not every possible missing
identifier in a document, and the same transaction can count in both exception totals.

- `/edi/receive`, `/edi/inbox`, `/edi/outbox`, `/edi/documents/{id}`, `/edi/transactions/{id}`.
- `/edi/attention` (semantic screen **edi.management.attention**).
- `/edi/partners/{partnerId}/item-references` and `.../item-references/{id}`.
- `/edi/partners/{partnerId}/location-references` and `.../location-references/{id}`.

Mapping links prefill contextual fields and return to the attached transaction; identity is selected by real path routes,
not query-string page selectors. Unknown identities return 404. Lists/selectors/history are bounded; full pagination is
not implemented. Outbound storage is modeled, but no outbound creation/delivery operation exists.

Permissions include ReceiveEdiDocument, ListEdiDocuments, ReadEdiDocument, ReadEdiTransaction, PreviewEdiTransaction,
ProcessEdiTransaction, ReadEdiOrderSources, ReadEdiReferences, MaintainEdiReferences, ResolveEdiTransaction,
ReadEdiDashboard, ReadEdiAttentionQueue and ReadEdiRecentActivity, plus existing partner/customer/item/address and Sales
command rights. ReadEdiDashboard explicitly permits company-wide counts; raw documents, recent/queue rows and target
masters retain independent resource checks. Company isolation uses the existing company database/DI context, not a new
RLS/production IAM claim. Widget visibility and navigation never grant business permissions.

## CLI and API

Database-independent utilities remain `edi read/write/validate/partner-validate`. Operational commands require explicit
company `--connection`/ConnectionStrings__Derp; writes including preview require `--actor`/DERP_ACTOR. The CLI is trusted
local administration: credentials confer access and actor is an audit label, not authentication.

```sh
derp edi receive order.x12
derp edi inbox list
derp edi document show <id>
derp edi transaction preview <id>
derp edi transaction process <id> --review <fingerprint> --confirm
derp edi transaction retry <id> --review <fresh-fingerprint> --confirm
derp edi transaction resolve-partner <id> --partner <partner-id> --confirm
derp edi item-reference list <partner-id>
derp edi item-reference save item-mapping.json
derp edi location-reference list <partner-id>
derp edi location-reference save location-mapping.json
derp edi attention list
derp edi metrics
```

Mapping save JSON uses SavePartnerItemReference (id, partnerId, qualifier, externalIdentifier, itemId, isActive,
expectedVersion) or SavePartnerLocationReference (id, partnerId, locationRole, qualifier, externalIdentifier, addressId,
isActive, expectedVersion). Generate a stable mapping UUID; use the empty version for creation and returned current
version for changes. Input `-` reads bounded JSON from stdin. Processing errors expose stable codes/reference context.

Equivalent operations under `/api/oms/edi`: POST `/documents` (base64 exact payload), GET documents/transactions,
POST document inspection, POST transaction preview/process/retry/resolve-partner, GET partner item/location-reference
collections/details, PUT each mapping's canonical `{id}` route, and GET `/metrics`, `/attention`, `/activity`. Mapping
request identities must match the route. Shared antiforgery and authorization apply. Processing errors use RFC 9457
Problem Details with stable code/reference extensions; missing resources 404, denied access 403, invalid confirmation
400, stale/conflicting review 409, transient/unknown outcome 503. No raw payloads or credentials are logged or put in events.

## Events and limits

Existing CloudEvents are `derp.edi.document-received.v1`, `derp.edi.transaction-processed.v1` and
`derp.edi.transaction-failed.v1`, all **Integration** classified because DERP prohibits durable Domain-classified
publication. Receipt/failure publish with their committed facts; success publishes in the shared business commit.
No events are consumed, and EDI never emits Sales-owned lifecycle events. No automatic Quartz job or new queueing
platform is enabled; future worker fan-out must bound concurrency because the business gate uses an additional connection.

Supported business import remains one original stand-alone 005010 850, 1–200 lines. Generic persistence retains other
sets/groups/versions without claiming they can become orders. CUR/ITD/DTM/SAC, UOM conversions, split delivery, arbitrary
transform scripts, certification, AS2/SFTP/VAN, acknowledgments, automatic approval/allocation and LLM mapping remain
out of scope. Unrepresentable instructions require clarification/corrected new receipt, never editing archived bytes.
