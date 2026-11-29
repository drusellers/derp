# Next slice: purchasing proposals

Status: implemented across domain, API, UI and CLI. See [purchase proposals](purchase-proposals.md) for behavior, migration, examples and deliberate limits.

Build on [the implemented planning slice](fulfillment-and-planning.md), not direct SO → PO creation.

## Intended flow

```text
Current shortage preview
    ↓ explicit planning run / refresh
Persisted purchase proposals with SO-line coverage links
    ↓ buyer review
Convert selected proposal quantities into draft PO lines
    ↓ existing Purchasing acceptance and receiving workflows
```

## Acceptance checklist

The implementation covers the following scope; consolidation is limited to one item/warehouse/vendor per conversion.

- [x] Planning owns proposal documents, with item/warehouse, quantities, need dates, supplier candidates, policy version and retained input evidence.
- [x] Refresh updates/supersedes uncommitted recommendations rather than appending duplicate buying intent on every run.
- [x] Source links retain how quantities cover one or several SO lines; one PO may cover several proposals.
- [x] Missing schedules/incomplete previews require explicit resolution before committing buying recommendations.
- [x] Revalidate current facts at refresh/conversion; the old preview is evidence, not a reservation.
- [x] Conversion is authorized and idempotent, with concurrent conversion/refresh protection and atomic PO/proposal linkage.
- [x] Draft POs converted from proposals must not cause duplicate suggestions merely because only accepted POs count as supply in the current preview. Define coverage for converted-but-unaccepted intent, and how rejection/cancellation releases it.
- [x] Buyer selects vendor and agreed purchase price; never use Inventory standard selling price as purchase cost.
- [x] Combine compatible proposals into PO lines/orders where policy permits, retaining their separate demand lineage.
- [x] Released/accepted POs remain immutable commercial commitments. Replanning produces buyer exceptions/change proposals, not silent edits.
- [x] Include previews, versioned execution evidence, retained prior definitions and document lineage.
- [x] Test cancellation, changed stock, partial coverage, concurrent buyers, crash/retry, stale proposals and duplicate coverage.

Start with explicit on-demand refresh and buyer conversion. Durable background replanning, release cutoffs, auto-buy policy, MOQ/pack sizes and advanced vendor selection can follow when the document behavior is proven.
