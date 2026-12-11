# Durable EDI — increment 3 / final delivery report

## Delivery status

All three **bounded** increments are implemented. An operator can receive and inspect a real 005010 850,
resolve qualified partner/customer/item/location references without editing source, explicitly approve a fresh
review, create one Sales draft, navigate its lineage/history, associate unchanged retransmissions and inspect
changed-business-content conflicts. This is a PostgreSQL-backed operating foundation, not a finished enterprise
EDI platform or partner-guide certification claim.

Entry: `/edi` → `/edi/receive`. The [current workflow](edi-sales-order-import.md) is authoritative;
[the ACME shirt demonstration](edi-shirt-demo.md) provides reproducible setup and steps. Prior increment reports
remain historical. All changes remain uncommitted; no application database was migrated, only test databases.

## Increment 3 implementation

### Exact references and exception resolution

- Typed `Inbound850` retains every PO1 identifier pair plus header ST/BT identifiers/postal segments.
  `SellerItemNumber` remains a compatibility display field, not the sole business lookup rule.
- `PartnerReferenceOperations` provides authorized item/location list, detail and versioned save commands.
  Item qualifiers start at VP/BP/UP/VN. Qualified external identifiers preserve exact case/spaces and leading zeros.
  Explicit mappings override only their exact pair; unmapped VP retains exact internal-number compatibility.
  All known identifiers must agree, inactive mappings block, and unknown secondary pairs remain visible.
- Locations resolve to existing active customer-owned ship-to/bill-to addresses, including bill-to-only.
  Supplied postal instructions must agree; extra N2/repeated/unsupported delivery instructions block explicitly.
  A different N1 label remains a notice. No item, customer, address, conversion or fuzzy match is invented.
- Structured diagnostic context includes qualifier, external identifier, role and line number. Transaction UI links
  unknown references to contextual maintenance forms; saving returns to the source and requires a fresh preview.
- Explicit unresolved-partner selection verifies the configured agreement and retains actor/decision history.
  Known/processed relationships are never reassigned through this operation.
- Reference IDs/versions, resolved target IDs/versions and direct-VP provenance are included in retained preview/
  completion evidence. Mapping/address changes invalidate approval even when a newly explicit map selects the same item.

### PostgreSQL ownership and integrity

Migration **20261211195530_PartnerCrossReferences**, designer and snapshot add:

| Table | Key/invariant |
| --- | --- |
| `edi.partner_item_references` | Unique partner + qualifier + external identifier; restrictive existing ItemId FK |
| `edi.partner_location_references` | Unique partner + ST/BT role + qualifier + external identifier; composite customer/address FKs |

Both use existing entity audit/version conventions. Mapping identity is immutable, deletion is refused and
maintenance uses deactivation/CAS. Location customer identity is derived from enrollment, not accepted from a
client. PostgreSQL triggers additionally prevent cross-customer references and changing an established customer link.
The existing migration context order now runs Inventory before EDI for these FKs; Customers already precedes EDI.
Parent-partner locks fence reference updates/inserts during committing source resolution. Direct VP rows and final
item/address dependencies are locked; application semantics remain in .NET, durable invariants in PostgreSQL.

### Sales integration and backward compatibility

The **existing** `SalesAccounting.CreateImportedDraft` path accepts an optional neutral reviewed-address argument.
Sales validates active customer ownership/version and captures snapshots in its creation transaction; EDI does not
write Sales entities or patch delivery after creation. Original no-address signature/receipt serialization remains.
No tax/freight quote, approval, allocation, fulfillment, invoicing or posting is automatic.

Processor review version advances for changed interpretation. `850-business-v1` keeps its increment-2 shape for
no-address imports; a frozen old serializer/receipt test proves adoption without rewriting its request/actor.
Address identity/postal meaning enters fingerprints only when selected. Mapping audit versions bind review without
creating a new business PO identity. Previously processed raw instructions are compared early so a changed quantity/
price cannot be obscured by an unknown-reference prompt. Original deterministic partner/PO command identity,
legacy canonical-source proof and edited/cancelled-order protections remain intact.

The increment-2 transactional callback/gate/recovery design remains unchanged: successful draft/link/attempt/event
share Sales' commit; rollback cannot leave a successful EDI result; failed/abandoned attempts retain separate evidence.
There is no parallel creator, Sales→EDI dependency or distributed transaction coordinator.

### Operational UI and discovery

- `/edi`: composed semantic screen **edi.management.workspace**.
- `/edi/attention`: semantic screen **edi.management.attention**, including failed work.
- Partner-scoped item/location reference collection and optional-ID detail routes, with route-bound identity,
  optimistic forms, target-owner links and modified actor/time. Query strings are contextual prefill/return state only.
- Existing receive/inbox/document/transaction/history/Sales-source routes remain canonical; unknown identities 404.
  `/edi/upload` stays generic, unretained and view-only. `/edi/outbox` is an honest modeled-but-unpopulated view.
- **Nine** registered read-only composable widgets: receipts today (UTC), processed, attention, failed, unprocessed,
  volume by type, unresolved item exceptions, unresolved location exceptions and recent processing activity.
  Counts query actual committed data. Attention overlaps Failed; unresolved counts mean latest retained blocker,
  not every possible unresolved identifier. Recent/queue records retain resource authorization.
- **EDI Management** code-owned starter workspace uses existing navigation/Work as infrastructure. It is not an IAM
  role; layout/widget visibility never grants command rights. Request reads are shared using native widget infrastructure.
- Existing entity templates, record fields/settings, resources, HTTP/CLI surfaces, operations, permissions and module
  catalogs include the new references/queries. Enrollment FDD **v4** records reviewed intent only through the existing
  review-note binding. Versions 1–3 and their old answers are not silently modified/upgraded.

### Shared commands, permissions and events

New/extended application operations: reference Items/Item/SaveItem and Locations/Location/SaveLocation;
`EdiProcessingOperations.ResolvePartner`; `EdiWorkspaceOperations.Metrics/Attention/Recent`; the shared resolver and
existing Preview/Process/Retry carry current mapping/address decisions through every host.

New permissions: **ReadEdiReferences, MaintainEdiReferences, ResolveEdiTransaction, ReadEdiDashboard,
ReadEdiAttentionQueue, ReadEdiRecentActivity**, in addition to existing EDI and target-owner/Sales permissions.
ReadEdiDashboard deliberately grants company aggregate visibility; document/queue/recent/master reads remain separate.
The current development authorization is not production IAM or RLS.

CLI adds item-reference/location-reference list/save, explicit transaction resolve-partner, metrics and attention.
It retains operational receive/review/process/retry and independent codec utilities. CLI reference JSON was regenerated.
API `/api/oms/edi` exposes corresponding versioned mapping reads/PUTs, partner resolution, metrics, attention and activity,
with shared antiforgery, authorization and RFC 9457 failures. JSON requires explicit activation/version fields for maps.
There is no host-specific resolver or HTTP/session dependency in application processing.

No additional event types were invented. The existing receipt/processed/failed **Integration** CloudEvents remain
transactional, omit raw payloads and use the native publisher. Integration classification is required because the
platform rejects durable Domain-classified publication. No EDI consumers or automatic Quartz schedules are enabled.

## ACME demonstration and tests

`test-data/edi/acme-shirts-850.x12` contains three shirt lines, an external BP identifier unlike DERP's item number,
an exact VP fallback, a leading-zero UP identifier, ST `92/0042` and BT `92/BILL`. Tests create actual existing masters,
not synthetic dashboard rows, then exercise receive → unknown BP → save mapping → fresh review → addressed Draft →
order/source/history navigation → unchanged re-envelope association → changed quantity/price conflict. UI/API/CLI
adapters share the same company operations. Subtotal 357.00 reflects the actual three imported lines.

Latest verification:

| Check | Result |
| --- | --- |
| DERP.EdiIntegration.Tests (real PostgreSQL, all tests) | **83 passed** |
| Focused Web EDI/discovery/navigation/template/capability/workspace checks | **57 passed** |
| Web CLI-reference checks | **2 passed** |
| DERP.FunctionalDesign.Tests | **115 passed** |
| DERP.EDI.Tests (database-independent codec/profile utilities) | **38 passed** |
| DERP.EventManagement.Tests | **39 passed** |
| Focused CLI EDI/command-reference checks | **6 passed** |
| DERP.ModuleManagement.Tests | **16 passed, 1 existing unrelated failure** |
| EF pending-model check | No changes since the last migration |
| `git diff --check` | Clean |

The unrelated failure is PublicSurfaceCoverageTests reporting the already-missing declaration
`DERP.ProcureToPay.PurchasingAccounting.ReceivingInquiry(System.DateOnly)`. It was not suppressed or patched.
The full solution suite was not run. Existing Finance/CLI/Web nullable warnings remain; EF tools 10.0.10 warn about
runtime 10.0.15. Host tests/builds use `-p:UseRazorSourceGenerator=false` in this repository.

Coverage includes exact BP/UP/VN/VP behavior and case/spaces, inactive overrides, multiple-identifier conflicts,
unknown/unsupported references, location/customer ownership, postal contradictions, bill-to-only, stale new/changed
mapping and address reviews, absent-reference insert locking, denied permissions, route/query identity isolation,
retention/deactivation/FKs/customer-link guards, cross-company isolation, rollback/concurrency/uncertain processing,
legacy receipts, edited/cancelled duplicates, actual metrics and the three-host shirt scenario.

## Known limits and next useful work

- Business interpretation remains one original standalone 005010 850 / one group / 1–200 lines, exact stocking units,
  four-place values and bounded VP/BP/UP/VN plus header ST/BT references. Other sets/groups/versions remain retained,
  not operational. CUR/ITD/DTM/SAC, split/line-level destinations and unsupported postal/business instructions block.
- Retained old view-only delivery semantics or a missing original legacy source may conservatively conflict; no evidence
  is rewritten to force adoption. Re-review the existing order through Sales, not a bypass or forced recreation.
- Mapping rows have latest common audit/version stamps, not a separate general configuration-change ledger. Processing
  previews/completions retain used reference/target versions and source decisions; this is not administrator-proof storage.
- Lists/history/selectors are bounded, without full pagination; latest-blocker metrics are not exhaustive defect discovery.
- No outbound creation/delivery, transport credentials/network protocols, acknowledgments, arbitrary transforms, LLM mapping,
  automatic approvals or automatic scheduling. Future workers need explicit authority/approval and bounded fan-out because
  the business gate uses an additional local connection. Native bus/Quartz boundaries are ready, not enabled speculatively.
- Application databases still need explicit migration and deliberate company/partner/master setup. A next increment should
  choose one explicit partner guide/operational need (pagination, transport/acknowledgment or controlled worker execution),
  not claim a generic enterprise mapping/automation platform.
