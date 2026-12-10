# DERP.Stock

Quantity-only inventory ledger in PostgreSQL `stock.movements`. Inventory owns items and their stocking units; Warehouse owns facilities, bins and physical allocations; Stock owns posted quantity documents. See [warehouse management](../../../../docs/warehouse-management.md).

## Historical costing arithmetic (not integrated)

`MovingAverageCost` supplies pure receipt, issue and transfer calculations over a `CostPoolBalance` (quantity and retained monetary value). It allocates rounded issue value directly from retained pool value, consumes exact remaining value on full depletion, and carries source value unchanged into transfers. It does not persist anything or change Stock posting behavior: quantities remain unvalued at runtime.

The current runtime direction is **FIFO**, selected in [FMS evolution](../../../../plans/fms-evolution.md). Cost Management requires a later detailed plan/review, including financial valuation scope, source ordering and reviewed cutover without duplicate purchase accruals. No FIFO runtime or valuation is implemented. The [moving-average plan](../../../../plans/inventory-costing-and-cogs.md) is retained as superseded design history, not an implementation instruction; do not infer a warehouse/bin financial scope from physical quantity tracking.

## Operations

```csharp
// Supply a host-owned NpgsqlDataSource for the same database as the module contexts,
// an ICurrentActor, TimeProvider and explicit resource-aware IOperationAuthorizer.
// Host composition supplies the shared registered IEventPublisherFactory; never silently skip publication.
var stock = new StockOperations(dataSource, actor, TimeProvider.System, authorizer, eventPublishers);

// Keep caller-generated command IDs across retries; use a new ID for a new intent.
await stock.Receive(receiptId, itemId, mainId, 10m, date, "Opening stock");
await stock.Issue(issueId, itemId, mainId, 3m, date, "Consumed");
var quantity = await stock.OnHand(itemId, mainId); // 7

await stock.Transfer(transferId, itemId, mainId, otherId, 2m, date, "Move stock");
// MAIN = 5, OTHER = 2. Total remains 7.
await stock.Adjust(adjustmentId, itemId, otherId, -0.5m, date, "Count correction");
```

`Adjust` accepts a **signed delta**, not a replacement count. All quantities are in the item's one stocking unit; there are no conversions or integer-only EA rules. Zero, excess precision and out-of-range quantities are rejected without rounding. Quantities fit numeric(19,4); receipts, issues and transfers require positive values.

`AddDerpStock(options => options.ConnectionString = connectionString)` registers the audited read context and scoped StockOperations. The host must also register NpgsqlDataSource, IOperationAuthorizer and the shared IEventPublisherFactory (DERP.ApplicationComposition supplies the same module set for all hosts). Unconfigured new writes fail closed; read-only methods retain compatibility. Both must target the same database/permission model; no permissive default authorizer is provided. The supplied data source remains host-owned.

## Integration facts

The common writer atomically publishes received/issued/adjusted/transferred v1 facts, structured entity references and fan-out in its existing transaction. Command replay never duplicates or backfills legacy movement facts. Allocated shipment/staging and purchasing receipt writers pass their actual process references/correlation. Planning's consumer records advisory notices only for existing scopes; it never refreshes or posts accounting. See [Event Management](../../../../docs/event-management.md).

## CLI

`DERP.CLI stock` exposes current on-hand, paginated movement inquiry, retained JSON evidence, receipt/issue/adjustment/transfer posting and advisory previews. `stock operations` and `stock graph StockPosting [--version 1|2]` work offline; `--json` exports the structured graph instead of Mermaid. See the [Stock CLI walkthrough](../../../../docs/cli-stock.md) for `mise run cli -- ...` examples, caller-ID safety, inactive-warehouse behavior and quantity-only accounting boundaries. The CLI uses an explicit trusted-local permissive authorizer, not a module default or authenticated-user policy.

## Posting and on-hand

- Every successful command immediately creates one immutable posted document. No draft lifecycle, mutable balance field, editable posted quantity or deletion operation.
- Receipt: destination gains quantity. Issue: source loses quantity. Adjustment: destination changes by signed quantity.
- Transfer: one record carries distinct source/destination UUIDs and a single quantity. Both effects exist together; no intermediate in-transit stock or independently posted transfer legs.
- On-hand is the sum of incoming quantities minus outgoing quantities for an item/bin (warehouse totals are derived across bins). No rows means zero. It is **current posted on-hand across all business dates**, not an as-of report or available-to-promise quantity.
- MovementDate is a business date; CreatedAt is the actual UTC posting instant. Backdating does not reconstruct or validate historical daily availability. No fiscal cutoff, future-date restriction or valuation is implied.
- Negative on-hand and consumption of outstanding Warehouse allocations are rejected by the posting boundary, including issues, transfers and negative adjustments. Unallocated stock is physical on-hand minus outstanding grants, not available-to-promise.
- Incoming stock requires an active destination. Issues, outgoing transfers and negative adjustments can drain inactive warehouses. Deactivation does not erase stock or history.
- Cross-schema restricted FKs retain referenced items/warehouses. Codes/numbers are editable; relations use UUIDs.

## Decisions, authorization and history

Following [decision graphs](../../../../docs/decision-graphs.md), `PostingGraph` version 1 drives execution, `Explain(StockRequest)` and Mermaid export:

1. Item exists.
2. Required warehouses exist.
3. Any incoming warehouse is active.
4. Sufficient stock exists for any reduction.

`Explain` writes nothing and reserves nothing. It returns the evaluation time, item version and observed source/destination balances. Execution always checks again. A StockBlockedException exposes the failed/not-evaluated trace; denied operations throw before loading business facts. Invalid request shape and dependency failures remain errors, not business rejections.

The authorizer receives Receipt/Issue/Adjustment/Transfer plus the item and every affected warehouse UUID, including on retries. ReadStock protects on-hand and linked history resources; ReadStockHistory also checks the command UUID.

A movement is its own successful command receipt: caller UUID, canonical request fields, actor/time, unit snapshot, definition version and JSON evidence containing the evaluated path, item number/name/version, source/destination code/name and pre-movement balances. `History(commandId)` returns that record rather than re-evaluating today's masters. Blocked/denied attempts are not persisted as stock documents. Definition versions must be retained when semantics change.

## Transactions and concurrency

Each command uses fresh contexts, one connection and one PostgreSQL READ COMMITTED transaction. A command-ID advisory lock serializes duplicate requests; an item-row FOR UPDATE lock serializes all supported quantity writers for that item. Warehouse and bin rows are locked FOR SHARE in deterministic UUID order to stabilize incoming eligibility. Availability is read **after** the item lock, so a competing withdrawal sees committed predecessor movements instead of overspending a stale balance.

A successful receipt and its evidence commit together. Same ID/request/actor returns the original record; changed arguments or actor are rejected. Deadlocks/serialization failures retry the entire operation at most three times with fresh contexts, never a failed SaveChanges against stale tracked state. Coarse per-item locking deliberately favors clarity over warehouse-scale throughput.

## Persistence limits

Normal StockDbContext saves reject edits/deletes and inserts outside StockOperations. Deployment migrations additionally install a trigger rejecting UPDATE, DELETE and TRUNCATE of posted movements. PostgreSQL constraints enforce valid movement shape, quantities, code format, required fields and FKs.

**Direct INSERT is not a supported business operation:** SQL/bulk inserts can bypass authorization, availability locks, unit matching, audit stamping and decision evidence. Database numeric scale can round direct inputs. Restrict database credentials; do not expose ledger CRUD as PGRest business operations. A database owner can also disable triggers; these protections are not a security boundary against administrators.

Apply deployment migrations; EnsureCreated does not install custom triggers. `DERP.ProcureToPay.PurchasingAccounting` now integrates PO receipts through an internal transaction-aware posting boundary that preserves these rules and authorizations; purchase receipt, all movements, accrual journal and evidence share one READ COMMITTED transaction. See [purchase-to-pay](../../../../docs/purchase-to-pay.md). SalesAccounting also atomically integrates quantity-only SO shipments through the transaction-aware boundary; see [fulfillment and planning](../../../../docs/fulfillment-and-planning.md). Stock itself remains quantity-only: no fulfillment document ownership, lots/serials, costing, GL ownership, BOMs or reversals are included. Warehouse owns reservations; the trusted shipment issue consumes exact grants atomically. HTTP operation adapters call the same posting boundary, never ledger CRUD. Adjustments are explicit new count corrections with reasons, not edits to prior documents or a linked reversal workflow.

## Tests

```bash
dotnet test tests/DERP.Stock.Tests
dotnet test tests/DERP.Migrations.Tests
```

PostgreSQL tests create and drop only uniquely named `derp_stock_test_<uuid>` databases. Override host/login with DERP_STOCK_TEST_POSTGRES_CONNECTION_STRING; its database component is ignored. The login needs CREATE/DROP DATABASE permission. Tests apply actual migrations, including custom triggers, and cover concurrency, atomic failure, idempotency, authorization, evidence, migration down/up and legacy-unit backfill.
