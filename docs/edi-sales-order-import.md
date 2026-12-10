# Customer EDI purchase orders → draft sales orders

> `/edi/upload` is now view-only: drag and drop or browse for a document to inspect it.
> Partner selection and draft creation are no longer exposed on this page. The workflow below
> describes the prior web adapter and the retained inbound application operations.

1. Apply the additive EdiDbContext `CustomerEdiEnrollment` migration (`mise run db:migrate`).
   Existing vendor/unlinked profiles remain unchanged. No partners or defaults are seeded.
   Downgrade refuses to discard customer-linked profiles.
2. Open **EDI → Trading partners**, choose Customer and an existing active customer.
   One profile per customer; the saved relationship cannot be reassigned. Keep the agreed
   local/remote ISA qualifiers/IDs, GS application IDs, 00501 / 005010 versions, T/P/I usage and 850 allowlist.
3. Open **EDI → Upload and view X12**, choose a local ASCII/UTF-8 file and the customer profile.
4. Review the customer, PO reference/date, item numbers, quantities and prices.
   Explicitly choose **Create draft sales order**. Select addresses manually on the resulting draft.

## Initial mapping

One ISA interchange, one PO group, one original stand-alone 850 (BEG01=00 / BEG02=SA);
1–200 lines, up to 256 KB / 5,000 segments. Sender/receiver and usage must match the profile.
BEG03 → customer PO reference; BEG05 → order date.
Exactly one PO1 VP seller product identifier matches the exact DERP item number.
Quantity and explicit per-stocking-unit price support four decimal places without rounding.
Units must match stocking units (M→MR, L→LT); no conversions or buyer-item mappings.
Line extensions use the normal Sales currency rounding; import does not substitute standard prices.

REF, PER, N1/N2/N3/N4 and PID are informational/view-only. Addresses and dates are not inferred.
Unsupported segments (including CUR, ITD, DTM, SAC), release orders and price-basis codes block
creation rather than silently dropping business instructions. CTT, if present, must match line count.
Customer payment defaults are captured by the normal draft workflow, not imported from EDI.
The generic viewer still displays valid envelopes that cannot be imported.

## Safety and retained evidence

Preview creates nothing. The protected review carries the uploaded content and expires after
30 minutes. Create rechecks source, profile version, active customer and item resolution.
The source partner check enlists in the atomic Sales transaction; all lines, header, terms and
immutable operation evidence commit together or not at all. Normal authorization and auditing apply.
The source hash and resolved lines are retained in the Sales CreateOrder receipt, not a separate inbox.

Same partner UUID + exact customer PO reference yields a stable command UUID. An unchanged
retry returns the existing order; changed content (including changed envelope controls) conflicts,
even after order editing/cancellation. Duplicate identity does not trim/case-fold the PO reference.
Command ownership still enforces the original actor. No automatic order acceptance, shipment,
billing, posting, acknowledgment, delivery or production readiness claim.

Uploads are not written to server files and client filenames are never used as paths.
Raw source is not archived; retain the original externally if needed. Protected review HTML
contains sensitive business data: responses are no-store, and data-protection keys must be shared
across web instances. This remains the repository's permissive local-development authorization host.

## Generic viewer

Open `/edi/upload` to inspect any transaction supported by the generic X12 envelope codec.
Expand segments for numbered raw elements; padding, empty elements, composite and repetition
delimiters are preserved. Envelope validation is not a full transaction schema or partner guide.

## Setup interview

`edi-partner-enrollment` v3 records reviewed intent with the existing review-note binding.
It does not write profiles, upload files, create orders or certify live exchange. Prior versions
remain unchanged. Routine setup stays at /edi/partners.

## Checks

`mise run test -- tests/DERP.EdiIntegration.Tests` covers mapping, setup, replay, rollback and blockers.
Web multipart/antiforgery/HTML-escaping/view-only tests are in `tests/DERP.Web.Tests/EdiUploadWebTests.cs`.
On this SDK, Razor source generation produces widespread parse errors; the verified test workaround is
`-p:UseRazorSourceGenerator=false` (normal Razor compilation still runs).
