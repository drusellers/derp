# Next slice: purchasing proposals

Status: follow-on implementation after fulfillment, planning inputs and read-only shortage preview. Not implemented yet.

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

- [ ] Planning owns proposal documents, with item/location, quantities, need dates, supplier candidates, policy version and retained input evidence.
- [ ] Refresh updates/supersedes uncommitted recommendations rather than appending duplicate buying intent on every run.
- [ ] Source links retain how quantities cover one or several SO lines; one PO may cover several proposals.
- [ ] Missing schedules/incomplete previews require explicit resolution before committing buying recommendations.
- [ ] Revalidate current facts at refresh/conversion; the old preview is evidence, not a reservation.
- [ ] Conversion is authorized and idempotent, with concurrent conversion/refresh protection and atomic PO/proposal linkage.
- [ ] Draft POs converted from proposals must not cause duplicate suggestions merely because only accepted POs count as supply in the current preview. Define coverage for converted-but-unaccepted intent, and how rejection/cancellation releases it.
- [ ] Buyer selects vendor and agreed purchase price; never use Inventory standard selling price as purchase cost.
- [ ] Combine compatible proposals into PO lines/orders where policy permits, retaining their separate demand lineage.
- [ ] Released/accepted POs remain immutable commercial commitments. Replanning produces buyer exceptions/change proposals, not silent edits.
- [ ] Include previews, versioned execution evidence, retained prior definitions and document lineage.
- [ ] Test cancellation, changed stock, partial coverage, concurrent buyers, crash/retry, stale proposals and duplicate coverage.

Start with explicit on-demand refresh and buyer conversion. Durable background replanning, release cutoffs, auto-buy policy, MOQ/pack sizes and advanced vendor selection can follow when the document behavior is proven.
