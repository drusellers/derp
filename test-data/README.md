# Composable demo data

Initialize the local database, then load the v23 starter (including payment terms, demo carriers, Ship Via and tax):

```sh
mise run init
mise run starter:v23
mise run web
```

| Layer | Data | Behavior |
| --- | --- | --- |
| `starter:v23` | [test-companies/v23](test-companies/v23/README.md) | Shared terms first, current UTC opening year (elapsed empty months closed; current/future months open), then company setup with Rebecca on NET30/$500 credit and Jeff/Charlie on PREPAY/zero credit with ship-to/bill-to addresses, 50 of each SKU at MAIN, then `starter:carriers`, `starter:ship-via` and `starter:tax` |
| `starter:payment-terms` | [payment-terms](payment-terms/README.md) | Ensure immutable shared PREPAY and NET30 definitions; preserve matching terms, reject conflicts |
| `starter:carriers` | [carriers](carriers/README.md) | Demo Express/Postal catalog and default service; preserves origin warehouse |
| `starter:ship-via` | [ship-via](ship-via/README.md) | Standard, Two Day and Next Day requirements/default; cheapest eligible demo offering |
| `starter:tax` | [tax/us](tax/us/README.md) | Destination-scoped 3% demo rates; preserves all customer exemptions |

`starter:v23` ensures shared payment terms first, initializes the current UTC fiscal year through GL commands, then runs company setup/stock/address loading,
then `starter:carriers`, `starter:ship-via` and `starter:tax` in sequence, stopping on failure. These layers can also run on their own. There is no implicit
reset, migration or automatic seed. `init` creates/migrates only; it does not load data.
Select a local database with `DERP_DB` as with the normal CLI.

- [Test-company contract](test-companies/README.md) and [schemas](schemas/v1/)
  cover version-1 company setup, not arbitrary configuration imports.
- Each starter uses supported CLI/domain operations, not SQL balance writes.
- The opening fiscal year starts elapsed months empty/closed and current/future months open. Reruns preserve its original opening cutoff and manual period decisions; operator-created years are untouched. Nonempty elapsed opening months require manual review; bootstrap is not an ongoing monthly-close job.
- Rerunning v23 replays its opening receipts, not replenishment. It does reapply explicit customer financial defaults; review credit policy first. The standalone payment-terms starter only ensures immutable catalog definitions.
- Rerunning tax replaces its rate/shipping section, not a per-row merge or an
  exemption reset. Existing customer exemptions, posting mappings and unrelated
  settings are untouched. Optimistic concurrency rejects stale saves.
- Rerunning carriers replaces the catalog and default service, preserving the origin warehouse.
- Starters are not one cross-layer transaction. Correct failures and rerun.
- Settings are global by default. The tax, carriers and Ship Via starters accept an explicit
  `DERP_STARTER_ENVIRONMENT=Development` override. Existing environment-specific
  settings can mask global rates; check saved and running values at /settings/tax.
  Hosts normally reload within 30 seconds; environment variables/CLI overrides win.
- Demo tax is not legal tax advice, nexus logic or a verified exemption certificate.
  V23 loads dedicated Shipping Revenue `4000-10` and Tax Payable `2000-10`
  accounts and their sales-posting mappings. Inspect them at /settings/sales-posting.

Checks: `node --test test-data/test-companies/v23/fiscal-year.test.mjs test-data/test-companies/v23/starter.test.mjs test-data/tax/us/starter.test.mjs test-data/carriers/starter.test.mjs test-data/ship-via/starter.test.mjs test-data/payment-terms/starter.test.mjs`.
Schema checks are documented in the test-company contract.
