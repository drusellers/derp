# Sales line pricing

Review how item prices are maintained and used when adding sales-order lines.
This interview records reviewed intent only; it does not set prices, configure a pricing engine or certify setup.

```fdd-definition
{"formatVersion":1,"id":"sales-line-pricing","version":2,"bindingVersion":1,"title":"Sales line pricing"}
```

## item-standard-prices
Who maintains item standard prices, and which items and prices have been verified for order entry?

**Mapping notes:** Inventory owns Item.StandardPrice (nonnegative numeric(19,4), including explicit zero).
Maintain it through /master-data/items or DataLoader items.standardPrice. This answer is a human-reviewed
setup note, not an executable item import or an automated verification of all items. Identify the item
numbers and checks in the review rationale; no master data is created from prose.

```fdd-question
{"id":"item-standard-prices","kind":"essay","required":true,"binding":"review-note"}
```

## add-line-defaults
Does the standard-price fallback meet your order-entry needs, and what exceptions require explicit overrides?

**Mapping notes:** SalesAccounting.AddOrderLine and ChangeOrderLine use Item.StandardPrice only when unitPrice is omitted/null.
The sales-order HTML form maps blank/missing price to null; an explicit zero is a free line, never a request
for a default. The chosen price is snapshotted with quantity and item identity in the line and operation
evidence. A retry with the same command UUID returns the original receipt without re-reading today's price.
Clearing the populated price on a draft line explicitly reapplies the current item standard price.
Leaving the populated price unchanged preserves the agreed price. Editing quantities alone does not automatically reprice lines.
CLI add-line currently requires an explicit --unit-price. Customer pricing, discounts, price lists and
quantity breaks are not implemented and cannot be enabled by this answer. No configuration key is written;
the fallback is fixed behavior, not a selectable pricing policy. Review exceptions explicitly.

```fdd-question
{"id":"add-line-defaults","kind":"essay","required":true,"binding":"review-note"}
```
