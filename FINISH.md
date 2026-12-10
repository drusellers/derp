# Features to finish

Source review baseline: `25ad48b`, including the current working tree. This is a static review of domain code, host adapters, UI, tests and implementation notes—not a browser walkthrough or a claim that tests pass.

“Half-implemented” means an identifiable foundation exists, but part of the intended workflow is missing. The first section contains concrete completion gaps; the second separates intentionally deferred extensions. DERP is a learning ERP, so a production-sized feature wishlist is not the goal. Priorities below are suggested sequencing, not defect severity.

## Targeted recheck — `21cc6c5`

The original baseline below is not a fresh whole-repository audit. A targeted source recheck confirmed partial-invoicing browser selection and cash-document navigation gaps remain, transient composition still advertises no execution, and SMTP was still unsupported at that recheck (subsequent completion is recorded below). Authentication is now designed in [the authentication plan](plans/authentication.md), but not implemented. The unified host lives at `src/hosts/DERP.Host`; older `DERP.Web` source links below need refreshing. No tests or browser walkthrough were run for this recheck. Revalidate provider/FMS findings against changes since the original baseline before treating every missing item as current.

## Completed since review

- [x] **9. SMTP email delivery:** MailKit submission with required STARTTLS/implicit TLS, certificate validation, optional password authentication, bounded timeout/cancellation and sanitized failures without fallback/retries. Settings → Email owns configuration-backed maintenance, write-only password preserve/clear and an explicit rate-limited test email using fresh saved values plus deployment overrides. FDD v2 maps only non-secret settings; historical v1 stays unchanged. Credentials use the existing plaintext configuration store; encrypted settings and a transactional-email HTTP API adapter remain separate TODOs.
  - Verified: 17 email transport tests, 114 FDD tests, 13 focused Web settings tests, 17 module-management tests and 22 runtime-role/module-settings Web tests passed against controlled local SMTP endpoints/disposable databases. Host builds; no real SMTP provider account or browser walkthrough was used.
  - See [email infrastructure](src/platform/DERP.Email/README.md) and [implementation plan](plans/smtp-email.md).

- [x] **2. Packaged item measurements:** CLI `item measurements list|add|update|remove` and browser `/master-data/items/{id}/measurements`, linked from the item overview/editor. Existing domain methods preserve immutable stocking UOM/profile scope and explicit units. Profile edits/removal require current versions; browser forms retain invalid input and enforce owning-item read/maintenance authorization plus antiforgery. The loader remains unchanged; no new schema/configuration is required.
  - Verified: 40 CLI master tests, 41 Inventory tests, 12 focused Web tests and 4 Playwright scenarios (390/1440px, JavaScript off/on) passed against disposable databases.
  - See [CLI commands](src/hosts/DERP.CLI/README.md) and [Inventory maintenance](src/subsystems/ims/DERP.Inventory/README.md#maintenance-interfaces).

## Concrete completion gaps

### 1. Inventory costing and COGS — arithmetic exists, runtime integration does not

**Present:** `MovingAverageCost` implements receipt, issue and transfer arithmetic, including rounding residuals, value conservation and exact depletion. Focused unit tests exist.

**Missing:** Stock posting remains explicitly quantity-only. The arithmetic has no runtime callers outside its tests; there are no persisted cost pools or integrated valuation/COGS effects.

- [ ] Persist per-item/per-warehouse cost pools and immutable movement valuation evidence.
- [ ] Implement reviewed opening valuation/cutover without reposting historical purchase accruals.
- [ ] Integrate receipts, issues, adjustments, transfers and shipment COGS atomically with quantity movements and GL effects.
- [ ] Add account setup/FDD, valuation inquiries, inventory-to-GL reconciliation, and concurrency/retry/rollback tests.

**Evidence:** [arithmetic](src/subsystems/wms/DERP.Stock/MovingAverageCost.cs), [quantity-only posting](src/subsystems/wms/DERP.Stock/StockOperations.cs), [tests](tests/DERP.Stock.Tests/MovingAverageCostTests.cs), [existing implementation plan](plans/inventory-costing-and-cogs.md).

### 3. Partial invoicing — supported by operations, not selectable in browser forms

**Present:** Sales invoice preparation accepts an order-line/quantity dictionary; purchase invoice preparation accepts a selected quantity dictionary. The Sales CLI exposes selection through `--file`.

**Missing:** Both browser order handlers omit `quantities`, selecting all remaining eligible quantities. A user cannot enter a smaller invoice selection there, even though the business boundary supports it.

- [ ] Add explicit line/quantity selection to customer invoice preparation and receipt-matched vendor invoice entry.
- [ ] Show remaining eligible quantities and preserve selection after validation failures.
- [ ] Test draft reservations, partial rounding, competing preparations and retry request matching through the browser adapter.

**Evidence:** [Sales operation](src/operations/DERP.SalesOperations/SalesAccounting.cs), [Purchasing operation](src/operations/DERP.PurchasingOperations/VendorInvoicing.cs), [Sales browser handler](src/hosts/DERP.Web/Pages/OrderToCash/Orders/Details.cshtml.cs), [Purchasing browser handler](src/hosts/DERP.Web/Pages/ProcureToPay/Orders/Details.cshtml.cs), [Sales CLI](src/hosts/DERP.CLI/ReceivablesCommands.cs).

### 4. Accounting inquiries — backend/CLI exist, browser loop is incomplete

**Present:** Customer/vendor as-of statements, AR/AP reconciliation and receiving-accrual inquiries exist in business operations and CLI. Vendor statements also have an HTTP endpoint. GL has browser trial-balance and ledger inquiries.

**Missing:** No corresponding customer/vendor statement or subledger reconciliation Razor pages were found. Browser users can post documents but must leave the browser workflow to inspect these accounting checks.

- [ ] Expose authorized, date-filtered customer/vendor statements.
- [ ] Expose existing AR/AP and received-not-invoiced reconciliation operations, with links from counterparties/accounting.
- [ ] Explain unapplied money, accounting dates and manual GL differences; test inclusive dates and snapshot-consistent totals.

This is interface completion for existing inquiries, **not** the separate, unimplemented aging feature.

**Evidence:** [Sales inquiries](src/operations/DERP.SalesOperations/SalesAccounting.cs), [Purchasing inquiries](src/operations/DERP.PurchasingOperations/PurchasingReports.cs), [AR CLI](src/hosts/DERP.CLI/ReceivablesCommands.cs), [AP HTTP adapter](src/hosts/DERP.Web/Api/PayablesApiEndpoints.cs), [browser page inventory](src/hosts/DERP.Web/Pages).

### 5. Setup data import — working loader, no first-class onboarding workflow

**Present:** The JSON-directory loader supports offline validation, preview, transactional execution, modes and source diagnostics. CLI commands expose those stages.

**Missing:** There is no general setup-data upload/staging/run UI. Onboarding does not own an import run or copy initiated imports into a designated import location. EDI upload and legacy partner import are separate, specialized workflows—not general setup import.

- [ ] Add bounded, authorized source staging with a stable snapshot/fingerprint.
- [ ] Provide validate → preview → explicit run from the UI, with retained diagnostics and retry behavior.
- [ ] Link import results to onboarding without treating successful loading as production readiness.
- [ ] Keep the existing loader/domain validation authoritative rather than creating a second import engine.

**Evidence:** [loader implementation](src/integrations/DERP.DataLoader/DataLoader.cs), [directory contract and limits](src/integrations/DERP.DataLoader/README.md), [CLI](src/hosts/DERP.CLI/DataLoadCommands.cs), [explicit backlog](TODO.md).

### 6. Cash-document navigation — retained relationships are not fully surfaced

**Present:** Receipt/payment details show posting status, GL links, applications and recovery guidance. Documents retain counterparty/source-order relationships.

**Missing:** Standalone detail views do not identify/link the customer or vendor. Source orders only feed the optional guided-process link rather than a normal source-record link. Application links are labelled simply “Invoice.”

- [ ] Add authorized counterparty and source-order links independent of guided-process visibility.
- [ ] Batch-resolve meaningful invoice numbers for application links.
- [ ] Keep denied/unavailable references explicit without leaking their labels.

**Evidence:** [receipt view](src/hosts/DERP.Web/Pages/OrderToCash/Receipts/Details.cshtml), [payment view](src/hosts/DERP.Web/Pages/ProcureToPay/Payments/Details.cshtml).


### 8. Transient/interactive UI composition — contracts only

**Present:** Widget usage/portability metadata, transient overlay/standalone request contracts, discovery and capability inspection exist.

**Missing:** `TransientCompositionDescriptor.Current` advertises `ExecutionSupported = false`; discovery marks the capability `NotImplemented`. There is no accepting render/preview/store endpoint, session ownership/expiry implementation or extracted interactive widget runtime. Sales Posting remains a conventional form.

- [ ] Decide whether to implement this next phase or retain it explicitly as a non-executable contract.
- [ ] If implemented, add authorized ownership, bounded lifetime, context resolution and rendering without bypassing business-operation authorization.
- [ ] Preserve form ownership, antiforgery, concurrency, validation and redirect behavior for any interactive extraction.

**Evidence:** [contracts](src/platform/DERP.UserInterfaceManagement/Widgets/WidgetUsageDefinition.cs), [discovery status](src/platform/DERP.UserInterfaceManagement/Discovery/UiCapabilityQueries.cs), [documented execution boundary](docs/ui-capabilities.md#deferred-compositioninteractivity).

## Deliberately deferred extensions with existing foundations

These are not accidental regressions or promises that the current slice is broken. They need explicit scope decisions before implementation.

### 11. EDI trading — bounded drafts/previews, not an end-to-end exchange

**Present:** Generic X12 viewing, partner enrollment, reviewed inbound original 005010 850 draft-order creation with duplicate protection, and test-only outbound PO 850 preview.

**Missing:** Broader document-specific processing, customer-specific item crosswalks, acknowledgments and production send/retry/control-number workflows. Inbound addresses/contacts are informational; supported drafts still need manual address selection.

- [ ] Choose a concrete next partner/document slice instead of claiming full EDI support.
- [ ] Add durable outbound control numbers, transport/retry evidence and acknowledgment handling if moving beyond preview.
- [ ] Add explicit partner item/address mappings and supported-term validation before expanding inbound automation.

**Evidence:** [inbound reader and rejected terms](src/integrations/DERP.EDI/Inbound850.cs), [integration boundary](src/integrations/DERP.EdiIntegration/README.md), [document support UI](src/hosts/DERP.Web/Pages/Edi/Documents.cshtml), [import limits](docs/edi-sales-order-import.md).

### 12. Tax and freight providers — working simulations, no live adapters

**Present:** Tax calculation and freight quote contracts, configurable simulated rates/exemptions, demo carrier/service catalogs, Ship Via selection and retained provider evidence.

**Missing:** Live tax-provider adapters and carrier rates/labels/tracking. Demo freight uses fixed per-order amounts/calendar-day estimates; tax simulation is not legal jurisdiction determination. Carrier success-rate scoring is also absent.

- [ ] Implement a selected live provider with explicit credentials, timeouts, provider correlation and failure/retry semantics.
- [ ] Add corresponding supported settings/FDD prerequisites and evidence; do not turn a provider selection into a false readiness claim.
- [ ] Keep labels/tracking and tax commit/remit/refund separately scoped from quote/calculation contracts.

**Evidence:** [tax interface/simulation](src/platform/DERP.Tax/TaxProvider.cs), [freight interface/simulation](src/operations/DERP.SalesOperations/FreightProvider.cs), [Ship Via limitations](src/hosts/DERP.Web/Pages/Settings/ShipVia.cshtml), [FDD provider blockers](src/business-configuration/DERP.FunctionalDesign/DesignPlanning.cs).

### 13. Return-to-refund — teaching definition, no business execution

**Present:** RTR has a process definition and lessons covering authorization, receiving, inspection, disposition, credit and settlement.

**Missing:** Every operational step is explicitly unavailable. There are no merchandise-return authorization/receipt/disposition operations, credit memos, credit applications or customer refunds behind that guide.

- [ ] Design independent OMS/WMS/FMS operations with original-document lineage and over-return/over-credit protections.
- [ ] Resolve valuation/COGS reversal before adding return accounting.
- [ ] Attach the learning flow only after real operations exist; approval “ReturnOrder” means correction, not merchandise return.

**Evidence:** [unavailable steps](src/hosts/DERP.Web/Processes/ReturnProcessSteps.cs), [unavailable-state handling](src/hosts/DERP.Web/Pages/Processes/Details.cshtml.cs), [guided-process scope](docs/guided-processes.md).

### 14. Identity/access control — persistence and authorization seams, no real host login

**Present:** IAM users/local identities and resource-aware authorization boundaries exist.

**Missing:** The web host registers a fixed `web-dev` audit actor and an authorizer that always returns true. IAM persistence is not a sign-in/password policy, and Work as roles/layout visibility are not security roles.

- [ ] Implement the agreed [authentication foundation](plans/authentication.md): local-only first-run `sa` provisioning, framework password verification, durable sessions and real current-user/audit identity. This is the selected next slice, not a completed feature.
- [ ] Enforce RFC 9457 HTTP errors: operational APIs return 503 `engine_setup_required` before initialization and 401 `login_required` afterward.
- [ ] Separately design fail-closed resource policies before any non-local deployment. Authentication alone does not replace the existing permissive business authorizers.
- [ ] Audit direct host reads/writes as well as operation boundaries under restrictive authorizers.
- [ ] Keep presentation role selection separate from permission grants; preserve existing antiforgery and replay checks.

**Evidence:** [host registrations](src/hosts/DERP.Web/Program.cs), [fixed actor](src/hosts/DERP.Web/Development/DevWebActor.cs), [permissive policy](src/hosts/DERP.Web/Development/DevWorkflowAuthorizer.cs), [identity-store contract](src/platform/DERP.IAM/Identity/ILocalIdentityStore.cs).

## Suggested order and exclusions

1. Implement the agreed authentication foundation; keep authorization a separate explicit design step. The host remains a local learning workbench until authorization is real.
2. Continue the already-started costing/COGS plan, or choose a bounded interface-completion slice: partial invoicing, accounting inquiries or cash navigation.
3. Complete setup import. Recheck glossary discoverability against the later glossary work rather than assuming the original gap remains.
4. Select deferred runtime/integration work deliberately; refresh the original provider findings and stale host links before choosing another slice.

Not counted as half-implemented: aging, subscriptions, multi-company/currency, custom fiscal calendars, manufacturing, warehouse waves/replenishment/cycle counts, and other roadmap-only capabilities. Existing quantities, direct receiving and outbound preparation should not be labelled broken just because larger ERP capabilities are absent. Optional persisted learning sessions are also deferred, not required to make the working stateless OTC/PTP walkthroughs correct.

The older [feature checklist](docs/feature-checklist.md) contains historical findings: F01–F05 are explicitly completed, and current navigation has moved on. Those completed items are not reopened here. No application code was changed and no build, test suite, migration or application-database mutation was run for the original review. Subsequent completion work and verification are recorded above.
