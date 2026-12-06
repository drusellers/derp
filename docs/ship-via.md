# Ship Via

**Ship Via is Sales' delivery requirement, not a carrier.** Configure it at
`/settings/ship-via` (Setup → Ship Via). Operations owns which carrier services may
fulfill each requirement; carrier offerings remain at `/settings/freight`.

## Starter

| Ship Via ID | Name | Maximum transit | Allowed demo services |
| --- | --- | --- | --- |
| standard | Standard | 3 calendar days | one-day, two-day, three-day |
| two-day | Two Day | 2 calendar days | one-day, two-day |
| next-day | Next Day | 1 calendar day | one-day |

`standard` is the default. `mise run starter:v23` now runs carriers, Ship Via, then
tax after company setup, stock and addresses. For an already loaded company, run
`mise run starter:ship-via` after reviewing its replacement behavior. Both starters
save global settings unless `DERP_STARTER_ENVIRONMENT` explicitly selects a scope.
Reruns replace that scope's catalog/default, not orders or evidence. No migration
or database reset is needed for Ship Via: it uses existing configuration/evidence.

The v23 MAIN warehouse already has a demo postal origin. When exactly one addressed
active warehouse exists, Sales selects it as a presentation default if no origin is
configured; with several, choose explicitly or save delivery defaults. No hidden
warehouse or address is created.

## Routing v1

When saving a draft order's delivery, Sales selects Ship Via. The server filters to
active carriers and active allowed service IDs, with a known transit estimate no
longer than MaximumCalendarDays. It selects the lowest fixed USD per-order charge.
Ties prefer faster transit, then ordinal carrier ID and service ID. If no offering
qualifies, saving fails without changing delivery; unknown transit is not treated
as same-day. Configuration saves reject unknown service IDs, inactive defaults and
active requirements with no eligible offering.

This is automatic **demo-offering selection**, not live rate shopping. All days are
calendar days, including weekends. There is no holiday/cutoff model or guaranteed
arrival date. Carrier success-rate scoring is deferred until measured, attributable
performance data exists; no synthetic reliability percentages are configured.
There is no real carrier booking, label, tracking, carrier bill or payment.

The charge still follows the existing per-order freight/tax and split-invoice rules.
Saving delivery invalidates tax; explicitly recalculate it. Acceptance freezes the
order. No shipment or accounting posting is created by a quote.

## Configuration and evidence

`Freight:ShipVia` is a JSON array of `{id,name,maximumCalendarDays,allowedServiceIds,isActive}`.
`Freight:DefaultShipVia` is an active routable ID. Settings use authorized, audited,
atomic scoped saves with optimistic concurrency. Keep IDs stable and deactivate
rather than reuse them. Environment-specific settings mask global settings; host
overrides and polling apply. Database save is not effective-host readiness.
Carrier edits through settings/FDD must preserve explicitly configured Ship Via routes.

Every quote retains the Ship Via policy, ordered eligible candidates and selected
carrier/service in existing immutable RequestJson evidence, alongside carrier names,
price, addresses and dates. The freight decision graph is v3; v1/v2 remain readable.
A late provider result compares the route/policy/candidates again before saving.
A command UUID replay returns its original receipt even if settings subsequently
change. Existing direct/manual quotes have no Ship Via intent inferred into history.
Explicitly requote a draft to adopt new routing/configuration.

The new `ship-via` v1 FDD uses the same catalog validator and validates eligibility
against carrier configuration. It changes only the reviewed catalog/default keys;
older freight interviews/answers remain versioned and unchanged.

## Interfaces

- `GET /api/sales/freight/ship-vias`: active runtime delivery requirements.
- `POST /api/oms/sales/orders/{id}/freight/quote`: send `commandId, originWarehouseId,
  shipToId, billToId, shipViaId, plannedShipDate`. Do not also send carrierId/serviceId.
- Existing API direct carrier/service and external/manual charge paths remain supported.
- CLI: `sales order quote-freight <order-id> --ship-via standard --origin MAIN
  --ship-to MAIN --ship-date 2026-01-01 --command-id <UUID>`.
- CLI setup: `sales freight-settings show|save-ship-via`; save JSON is
  `{expectedVersion,policies,defaultShipViaId}`. These commands share the settings boundary.

Mutations retain authorization, antiforgery (HTTP), audit actor and idempotency rules.
