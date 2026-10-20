# DERP.PaymentTerms

Shared immutable payment-term definitions and small pure rule snapshots.
PREPAY is the built-in safe default; NetDays supports 0–3650 calendar days.
Definitions have stable UUIDs and unique normalized codes. Never confuse PREPAY with NetDays(0).

This module owns only `payment_terms.terms`. Customer AR settings, vendor AP settings,
captured order terms, funding assignments and cash documents remain with Receivables/Payables.
The two orchestration modules coordinate exposure and release decisions.

See [payment terms and credit](../../../docs/payment-terms-and-credit.md) for setup, payment
recording, graph versions, accounting scope, migrations and limitations.
