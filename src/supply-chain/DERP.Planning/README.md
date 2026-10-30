# DERP.Planning

Explainable shortage planning and explicit buyer-reviewed purchase proposals in C#.

- `ShortagePolicy.Calculate`: pure deterministic pooled-supply netting and calendar-day supplier cutoffs.
- `PlanningOperations.PreviewShortages`: authorized current-snapshot preview for an item/location, with incomplete-input issues and source/version evidence.
- `PurchaseProposalOperations`: persisted refresh, versioned previews/history, SO coverage, linked draft intent, buyer exceptions and atomic draft PO conversion.
- `InventoryPlanningInquiry`: batched, authorized read-only multi-scope snapshot and unassigned-input queue; real shortage stays distinct from linked-draft buying need.
- `BulkProposalRefresh`: fixed manifests delegate to independent existing preview/refresh commands, preserving partial results and child idempotency.
- `PlanningDbContext`: schema `planning` owns proposals, allocations, command receipts and scope concurrency fences. Apply deployment migrations first.
- API, Razor Pages and CLI share the same workflow. No reservations, automatic buying or background processing.

See [fulfillment and planning](../../../docs/fulfillment-and-planning.md) for the policy, APIs, transaction/authorization boundaries and legacy-data handling. See [purchase proposals](../../../docs/purchase-proposals.md) for implemented rules, API/UI/CLI and limitations.

```bash
mise run test -- tests/DERP.Planning.Tests
mise run test -- tests/DERP.Accounting.Tests
```
