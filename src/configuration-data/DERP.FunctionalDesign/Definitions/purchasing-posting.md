# Purchasing posting accounts

Choose the accounts for physical receiving, matched vendor invoices and recorded payments.
Receiving debits Inventory and credits Received not invoiced. A matched invoice clears that
accrual into Accounts payable. A payment debits Accounts payable and credits Cash; applying
it to an invoice creates no additional journal. Posting a payment does not send money.

Routine maintenance: /settings/purchase-posting. Create missing accounts there or at
/finance/accounts, then refresh the plan. Freight and nonrecoverable tax expense mappings
remain separate at /settings/purchase-invoices and in purchase-invoice-charges v1.
This setup does not activate inventory costing or COGS.

```fdd-definition
{"formatVersion":1,"id":"purchasing-posting","version":1,"bindingVersion":1,"title":"Purchasing posting accounts"}
```

## inventory
Which asset account records received inventory?

**Mapping notes:** Writes Purchasing:Accounts:Inventory using an exact existing active Asset
account number. This is not the selling price or a valuation method.

```fdd-question
{"id":"inventory","kind":"reference","required":true,"binding":"purchase-inventory","reference":"gl-account"}
```

## receipt-accrual
Which liability account records goods received but not yet invoiced?

**Mapping notes:** Writes Purchasing:Accounts:ReceivedNotInvoiced with an existing active Liability account.

```fdd-question
{"id":"receipt-accrual","kind":"reference","required":true,"binding":"purchase-accrual","reference":"gl-account"}
```

## payables
Which liability account records vendor debt?

**Mapping notes:** Writes Purchasing:Accounts:Payables with an existing active Liability account.

```fdd-question
{"id":"payables","kind":"reference","required":true,"binding":"purchase-ap","reference":"gl-account"}
```

## cash
Which asset account records paid cash?

**Mapping notes:** Writes Purchasing:Accounts:Cash with an existing active Asset account.
It must agree with Sales:Accounts:Cash when Sales is configured.

```fdd-question
{"id":"cash","kind":"reference","required":true,"binding":"purchase-cash","reference":"gl-account"}
```

All four roles must be distinct. Inventory, accrual and AP mappings with posted activity
cannot be changed without a separate accounting migration/reconciliation plan.
Review and explicitly apply a fresh authorized plan. Scoped saves preserve unrelated values,
invalidate stale reviews and never rewrite existing journals. Runtime overrides and reload
delays still apply: database configured is not verified posting readiness.
