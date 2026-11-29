# US postal jurisdiction demo tax

Run `mise run init`, then `mise run starter:tax` for tax alone.
`mise run starter:v23` automatically runs this tax starter after company setup succeeds.

[rates.json](rates.json) contains exactly 59 **fictional 3% base rates**:
the 50 states, Washington DC, AS (American Samoa), GU (Guam), MP (Northern Mariana
Islands), PR (Puerto Rico), VI (US Virgin Islands), and military postal codes
AA/AE/AP. Territories are not provinces; FM/MH/PW are not included. Military
addresses are treated as US regions purely for this demo.

Only the ship-to country/region's matching rate is charged, so an order shipped
to TX incurs 3%, not 59 × 3%. Freight is taxable in this demo. No county/city tax,
nexus, legal rate accuracy, military exemption or legal determination is implied.
A destination without a configured match blocks calculation instead of inventing
zero tax. Existing unscoped custom rows still apply everywhere and add to matched
rows; this starter replaces the rate list with scoped rows only.

The starter reads a fresh rate-section fingerprint and saves rates/shipping
atomically through `sales tax-settings show|save-rates`. It preserves exemptions,
customers and all other configuration. Exemptions can be maintained separately
at /settings/tax; they zero taxable amounts but retain selected rate evidence.
Rerunning this layer does not clear registered exemptions.

Global scope is the default. Set `DERP_STARTER_ENVIRONMENT` explicitly to target
one environment; the starter never guesses a scope. Overrides and host reload
delays still apply. This does not recalculate existing orders or create GL accounts
or posting mappings. See [composing layers](../../README.md).
