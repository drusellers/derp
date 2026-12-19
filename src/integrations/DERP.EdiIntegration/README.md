# DERP.EdiIntegration

Durable, company-database EDI management with one operational inbound transaction: an explicitly reviewed
original X12 005010 850 creates a **draft** through existing Sales operations. Exact partner item/location
references, exception resolution, operational widgets and the ACME shirt demonstration are implemented.
This is not live transport, full implementation-guide certification or automatic business approval.

- [Operational workflow, identities, permissions and limitations](../../../docs/edi-sales-order-import.md)
- [ACME shirt demonstration](../../../docs/edi-shirt-demo.md)
- [Increment 3 / final implementation report](../../../docs/edi-increment-3-report.md)

## Boundaries

DERP.EDI owns dependency-free text/envelope validation and typed 850 interpretation, including all product
identifier pairs and ST/BT header data. Integration owns PostgreSQL persistence, enrollment, reference
resolution, reviews, processing and EDI-owned events. Sales owns validation, draft creation, customer address
snapshots and lifecycle. Hosts adapt the same operations; Sales never depends on EDI or X12.

`Inbound850Processor` reuses `Inbound850Operations` and `SalesAccounting.CreateImportedDraft`. The existing
Sales import accepts optional neutral reviewed address identities/versions; Sales validates customer ownership
and captures snapshots inside its own transaction. Its original no-address receipt shape remains unchanged.
There is no second order-creation mechanism or patch-after-create delivery operation.

## Owned PostgreSQL data

| Table | Meaning |
| --- | --- |
| `edi.partners` | Audited/versioned customer/vendor agreement; immutable enrolled relationship |
| `edi.documents` | Exact original `bytea`, physical SHA-256 and receipt/envelope diagnostics |
| `edi.transactions` | Document/ordinal ST identity, review state, business fingerprint and result link |
| `edi.processing_attempts` | Numbered actor/key/version/outcome/JSONB evidence; completed attempts immutable |
| `edi.partner_item_references` | Exact partner + qualifier + external identifier → existing inventory item |
| `edi.partner_location_references` | Exact partner + role + qualifier + external identifier → customer address |

Original receipt evidence, transaction source identity and processed results are protected by PostgreSQL guards.
References cannot be deleted/reassigned; deactivate them. Item/address FKs are restrictive, addresses use composite
customer ownership keys and a partner-customer guard. Common entity audit/version stamps and optimistic CAS apply.
Migrations are additive and refuse evidence/configuration-discarding downgrade. Inventory/Customers migrate before
EDI. Runtime never migrates or seeds operating counts. No blob store or compression is introduced.

## Resolution and review

Every supplied product identifier is retained. Initial mappings support VP, BP, UP and VN. Explicit maps take
priority; only an unmapped VP can fall back to an exact DERP item number. Known pairs must agree, inactive maps
block, unknown secondary pairs stay visible, and at least one supported identifier must resolve. Case/spaces are
preserved, not fuzzily normalized. No item is created and no unit conversion is performed.

Header ST/BT identifiers resolve to existing active role-specific addresses of the enrolled customer. Supplied
postal instructions must agree; extra/conflicting delivery data blocks rather than disappearing. Ship-to-only,
bill-to-only and both roles are supported. No absent destination is guessed. Names/other informational details
remain retained and visible as notices/source data. Unsupported or split/line-level destinations stay blocked.

`PartnerReferenceOperations` owns authorized list/detail/save operations. Parent-partner locks fence reference
inserts/updates during committing review, including missing-map cases. Mapping/customer/item/address versions
participate in the source-bound, actor-bound 30-minute review. `ResolvePartner` only selects a previously unresolved
partner explicitly, validates the agreement and retains evidence; it cannot reassign a processed relationship.
Diagnostics carry stable code and optional qualifier/external identifier/role/line context for future guided tasks.
No LLM or script-driven mapping exists.

## Processing and identity

`EdiDocumentOperations.Receive/List/Get/GetTransaction/Inspect/ForSalesOrder` and
`EdiProcessingOperations.Preview/Process/Retry/ResolvePartner` are the shared company application boundary.
Receipt plus receipt event commit before decoding. Invalid/unsupported source is retained, not silently lost.
Preview resolves supported business inputs without creating orders. Confirmation creates or associates only a draft.

Physical receipts remain distinct; the original-byte hash identifies identical retransmissions. Envelope controls
are scoped lookup identity, never globally unique forever. Business identity preserves the original partner/exact-PO
command UUID. `850-business-v1` excludes transport controls/timestamps but includes meaningful source instructions,
resolved item identities and, when supplied, reviewed address identities/postal meaning. No-address hashes remain
compatible with increment 2. Mapping versions fence approval separately from business meaning.

The business advisory gate serializes duplicate processing. Started attempt evidence commits independently;
EDI successful state/result/history/event enlist in Sales' transaction. Failure rolls back all success effects,
then records failure history separately. Abandoned attempts are recovered/fenced under the gate, and uncertain
commit replies re-read state before declaring failure. There is no distributed transaction coordinator.

Unchanged retransmissions associate the original order without modifying edited/cancelled orders. Changed source
or resolved business meaning conflicts. Legacy canonical Sales receipts, actors and requests are not rewritten:
initial association must prove the exact original canonical source/resolved request. Unproven re-envelopes or old
view-only delivery imports with newly different address meaning conservatively conflict, never silently upgrade.

## Hosts, workspace and events

UI: `/edi` composed **EDI Management** workspace; `/edi/receive`, `/edi/inbox`, `/edi/outbox`, `/edi/attention`,
`/edi/documents/{id}`, `/edi/transactions/{id}` and partner-scoped item/location reference collection/detail routes.
Nine display widgets use persisted counts/volume/latest blockers/activity, sharing authorized request reads.
The existing `/edi/upload` remains a view-only generic inspector; the support guide is at `/documentation/edi/x12-document-support`.
Customer/Inventory/Address links go to existing master screens. Authorized Sales records link back to EDI sources.

CLI file utilities remain database independent. Operational commands include receive/inbox/document/transaction,
review/process/retry/resolve-partner, item-reference/location-reference list/save, attention and metrics. API parity
lives under `/api/oms/edi`, with shared authorization, antiforgery and RFC 9457 errors. No host has a second resolver.
FDD enrollment v4 records review-only partner/reference decisions; prior versions remain unchanged.

Existing Integration events: `derp.edi.document-received.v1`, `derp.edi.transaction-processed.v1`,
`derp.edi.transaction-failed.v1`. They commit with their facts, omit raw payloads and use the native CloudEvents
publisher. DERP prohibits durable Domain-classified publication, so these notifications are Integration classified.
No events are consumed, no Sales-owned events are emitted by EDI and no automatic Quartz processing is enabled.

## Enrollment and local catalog compatibility

Use /edi/partners for active customer/vendor enrollment. Role, customer/vendor links, uppercase unique code,
agreement bounds, audit/versioning and allowlist are maintained by PartnerOperations. Inactive profiles remain
retained. Portable profile export keeps the dependency-free DERP.EDI.TradingPartner JSON shape.

`/edi/partners/import` reads only server-owned `App_Data/edi/partners.json`: at most 1 MB / 200 enrollments,
explicit fingerprint review, atomic import as Unlinked, original UUID/provenance retained, no inferred matching,
file deletion or source rewrite. Identical unchanged imports skip; conflicting/edited/linked rows fail the batch.
Runtime/per-statement retries do not replay this explicit transaction. Configuration edits do not rewrite FDD history.

The host's current local development authorization remains permissive. Actor labels do not confer permission;
production resource policy, transport security and operational readiness are not claimed.

## Outbound demo and known limits

Purchasing/vendor previews remain read-only 005010 850 test output with fixed demo controls and T usage, even
for profiles configured P/I. They neither create retained outbound documents nor send them. Supported unit aliases
and agreed PO values remain unchanged; no addresses/currency/dates/terms are invented. **Do not send demo output.**

Typed inbound support is one original stand-alone 850, one group, 1–200 lines, exact stocking-unit quantities and
prices fitting four decimal places. CUR, ITD, DTM, SAC, extra N2/unsupported delivery terms, UOM conversions,
split destinations, arbitrary scripts, acknowledgments, AS2/SFTP/VAN and production scheduling remain unsupported.
Lists/history/selectors are bounded without full pagination. Unresolved exception counts describe latest retained
blockers, not a scan inferring every possible missing reference. Future worker fan-out must bound concurrency
because the business gate uses an additional local connection. See the workflow/report for all guarantees and checks.
