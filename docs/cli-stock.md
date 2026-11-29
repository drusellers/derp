# Exercise Stock from the CLI

Warehouse/bin cutover: see [Warehouse management](warehouse-management.md) for explicit bin selection, allocation-required shipping, split-bin receiving and current CLI/HTTP payloads. Plan SO/PO lines by warehouse first. `ship` consumes grants; use `allocate-and-ship` for the atomic quick path. Quantities belong to bins, not facility UUIDs. An omitted CLI bin selects the designated default; invalid explicit bins never fall back.

Stock commands call the existing `StockOperations` posting boundary. They own
**quantities only**: no inventory valuation, GL, COGS, PO receipts, customer cash
receipts or sales shipment documents are created by standalone Stock commands.
Use `purchasing order receive` / `sales order ship` for those integrated workflows.

Use a migrated local development database and the existing connection/actor
conventions. No automatic database startup, migrations or seeding occurs. This is
trusted direct-database administration with an explicitly permissive local
authorizer; the actor is an audit label, not authentication.

```sh
export ConnectionStrings__Derp='Host=localhost;Port=54329;Database=derp_test;Username=derp;Password=derp'
export DERP_ACTOR='dru'

# Reuse these masters if they already exist.
mise run cli -- item create --number WIDGET --name Widget --stocking-unit EA
mise run cli -- warehouse create --code MAIN --name 'Main stockroom'
mise run cli -- warehouse create --code OTHER --name 'Other stockroom'

mise run cli -- stock on-hand --item WIDGET --warehouse MAIN
```

## Receive, issue, transfer and adjust

Retain each UUID before submitting its new intention. After an ambiguous result,
retry the same UUID, request and actor; do not regenerate IDs.

```sh
RECEIVE_ID=$(uuidgen)
ISSUE_ID=$(uuidgen)
TRANSFER_ID=$(uuidgen)
ADJUSTMENT_ID=$(uuidgen)

mise run cli -- stock preview-receive --item WIDGET --warehouse MAIN --quantity 10 --date 2026-10-20 --reason 'Opening stock'
mise run cli -- stock receive --id "$RECEIVE_ID" --item WIDGET --warehouse MAIN --quantity 10 --date 2026-10-20 --reason 'Opening stock'
mise run cli -- stock issue --id "$ISSUE_ID" --item WIDGET --warehouse MAIN --quantity 3 --date 2026-10-20 --reason 'Consumed'
mise run cli -- stock preview-transfer --item WIDGET --from MAIN --to OTHER --quantity 2 --date 2026-10-20 --reason 'Move stock'
mise run cli -- stock transfer --id "$TRANSFER_ID" --item WIDGET --from MAIN --to OTHER --quantity 2 --date 2026-10-20 --reason 'Move stock'
mise run cli -- stock adjust --id "$ADJUSTMENT_ID" --item WIDGET --warehouse OTHER --delta -0.5 --date 2026-10-20 --reason 'Count correction'

mise run cli -- stock on-hand --item WIDGET --warehouse MAIN
mise run cli -- stock on-hand --item WIDGET --warehouse OTHER
```

Starting from zero, MAIN ends at 5 and OTHER at 1.5, in the item's stocking unit.
A transfer is **one indivisible movement**, not two independently posted legs.
`adjust --delta` is a signed change, **not a replacement physical count**. All
quantities fit numeric(19,4) without rounding; only adjustments permit negatives.
Zero, excess precision, insufficient stock, invalid shapes and same-warehouse
transfers are rejected. Reasons are required, trimmed and at most 200 characters.

`preview-issue` and `preview-adjust` accept the same business flags as their posting
commands. Previews need no actor or caller ID, write nothing and reserve nothing.
An ephemeral request ID satisfies the domain's request shape only; previews do not
replay prior commands. Unlike some process previews, Stock's current Explain method
takes short-lived item/warehouse locks to observe coherent availability. Execution
checks again. A successful preview predicts `posted`; it does not mean a document
was written. Blocked previews/commands emit the decision evaluation on stdout and
exit 2. Blocked commands retain no movement/evidence record.

Incoming quantities require active warehouses. Issues, outgoing transfers and
negative adjustments can drain inactive warehouses. Inactivation never erases stock
or history. A successful command immediately posts an immutable movement and its
retained evidence; there are no drafts, update/delete/unpost commands or linked
reversals. Corrections are explicit new movements with reasons.

## Inquiry and retained evidence

```sh
mise run cli -- stock movement list --item WIDGET --warehouse MAIN
mise run cli -- stock movement list --kind Transfer --from 2026-10-01 --to 2026-10-31 --limit 20 --offset 0 --json
mise run cli -- stock movement show "$RECEIVE_ID"
mise run cli -- stock movement evidence "$RECEIVE_ID" --json
```

- On-hand requires an existing item/warehouse (public keys, normalized by their
  modules) and includes **all posted business dates**. An existing pair with no
  movements is zero; a missing master exits 3. There is intentionally no `--as-of`:
  this is not historical availability or available-to-promise.
- Lists sort by business date then UUID, with limit 1–1000 (default 100) and
  nonnegative offset. Date filters are inclusive and select movement documents,
  not an as-of balance. WarehouseFacility filters match either side of a transfer. Inactive
  masters and movements generated by PO receiving/SO shipping remain visible.
- Movement UUID is also its command UUID. Show returns stored fields/audit metadata
  and raw JSON evidence. Evidence renders the retained JSON object without
  re-evaluating current facts. Its original PascalCase keys are preserved, including
  the graph ID/version, evaluation, item/warehouse label snapshots, unit and
  pre-movement balances. PostgreSQL jsonb may normalize whitespace/property order.
- Renaming/renumbering masters does not rewrite movement evidence. Lookups for new
  commands use current public keys; relationships target stable UUIDs. Reads need
  no actor. Unknown movement IDs exit 3.
- MovementDate is a business date, CreatedAt the actual posting timestamp.
  Back/future dating does not reconstruct daily availability or impose fiscal cutoffs.
- The workflow owns supported transactional retries and caller-ID idempotency.
  The CLI adds no retry layer. Same request/actor/UUID returns the retained movement;
  changed parameters or actor fail. Do not reuse IDs across Stock or integrated
  receiving/shipping intentions.

## Graphs and deferred work

```sh
mise run cli -- stock operations
mise run cli -- stock graph StockPosting
mise run cli -- stock graph Transfer --version 1 --json
```

All four stock operations use the same `StockPosting` graph. See
[decision-graph CLI](cli-decision-graphs.md) for offline process discovery and
versioned Mermaid/JSON export. Planning/purchasing scheduling extensions and item
measurement maintenance are deferred in [TODO.md](../TODO.md).
