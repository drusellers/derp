# Planning interfaces

Shortage inquiry, PO scheduling/previews and vendor/item flat-price and lead-time maintenance are available through
CLI, JSON HTTP operations and Razor Pages. They use the Planning/Purchasing boundaries. The subsequent [purchase proposals](purchase-proposals.md)
workflow adds explicit persisted refresh and draft PO conversion through all three interfaces, with a new
Planning migration. No reservations, automatic buying or background engine.

## CLI

Run with `dotnet run --project src/hosts/DERP.CLI -- …`.
Configure `ConnectionStrings__Derp` (or `--connection`); writes require `--actor` or `DERP_ACTOR`.
Actor is an audit label, not authentication. These commands do not require GL posting-account mappings.
Help is offline. Add `--json` for the complete structured result.

```bash
planning shortages --item WIDGET --warehouse MAIN --date 2026-10-20 --json

purchasing supplier-item list --item WIDGET --limit 100 --offset 0 --json
purchasing supplier-item set --item WIDGET --vendor SUPPLY --lead-time-days 3 --unit-price 5 --vendor-item-number SUP-WIDGET --version 00000000-0000-0000-0000-000000000000 --actor buyer

purchasing order preview-schedule ORDER_UUID --line LINE_UUID --warehouse MAIN --expected-date 2026-10-23 --json
purchasing order schedule ORDER_UUID --line LINE_UUID --warehouse MAIN --expected-date 2026-10-23 --command-id COMMAND_UUID --actor buyer
```

Item/vendor numbers and warehouse codes are exact public-key lookups (normalized by their domain), not
ranked text search. Orders/lines/command IDs are stable UUIDs. Reuse a scheduling command UUID with the
same request and actor after an ambiguous response. Changed requests are rejected. Scheduling accepted
orders changes logistics only, not agreed quantities/costs.

Supplier links are natural-key audited upserts, not immutable command receipts. Lead times are 0–3650
calendar days. Vendor must be active when setting a link. Inquiry includes inactive vendors explicitly;
planning excludes them. List is ordered by vendor UUID, bounded to 1–1000 rows, default 100.

Incomplete shortage results remain successful inquiries: inspect `isComplete` and `issues`.
A blocked/denied scheduling preview exits 2 with its decision trace. Missing public keys exit 3.
Ordinary CLI usage/error/actor conventions are unchanged.

## HTTP operations

The existing common `data/meta/links` envelope is used for successful responses. These are explicit
business operation endpoints, **not** EF/entity CRUD or a full PostgREST query implementation.
Resource descriptions are discoverable at `GET /api/schema`, with entry links at `GET /api`.

| Method | Path | Inputs |
| --- | --- | --- |
| GET | `/api/ims/planning/shortages` | Required query: `itemId`, `warehouseId`, `planningDate` |
| GET | `/api/pms/purchasing/supplier-items` | Required `itemId`; optional `limit` (default 100), `offset` (default 0) |
| PUT | `/api/pms/purchasing/supplier-items/{vendorId}/{itemId}` | JSON: `{"leadTimeDays":3,"unitPrice":5,"vendorItemNumber":"SUP-WIDGET","isPreferred":false,"expectedVersion":"00000000-0000-0000-0000-000000000000"}` |
| POST | `/api/pms/purchasing/orders/{orderId}/lines/{lineId}/schedule/preview` | JSON: `{"warehouseId":"UUID","expectedDate":"2026-10-23"}` |
| POST | `/api/pms/purchasing/orders/{orderId}/lines/{lineId}/schedule` | Same JSON plus required `commandId` UUID |

HTTP uses UUIDs, not editable public numbers. Dates use `yyyy-MM-dd`.
Previews return the versioned `OperationPreview`; a blocked/denied preview is a successful advisory
response (200) whose evaluation contains that outcome. It does not mutate schedules or reserve stock.

These endpoints share an operation filter translating expected failures into Problem Details:
400 for malformed/invalid input, 403 for denied resource access, 404 for missing resources and 409 for
blocked commands/conflicts (including decision evaluation on blocked commands). Infrastructure failures
remain server errors. Responses use `Cache-Control: no-store` to avoid treating cached planning as current facts.

### Local dev/test safety and antiforgery

HTTP and browser operations require [local authentication](authentication.md) and use verified user UUIDs for audit. Authenticated business permissions remain permissive.
**Keep the host local; this is not production resource authorization.**
The domain authorizer is still consulted for planning facts, supplier reads and commands. A hidden related
document fails the inquiry rather than silently returning a partial, apparently complete plan.

Every PUT/POST above, including POST preview, requires antiforgery:
fetch `GET /api/antiforgery`, retain the cookie and send `data.requestToken` in `X-CSRF-TOKEN`.

```bash
base=http://localhost:5000 # substitute the host's actual listening URL
token=$(curl -fsS -c /tmp/derp-cookies "$base/api/antiforgery" | jq -r '.data.requestToken')
curl -fsS -b /tmp/derp-cookies -H "X-CSRF-TOKEN: $token" -H 'Content-Type: application/json' \
  -X PUT "$base/api/pms/purchasing/supplier-items/VENDOR_UUID/ITEM_UUID" -d '{"leadTimeDays":3,"unitPrice":5,"vendorItemNumber":"SUP-WIDGET","isPreferred":false,"expectedVersion":"00000000-0000-0000-0000-000000000000"}'
```

## Web UI

- `/inventory`: combined inventory and planning by optional item number/warehouse code. Omit both for company-wide visibility; select one for all warehouses/all items. Relevant pairs are the default; Options can include unused zero pairs on the inventory page. Inventory and unassigned-input lists paginate independently (50 rows).
- `/planning/shortages`: the same workbench in Exceptions mode, including incomplete/excess/unresolved buying intent as well as physical shortages. Exact item/warehouse links retain time-phased demand/coverage and snapshot evidence. All dates participate; planning date is not a through-date cutoff.
- `/procure-to-pay/supplier-items`: paged inquiry by item or vendor (50 rows), prefilled catalog edits and stale-save protection; see [vendor/item pricing](vendor-item-pricing.md).
  Inactive vendors remain visible but cannot be used for new setup updates.
- `/procure-to-pay/orders/{id}`: existing scheduling command plus **Preview line schedule (read-only)**,
  with graph/version and evaluated decisions; current schedules appear in Logistics.

The compact filter toolbar has searchable item/warehouse pickers, an Exceptions/All inventory view and **Apply filters**. Pickers suggest up to 20 authorized matches by code/number or name; exact public-key entry still works without JavaScript. Clearing either picker means all. Planning date defaults to today under Options; non-default dates and date errors expand Options. Unused zero pairs are not offered on the shortages page. Filter changes reset pagination, while paging and bulk forms retain the current selection/date.

Navigation and the home workspace link to planning. Writes remain antiforgery-protected forms.
Keep the command ID on validation/ambiguous-response retry; preview is not a guarantee of later execution.

## Multi-scope inventory and proposal refresh

`GET /api/ims/planning/inventory` requires `planningDate`; optional `itemId`, `warehouseId`, `exceptionsOnly=false`, `showAll=false`, `limit=50` (1–100), `offset=0` and `unassignedOffset=0` (0–10000). Results include exact pair and unassigned counts; off-page contributing facts are authorized before anything returns. Denial fails the inquiry, not just a row. Responses are read-only REPEATABLE READ snapshots with one evaluation time. Opening detail later evaluates fresh facts.

Physical shortage nets real on-hand and eligible dated accepted supply. **Buying need** additionally nets current linked draft PO intent; that intent is not physical stock or accepted incoming. Supply/demand column totals are descriptive: late supply can leave a shortage even when total incoming exceeds demand. No cross-item/unit totals or cross-warehouse pooling.

Unscheduled demand/accepted supply appears once per source line in a separate **Unassigned planning inputs** list, including items with no stock or known warehouse. With a warehouse filter, these inputs may affect the selected warehouse but are never allocated to it. Such inputs keep affected item scopes incomplete. Inactive warehouses remain visible.

CLI:
```bash
planning inventory --date 2026-10-20 --json
planning inventory --item WIDGET --date 2026-10-20 --json
planning inventory --warehouse MAIN --date 2026-10-20 --exceptions-only --json
planning proposals preview-refresh-bulk --file refresh-manifest.json --json
planning proposals refresh-bulk --file refresh-manifest.json --actor buyer --json
```

Bulk manifest is a JSON array of 1–100 distinct `ProposalRefresh` objects (`commandId`, `itemId`, `warehouseId`, `planningDate`). UUIDs must be nonempty; each child has its own command UUID. Preview uses `POST /api/ims/planning/proposals/refresh/bulk/preview`; execute uses `POST /api/ims/planning/proposals/refresh/bulk`. Both require antiforgery.

Browser selection is current-page only and previews before confirmation. Refresh replaces recommendations for each **entire scope**, including obsolete recommendations when current buying need is zero. It creates no POs. Each child is independently authorized/atomic/idempotent: valid scopes commit while blocked/denied/conflicting/missing scopes report their own outcomes. Replay the exact manifest/actor after ambiguous responses; intentional new refreshes need new child IDs. No batch receipt table is added.

Expected mixed business outcomes return HTTP 200 with per-row outcomes (CLI exit 2 if any scope is not refreshed). Infrastructure/cancellation interruption stops subsequent work: completed children remain committed, current child is unknown and remaining children unattempted. HTTP 500 Problem Details includes `partial`; CLI exit 1 includes error and partial outcomes. Neither implies rollback of completed scopes.

## Interpreting a shortage

The planning date anchors a **current snapshot**, not historical stock as of that date. All posted
movements participate in current on-hand. Stock is pooled by need date/warehouse without reservations.
Only unreceived accepted POs with eligible schedules supply incoming quantities; overdue receipts,
missing schedules and missing eligible suppliers surface as issues rather than invented coverage.
Supplier order-by dates use calendar days. Catalog price, vendor SKU and explicit preference are exposed without changing shortage math; preferred source is only a buyer-changeable UI default.

See [fulfillment and planning](fulfillment-and-planning.md) for netting and authorization semantics,
and [purchase proposals](purchase-proposals.md) for the implemented buyer-reviewed follow-on.
