# Payment terms starter

`mise run starter:payment-terms` ensures two shared, immutable configuration definitions:

| Code | Kind | Calendar days | Meaning |
| --- | --- | --- | --- |
| PREPAY | Prepay | 0 | Payment before fulfillment; not NetDays(0) |
| NET30 | NetDays | 30 | Invoice date plus 30 calendar days |

Run `mise run init` first. `starter:v23` runs this prerequisite before loading customer financial defaults. Rebecca (`0002`) uses NET30 with $500 credit; Jeff, Charlie and both vendors use PREPAY with zero credit.

The starter reads `terms list`, checks existing definitions, then uses authorized/audited `terms create --id <stable UUID>` only for missing codes. Matching terms retain their existing UUIDs, versions and audit history. Conflicting kind, days or description stops setup before any creation; immutable definitions are never overwritten. Extra terms are untouched. Exact creation retries retain identity. If a concurrent setup creates a matching code under another UUID, rerun to verify and preserve it; there is no blind overwrite/retry.

These are shared catalog rows in `payment_terms.terms`, not environment-scoped key/value settings. `DERP_DB` selects the local database. This starter does not change partner credit limits/defaults, captured order terms, due dates, balances or documents. The v23 company loader separately applies Rebecca's explicitly configured financial defaults; rerunning that loader can change existing customer setup, so review first.

The existing payment-terms-and-credit v1 FDD remains reviewed intent and verification, not automatic creation. No new term kind, rule, migration or FDD binding is introduced. Maintain definitions at [Payment terms](http://localhost:5263/settings/payment-terms).
