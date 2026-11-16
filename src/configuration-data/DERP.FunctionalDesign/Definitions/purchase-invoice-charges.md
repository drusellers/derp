# Purchase invoice freight and tax

Receive the vendor’s bill in Accounts payable after recording the physical goods receipt.
Match goods at their retained receipt cost and enter the actual freight and nonrecoverable tax
printed on this bill. Explicit zero means no such charge. Do not copy full-bill charges onto each
partial invoice. No sales-tax provider, carrier quote or automatic rate is used.

This version expenses charges when the reviewed invoice posts. It does not allocate landed cost,
recover VAT/GST, handle price variances or create stock. If those capabilities are required,
do not use this workflow as a substitute.

Routine maintenance: /settings/purchase-invoices. Create missing active Expense accounts in
/finance/accounts or load them through DataLoader before refreshing the plan.
Existing inventory, receipt-accrual, AP and cash mappings remain independently required for posting.

```fdd-definition
{"formatVersion":1,"id":"purchase-invoice-charges","version":1,"bindingVersion":1,"title":"Purchase invoice charges"}
```

## freight-expense
Which expense account records inbound freight billed by the vendor?

**Mapping notes:** Writes Purchasing:Accounts:FreightExpense with an exact existing active Expense
account number, distinct from the purchase-tax expense account. It debits the actual freight amount
on invoice posting only. It creates no carrier service, shipment, payment or inventory valuation.

```fdd-question
{"id":"freight-expense","kind":"reference","required":true,"binding":"purchase-freight-expense","reference":"gl-account"}
```

## purchase-tax-expense
Which expense account records nonrecoverable tax on the vendor’s bill?

**Mapping notes:** Writes Purchasing:Accounts:PurchaseTaxExpense with an exact existing active Expense
account number, distinct from freight expense. This is nonrecoverable tax expense, not sales tax payable
or a recoverable purchase-tax asset. No tax rate or legal tax determination is inferred.

```fdd-question
{"id":"purchase-tax-expense","kind":"reference","required":true,"binding":"purchase-tax-expense","reference":"gl-account"}
```

Review and explicitly apply a fresh plan. Changes are scoped to the interview environment,
preserve unrelated settings and never rewrite posted invoices or journals. Runtime environment/CLI
overrides and database polling can differ from saved values; configured is not verified posting readiness.
Existing draft invoices retain their entered charges and use currently configured eligible accounts at posting.
Direct settings saves invalidate stale reviewed plans without rewriting interview history.
