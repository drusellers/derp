# Vendor items and flat purchase prices

Review supplier setup before buying. This interview records reviewed intent only: it does not create
supplier links, set prices, choose vendors automatically or certify the catalog.

```fdd-definition
{"formatVersion":1,"id":"purchase-supplier-pricing","version":1,"bindingVersion":1,"title":"Vendor items and flat purchase prices"}
```

## supplier-catalog
Who maintains vendor/item links, vendor item numbers, flat unit prices and lead times, and which pairs have been verified?

**Mapping notes:** Purchasing owns SupplierItem.VendorId/ItemId (stable UUID references), VendorItemNumber
(required trimmed text, maximum 100), UnitPrice (nonnegative numeric(19,4), including explicit zero),
LeadTimeDays (0–3650 calendar days) and IsPreferred. Maintain through /procure-to-pay/supplier-items,
PurchasingAccounting.SetSupplierItem, purchasing supplier-item set, or DataLoader supplierItems
(unitPrice, vendorItemNumber, leadTimeDays, optional isPreferred). New draft lines and submission require
the vendor/item link; accepted historical PO receiving/billing is not retroactively restricted.
This is a human-reviewed setup note, not executable master-data import or automated verification.

```fdd-question
{"id":"supplier-catalog","kind":"essay","required":true,"binding":"review-note"}
```

## price-defaults-and-overrides
Have buyers reviewed how catalog prices default and how agreed PO costs are retained?

**Mapping notes:** PurchasingAccounting.AddPurchaseOrderLine and ChangePurchaseOrderLine use the selected
vendor/item UnitPrice only when unitCost is null/omitted. A blank HTML price requests that default;
explicit zero means free, and an explicit cost overrides the catalog. Populated edit forms preserve
the agreed cost on quantity-only edits. PO lines snapshot the vendor item number when added and retain
it through later quantity/cost changes. Catalog changes never reprice existing lines; command retries
return original receipts. Proposal conversion requires explicit costs; its UI prefills editable supplier
prices. Item.StandardPrice is never a purchase cost. No configuration key or policy switch is written.
Quantity breaks, effective-date prices, currency conversion and quantity-unit conversions are unsupported.

```fdd-question
{"id":"price-defaults-and-overrides","kind":"essay","required":true,"binding":"review-note"}
```

## preferred-source
Which items need a preferred vendor, and have buyers reviewed alternate suppliers?

**Mapping notes:** SupplierItem.IsPreferred allows at most one preferred vendor per item; selecting a new
one clears the old preference atomically. Preference is optional. An eligible active preferred vendor
is preselected on initial proposal workspace load only; buyers may select another linked vendor.
Inactive preferred vendors do not trigger automatic fallback. No automatic buying or cheapest/fastest
sourcing policy is enabled by this answer. Maintain actual links through the Purchasing-owned setup boundary.

```fdd-question
{"id":"preferred-source","kind":"essay","required":true,"binding":"review-note"}
```

## demo-values-reviewed
Which placeholder vendor item numbers and prices still need confirmation before buying?

**Mapping notes:** Legacy supplier links were explicitly backfilled with UnitPrice 1.0000 and
VendorItemNumber DEMO-<item number>, with no preferred vendor. The v23 sample catalog also uses
clearly labeled demo values. These are not quotes. Review and replace them through supplier setup;
do not change historical PO prices or invent missing links from old POs. This answer records human
review only and cannot certify that all placeholders have been replaced.

```fdd-question
{"id":"demo-values-reviewed","kind":"essay","required":true,"binding":"review-note"}
```
