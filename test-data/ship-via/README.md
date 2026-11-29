# Ship Via starter

`mise run starter:ship-via` saves Standard (3 calendar days), Two Day (2) and Next Day (1), with Standard as default. Run `starter:carriers` first. `starter:v23` composes both before tax setup.

Uses `sales freight-settings show|save-ship-via` with a fresh version and explicit actor. Optional `DERP_STARTER_ENVIRONMENT` selects the configuration scope; omitted means global. Rerunning replaces that scope's Ship Via catalog/default. Review before replacing an edited company configuration. Origin, carrier catalog, tax and posting settings are preserved. It never reprices existing orders or resets a database.

Sales chooses Ship Via; the server selects the cheapest active allowed demo offering with known transit within the maximum. No real carrier integration, guarantee or success-rate scoring is implied. See [Ship Via](../../docs/ship-via.md).
