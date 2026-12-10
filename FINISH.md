# Features to finish

Original static-review baseline: `25ad48b`; historical targeted recheck: `21cc6c5`. This document now includes completion work and a targeted documentation/source reconciliation against `b49b321` plus the current working tree. It is not a fresh whole-repository audit or browser walkthrough.

Keep three states separate: **completed interfaces**, **concrete unfinished workflows**, and **planned/deferred capabilities**. A contract, simulation or historical arithmetic helper is not an implemented runtime feature. Original item numbers are retained for traceability; gaps in numbering are intentional.

## Current disposition

- **Completed:** 2 packaged measurements, 3 partial invoicing, 4 accounting inquiries, 6 cash navigation, 9 SMTP, 14 local authentication foundation (not resource authorization). Verification below records the respective completion runs, not a new full-suite run.
- **Unfinished workflows:** 14 fail-closed resource authorization/direct-access audit (authentication foundation is implemented), 5 setup-data import UI.
- **Selected financial direction, not an interface fix:** 1 FIFO Cost Management/COGS. The moving-average runtime proposal is superseded; no costing implementation is authorized by this document.
- **Explicitly deferred:** 8 transient/interactive composition execution, 11 broader EDI trading, 12 live tax/freight providers, 13 return-to-refund execution. Existing bounded behavior remains supported; these are not immediate completion promises.

This reconciliation checked host identity registrations, Stock's quantity-only boundary, import/UI surfaces, transient discovery, RTR unavailability and provider implementations. It refreshed host evidence links and reconciled the FIFO direction with [FMS evolution](plans/fms-evolution.md). No tests, builds, migrations or application-database changes were run for that documentation-only reconciliation. Subsequent authentication implementation/verification is recorded below.

## Completed since review

- [x] **14. Local authentication foundation:** IAM-owned one-time `sa` provisioning with PostgreSQL advisory/table fences, immutable completion history, patched framework password hashing/rehashing and durable hashed session references. The host provides actual-loopback-only setup, login and CSRF-protected logout, bounded rate limits, protected session cookies, 30-minute idle / 8-hour absolute expiry, per-request active-account checks and UUID audit identity. UI/API operational access is gated before screen execution; operational APIs return RFC 9457 503 `engine_setup_required` before initialization, then 401 `login_required`, with distinct storage failures. API-only hosting never redirects to unavailable UI; worker principals and trusted-local MCP/CLI boundaries remain separate. Authentication **does not** implement resource authorization.
  - Verified: 12 IAM tests, 23 migration tests, 11 real HTTP authentication/error tests, 49 focused authentication/runtime/ownership/resource-discovery Web checks, 40 focused HTTP/catalog/form checks and 27 business/restrictive-authorizer regression checks passed in separate runs (overlapping selections, not additive suite coverage). A real Playwright login → protected Finance → logout → denied access → fresh login scenario passed on a uniquely named migrated disposable database, then that database was dropped by exact name. Solution build, TypeScript checks and 18 client unit tests pass; idempotent IAM deployment SQL was generated for review.
  - The all-in-one Web attempt was aborted after excessive test-host memory growth; it is not a green full regression. Early CSRF/readiness-ordering/form/catalog failures were corrected and rerun in focused selections. Finish the remaining regression with the existing bounded-batch runner. No working ERP database migration/reset was performed.
  - See [authentication behavior and boundaries](docs/authentication.md), [plan/status](plans/authentication.md), [IAM service](src/platform/DERP.IAM/Authentication/IamAuthentication.cs), [request gate](src/hosts/DERP.Host/Authentication/AuthRequestGate.cs), [IAM tests](tests/DERP.IAM.Tests/AuthenticationTests.cs) and [real HTTP tests](tests/DERP.Web.Tests/AuthenticationWebTests.cs).

- [x] **3. Partial invoicing:** Sales and purchasing order forms now explicitly choose all remaining quantities or selected partial quantities. Sales selects order lines; receipt-matched vendor entry selects individual receipt lines, even when receipts share an order line. The forms show ordered/received, draft-reserved, posted and remaining eligible quantities. Blank/zero selected quantities omit a line; invalid selections retain their entered values and command identity. Existing operations remain authoritative for authorization, transactional reservations, cancellation release, cent rounding and canonical retry matching; no second invoice-preparation engine or schema change was introduced.
  - Verified: 9 focused partial-invoicing Web tests plus 3 existing end-to-end/charge-entry regression tests passed against disposable databases. Coverage includes invalid/empty/negative/foreign selections, stale reservations, cancellation release, identical versus changed retries, competing preparations, rounded value conservation, unsafe cent splits, explicit all-remaining selection and receipt-line identity. Host builds; no browser walkthrough was run.
  - See [shared selection form](src/hosts/DERP.Host/Pages/Shared/_InvoiceSelection.cshtml), [Sales handler](src/hosts/DERP.Host/Pages/OrderToCash/Orders/Details.cshtml.cs), [Purchasing handler](src/hosts/DERP.Host/Pages/ProcureToPay/Orders/Details.cshtml.cs) and [Web tests](tests/DERP.Web.Tests/PartialInvoicingWebTests.cs).

- [x] **4. Accounting inquiries:** Authorized customer/vendor as-of statement pages at `/master-data/customers/{id}/statement` and `/master-data/vendors/{id}/statement`, linked from counterparty details/editors. Finance links canonical AR, AP and received-not-invoiced reconciliation routes under `/finance/reconciliation/{kind}`. Statements show open invoice numbers, unapplied money and net balances; receiving detail and its GL comparison share one serializable snapshot. Guidance explains inclusive accounting/application dates, draft exclusion, functional currency and manual control-account GL differences. Aging remains separate and unimplemented.
  - Verified: 8 focused Web tests and 3 Accounting tests passed against disposable databases, covering direct routes, unknown identities, restrictive authorization, invalid/inclusive dates, unapplied money, manual GL differences and snapshot-consistent reads during concurrent posting/application. Host builds; no browser walkthrough was run.
  - See [customer statement](src/hosts/DERP.Host/Pages/MasterData/Customers/Statement.cshtml), [vendor statement](src/hosts/DERP.Host/Pages/MasterData/Vendors/Statement.cshtml), [reconciliation page](src/hosts/DERP.Host/Pages/Finance/Reconciliation.cshtml), [purchasing inquiry operations](src/operations/DERP.PurchasingOperations/PurchasingReports.cs), [Web tests](tests/DERP.Web.Tests/AccountingInquiryWebTests.cs) and [snapshot tests](tests/DERP.Accounting.Tests/ReceivingInquiryTests.cs).

- [x] **6. Cash-document navigation:** Receipt/payment details identify and link authorized counterparties and source orders independently of guided-process visibility. Application invoice numbers are batch-resolved from authorized invoice identities rather than loaded per application. Denied/missing references render explicit unavailable messages without their labels or links; absent source provenance says “No source order.” A denied invoice reference no longer hides the otherwise authorized cash document. Posting boundaries remain unchanged.
  - Verified: 12 focused Web navigation/regression tests passed against disposable databases, including guided-process on/off, resource-specific invoice denial, multiple applications, counterparty/source-order denial on GET and invalid-POST redisplay, cash-document read denial and posting recovery. Host builds; no browser walkthrough was run.
  - See [receipt model/view](src/hosts/DERP.Host/Pages/OrderToCash/Receipts/Details.cshtml.cs), [payment model/view](src/hosts/DERP.Host/Pages/ProcureToPay/Payments/Details.cshtml.cs), [navigation tests](tests/DERP.Web.Tests/CashDocumentNavigationTests.cs) and [cash regression tests](tests/DERP.Web.Tests/CashWorkflowCompletionTests.cs).

- [x] **9. SMTP email delivery:** MailKit submission with required STARTTLS/implicit TLS, certificate validation, optional password authentication, bounded timeout/cancellation and sanitized failures without fallback/retries. Settings → Email owns configuration-backed maintenance, write-only password preserve/clear and an explicit rate-limited test email using fresh saved values plus deployment overrides. FDD v2 maps only non-secret settings; historical v1 stays unchanged. Credentials use the existing plaintext configuration store; encrypted settings and a transactional-email HTTP API adapter remain separate TODOs.
  - Verified: 17 email transport tests, 114 FDD tests, 13 focused Web settings tests, 17 module-management tests and 22 runtime-role/module-settings Web tests passed against controlled local SMTP endpoints/disposable databases. Host builds; no real SMTP provider account or browser walkthrough was used.
  - See [email infrastructure](src/platform/DERP.Email/README.md) and [implementation plan](plans/smtp-email.md).

- [x] **2. Packaged item measurements:** CLI `item measurements list|add|update|remove` and browser `/master-data/items/{id}/measurements`, linked from the item overview/editor. Existing domain methods preserve immutable stocking UOM/profile scope and explicit units. Profile edits/removal require current versions; browser forms retain invalid input and enforce owning-item read/maintenance authorization plus antiforgery. The loader remains unchanged; no new schema/configuration is required.
  - Verified: 40 CLI master tests, 41 Inventory tests, 12 focused Web tests and 4 Playwright scenarios (390/1440px, JavaScript off/on) passed against disposable databases.
  - See [CLI commands](src/hosts/DERP.CLI/README.md) and [Inventory maintenance](src/subsystems/ims/DERP.Inventory/README.md#maintenance-interfaces).

## Concrete unfinished workflows

### 14. Resource authorization — authenticated local workbench remains permissive

**Present:** Local authentication is implemented above. Operational requests have verified user UUIDs, and worker execution retains separate service principals. Existing resource-aware operation/UI seams and restrictive-authorizer tests remain available.

**Missing:** `AuthenticatedWorkbenchAuthorizer` still permits business operations for authenticated requests. There is no production resource-policy or user-role/grant model. Login, the `sa` username, Work as roles, navigation and layout visibility are not resource permission grants.

- [ ] Separately design fail-closed resource policies before any non-local deployment.
- [ ] Audit direct host/module reads and writes as well as operation boundaries under restrictive authorizers; an authentication gate does not complete that audit.
- [ ] Keep presentation role selection separate from permission grants; preserve antiforgery, stable audit identity, command replay and worker authority.
- [ ] Remediate remaining legacy HTTP error responses to RFC 9457 without claiming the authentication slice fixed every older API.

**Evidence:** [request/worker identity registrations](src/hosts/DERP.Host/Runtime/SharedApplicationServices.cs), [verified request identity and permissive workbench policy](src/hosts/DERP.Host/Authentication/RequestIdentity.cs), [authentication boundaries](docs/authentication.md).

### 5. Setup data import — working loader, no first-class onboarding workflow

**Present:** The JSON-directory loader supports offline validation, preview, transactional execution, modes and source diagnostics. CLI commands expose those stages.

**Missing:** There is no general setup-data upload/staging/run UI. Onboarding does not own an import run or copy initiated imports into a designated import location. EDI upload and legacy partner import are separate, specialized workflows—not general setup import.

- [ ] Add bounded, authorized source staging with a stable snapshot/fingerprint.
- [ ] Provide validate → preview → explicit run from the UI, with retained diagnostics and retry behavior.
- [ ] Link import results to onboarding without treating successful loading as production readiness.
- [ ] Keep the existing loader/domain validation authoritative rather than creating a second import engine.

**Evidence:** [loader implementation](src/integrations/DERP.DataLoader/DataLoader.cs), [directory contract and limits](src/integrations/DERP.DataLoader/README.md), [CLI](src/hosts/DERP.CLI/DataLoadCommands.cs), [explicit backlog](TODO.md).

## Planned financial capability — detailed design required

### 1. Inventory costing and COGS — FIFO selected, runtime not implemented

**Present:** Stock owns immutable quantity movements and a shared transaction-aware writer. Purchase receipts already debit Inventory / credit GRNI. Historical `MovingAverageCost` arithmetic and tests remain useful reference code, but are neither FIFO implementation nor a reason to resume the old runtime design.

**Missing:** FIFO cost books/profiles/scopes/layers, acquisition and consumption evidence, supported activation/cutover, shipment COGS, valuation and inventory-to-GL reconciliation. Quantity posting remains unvalued at runtime. A financial valuation scope is not automatically a warehouse or bin.

**Decision:** Stay with **FIFO**, as selected by [FMS evolution](plans/fms-evolution.md). Cost Management is a later FMS phase following Accounting Engine; that roadmap authorized Mature Ledger Phase 1 only. The [old moving-average plan](plans/inventory-costing-and-cogs.md) is historical, not an executable backlog. This document does not authorize either later phase.

Before runtime work:
- [ ] Prepare and review a detailed FIFO plan against the then-current code, including Accounting Engine dependency/handoff and explicit synchronous versus asynchronous consistency boundaries.
- [ ] Define financial ownership/scopes, immutable layers and consumption evidence, deterministic source/predecessor ordering, transfers, exact depletion/rounding, backdated activity and no-negative-valuation behavior.
- [ ] Define reviewed opening/cutover for existing quantity-only activity without inventing cost history, resetting data or duplicating existing Inventory/GRNI journals.
- [ ] Cover every supported financially relevant Stock writer: valued effects or explicit durable exceptions, with no silent quantity-only bypass after activation.
- [ ] Include account setup/FDD, valuation and GL reconciliation, authorized interfaces, source traceability and migration/concurrency/retry/rollback acceptance gates.

**Evidence:** [current FMS direction and Cost boundaries](plans/fms-evolution.md), [Stock boundary](src/subsystems/wms/DERP.Stock/StockOperations.cs), [Stock documentation](src/subsystems/wms/DERP.Stock/README.md), [historical arithmetic](src/subsystems/wms/DERP.Stock/MovingAverageCost.cs) and [tests](tests/DERP.Stock.Tests/MovingAverageCostTests.cs).

## Deliberately deferred extensions with existing foundations

These are not accidental regressions or promises that the current slice is broken. They need explicit scope decisions before implementation. Do not turn this list into placeholder projects, executable-looking UI or competing domain engines.

### 8. Transient/interactive UI composition — contracts only

**Present:** Widget usage/portability metadata, transient overlay/standalone request contracts, discovery and capability inspection exist.

**Missing:** `TransientCompositionDescriptor.Current` advertises `ExecutionSupported = false`; discovery marks the capability `NotImplemented`. There is no accepting render/preview/store endpoint, session ownership/expiry implementation or extracted interactive widget runtime. Sales Posting remains a conventional form.

**Disposition:** Retain the current non-executable contract/discovery boundary as deferred. No execution implementation is selected by this cleanup; revisit only for a concrete caller/workflow.
- [ ] Before selecting implementation, plan authorized ownership, bounded lifetime, context resolution and rendering without bypassing business-operation authorization.
- [ ] Preserve form ownership, antiforgery, concurrency, validation and redirect behavior for any interactive extraction.

**Evidence:** [contracts](src/platform/DERP.UserInterfaceManagement/Widgets/WidgetUsageDefinition.cs), [discovery status](src/platform/DERP.UserInterfaceManagement/Discovery/UiCapabilityQueries.cs), [documented execution boundary](docs/ui-capabilities.md#deferred-compositioninteractivity).


### 11. EDI trading — bounded drafts/previews, not an end-to-end exchange

**Present:** Generic X12 viewing, partner enrollment, reviewed inbound original 005010 850 draft-order creation with duplicate protection, and test-only outbound PO 850 preview.

**Missing:** Broader document-specific processing, customer-specific item crosswalks, acknowledgments and production send/retry/control-number workflows. Inbound addresses/contacts are informational; supported drafts still need manual address selection.

- [ ] Choose a concrete next partner/document slice instead of claiming full EDI support.
- [ ] Add durable outbound control numbers, transport/retry evidence and acknowledgment handling if moving beyond preview.
- [ ] Add explicit partner item/address mappings and supported-term validation before expanding inbound automation.

**Evidence:** [inbound reader and rejected terms](src/integrations/DERP.EDI/Inbound850.cs), [integration boundary](src/integrations/DERP.EdiIntegration/README.md), [document support UI](src/hosts/DERP.Host/Pages/Edi/Documents.cshtml), [import limits](docs/edi-sales-order-import.md).

### 12. Tax and freight providers — working simulations, no live adapters

**Present:** Tax calculation and freight quote contracts, configurable simulated rates/exemptions, demo carrier/service catalogs, Ship Via selection and retained provider evidence.

**Missing:** Live tax-provider adapters and carrier rates/labels/tracking. Demo freight uses fixed per-order amounts/calendar-day estimates; tax simulation is not legal jurisdiction determination. Carrier success-rate scoring is also absent.

- [ ] Implement a selected live provider with explicit credentials, timeouts, provider correlation and failure/retry semantics.
- [ ] Add corresponding supported settings/FDD prerequisites and evidence; do not turn a provider selection into a false readiness claim.
- [ ] Keep labels/tracking and tax commit/remit/refund separately scoped from quote/calculation contracts.

**Evidence:** [tax interface/simulation](src/platform/DERP.Tax/TaxProvider.cs), [freight interface/simulation](src/operations/DERP.SalesOperations/FreightProvider.cs), [Ship Via limitations](src/hosts/DERP.Host/Pages/Settings/ShipVia.cshtml), [FDD provider blockers](src/business-configuration/DERP.FunctionalDesign/DesignPlanning.cs).

### 13. Return-to-refund — teaching definition, no business execution

**Present:** RTR has a process definition and lessons covering authorization, receiving, inspection, disposition, credit and settlement.

**Missing:** Every operational step is explicitly unavailable. There are no merchandise-return authorization/receipt/disposition operations, credit memos, credit applications or customer refunds behind that guide.

- [ ] Design independent OMS/WMS/FMS operations with original-document lineage and over-return/over-credit protections.
- [ ] Resolve valuation/COGS reversal before adding return accounting.
- [ ] Attach the learning flow only after real operations exist; approval “ReturnOrder” means correction, not merchandise return.

**Evidence:** [unavailable steps](src/hosts/DERP.Host/Processes/ReturnProcessSteps.cs), [unavailable-state handling](src/hosts/DERP.Host/Pages/Processes/Details.cshtml.cs), [guided-process scope](docs/guided-processes.md).

## Suggested order and exclusions

1. Keep the authenticated host local. Design/review fail-closed resource policies and audit direct access before any non-local deployment; finish the remaining batched Web regression. Authentication alone is not production authorization.
2. Complete the bounded setup-import workflow when selected, reusing the existing loader.
3. For financial expansion, detail/review Accounting Engine and then FIFO Cost Management according to the FMS roadmap. Do not resume the superseded moving-average runtime checklist.
4. Leave transient composition, broader EDI, live providers and return execution explicitly deferred until a concrete slice is selected. Completed interface work above is not reopened.

Not counted as half-implemented: aging, subscriptions, multi-company/currency, custom fiscal calendars, manufacturing, warehouse waves/replenishment/cycle counts, and other roadmap-only capabilities. Existing quantities, direct receiving and outbound preparation should not be labelled broken just because larger ERP capabilities are absent. Optional persisted learning sessions are also deferred, not required to make the working stateless OTC/PTP walkthroughs correct.

The older [feature checklist](docs/feature-checklist.md) contains historical findings: F01–F05 are explicitly completed, and current navigation has moved on. Those completed items are not reopened here. No application code was changed and no build, test suite, migration or application-database mutation was run for the original review. Subsequent completion work and verification are recorded above.
