# DERP.Planning

Read-only, explainable shortage planning in C#.

- `ShortagePolicy.Calculate`: pure deterministic pooled-supply netting and calendar-day supplier cutoffs.
- `PlanningOperations.PreviewShortages`: authorized current-snapshot preview for an item/location, with incomplete-input issues and source/version evidence.
- No owned tables, persistent reservations, proposals, automatic POs, background processing or HTTP endpoints.

See [fulfillment and planning](../../../docs/fulfillment-and-planning.md) for the policy, APIs, transaction/authorization boundaries and legacy-data handling. [Purchasing proposals](../../../docs/po-proposals-next.md) are the next slice.

```bash
dotnet test tests/DERP.Planning.Tests
dotnet test tests/DERP.Accounting.Tests
```
