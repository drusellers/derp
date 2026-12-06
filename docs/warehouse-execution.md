# Warehouse management: execution

## Boundary

The ERP determines commercial demand; WMS manages physical execution; ledgers retain posted results.

| Owner | Authoritative records |
| --- | --- |
| Sales / Purchasing / future Manufacturing | Commercial commitments, accepted demand and commercial fulfillment/receipt results |
| Warehouse Management | Outbound preparation, picking work, confirmations, cartons, assignment and execution policy |
| Warehouse | Shared facilities, bins and immutable physical allocation history |
| Stock | Immutable physical receipts, issues, adjustments and balanced transfers |
| GL / financial modules | Financial postings, settlement and future inventory valuation |

WMS is first-class under `src/subsystems/wms/DERP.WarehouseManagement`, schema `wms`. Facilities/bins and allocation primitives remain in `DERP.Warehouse`, grouped with `DERP.Stock` and execution under WMS; the three modules retain their own schemas and authority. There is no duplicate item master, stock balance or commercial order. Capability folders/assemblies can be extracted when complexity warrants; eleven empty assemblies are not a prerequisite.

The first integration reuses the existing internal OrderToCash transaction session and immutable fulfillment posting boundary. WMS owns its commands and dispatch transaction; `SalesAccounting.ShipInTransaction` rechecks accepted demand, credit, authorization and stock in that transaction. Sales/Stock do not reference WMS. A nullable allocation WorkId identifies the execution owner without copying WMS state into Sales.

## Outbound lifecycle

`Draft → Released → InProgress → Ready → Dispatched`

- Create from existing allocations for **one accepted sales order and one warehouse**. Partial quantities are supported. Creating work atomically replaces selected reservations with work-owned grants; it moves no stock.
- Release exposes picking work in the worker queue.
- Claim an unassigned ticket or explicitly assign it with separate permission; start the assigned ticket before confirmations. Worker labels follow the current actor convention, not a new IAM authentication system.
- Confirm partial picks, unpicks or shortages with a business date and reason.
- Complete preparation and mark ready. Directed work must account for every planned unit as picked or shorted. At least one unit must ship.
- Dispatch atomically records the immutable Sales shipment, allocation consumption, Stock issues, WMS status and receipts.
- Reopen ready work before editing it.
- Cancel before dispatch only after unpacking and unpicking. Cancellation returns reservations to the order as **unclaimed allocations**; release those separately if demand is cancelled.
- Dispatch cannot be cancelled or edited here. A future return/correction workflow must post explicit compensating documents; no reverse-logistics implementation is implied.

Document UUIDs are stable identities; OUT and PICK numbers are generated public labels. Item number, description and stocking unit are retained on work lines.

A PickTicket owns picking assignment/status. It is not a universal task aggregate. Future putaway/counting tasks should share release/claim/start/confirmation/exception, versioning, authorization and idempotency conventions while retaining their own business models. The work queue is a projection, not another owner of task state.

## Protected staging

A pick transfers quantity from the source bin to an explicitly chosen different staging bin in the same warehouse. Total warehouse on-hand does not change. Stock remains on-hand until dispatch.

The Stock-owned internal allocated-transfer boundary:

1. Locks the item using the same deterministic item-lock convention as all withdrawals.
2. Validates the exact work-owned source grant and quantity.
3. Appends a source reservation release.
4. Posts a balanced Stock transfer using normal destination/availability rules.
5. Appends the replacement reservation in staging.

All steps and their command/confirmation evidence commit in **one transaction**. No other supported withdrawal sees an unprotected gap. There is no public reservation-bypass flag.

Unpick performs the reverse protected transfer to the line's original source bin; unpack first. Inactive source bins can be drained, but destinations must be active. A shortage moves no stock: it returns the unpicked reservation to the order, retaining the short reason. This is a work exception, **not** a count correction or assertion that stock is missing. Reconcile physical discrepancies separately.

Shipment decision graphs retain prior versions; ShipOrder v4 and AllocateAndShip v2 add an explicit warehouse-execution policy check with actionable recovery guidance. Direct shipping filters out work-owned grants; ordinary release cannot release them. Quick allocate-and-ship still protects existing grants and respects required controls. Planning must not subtract both allocations and the same commercial demand.

## Cartons and packing slips

Cartons have stable UUIDs and shipment-scoped unique labels. Contents refer to exact shipment lines, including split source-bin lines. Quantities cannot exceed picked quantities (or planned quantities when picking is not required). Packing is descriptive: it posts no Stock movement and creates no balance.

Set a carton's total line quantity; zero removes that content. Closed cartons must be reopened before changes. Nonempty cartons must be closed before readiness, and required packing must cover every executable unit. Unused empty cartons are retained but omitted from the printable packing slip. Cartons can contain multiple lines and a line can span cartons. Printable packing slips use retained work item descriptions/units and carton contents. They explicitly distinguish preparation from dispatched fulfillment; no carrier label, tracking number or carrier acceptance is implied.

## Independent policies and teaching presets

Each warehouse independently stores `RequirePicking` and `RequirePacking` on its versioned master. They default false, preserving existing direct execution. `WarehouseExecutionOperations.SetPolicy` is the authorized, audited, retry-safe maintenance boundary; UI, API and CLI use it. There are no environment overrides or numeric “level” setting.

A shipment may opt into stronger controls. Creation incorporates current required controls; requirements cannot be relaxed on existing work. Dispatch also checks current policy and blocks older work missing newly required controls. Unpack/unpick, cancel and recreate that work explicitly rather than silently changing its model.

| Teaching preset | Example flow | Status |
| --- | --- | --- |
| Direct execution | Receive → Store → Ship | Existing |
| Controlled inventory | Allocate → Ship | Existing |
| Directed work | Allocate → Pick → Ship | Implemented |
| Packing | Allocate → Pick → Pack → Ship, or Allocate → Pack → Ship | Implemented independently of picking |
| Coordinated execution | Wave → Pick → Pack → Ship | Future |
| Advanced warehouse | Directed putaway, replenishment and cycle counting | Future |

The `warehouse-execution` v1 FDD checks existing policy and an active owned staging example. Its answers write **no** policy/default/master/work. Mismatch blocks review; save policy explicitly, refresh and review a fresh fingerprint. The earlier `warehouse-setup` v1 is retained unchanged.

## Interfaces

### Web

- `/warehouse/work?warehouseId=<UUID>`: outbound queue, released/active picking queue, independent policy maintenance.
- Existing `/warehouse/orders/{orderId}`: allocation/direct shipping and a link to create managed outbound work.
- `/warehouse/orders/{orderId}/outbound/new`: select existing allocations and controls.
- `/warehouse/outbound/{id}`: release, claim/assign, start, confirm, pack, ready/reopen, cancel, dispatch and history.
- `/warehouse/outbound/{id}?packingSlip=true`: read-only printable packing slip.

These are development-host workflows, not a production scanner/authentication integration. Record links retain UUID routes and meaningful labels.

### HTTP

All responses use the standard API document envelope. Get antiforgery at `/api/antiforgery` and send `X-CSRF-TOKEN` for mutations.

- GET `/api/wms/warehouse/work?warehouseId=<UUID>&worker=<optional>&limit=100` (1–500).
- GET `/api/wms/warehouse/outbound/{id}`: shipment, pick ticket, outstanding work grants and immutable confirmations.
- POST `/api/wms/warehouse/outbound`: commandId, shipmentId, orderId, warehouseId, allocations [{grantId,quantity}], picking, packing, stagingBinId.
- POST `/api/wms/warehouse/outbound/{id}/{operation}`: release, claim, assign, start, confirm-pick, cartons, pack, close-carton, ready, reopen, cancel, dispatch.
- PUT `/api/wms/warehouse/warehouses/{id}/execution-policy`: commandId, expectedVersion, requirePicking, requirePacking.

All update requests carry commandId and expectedVersion. Confirmations also carry lineId, grantId, kind (0 Pick / 1 Unpick / 2 Short), quantity, date and reason. Packing carries cartonId, lineId and absolute quantity; close-carton carries cartonId and closed. Dispatch carries date and optional freightProvider. API resource discovery describes implemented capabilities without granting permission or CRUD.

### CLI

Use an explicit connection and write actor as for existing commands:

```bash
warehouse-work queue <warehouse-UUID> --json
warehouse-work outbound-queue <warehouse-UUID> --json
warehouse-work create <shipment-UUID> --id <command-UUID> --file create.json
warehouse-work get <shipment-UUID> --json
warehouse-work release <shipment-UUID> --id <command-UUID> --version <shipment-version>
warehouse-work claim <shipment-UUID> --id <command-UUID> --version <shipment-version>
warehouse-work start <shipment-UUID> --id <command-UUID> --version <shipment-version>
warehouse-work confirm-pick <shipment-UUID> --id <command-UUID> --version <shipment-version> --file confirmation.json
```

Other verbs: assign, add-carton, pack, close-carton, ready, reopen, cancel, dispatch, set-policy. JSON payloads match the business fields described above, but command UUID is supplied as `--id`, expected version as `--version`, and resource identity as the argument. Creation JSON omits shipmentId; policy JSON uses independent `picking` and `packing` booleans. Use `--file -` for stdin. Reads need no actor; writes require one. CLI is trusted direct-database administration, not authenticated warehouse-worker access.

## Integrity and deployment

Commands retain caller UUID/request/actor and result snapshots. Retrying the same command does not repeat effects; changed requests/actors cannot reuse the UUID. Successful retries return the current document, while the receipt retains the original result. Expected versions reject stale independent commands. HTTP/form retries must keep the original command ID and request after ambiguous responses.

Order locks protect commercial demand; item locks protect quantities/reservations. Dispatch retains the existing credit fence. Deadlocks/serialization failures retry the entire transaction with fresh contexts. Reads and commands authorize independently; work assignment and workspace roles are never authorization.

Normal EF writes must use the WMS boundary. PostgreSQL retains immutable commands/confirmations and protects dispatched headers/lines/tickets/cartons/contents, with cross-schema references to commercial results, stock and grants. Direct SQL INSERT is not an authorized workflow and can bypass business predicates; do not expose generic CRUD or end-user write credentials.

Review/apply additive migrations through the existing runner. No reset or data deletion is authorized. Migrations were exercised on isolated disposable test databases; do not infer they have been applied to your development/company database.

## Capability map

| Capability | Current scope |
| --- | --- |
| Warehouse management | Existing facilities/bins/defaults; zones deferred |
| Allocation management | Existing bin commitments; WMS work ownership and protected relocation added |
| Receiving | Existing direct split-bin PO receiving/accrual; separate inbound work deferred |
| Putaway | Future directed task type |
| Picking | Durable tickets, assignments, partial confirmations, unpick and shortages |
| Wave management | Future grouping/release coordination |
| Replenishment | Future forward-pick restocking tasks |
| Containerization | Shipment cartons/contents and printable packing slips; nesting/reuse deferred |
| Shipping | Independent preparation lifecycle and atomic dispatch; carrier integrations deferred |
| Inventory control | Existing adjustments; count work, holds and discrepancy reconciliation deferred |
| Work management | Picking-specific assignment/lifecycle plus bounded queues; future task types retain their own entities |

## Process map and remaining capabilities

| Process | Collaboration | Current boundary |
| --- | --- | --- |
| Inbound logistics | Receive → Inspect → Putaway | Existing direct PO receiving; separate inspection/putaway work deferred |
| Outbound logistics | Allocate → Pick → Pack → Dispatch | Implemented managed flow plus direct alternatives |
| Internal logistics | Replenish → Move → Transfer | Existing Stock transfers; protected pick/unpick transfers; replenishment tasks deferred |
| Inventory control | Count → Reconcile → Adjust | Existing adjustments; durable count assignments/holds/discrepancy workflow deferred |
| Reverse logistics | Return → Inspect → Disposition | Future; never simulated by editing dispatch history |

Zones, waves, automatic allocation/bin selection, directed putaway, automated replenishment, cycle-count assignments, inventory holds, reusable/nested containers, cross-order consolidation, carrier labels/tracking, lot/serial capture, scanner adapters, inventory costing and COGS are not implemented by this slice.
