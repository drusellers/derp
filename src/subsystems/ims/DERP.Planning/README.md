# DERP.Planning

Explainable shortage planning and explicit buyer-reviewed purchase proposals in C#.

- `ShortagePolicy.Calculate`: pure deterministic pooled-supply netting and calendar-day supplier cutoffs. `PlanningSupplyKind` types supply/coverage sources; `UnassignedPlanningKind` distinguishes missing demand/supply destinations. Both retain existing string names in JSON evidence and APIs. Supply ties remain ordered by ordinal name, not enum value. `BulkRefreshOutcomes` names batch transport results; preview outcome IDs remain graph-defined strings.
- `PlanningOperations.PreviewShortages`: authorized current-snapshot preview for an item/warehouse, with incomplete-input issues and source/version evidence.
- `PurchaseProposalOperations`: persisted refresh, versioned previews/history, SO coverage, linked draft intent, buyer exceptions and atomic draft PO conversion.
- `InventoryPlanningInquiry`: batched, authorized read-only multi-scope snapshot and unassigned-input queue; real shortage stays distinct from linked-draft buying need.
- `AvailableToPromiseInquiry`: read-only REPEATABLE READ snapshot for the draft sales-order item picker. Three set-based reads cover warehouse status, posted stock and open commercial lines; authorize every contributing item/warehouse/order, not just the selected item. `AvailableToPromisePolicy` protects all outstanding accepted demand up front at each active warehouse and adds eligible incoming receipts by date. This is deliberately more conservative than need-date shortage netting; it never assumes a transfer, reservation or hypothetical replenishment. On-hand/on-order remain visible even when supply is ineligible; missing demand destinations withhold ATP. The UTC calendar day is captured once. See [ATP](../../../../docs/glossary.md#available-to-promise-atp).
- `BulkProposalRefresh`: fixed manifests delegate to independent existing preview/refresh commands, preserving partial results and child idempotency.
- `PlanningDbContext`: schema `planning` owns proposals, allocations, command receipts and scope concurrency fences. Apply deployment migrations first.
- API, Razor Pages and CLI share the same workflow. No reservations or automatic buying. The optional `planning.check-shortages` scheduled job only calls the existing read-only shortage preview; it never refreshes proposals or creates purchase orders.

## Scheduled shortage check

The module contributes `planning.check-shortages` with explicit item/warehouse UUIDs and a date offset of -365…365 days. The planning date comes from the scheduled occurrence in the schedule's time zone, not the retry/execution wall clock. It retains only completeness, shortage, demand/issue counts and policy version in the protected execution summary.

No enabled schedule is created automatically. Administrators must opt in to a schedule and enable `Scheduling:Features:planning-shortage-check`. The scheduler principal separately needs `scheduling.workers.run`, `ReadPlanning`, `ReadStock`, `ReadSupplierItems`, `ReadOrder`, `ReadPurchaseOrder` and `ReadVendor`; underlying operations still authorize each contributing resource. Company IDs, when supplied, must match the persisted local database binding. This remains a local learning database, not multi-company isolation.

See [fulfillment and planning](../../../../docs/fulfillment-and-planning.md) for the policy, APIs, transaction/authorization boundaries and legacy-data handling. See [purchase proposals](../../../../docs/purchase-proposals.md) for implemented rules, API/UI/CLI and limitations.

```bash
mise run test -- tests/DERP.Planning.Tests
mise run test -- tests/DERP.Accounting.Tests
```
