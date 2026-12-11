# Durable EDI — increment 1 implementation report

> Historical increment-1 report. For the subsequent operational-processing delivery, see
> [increment 2](edi-increment-2-report.md) and the [current workflow](edi-sales-order-import.md).

## Scope and status

Delivered **increment 1 only**, plus thin receipt/inspection CLI and API adapters. The full requested
iteration and its 13-step shirt-business demonstration are **not complete**. Increments 2–3 remain work.
No operational screen claims that receipt inspection creates a sales order.

## Repository findings

- `/edi/upload` is view-only; its prior partner/creation instructions were obsolete.
- `Inbound850`, `Inbound850Operations` and `SalesAccounting.CreateImportedDraft` remain implemented.
- Existing creation uses deterministic partner/PO command identity, Sales receipts and source validation
  enlisted in the PostgreSQL Sales transaction. Those contracts and fingerprints were not changed.
- Existing fingerprints include envelope controls. Changing that behavior needs an explicit legacy-receipt
  compatibility strategy; this increment does not silently reinterpret previous Sales evidence.
- Module declarations, company DbContexts, resource authorizers, conventional entity screen templates,
  native PostgreSQL transactional events and scoped scheduling infrastructure are the existing extension points.

## Implemented

Migration: `src/hosts/DERP.Migrations/Migrations/Edi/20261211183029_DurableEdiDocuments.cs`, with designer
and updated `EdiDbContextModelSnapshot`.

Tables:

- `edi.documents`: original `bytea`, physical SHA-256, receipt source/filename/actor/time, envelope identity,
  optional partner and JSONB diagnostics.
- `edi.transactions`: one row per ST/SE, document ordinal, controls/version/reference, controlled status,
  reserved business fingerprint and result linkage fields.
- `edi.processing_attempts`: numbered retained actor/processor/version/outcome/JSONB evidence, with at most
  one unfinished attempt per transaction.

PostgreSQL triggers protect original receipt evidence, transaction source identity and completed attempts;
evidence cannot be deleted. Restrictive FKs, status/result consistency checks and operational/identity
indexes are included. Downgrade refuses to discard retained documents. No external storage or compression.

`EdiDocumentOperations` supplies `Receive`, `Inspect`, `List`, `Get` and `GetTransaction`, registered in DI
and module public surfaces. Permissions are `ReceiveEdiDocument`, `ListEdiDocuments`, `ReadEdiDocument`
and `ReadEdiTransaction`; partner resolution also checks `ReadEdiPartner`.

Receipt commits before parsing. Malformed UTF-8/X12 is retained with diagnostics. Valid interchanges retain
all transaction identities, including unsupported and multiple sets. Exact ISA partner lookup does not
choose among ambiguous candidates. Supported single 850 interpretation reuses `Inbound850`, not a second
business mapper. Inspection is row-locked, atomic and safely resumable in a fresh operation scope.

All retransmissions are retained as separate receipts; indexed physical hashes connect identical payloads.
Envelope controls are intentionally not globally unique. No business-order deduplication is claimed here.

## Hosts and discovery

- UI: `/edi/receive`, `/edi/inbox`, `/edi/outbox`, `/edi/documents/{id}`, `/edi/transactions/{id}`.
- Original-byte download and reuse of the existing X12 hierarchy/segment viewer.
- Canonical direct-load routes; unknown UUIDs return 404. Existing `/edi/documents` support guide remains.
- Entity templates, stable navigation destinations and existing Administration starter navigation reused.
  No new composed record layouts, widget registry or seeded metrics.
- CLI: `edi receive`, `edi inbox list`, `edi document show`, `edi document inspect`, `edi transaction show`.
  Existing file utilities remain database independent. Operational commands use ordinary explicit company
  connections and trusted-local actor conventions. Generated CLI reference refreshed.
- API: receipt/list/detail/resume-inspection/transaction-detail under `/api/oms/edi`, using shared operations,
  antiforgery, authorization and Problem Details. JSON receipt payload is base64 original bytes.
- Module operation/permission/resource catalogs, storage coverage and host discovery updated.

No events were added, published or consumed. No background processing was enabled.

## Verification

- `dotnet test tests/DERP.EdiIntegration.Tests --no-restore`: **46 passed** on real PostgreSQL.
- `dotnet test tests/DERP.EDI.Tests --no-restore`: **38 passed**.
- Focused web EDI/resource/navigation/screen-template tests, with `-p:UseRazorSourceGenerator=false`:
  **42 passed**.
- Focused CLI EDI/reference tests: **6 passed**.
- Module Management suite: **16 passed, 1 failed**. The remaining failure identifies the existing unrelated
  missing public-surface declaration `DERP.ProcureToPay.PurchasingAccounting.ReceivingInquiry(System.DateOnly)`.
  Purchasing implementation/declarations were not modified to conceal that failure.
- Web host and CLI builds succeeded, with existing nullable warnings in Finance/CLI code.
- `dotnet ef migrations has-pending-model-changes --project src/hosts/DERP.Migrations --context EdiDbContext`:
  **no pending model changes**.
- `git diff --check`: clean.

New tests cover exact bytes/BOM/line breaks, malformed and invalid-UTF8 retention, unsupported/multiple
sets, unknown/ambiguous/mismatched partners, identical concurrent receipts, EF and direct-SQL immutability,
injected transient rollback with retained raw evidence, concurrent inspection recovery, authorization,
separate real company databases, canonical links/direct loads/404s, antiforgery, escaping and receipt
visibility across CLI/API/UI. Existing Sales replay/creation/rollback tests continue to pass.
Only disposable test databases were migrated; no application database was upgraded automatically.

## Remaining work and recommended next increment

Implement increment 2 as a focused transactional slice:

1. Processor registry/contract with the initial 850 processor delegating to the existing import boundary.
2. Explicit source-bound preview/approval/process operations, reviewed dependency fencing and durable
   failed/abandoned attempt recovery.
3. A transport-independent business fingerprint with compatibility for legacy Sales receipts.
4. Concurrency-safe partner/PO business identity and atomic Sales creation, EDI completion and result links.
5. Transactional EDI-owned events through the existing publisher; never emit Sales-owned lifecycle facts.
6. Operational preview/process/retry adapters and bidirectional order/source navigation.

Then increment 3: retain all typed product identifiers; item/location mapping tables and authorized/versioned
maintenance; customer address ownership validation; guided-task-ready diagnostics and exception resolution;
attention queues, real persisted-data widgets and the ACME shirt demonstration. No transport, acknowledgments,
automatic approval/allocation, UOM conversions or LLM mapping should be introduced.

Known limits: bounded lists/history without full pagination; no outbound creation; no explicit ambiguous-partner
resolution yet; no mappings, stale-review approval contract or retained-transaction order creation. A failed receive
after the raw commit may leave a `Received` receipt even though the caller sees an error: inspect the inbox before
resubmitting and explicitly resume inspection. Do not interpret the archive as an exactly-once business channel.
