# DERP.PaymentTerms

Shared immutable payment-term definitions and small pure rule snapshots.
PREPAY is the built-in safe default; NetDays supports 0–3650 calendar days.
Definitions have stable UUIDs and unique normalized codes. Never confuse PREPAY with NetDays(0).

`PaymentTermOperations` supplies independently authorized catalog reads and audited immutable creation for Web and CLI. Definition UUIDs bind retries to the same payload; duplicate codes and changed replays are rejected. The Web catalog lives at `/settings/payment-terms` under Setup. Creating a definition never selects partner defaults or changes existing documents.

`mise run starter:payment-terms` ensures PREPAY and NET30 through the shared catalog operations, with stable creation UUIDs, matching-definition preservation and conflict rejection. `starter:v23` runs it before loading customer defaults; Rebecca (0002) gets NET30 / $500 credit. The starter never changes partner settings by itself. See [starter behavior](../../../../test-data/payment-terms/README.md).

This module owns only `payment_terms.terms`. Customer AR settings, vendor AP settings,
captured order terms, funding assignments and cash documents remain with Receivables/Payables.
The two orchestration modules coordinate exposure and release decisions.

See [payment terms and credit](../../../../docs/payment-terms-and-credit.md) for setup, payment
recording, graph versions, accounting scope, migrations and limitations.
