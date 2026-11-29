# Demo carriers starter

Run `mise run init`, then `mise run starter:carriers`. `starter:v23` calls this layer automatically after company setup and before tax.

Loads Demo Express Next Day ($30/1 calendar day), Two Day ($20/2 days), Three Day ($10/3 days, default), and Demo Postal First Class ($5/no promised delivery date). All carriers/levels are active. These are simulated fixed per-order charges, not live integrations.

Uses `sales freight-settings show|save-catalog` with a fresh optimistic-concurrency fingerprint. Rerunning replaces the carrier catalog and default service; it preserves the origin warehouse, tax settings and posting mappings. It can run before company setup, but does not configure an origin/address.

Select the database with `DERP_DB`. Settings default to global scope; use `DERP_STARTER_ENVIRONMENT=Development` for an explicit scope. Environment-specific settings and host overrides can mask global values. Inspect `/settings/freight`; hosts normally reload within 30 seconds.

The existing code defaults in `FreightCatalog.Defaults` remain as backward-compatible fallbacks when no catalog is configured. This starter explicitly persists the demo catalog through the supported settings operation.
