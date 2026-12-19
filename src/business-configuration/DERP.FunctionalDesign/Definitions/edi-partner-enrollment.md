# EDI trading-partner enrollment — offline profiles

Review the exchange agreement before entering a partner profile. This interview records reviewed intent only;
it does not save profiles, enable transaction implementations or activate live delivery. Maintain actual profiles at
/edi/partners and inspect current capabilities at /documentation/edi/x12-document-support. Do not enter passwords or transport credentials.

```fdd-definition
{"formatVersion":1,"id":"edi-partner-enrollment","version":1,"bindingVersion":1,"title":"EDI trading-partner enrollment — offline profiles"}
```

## partner-identifiers
Who is the partner, and have both sides confirmed their ISA qualifiers, interchange IDs and GS application IDs?

**Mapping notes:** DERP.EDI owns TradingPartner.Id (stable UUID), Code (trimmed unique case-insensitive code,
maximum 50 characters in maintenance), Name (maximum 200), Local and Remote X12Party. Qualifier is exactly
2 printable non-space ASCII characters, InterchangeId is 1–15, ApplicationId is 2–15. Local is our company;
remote is the partner. Direction reverses sender/receiver during manual CLI validation. Maintain through
/edi/partners; no customer/vendor foreign keys or item cross-references exist. This essay has review-note binding
only: a human must independently inspect the saved profile, mark the answer reviewed and record disposition.
No profile values are inferred or imported from prose.

```fdd-question
{"id":"partner-identifiers","kind":"essay","required":true,"binding":"review-note"}
```

## envelope-and-documents
Which versions, usage indicator and transaction codes were agreed, and which unsupported integration steps remain?

**Mapping notes:** TradingPartner.InterchangeVersion is five digits, 00401 or later; GroupVersion is the agreed
GS release string (maintenance limits it to 30 characters). UsageIndicator is T (test), P (production indicator)
or I (information). New forms suggest 00501 / 005010 / T; these are not certifications of a transaction guide.
TransactionSets requires at least one three-digit code. Maintenance deduplicates the comma/whitespace-separated
allowlist, used for both inbound and outbound manual checks. TA1 is not a transaction set and is rejected here.
No typed transaction-set or ERP processing support exists, including 850, 855, 810, 997 and 999. Generic envelope
checks are available; business validation, acknowledgments and live transport are unsupported. This review-note
answer records human disposition only and cannot configure an adapter, enable a set or certify readiness.

```fdd-question
{"id":"envelope-and-documents","kind":"essay","required":true,"binding":"review-note"}
```

## storage-and-verification
Who owns offline profile maintenance, sample-file verification and server-file retention?

**Mapping notes:** TradingPartnerFileStore persists one server-local App_Data/edi/partners.json catalog beneath
the web content root, outside wwwroot, shared by this host rather than scoped to a company database. Stable UUIDs,
case-insensitive code uniqueness, version checks and exclusive file locking protect atomic catalog replacement.
TradingPartnerEnrollment.IsActive controls new web exports only; deactivation does not revoke exported files.
Version, UpdatedAt and UpdatedBy retain the latest save, not immutable audit history. Development writes use
web-dev, with permissive dev/test authorization and antiforgery. Export contains only TradingPartner, compatible
with existing edi CLI commands; manually supply --partner and --direction to validate samples. GET never enrolls
or saves a partner. Use persistent server storage/backups; this is not multi-host enrollment or production IAM.
This review-note answer makes no data changes and performs no file, runtime or network verification.

```fdd-question
{"id":"storage-and-verification","kind":"essay","required":true,"binding":"review-note"}
```
