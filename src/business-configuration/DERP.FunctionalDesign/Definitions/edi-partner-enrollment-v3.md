# EDI trading partners — customer 850 imports and vendor previews

Review the agreement, then maintain the profile at /edi/partners. This interview records
human-reviewed intent only; it neither enrolls a partner nor uploads or creates orders.
Versions 1 and 2 remain unchanged. Never enter credentials.

```fdd-definition
{"formatVersion":1,"id":"edi-partner-enrollment","version":3,"bindingVersion":1,"title":"EDI trading partners — customer 850 imports and vendor previews"}
```

## partner-identifiers
Which customer or vendor owns this agreement, and who confirmed the ISA and GS identifiers?

**Mapping notes:** DERP.EdiIntegration owns edi.partners. Choose one explicit Customer or Vendor
role, referencing an existing active master UUID for new enrollment. CustomerId and VendorId
are mutually exclusive, restrictive foreign keys and separately unique; saved links cannot be
reassigned. Legacy imports alone may remain Unlinked until explicitly enrolled.
Code is unique uppercase (up to 50), name up to 200. Local is our company; remote is the partner.
ISA qualifiers are 2 characters, interchange IDs 1–15 and GS application IDs 2–15.
Use /edi/partners or the customer/vendor record's setup link. No names, links or identifiers
are inferred from this essay. Reviewers must independently inspect current master data.

```fdd-question
{"id":"partner-identifiers","kind":"essay","required":true,"binding":"review-note"}
```

## envelope-and-documents
Which document flow was agreed, and have the versions, usage, item numbers and unsupported terms been reviewed?

**Mapping notes:** Profiles retain ISA version, GS version, T/P/I usage and transaction allowlist.
Customer import at /edi/upload requires an active customer-linked profile with 850 enabled,
ISA 00501 / GS 005010 and matching inbound ISA/GS identities and usage. One group with one
original BEG00=00, BEG02=SA 850 per file, with 1–200 PO1 lines. BEG03 becomes the customer PO
reference, BEG05 the order date. Exactly one VP product identifier per line matches the DERP
inventory item number, never a fuzzy name or buyer-item match. Explicit quantity and per-unit
price must fit numeric(19,4) without rounding. UOM must match the item's stocking unit
(M→MR, L→LT); no quantity conversions. Informational REF/PER/N1/N2/N3/N4/PID data stays in
the viewer, not order policy. Other segments, including charges, currency, payment terms
and delivery-date rules, block import rather than being silently applied.
Select addresses manually on the draft; the normal draft workflow captures customer payment
defaults. The vendor outbound 005010 demo remains test-only with fixed controls; do not send.
Neither flow certifies a partner guide. This essay enables nothing automatically.

```fdd-question
{"id":"envelope-and-documents","kind":"essay","required":true,"binding":"review-note"}
```

## storage-and-verification
Who reviews each uploaded order, resolves failures and verifies duplicate protection before using this workflow?

**Mapping notes:** Generic viewing needs no partner selection and creates no ERP records.
Upload limit is 256 KB / 5,000 segments. Explicit draft creation follows a protected 30-minute
review; source, profile version and item resolution are rechecked. Partner validation joins the
atomic Sales operation transaction. Same partner UUID and exact PO reference reuse one stable
command UUID; exact retries return the existing order, changed duplicates fail. Source hash,
resolved lines and order evidence remain in the immutable Sales operation receipt.
This is application import duplicate protection, not transport replay detection or a durable inbox.
Raw uploaded files are not archived. Partners stay in the company database with audit/version stamps.
No acceptance, stock movement, billing, posting, acknowledgment or transport is performed.
Development authorization is permissive; no production IAM claim. Reviewer notes configure
nothing and cannot attest to live transport or runtime readiness.

```fdd-question
{"id":"storage-and-verification","kind":"essay","required":true,"binding":"review-note"}
```
