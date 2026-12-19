# DERP.EDI

Dependency-free X12 text reader/writer and trading-partner profiles. The existing
`DERP.CLI edi` commands drive the library; there is no separate EDI executable.

## Current scope

- Read one complete ISA/IEA interchange containing one or more GS/GE groups and ST/SE transactions.
- Discover delimiters from the fixed-width ISA header (00401 and later).
- Preserve element padding, empty/trailing elements, composites and repetitions as strings.
- Write editable interchange JSON back to X12; validate before emitting output.
- Validate envelope nesting, counts, matching control numbers and ISA widths.
- Validate optional partner identity, versions, usage indicator and allowed transaction sets.

This is **structural envelope validation**, not proof that an 850, 810, etc. conforms
to its X12 transaction schema or a partner's implementation guide. Unknown transaction
sets and body segments can round-trip without document-specific support.

Printable ASCII text only; binary BIN/BDS segments and concatenated interchanges
are explicitly unsupported. CR/LF between segments and an initial BOM are accepted;
output is canonical compact text, so byte-for-byte whitespace round-tripping is not promised.
No automatic count repair, control-number allocation, business writes, acknowledgments,
database storage in this codec, partner mapping engine or network delivery exists here.

## Trading partners

`TradingPartner` owns partner configuration, separate from transport. Profiles have
a stable UUID, editable code/name, local and remote ISA/GS identifiers, interchange/group
versions, test/production usage and an explicit transaction-set allowlist.

Portable profiles remain JSON files for CLI/offline use. `TradingPartnerFileStore` remains
available for offline callers. Web maintenance at `/edi/partners` now uses the separate
[DERP.EdiIntegration](../DERP.EdiIntegration/README.md) DLL and PostgreSQL schema `edi`.
It links a profile to an existing customer or vendor, with audit/version checks and an explicit legacy
local-catalog import at `/edi/partners/import`. Import preserves files and UUIDs; imported profiles
need explicit business enrollment. Export retains the existing portable CLI JSON format.
Activation gates new web profile exports and PO test previews; earlier files remain usable.
Customer links and reviewed inbound 005010 850 draft creation are implemented in EdiIntegration.
Exact VP/BP/UP/VN item mappings and customer ST/BT location references are implemented in EdiIntegration,
not in this protocol library. Acknowledgments and production control-number allocation remain deferred.
Never put transport credentials in these profiles.

See [the sample profile](examples/acme.partner.json). Local and remote identifiers
reverse when validating inbound versus outbound documents. Validating against a profile
does not rewrite a document or generate an acknowledgment.

## Web maintenance

- `/edi` is the composed EDI Management workspace with actual persisted-data widgets and exception navigation.
- `/edi/receive`, `/edi/inbox`, retained document/transaction details and `/edi/attention` provide operational review.
- `/edi/upload` remains a generic, unretained, view-only inspector.
- `/documentation/edi/x12-document-support` distinguishes generic envelope support, the limited outbound PO 850 demo
  and the unimplemented full typed transaction checklist below.
- `/edi/partners` maintains customer/vendor enrollments and links to exact item/location references; retain/deactivate rather than delete.
- Test usage is the default. Choosing production only changes the expected ISA indicator;
  saving never connects a partner or processes ERP documents.
- The current host intentionally uses permissive dev/test authorization. Keep antiforgery
  and stale-edit protections; this is not a production enrollment permission model.
- The `edi-partner-enrollment` FDD v4 records reviewed partner/reference decisions only. Versions 1–3 remain unchanged historical definitions; none writes profiles or mappings.

## Bounded typed inbound 850

`Inbound850` interprets one original stand-alone 005010 850 with validated BEG/PO1/CTT values.
`Inbound850Line.ProductIdentifiers` retains every qualifier/identifier pair; `SellerItemNumber` is a compatibility
display field, not an ERP resolution rule. Header ST/BT identifiers and their N2/N3/N4 segments are retained.
The typed model has no ERP persistence, customer/item/address UUIDs, fuzzy matching or business writes.
EdiIntegration applies its explicit supported mapping/ownership rules and rejects unsupported instructions.
See [the operational workflow](../../../docs/edi-sales-order-import.md) and [shirt fixture](../../../test-data/edi/acme-shirts-850.x12).

## CLI

From the repository root:

```sh
dotnet run --project src/hosts/DERP.CLI -- edi --help
dotnet run --project src/hosts/DERP.CLI -- edi read src/integrations/DERP.EDI/examples/order-850.x12 --output /tmp/order.json
dotnet run --project src/hosts/DERP.CLI -- edi write /tmp/order.json --output /tmp/order.x12
dotnet run --project src/hosts/DERP.CLI -- edi validate /tmp/order.x12
dotnet run --project src/hosts/DERP.CLI -- edi partner-validate src/integrations/DERP.EDI/examples/acme.partner.json
dotnet run --project src/hosts/DERP.CLI -- edi validate /tmp/order.x12 --partner src/integrations/DERP.EDI/examples/acme.partner.json --direction inbound
```

Input `-` reads stdin. Conversion output defaults to stdout; `--output -` does too.
File outputs use create-new semantics: existing files are never overwritten.
Read/write stdout contains only the converted document; diagnostics go to stderr.
Exit codes: 0 success, 2 invalid input/configuration or file error, 130 cancellation.
No PostgreSQL connection or actor is needed. The global administration `--json` flag
does not change EDI conversion formats or validation messages.

JSON contains `separators` and ordered `segments`, each with `tag` and `elements`.
ISA elements must retain their fixed-width padding, and trailer counts/control numbers
must agree. A pre-00402 document uses `null` for the repetition separator.

## X12 document implementation checklist

A checked item will mean **document-specific reading, writing, validation and fixture
tests** for an explicitly supported version/guide—not merely generic segment round-tripping.
ERP integration is a separate milestone for each document.

### Envelope and technical acknowledgments

- [x] Generic ISA/IEA, GS/GE, ST/SE text reading/writing and envelope checks.
- [ ] 997 — Functional Acknowledgment.
- [ ] 999 — Implementation Acknowledgment.
- [ ] TA1 — Interchange Acknowledgment (an interchange-level segment, not an ST/SE transaction set; requires extending the current envelope model).

### Orders — first priority

- [ ] 850 — Purchase Order.
- [ ] 855 — Purchase Order Acknowledgment.
- [ ] 860 — Purchase Order Change Request — Buyer Initiated.
- [ ] 865 — Purchase Order Change Acknowledgment/Request — Seller Initiated.

An inbound original customer 005010 850 now maps to reviewed draft Sales creation through
EdiIntegration; see [the durable processing workflow](../../../docs/edi-sales-order-import.md). The separate EdiIntegration
DLL now offers a limited outbound supplier 850 test preview from Purchasing data (005010 only,
fixed demo control numbers, always T). **Do not send it.** This is not a full typed 850 implementation
or partner-guide validation, so the checklist intentionally remains unchecked. An 855 is business acceptance/rejection, not a 997/999.

### Fulfillment and inventory

- [ ] 856 — Ship Notice/Manifest (ASN).
- [ ] 861 — Receiving Advice/Acceptance Certificate.
- [ ] 846 — Inventory Inquiry/Advice.
- [ ] 940 — Warehouse Shipping Order.
- [ ] 945 — Warehouse Shipping Advice.
- [ ] 943 — Warehouse Stock Transfer Shipment Advice.
- [ ] 944 — Warehouse Stock Transfer Receipt Advice.

### Billing and settlement

- [ ] 810 — Invoice.
- [ ] 812 — Credit/Debit Adjustment.
- [ ] 820 — Payment Order/Remittance Advice.
- [ ] 824 — Application Advice (application-level errors/results, distinct from technical acknowledgment).

### Manufacturing planning — later

- [ ] 830 — Planning Schedule with Release Capability.
- [ ] 862 — Shipping Schedule.
- [ ] 840 — Request for Quotation.
- [ ] 843 — Response to Request for Quotation.
- [ ] 832 — Price/Sales Catalog.

Select an explicit transaction version and partner guide before expanding typed support.
The bounded 005010 850 reader is not universal mapping across versions or partners.
Sequence additional 850/855 capabilities and technical acknowledgments with ERP capabilities.

## Explicitly deferred

VAN, FTP/SFTP and AS2; automated delivery/polling; automatic ERP acceptance/posting;
outbound generation/production control allocation, transport retries and automatic acknowledgment generation.
Durable inbound receipt, explicit reviewed processing and business duplicate handling live in EdiIntegration.
Business modules must not depend on this library. Future adapters call business operations,
not HTTP endpoints or direct entity inserts.
