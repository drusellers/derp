# Purchase proposals

See [vendor/item flat pricing](vendor-item-pricing.md) for required sourcing links, default/override semantics, preferred suppliers and demo-value review.

An explicit buyer workflow across the Planning domain, JSON operations, Razor Pages and CLI:

```text
Current shortage facts → explicit refresh → retained purchase recommendations
    → select vendor, quantity and agreed cost → atomic draft PO + logistics + demand linkage
    → existing Purchasing submission, acceptance, receiving and accounting
```

Apply the new Planning migration before using this feature: `mise run db:migrate`.
No startup migration, automatic buying, background replanning, stock reservation or GL posting is introduced.
The web host remains a **local dev/test workbench**, not authenticated production ERP access.

## Rules and persistence

`DERP.Planning.PurchaseProposalOperations` owns the workflow; `PlanningDbContext` owns schema `planning`:

- `purchase_proposals`: one item/warehouse/need-date recommendation, quantity, converted quantity, version,
  original input evidence, policy version, eligible suppliers and explicit SO-order/line coverage.
- `proposal_allocations`: immutable proposal → draft PO/line links, converted quantities and allocated SO demand.
- `proposal_operations`: ordered immutable command receipts, actor, canonical request, evaluated graph/version,
  retained planning evidence and original result. Superseded recommendations retain both refresh links.
- `proposal_scopes`: item/warehouse concurrency fence for refresh/conversion, not a stock balance or reservation.

Refresh re-nets **current** stock, remaining SO demand and accepted incoming POs using the existing shortage
policy. It supersedes prior recommendations, including partially converted remainders, rather than adding
another copy of buying intent. A new UUID is required for an intentional new refresh; reusing the original
UUID with the same request/actor returns its original receipt, even if later refreshes superseded its documents.
Missing schedules, overdue supply, no eligible supplier or inactive destination block committing recommendations;
resolve source data explicitly. Incomplete inquiry/preview remains readable.

### Converted intent and buyer exceptions

Ordinary shortage inquiry remains read-only and counts only real stock/accepted incoming POs. Proposal planning
also nets the **current quantities and schedules of linked draft PO lines** as `DraftPurchaseIntent`. These are
pending buying intent, not available stock. A partial conversion therefore suppresses only the corresponding
quantity. Accepted POs are counted by ordinary incoming supply exactly once. Rejected/cancelled POs release
intent on the next inquiry/refresh; revising a rejected PO to Draft reacquires pending intent. Converted
allocations remain immutable history; they are not reopened for conversion. Refresh creates replacement
recommendations when necessary.

Moved, overdue or unscheduled linked draft intent is flagged as incomplete instead of silently suggesting
replacement purchases. Excess draft or accepted supply appears as `ExcessBuyingIntent` buyer exceptions.
Accepted commercial terms are never changed by replanning. Buyer review, explicit cancellation/rescheduling
and the normal Purchasing lifecycle resolve exceptions; no automatic change orders are issued.

### Conversion

Conversion accepts 1–100 distinct versioned proposals from one item/warehouse scope, one buyer-selected eligible
vendor, an order date, selected quantities and **explicit agreed unit costs**. Costs are never taken from the
item's standard selling price. Four decimal places are supported; explicit zero cost is allowed. Full or partial
quantities may be selected. Compatible equal-need-date/equal-cost selections share a PO line; separate dates/costs
remain separate lines in one draft PO. Multi-item/warehouse/vendor consolidation is intentionally not implemented.

Within one SERIALIZABLE transaction, conversion rechecks completeness, active warehouse, eligible supplier,
proposal versions, remaining quantities, current SO-line shortages and need dates. It rejects stale/superseded
recommendations, changed demand dates, excess coverage and need dates before the planning/order date.
It creates a draft PO and schedules through an internal transaction-aware Purchasing boundary, then saves
allocation links, converted quantities and command evidence atomically. Purchasing retains its own creation
receipt. Receipt/evidence failure rolls everything back. No independently committed create/add/schedule steps.

Concurrent refresh/conversion touches the scope fence; PostgreSQL serialization/concurrency/unique conflicts
retry the **whole operation** with fresh contexts (at most four attempts). Same-command retries return the
original result, even after proposal versions change. Selection order and decimal scale do not change request
identity; changing request content or actor with a reused UUID conflicts. Authorization is checked on retries.
Deployment triggers retain original evidence, operations and links; application saves reject direct proposal CRUD.
Like other modules, direct SQL INSERT is not an authorized workflow API.

## UI

Open `/planning/proposals` from navigation or the home workspace:

1. Enter item number, warehouse code and current planning date.
2. Inspect completeness, real shortage, uncovered quantity after draft intent and buyer exceptions.
3. Preview refresh, then explicitly refresh recommendations.
4. Select one or more displayed recommendations, quantities, vendor number, PO date and agreed unit costs.
5. Preview conversion, then create the draft PO. Successful conversion redirects to its existing Purchasing screen.

Proposal details at `/planning/proposals/{id}` retain SO demand links, PO/line allocations, recorded decisions,
actors, command UUIDs and input evidence. Preview uses current facts; history uses recorded evidence, not a
re-evaluation. Forms preserve command UUIDs and submitted versions after validation errors or previews.
Inquiry is paged (50 rows). Refresh affects the entire selected item/warehouse scope, not just the displayed page.
Browser writes retain antiforgery. Codes, dates and amounts disable saved-profile autocomplete.

## API

All paths below are under `/api/ims/planning/proposals`. Successful responses use `data/meta/links`.
UUIDs identify domain resources; editable public keys are for UI/CLI lookup only.

| Method | Path | Inputs |
| --- | --- | --- |
| GET | `/` | `itemId`, `warehouseId`, optional `includeSuperseded=false`, `limit=100` (1–1000), `offset=0` |
| GET | `/preview` | `itemId`, `warehouseId`, `planningDate` → snapshot, intent-aware calculation, exceptions |
| GET | `/{id}` | Retained proposal, allocations and related command history |
| GET | `/graphs/{operation}` | `RefreshPurchaseProposals` or `ConvertPurchaseProposals`; optional `version=1` |
| POST | `/refresh/preview` | Refresh JSON → advisory `OperationPreview`; command ID may be empty |
| POST | `/refresh` | Refresh JSON → immutable result |
| POST | `/convert/preview` | Conversion JSON → advisory `OperationPreview` |
| POST | `/convert` | Conversion JSON → original command result and draft PO UUID |

Refresh request:

```json
{
  "commandId": "CALLER_UUID",
  "itemId": "ITEM_UUID",
  "warehouseId": "WAREHOUSE_UUID",
  "planningDate": "2026-10-20"
}
```

Conversion request (retain the same command ID for preview/execution/retry):

```json
{
  "commandId": "CALLER_UUID",
  "itemId": "ITEM_UUID",
  "warehouseId": "WAREHOUSE_UUID",
  "planningDate": "2026-10-20",
  "vendorId": "VENDOR_UUID",
  "orderDate": "2026-10-20",
  "selections": [
    { "proposalId": "PROPOSAL_UUID", "version": "CURRENT_VERSION_UUID", "quantity": 5, "unitCost": 3.25 }
  ]
}
```

`unitCost` must appear in JSON, including when zero. POSTs, including previews, require the antiforgery cookie
and `X-CSRF-TOKEN` header from `GET /api/antiforgery`. Example with real UUIDs in `refresh.json`:

```bash
base=http://localhost:5263
# Use an appropriately private cookie-file warehouse for your environment.
token=$(curl -fsS -c /tmp/derp-cookies "$base/api/antiforgery" | jq -r '.data.requestToken')
curl -fsS -b /tmp/derp-cookies -H "X-CSRF-TOKEN: $token" -H 'Content-Type: application/json' \
  -d @refresh.json "$base/api/ims/planning/proposals/refresh"
```

Blocked/denied previews return 200 with their decision outcome; previews reserve nothing.
Commands return Problem Details: 400 invalid input/antiforgery, 403 denied access, 404 missing detail,
409 blocked/stale/conflicting commands (with evaluation for blocked commands). Infrastructure errors remain 500s.
All operation responses are `no-store`. API root/schema advertise these operations.

## CLI

No GL mapping is required. Writes require `--actor`/`DERP_ACTOR`; this is an audit label, not authentication.
Use `mise run cli -- …` against the migrated worktree database, or direct CLI connection options.

```bash
planning proposals operations --json
planning proposals graph ConvertPurchaseProposals --version 1       # offline Mermaid; --json for definition
planning proposals preview --item WIDGET --warehouse MAIN --date 2026-10-20 --json
planning proposals preview-refresh --item WIDGET --warehouse MAIN --date 2026-10-20 --json
planning proposals refresh --item WIDGET --warehouse MAIN --date 2026-10-20 --command-id CALLER_UUID --actor buyer --json
planning proposals list --item WIDGET --warehouse MAIN --limit 100 --offset 0 --json
planning proposals list --item WIDGET --warehouse MAIN --include-superseded --json
planning proposals show PROPOSAL_UUID --json
planning proposals preview-convert --item WIDGET --warehouse MAIN --date 2026-10-20 \
  --vendor SUPPLY --order-date 2026-10-20 --command-id CALLER_UUID --file selections.json --json
planning proposals convert --item WIDGET --warehouse MAIN --date 2026-10-20 \
  --vendor SUPPLY --order-date 2026-10-20 --command-id CALLER_UUID --file selections.json --actor buyer --json
```

`selections.json` is the `selections` array shown above; `--file -` reads stdin. Keep proposal versions from list/show.
Blocked/denied previews and blocked commands exit 2; ordinary missing-key/usage conventions remain unchanged.

## Multi-scope refresh

The [inventory workbench](planning-interfaces.md#multi-scope-inventory-and-proposal-refresh) adds current-page multi-selection and an explicit preview/confirm flow. API/CLI accept fixed manifests of independent child refresh commands. Partial success is intentional; keep each child UUID for retries. Existing graphs, scope fences and receipts remain the execution boundary. Conversion remains single-scope and buyer-reviewed.

## Deliberate limits

No background engine, automatic buying, inferred purchase prices, MOQ/pack policy, stock reservation,
release cutoff, automatic PO changes, multi-scope consolidation or durable buyer change-order workflow.
Dates/warehouses are explicit; there is no invented historical logistics or accounting effect.
Tests cover API/web/CLI round-trips, partial and pooled coverage, retries, stale dates/stock/versions, permissions,
concurrent buyers/refresh, cancelled/rejected/revised/accepted intent, buyer exceptions, rollback and SQL retention.
