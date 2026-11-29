# Composable demo data

Initialize the local database, then load the v23 starter (including demo tax):

```sh
mise run init
mise run starter:v23
mise run web
```

| Layer | Data | Behavior |
| --- | --- | --- |
| `starter:v23` | [test-companies/v23](test-companies/v23/README.md) | Company setup, three PREPAY/zero-credit customers with ship-to/bill-to addresses, 50 of each SKU at MAIN, then `starter:tax` |
| `starter:tax` | [tax/us](tax/us/README.md) | Destination-scoped 3% demo rates; preserves all customer exemptions |

`starter:v23` runs company setup/stock/address loading first, then runs `starter:tax`
only if that succeeds. `starter:tax` can also run on its own. There is no implicit
reset, migration or automatic seed. `init` creates/migrates only; it does not load data.
Select a local database with `DERP_DB` as with the normal CLI.

- [Test-company contract](test-companies/README.md) and [schemas](schemas/v1/)
  cover version-1 company setup, not arbitrary configuration imports.
- Each starter uses supported CLI/domain operations, not SQL balance writes.
- Rerunning v23 replays its opening receipts, not replenishment.
- Rerunning tax replaces its rate/shipping section, not a per-row merge or an
  exemption reset. Existing customer exemptions, posting mappings and unrelated
  settings are untouched. Optimistic concurrency rejects stale saves.
- Starters are not one cross-layer transaction. Correct failures and rerun.
- Settings are global by default. The tax starter accepts an explicit
  `DERP_STARTER_ENVIRONMENT=Development` override. Existing environment-specific
  settings can mask global rates; check saved and running values at /settings/tax.
  Hosts normally reload within 30 seconds; environment variables/CLI overrides win.
- Demo tax is not legal tax advice, nexus logic or a verified exemption certificate.
  V23 loads dedicated Shipping Revenue `4000-10` and Tax Payable `2000-10`
  accounts and their sales-posting mappings. Inspect them at /settings/sales-posting.

Checks: `node --test test-data/test-companies/v23/starter.test.mjs test-data/tax/us/starter.test.mjs`.
Schema checks are documented in the test-company contract.
