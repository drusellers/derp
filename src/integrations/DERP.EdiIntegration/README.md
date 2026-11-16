# DERP.EdiIntegration

Company-database EDI enrollment and **test-only** outbound purchase-order 850 previews.
The generic dependency-free codec remains in DERP.EDI; Purchasing/Vendors do not depend on EDI.

## Setup

Apply the standalone EdiDbContext migration after Vendors. Runtime does not migrate or seed.
Use /edi → Trading partners to enroll one active vendor per profile. Existing inactive vendors
can retain their profile. Vendor links cannot be reassigned; deactivate rather than delete.
Code is normalized uppercase and unique; VendorId has a restrictive FK and unique index.
Agreement-only changes update the owning version; all writes use common actor/audit infrastructure.
There is no login/production enrollment authorization yet: the web host supplies permissive dev authorization.

Agreement fields are EF-owned, explicitly bounded columns/allowlist in edi.partners.
Unlinked is reserved for legacy imports; new profiles require Vendor role and an active vendor.
Portable JSON export uses the unchanged DERP.EDI.TradingPartner shape (no ERP metadata).
Activation gates new web exports and previews, not previously downloaded files.

## Local catalog transition

/edi/partners/import previews only the fixed server-owned App_Data/edi/partners.json file.
It accepts at most 1 MB / 200 profiles. Confirmation verifies a content fingerprint and atomically
imports as Unlinked, preserving UUIDs and original actor/time as separate legacy provenance.
No inferred vendor matching, startup import, file deletion or file modification.
The EDI context disables per-statement automatic retries because import owns the transaction;
on contention or transient failure, retry the whole explicit user command.
Identical unchanged legacy rows skip on repeat; code/UUID conflicts and edited/linked rows fail
the entire import. Resolve conflicts manually before repeating; never overwrite setup silently.
Latest-save stamps are not an immutable maintenance history. Company backup policies now apply.

## Demo 850 mapping

The read-only repeatable-read PostgreSQL snapshot includes order, vendor, profile and item units.
Preview supports any nonempty PO lifecycle, but clearly labels Draft/Rejected/Cancelled as
non-commitments and Closed as history. It neither submits nor resends an order.

Only active linked profiles allowing 850 with ISA 00501 / GS 005010 are supported.
ISA/GS local sender → remote vendor; UTC preview time in envelope; ST 850; BEG 00/SA with PO
number (1–22) and retained order date; ordered PO1 lines (not remaining quantities) with quantity,
agreed unit cost and optional retained VP vendor item number (1–48). CTT and trailers are computed.
No currency/address/delivery-date invention or current supplier-price substitution.
Numbers use invariant decimals with at most four places and no rounding; quantity max 15 characters,
cost max 17. Scalar fields reject ASCII delimiters * : ~ ^ and non-ASCII/control characters.

Explicit stocking-unit mappings (no quantity conversions):
EA, BX, CA, PK, PR, DZ, LB, KG, FT, IN → same X12 codes; M → MR; L → LT.
Other units block generation, never silently default to EA.

Every preview uses T even for saved P/I agreements. Saved settings are unchanged.
ISA/GS/ST control numbers are fixed **demo values** 000000001 / 1 / 0001.
View and download carry the same timestamp and fingerprint; changed source content requires a reload.
A direct download always rechecks setup. HTML segment formatting is separate from canonical raw text.

**Preview only — do not send.** Envelope validation and a bounded outbound demo do not constitute
full typed 850 support or compliance with a partner implementation guide. No durable documents,
production sequence allocation, live transport, acknowledgment generation or inbound ERP processing.
Customer roles and sales-order integrations are deferred. FDD enrollment v2 records review-only intent;
v1 remains available unchanged.
