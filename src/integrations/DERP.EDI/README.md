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
database storage, partner mapping engine or network delivery exists yet.

## Trading partners

`TradingPartner` owns partner configuration, separate from transport. Profiles have
a stable UUID, editable code/name, local and remote ISA/GS identifiers, interchange/group
versions, test/production usage and an explicit transaction-set allowlist.

Profiles are JSON files for this offline slice. The web maintenance area at `/edi/partners`
uses `TradingPartnerFileStore` to persist an atomic server-local catalog under the web content
root at `App_Data/edi/partners.json` (outside wwwroot). It enforces case-insensitive code
uniqueness, stable UUIDs, exclusive file locking and optimistic version checks. Latest-save
actor/time is retained, not an immutable audit trail. Active/inactive controls new web exports
only; deactivation cannot revoke earlier exports. Exports contain the existing CLI profile
format. Storage is host-local and not company-database-scoped: retain/back up the directory,
and do not share this setup across web instances. No migrations or new connection settings.
Database-backed configuration, customer/vendor links, external item mappings,
acknowledgment policy and durable control-number allocation are future work.
Never put transport credentials in these profiles.

See [the sample profile](examples/acme.partner.json). Local and remote identifiers
reverse when validating inbound versus outbound documents. Validating against a profile
does not rewrite a document or generate an acknowledgment.

## Web maintenance

- `/edi/documents` distinguishes generic envelope support from the unimplemented typed
  transaction checklist below; unlisted sets have no typed support either.
- `/edi/partners` lists offline enrollments; create/edit profiles, deactivate and export JSON.
- Test usage is the default. Choosing production only changes the expected ISA indicator;
  saving never connects a partner or processes ERP documents.
- The current host intentionally uses permissive dev/test authorization. Keep antiforgery
  and stale-edit protections; this is not a production enrollment permission model.
- The `edi-partner-enrollment` FDD records reviewed intent only and does not write profiles.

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

An inbound customer 850 eventually maps to a Sales operation; an outbound supplier
850 originates from Purchasing. An 855 is business acceptance/rejection, not a 997/999.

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

Select the first transaction version and partner guide before implementing a typed
document. Do not silently assume a universal mapping across versions or partners.
Start with 850/855 and technical acknowledgments; sequence the rest with ERP capabilities.

## Explicitly deferred

VAN, FTP/SFTP and AS2; automated delivery/polling; ERP document processing;
durable inbox/outbox, retries and duplicate detection; automatic acknowledgment generation.
Business modules must not depend on this library. Future adapters call business operations,
not HTTP endpoints or direct entity inserts.
