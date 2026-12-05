# EDI trading-partner enrollment — vendors and PO test previews

Record the reviewed agreement, then maintain setup at /edi/partners under /edi.
This interview records intent only. It never enrolls a vendor, imports a catalog, writes profiles,
allocates control numbers or activates transport. Do not enter credentials. Version 1 remains
the historical offline-profile interview; existing answers are never upgraded automatically.

```fdd-definition
{"formatVersion":1,"id":"edi-partner-enrollment","version":2,"bindingVersion":1,"title":"EDI trading-partner enrollment — vendors and PO test previews"}
```

## partner-identifiers
Which vendor is this agreement for, and have both parties confirmed ISA qualifiers, interchange IDs and GS application IDs?

**Mapping notes:** DERP.EdiIntegration owns edi.partners with a stable UUID, normalized unique code
(maximum 50), name (maximum 200), explicit Vendor role and restrictive vendor UUID foreign key.
One profile per vendor, including inactive profiles; linked vendors cannot be reassigned. New enrollment
requires an active vendor. Imported legacy profiles alone may remain Unlinked pending explicit assignment.
Customer enrollment and sales-order integration are deferred. The portable DERP.EDI TradingPartner
contains the exchange agreement, not ERP links. Qualifiers require 2 printable non-space ASCII characters,
ISA IDs 1–15, and GS IDs 2–15. Local is our company and remote is the vendor.
Maintain through /edi/partners; no values or links are inferred from this review-note essay.

```fdd-question
{"id":"partner-identifiers","kind":"essay","required":true,"binding":"review-note"}
```

## envelope-and-documents
Which versions, usage indicator and transaction sets were agreed, and does the limited demo cover this purchase order?

**Mapping notes:** Profiles retain their agreed ISA version (00401 or later), GS version (up to 30),
usage T/P/I and explicit three-digit transaction-set allowlist. The outbound PO demo supports only
ISA 00501 / GS 005010 with 850 enabled and an active vendor-linked profile. It maps PO number/date
and ordered lines with agreed quantity/cost, supported stocking UOMs and retained vendor item references.
Unsupported units, delimiters, non-ASCII and overlength fields block previews; no rounding or invented
addresses, currency or delivery dates. Every preview overrides usage to T without altering setup,
uses fixed demonstration control numbers, and must not be sent. No full typed 850 reader,
partner-guide validation, transport, acknowledgment automation, durable document storage or ERP ingestion
exists. TA1 is not a transaction set. This review-note essay cannot certify readiness or enable adapters.

```fdd-question
{"id":"envelope-and-documents","kind":"essay","required":true,"binding":"review-note"}
```

## storage-and-verification
Who maintains company-database enrollment, reviews local imports and verifies PO previews against the real partner guide?

**Mapping notes:** DERP.EdiIntegration persists profiles in PostgreSQL schema edi with common audit stamps,
optimistic versions and unique vendor/code constraints. Explicit import at /edi/partners/import reads only the
server's App_Data/edi/partners.json; preview-and-confirm compares a source fingerprint and imports atomically,
preserving UUIDs and legacy provenance separately from import audit stamps. Files are untouched.
Imported records start Unlinked; no vendor number/name matching is inferred. Exact repeats skip unchanged
legacy records; conflicts or edited/linked records cannot be overwritten. Antiforgery protects writes.
Active controls new profile exports and PO previews, not prior files. Portable JSON export remains compatible
with existing edi CLI validation. Development authorization is permissive, not production IAM.
This review-note essay performs no file, database, runtime or network verification and configures nothing.

```fdd-question
{"id":"storage-and-verification","kind":"essay","required":true,"binding":"review-note"}
```
