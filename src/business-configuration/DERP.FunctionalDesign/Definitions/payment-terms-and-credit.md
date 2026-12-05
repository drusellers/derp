# Payment terms and credit controls

```fdd-definition
{"formatVersion":1,"id":"payment-terms-and-credit","version":1,"bindingVersion":1,"title":"Payment terms, credit and recorded prepayments"}
```

This interview records reviewed setup decisions only. It does not create terms, assign limits,
charge cards, or certify that financial setup is complete. Use the financial-settings screens
and supported CLI/DataLoader setup operations to apply domain data. Never enter card numbers,
security codes, payment credentials or secrets.

## term-definitions
Which shared payment-term codes does this business use? PREPAY is the built-in safe default.
V23 uses only PREPAY. Additional terms can use calendar-day NetDays (0–3650 days).
PREPAY is not NetDays(0): orders can be accepted while awaiting payment, but full order funding
is required before the first shipment or receipt.

**Mapping notes:** Reviewed intent only (`review-note` binding). Shared definitions live in
`payment_terms.terms`. Define additional codes with `terms create`; rule changes require
a new code. This answer never invents or mutates definitions. Verify the actual `terms list`
output and attach a review rationale; no automated completeness check is claimed.

```fdd-question
{"id":"term-definitions","kind":"essay","required":true,"binding":"review-note"}
```

## counterparty-credit
Which terms and limits should each customer and vendor use? Customer limits are credit we
extend; vendor limits are credit suppliers extend to us, not purchasing budgets.
Zero means zero credit, never unlimited. Unconfigured defaults are PREPAY and zero credit.

**Mapping notes:** Reviewed intent only. Customer AR data belongs to
`receivables.financial_settings.DefaultTermId/CreditLimit`; vendor AP data belongs to
`payables.financial_settings.DefaultTermId/CreditLimit`. Use the customer/vendor financial-settings
screens or `sales/purchasing set-financial-settings`, supplying the current version when updating.
DataLoader customer/vendor inputs accept `paymentTermCode` and `creditLimit`; omitted values
preserve current setup. Existing order and invoice snapshots are not rewritten.
Document independently checked settings and authorization in the review rationale.

```fdd-question
{"id":"counterparty-credit","kind":"essay","required":true,"binding":"review-note"}
```

## payment-recording
How will operators record externally settled payments and assign them to orders?
For example, record a credit-card settlement reference, post the receipt/payment, then assign
its entire value to one order with method label CreditCard. This does not contact a processor.
Card authorizations alone are not settled cash and must not be posted as funds.

**Mapping notes:** Reviewed operating procedure only. Existing AR receipts debit Cash/credit AR;
existing AP payments debit AP/credit Cash. This slice uses those existing on-account credit/debit
balances, not separate customer-deposit liability/supplier-advance GL accounts. Assigning posted
cash to one order creates no second journal. Later invoice application creates no journal and
cannot divert assigned funds to another order. Split assignment across orders, refunds,
chargebacks and posted reversals are unsupported; retained assignments cannot be silently moved.
Capture the operational reconciliation and correction procedure in the human review.
No gateway, secret reference, posting-account change or feature toggle is inferred from this answer.

```fdd-question
{"id":"payment-recording","kind":"essay","required":true,"binding":"review-note"}
```
