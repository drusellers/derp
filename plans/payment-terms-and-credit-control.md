# Payment terms and credit control

Implemented core behavior; authoritative details: [payment terms and credit](../docs/payment-terms-and-credit.md).

## Delivered

- Shared immutable definitions, default PREPAY, optional calendar-day NetDays terms.
- Typed customer AR/vendor AP financial settings, default term UUID and numeric credit limit.
- PREPAY/zero-credit initialization for every existing/new counterparty; V23 explicitly uses only PREPAY.
- Order/invoice rule snapshots, calculated invoice due dates and explicit invoice term/date overrides.
- Credit gates at acceptance and rechecks before shipping/receiving; archived graph definitions retained.
- Full-order PREPAY enforcement using posted on-account receipts/payments assigned to one order.
- Payment method/transaction-reference recording without a processor integration.
- Counterparty concurrency fences, bounded whole-command retries, idempotent assignment, retained evidence.
- Financial-settings Web screens, funding/credit on order screens, CLI commands, loader/schema updates.
- Reviewed-decision FDD, migrations/retention guards and tests.

## Deliberate implementation boundary

The earlier proposal included separate deposit-liability/advance-asset accounting. This implementation
uses the smaller existing on-account AR/AP payment model to meet the recorded-payment requirement.
Assignment/application does not post cash twice. It must not be described as separate deposit-account
posting; that accounting extension remains future work.

Also deferred: live card processing, refunds/chargebacks/reversals, splitting one payment across orders,
moving retained assignments, proportional deposit release schedules, manager credit overrides,
discount/month-end terms and bucketed aging reports. Current statements retain due dates and
as-of outstanding balances. Historical due dates/journals are unchanged.
