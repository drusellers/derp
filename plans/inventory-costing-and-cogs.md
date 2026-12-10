# Inventory costing and COGS

Status: **runtime direction superseded by FIFO** in [FMS evolution](fms-evolution.md). Only the historical pure moving-average arithmetic foundation is implemented; retain its code/tests and the design below as history, not the current implementation instruction. No FIFO runtime, valuation or COGS capability is implemented by Mature Ledger Phase 1. Cost Management requires its own later detailed approval.

## Historical moving-average proposal (superseded)

The remaining sections record the old proposal and its historical verification. Unchecked items below are not the current executable backlog; use [FMS evolution](fms-evolution.md) and a separately reviewed FIFO plan for future work.

- The former proposal selected perpetual moving average. **Financial pool granularity needs review after the warehouse/bin split**: do not reinterpret the retired generic location as a per-bin financial pool. Facility-level pools are a proposal, not runtime behavior. Bin quantity tracking and physical allocations do not implement valuation.
- Explicit reviewed opening valuation for existing quantity-only activity. Do not reconstruct invented receipt costs or rewrite history.
- A fresh database loaded from V23 is an alternative demonstration path, not authorization to reset the current database.
- The former proposal would have recorded costing method in the FDD and supported only moving average initially, with no editable method switch after activity. That method choice is superseded by FIFO; neither runtime is implemented.
- AR/AP aging follows this feature. Returns/RMA and subscriptions remain future work.

## Existing integration points

- `DERP.Stock` owns immutable quantity movements and serializes writers using item row locks in READ COMMITTED.
- `PurchaseReceiving.cs` already posts Dr Inventory / Cr ReceivedNotInvoiced. Use each retained receipt-line Amount as the incoming value, not an independently rounded total or catalog price. Never post the receipt asset twice.
- `SalesFulfillment.cs` posts Stock issues but no GL. Add Dr COGS / Cr Inventory in the same transaction as shipment, movements, cost evidence and command receipt. Billing and revenue recognition remain separate.
- `AccountingSession` and `PurchasingSession` enlist fresh contexts on the same transaction. Costing must use those transactions, not call standalone commands inside them.
- Stock CLI/Web paths and direct supported StockOperations calls currently allow quantity-only writes. Activation must prevent any of them from bypassing valuation.

## Costing rules

- Quantity is numeric(19,4), retained value is nonnegative numeric(19,2); derive average cost, never use a rounded displayed average as the costing source.
- Receipts add quantity and retained value. An explicit zero cost is valid; a missing cost is not zero. Inventory StandardPrice is a selling price and must never supply cost.
- Partial issues allocate `round(pool value * issue quantity / pool quantity, 2)` away from zero. Use exact scaled-integer arithmetic to avoid decimal product overflow and double rounding. Full depletion consumes the exact remaining value.
- Zero-value remaining stock is valid (free stock or penny allocation); zero quantity with nonzero value is invalid. No negative stock or value.
- Transfers allocate source value with the same issue rule, then add exactly that amount to the destination pool. No net company-wide value or GL effect with a single inventory control account.
- Negative adjustments and standalone issues expense the allocated value through an explicitly configured adjustment/consumption account, not automatically sales COGS. Positive adjustments and standalone receipts require explicit value and an offset account. Review the public command shape before exposing it.
- All valued effects retain quantity/value before and after, allocated value, method/version, movement/source links and accounting journal links. GL amounts are two decimals. Zero-valued effects retain evidence but do not require a zero-only journal.

## Persistence and ownership

Keep quantity ledger ownership in Stock. Introduce a dedicated inventory-costing capability under supply-chain with its own schema/context for immutable cost entries, pool concurrency/sequence, opening documents and activation evidence; keep orchestration separate from pure arithmetic. Do not make the item master own mutable financial balances.

Before integration, finalize the minimal dependency shape so every supported Stock writer participates without circular references between Stock, costing and process assemblies. One shared transaction-aware posting boundary must check activation and enforce quantity/value pairing; do not rely only on Web/CLI adapters. A cached pool balance, if used, is a rebuildable projection of immutable cost entries, never independent financial truth.

Serialize costing using the same item locks as quantity posting. Deterministically order multi-item/financial-pool locks. Read predecessor balances after acquiring locks. Preserve command replay before resolving current costs/configuration, resource authorization on replay/retry, bounded whole-command retries and atomic retained evidence.

## Chronology and opening valuation

Moving average is posting-sequence dependent. Initial proposed policy: after activation, reject accounting dates earlier than the latest costed date for each affected pool; same-day commands use retained posting sequence. Validate transfer dates against both pools. Document current physical-stock dates versus accounting dates; do not imply a retrospectively recomputed average or silently revalue prior shipments. Future-dated posting and as-of reporting need explicit consistent date validation before delivery.

Opening workflow must fence all quantity writers during review/apply, fingerprint exact current bin quantities and reviewed financial-pool rollups and existing Inventory GL balance, authorize review/apply, reject stale facts and retain idempotent evidence. Require complete coverage of existing nonzero pools and explicit entered values (including reviewed zero). Opening entries seed valuation only: do not create duplicate physical receipts.

Reconcile the entered opening total to the existing Inventory control-account balance. Any difference requires an explicit reviewed opening adjustment and offset account; never debit the entire opening value when historical PO receipts already debited Inventory. Preserve old journals/movements unchanged. Activation is atomic with opening entries, any approved delta journal and activation evidence. New empty companies can activate with an explicitly reviewed zero opening. Decide a clear cutover treatment for old/future-dated movements before shipping.

## Setup, FDD and interfaces

- Domain-owned setup: supported method, reviewed item/financial-pool scope (warehouse versus bin is not inferred), Inventory asset account, COGS expense account, adjustment/consumption and opening-offset accounts as applicable, activation/cutover state.
- Inventory account must agree with Purchasing's existing Inventory mapping. Validate active account types and distinct incompatible roles; prevent casual account/method changes once activity exists.
- Purpose-built setup/opening screens plus versioned FDD coverage following `docs/prompts/functional-design-questionnaire.md`. FDD records/reviews decisions and checks supported prerequisites; questionnaire completion must not claim that an opening was posted.
- Add Web and CLI valuation, cost-entry history, shipment cost links and as-of Inventory-to-GL reconciliation. HTTP business operations must use the same owner boundaries, not ledger CRUD.
- Keep operational COGS traceable to shipments. Do not present invoice revenue minus all shipments as realized matched gross margin when shipment and invoice quantities/dates differ; defer a margin report until its matching basis is explicit.
- Extend V23 setup and walkthrough with two differently priced purchases, partial shipment, transfer and stock adjustment. No implicit reset/seed.

## Historical implementation checklist (not authorization for runtime work)

- [x] Pure moving-average receipt/issue/transfer arithmetic and focused NUnit tests in existing Stock project (no runtime behavior change).
- [ ] Finalize transaction/dependency boundary and date/cutover rules; add costing persistence and migration snapshots/immutability protections.
- [ ] Add guarded setup, opening review/apply and activation; prohibit post-activation quantity-only bypasses at the shared writer boundary.
- [ ] Integrate PO receipt retained values without duplicate GL; integrate shipment COGS atomically with versioned decisions/previews/history.
- [ ] Integrate standalone receipts/issues/adjustments and value-preserving transfers; preserve legacy evidence/graph versions and canonical replay contracts.
- [ ] Add valuation/as-of reports, inventory reconciliation, linked shipment cost evidence, setup/opening and inquiry interfaces.
- [ ] Add FDD definition/bindings/prerequisites, demo data/walkthrough and glossary/module/route documentation.
- [ ] Run migration, concurrency, authorization, rollback and interface suites, followed by full repository checks.

## Verification so far

- `dotnet test tests/DERP.Stock.Tests --filter FullyQualifiedName~MovingAverageCostTests --no-restore`: 17 passed.
- No runtime posting behavior changed. No migrations, application-database writes or resets performed.

## Verification requirements

- Arithmetic: mixed costs, fractional quantities, rounding ties, exact full depletion, free stock, precision/range boundaries, no decimal intermediate overflow, transfer value conservation.
- Integration: receipt/issue/adjustment/transfer, concurrent withdrawal/receipt, deterministic multi-pool locks, stale opening/configuration, caller retry after cost changes, unauthorized reads/writes, all-or-nothing GL/quantity/value/evidence rollback.
- Cutover: historical PO journals are not duplicated, no historical movement mutation, explicit zero openings, missing pool coverage, stale review, competing stock writer, approved delta reconciliation, no unexpected reset.
- Reporting: date boundaries, retained posting order, opening balance treatment, zero activity, manual GL differences, current/as-of consistency and permissions across linked resources.
- Deploy only through DERP.Migrations; actual migrations and idempotent SQL on disposable databases. Do not migrate or reset the review database without explicit direction.
