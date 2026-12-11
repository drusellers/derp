# Durable EDI — partners and exact business references

Review the agreement, then maintain real configuration at /edi/partners and process retained documents at /edi.
This interview records reviewed intent only. It never creates partners, mappings, addresses or orders and never
enables transport. Versions 1–3 remain interpretable unchanged; their former upload instructions are historical.
Never enter credentials or complete customer purchase orders in interview answers.

```fdd-definition
{"formatVersion":1,"id":"edi-partner-enrollment","version":4,"bindingVersion":1,"title":"Durable EDI — partners and exact business references"}
```

## partner-identifiers
Which existing customer or vendor owns this agreement, and who confirmed its ISA/GS identifiers?

**Mapping notes:** DERP.EdiIntegration owns edi.partners. New enrollment uses an existing active Customer or
Vendor UUID, never an inferred name. Local/remote ISA qualifiers, interchange IDs, GS application IDs, versions,
usage and allowlist are maintained by PartnerOperations at /edi/partners. Existing customer/vendor links are
retained, unique and cannot be reassigned. Unlinked is only a legacy transition state. This answer records a
human decision; it creates no enrollment and does not verify the referenced master automatically.

```fdd-question
{"id":"partner-identifiers","kind":"essay","required":true,"binding":"review-note"}
```

## envelope-and-documents
Which supported document flow and business instructions were agreed, and which unsupported terms need clarification?

**Mapping notes:** The operational inbound channel supports one original stand-alone 005010 850 per interchange,
BEG01=00 / BEG02=SA, with 1–200 PO1 lines. Matching active customer agreement, quantities/prices fitting four
places without rounding, exact stocking-unit compatibility and existing masters are required. There is no UOM
conversion, CUR/ITD/DTM/SAC mapping, automatic approval/allocation or fulfillment. Outbound PO preview remains
test-only; no transport or acknowledgment is available. /edi/upload is view-only; /edi/receive archives exact bytes.
These notes enable nothing and are not implementation-guide certification.

```fdd-question
{"id":"envelope-and-documents","kind":"essay","required":true,"binding":"review-note"}
```

## item-reference-policy
Who verifies the partner's external item identifiers against existing inventory items, including conflicting pairs?

**Mapping notes:** Use PartnerReferenceOperations.SaveItem and /edi/partners/{partnerId}/item-references.
Inputs are stable mapping UUID, partner UUID, exact VP/BP/UP/VN qualifier, case/space-preserving external identifier, existing
ItemId, IsActive and ExpectedVersion. Identity is partner/qualifier/external identifier; it is not reassigned.
All known supplied pairs must identify the same item. Unknown secondary pairs remain visible; an unmapped VP
may match an exact DERP item number for compatibility. Explicit inactive mappings suppress fallback. No fuzzy
matching or item creation occurs. MaintainEdiReferences plus target read permission, optimistic concurrency,
parent locking and fresh processing review are required. This essay saves no mapping: reviewers must inspect
actual inventory and saved configuration independently. A missing item is resolved in Inventory first.

```fdd-question
{"id":"item-reference-policy","kind":"essay","required":true,"binding":"review-note"}
```

## location-reference-policy
Which existing customer ship-to and bill-to addresses match the partner's external location identifiers?

**Mapping notes:** Use CustomerAddressOperations to maintain customer-owned addresses, then
PartnerReferenceOperations.SaveLocation at /edi/partners/{partnerId}/location-references. Inputs are mapping UUID,
partner UUID, ST/BT role, exact qualifier/external identifier, existing role-specific AddressId, IsActive and
ExpectedVersion. Composite restrictive FKs and owner validation require the address to belong to the enrolled
customer. Inline postal instructions must agree; extra or conflicting delivery instructions block processing.
Mapping/address versions fence approval. Sales captures reviewed snapshots atomically when creating the draft;
no address is invented and no tax or freight is inferred. This answer records intent only and cannot attest to
an address/mapping being saved, active or valid.

```fdd-question
{"id":"location-reference-policy","kind":"essay","required":true,"binding":"review-note"}
```

## storage-and-verification
Who reviews retained transactions, resolves exceptions and verifies replay and conflict behavior before use?

**Mapping notes:** edi.documents retains original bytea and SHA-256; edi.transactions owns ST/SE identity,
review/result linkage and processing state; edi.processing_attempts retains immutable completed diagnostics and
review evidence. Unknown/ambiguous partners require explicit authorized resolution, never guessing. Exact
partner/PO identity fences duplicates, with an envelope-independent business fingerprint and conservative
legacy receipt compatibility. A 30-minute actor-bound preview and explicit confirmation create only a draft or
associate an unchanged existing order. Changed content conflicts; edited/cancelled orders are never recreated.
EDI completion and its Integration event commit with Sales creation. Failure/interruption history survives;
retry requires fresh review. Dashboard widgets count actual persisted states, not seeded metrics. No automatic
worker or production IAM/transport-readiness claim follows from these notes. Maintain configuration and execute
operations through their authorized owner boundaries; this interview configures nothing automatically.

```fdd-question
{"id":"storage-and-verification","kind":"essay","required":true,"binding":"review-note"}
```
