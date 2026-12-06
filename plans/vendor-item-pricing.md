# Vendor/item relationships and flat purchasing prices

## Context
- Purchase orders already reference vendors and item lines. A supplier/item relationship also exists, but currently stores only calendar-day lead time; the UI explicitly excludes purchase prices.
- Goal: make “this vendor supplies this item at this flat unit price” maintainable and useful when buying.
- Existing working-tree changes are extensive; preserve them and build on the current files.

## Approach
- Extend the existing Purchasing-owned supplier/item setup rather than create a second vendor catalog.
- Keep one current nonnegative `UnitPrice` (numeric(19,4), explicit zero allowed), required trimmed `VendorItemNumber` (maximum 100 characters), `IsPreferred`, and existing lead time per vendor/item, priced in the item's immutable stocking unit. Retain the existing UUID identity and unique vendor/item pair.
- No quantity breaks, effective dates, currencies, UOM conversion, automated buying, relationship deletion/deactivation or pricing-policy configuration.
- Confirmed: require the vendor/item link for purchasing; catalog price is a default with buyer overrides. Include vendor item number and preferred vendor.
- Existing PO costs already snapshot numeric(19,4) values; never substitute the item's selling price or reprice existing lines.
- Supplier setup is shared with API, CLI and atomic DataLoader imports; extend that boundary and its batched validation rather than bypass it.
- PO add/change currently take explicit costs; proposal conversion also takes explicit costs and uses an internal transaction-aware purchasing boundary. Enforce sourcing in both paths, not only the UI.
- Planning currently uses active supplier links only for lead time. Carry price, vendor item number and preference into buyer-facing options without changing shortage arithmetic or automatically buying.
- Add Purchasing migration(s) for supplier commercial fields and nullable PO `VendorItemNumber` snapshots; preserve historical costs and existing operation evidence.
- Confirmed legacy backfill: existing supplier links receive price `1.0000` and vendor item number `DEMO-<current item number>`; preference starts false. Show a visible review reminder for demo supplier values. These are user-approved placeholders, not quotes. New setup/imports require explicit real inputs; do not keep placeholder database defaults.
- At most one preferred link per item, enforced by a partial unique index. Selecting a new preferred vendor atomically clears the previous preference; false permits no preference. No automatic preference on insert or fallback when the preferred vendor is inactive. Preselect an eligible preferred vendor on initial proposal load only; buyer selection wins thereafter.
- Setup saves retain authorization/auditing and batched master validation. Reject conflicting preferred selections within a batch; authorize displaced links and serialize preference changes on the shared item row, using deterministic lock order and clear-before-set updates. Reject stale interactive edits using the existing entity Version; preserve caller-owned import transactions.
- Require the vendor/item pair in supported add/change/submit operations and proposal conversion. Submit revalidates all pairs; existing drafts with unlinked items require setup before submission. Do not retroactively constrain receiving/billing of accepted historical POs or manufacture links from old orders.
- Add/change accepts nullable cost: blank/null explicitly takes the current supplier price; explicit zero is free and any supplied cost overrides the default. Populated edit forms retain the agreed price for quantity-only changes. Never use Item.StandardPrice. Record the resolved price, source/version and vendor item number as evidence; snapshot vendor item number when adding a line, retaining it through later quantity/cost edits.
- Resolve defaults inside the existing transaction after command-receipt lookup. Canonicalize caller intent, including null, so retries return the original result despite catalog edits. Reuse the Sales implementation pattern rather than adding a pricing engine.
- Proposal conversion retains its explicit-cost contract: UI prepopulates editable costs from the chosen supplier, including on vendor changes, without overwriting buyer edits silently. Backend conversion and its internal Purchasing boundary revalidate the pair and snapshot the vendor item number. Carry price/preference metadata in planning supplier options; keep shortage math unchanged.
- New sourcing checks must appear in versioned decision graphs, current previews and recorded evaluations; retain all prior graph definitions. For add/change, use selection-aware evaluation rather than pretending an order-only preview knows an unprovided item.
- Add a purchase-supplier setup FDD using existing `review-note` binding: ownership, required link/SKU, pricing/default/override semantics, preference and placeholder review. It records reviewed intent only, not executable catalog maintenance or a configurable bypass.

## Files to modify
- Purchasing entities/configuration: `src/subsystems/pms/DERP.Purchasing/Entities/{PlanningInputs,PurchaseOrder,PurchaseOrderLine}.cs`, `EntityFramework/{PlanningInputConfiguration,PurchasingModelConfiguration}.cs` and submission graph definitions in `PurchaseOrder.cs`.
- Workflow: `src/operations/DERP.PurchasingOperations/{SupplierItemSetup,PurchasingSchedules,PurchaseOrderWorkflow,PurchasingDecisions,ProposalDraftPurchasing}.cs`.
- Persistence: new migration/designer under `src/hosts/DERP.Migrations/Migrations/Purchasing/` and its `PurchasingDbContextModelSnapshot.cs`.
- Planning: `src/subsystems/ims/DERP.Planning/{PlanningOperations,ShortagePolicy,PurchaseProposalOperations}.cs` (supplier option contract only in ShortagePolicy; no arithmetic changes).
- Web: `src/hosts/DERP.Web/Pages/ProcureToPay/SupplierItems.cshtml[.cs]`, `ProcureToPay/Orders/Details.cshtml[.cs]`, `Planning/Proposals/Index.cshtml[.cs]`; vendor/item edit pages and models for prefiltered catalog links. Preserve `/procure-to-pay/supplier-items`; support inquiry from either master, showing linked record labels rather than UUIDs.
- Web discovery/copy: `Pages/Index.cshtml`, `Pages/Shared/_Navigation.cshtml`, `Pages/Planning/Shortages.cshtml`; rename “Supplier lead times” to “Vendor items and prices”.
- Adapters: `src/hosts/DERP.Web/Api/PlanningApiEndpoints.cs`, `src/hosts/DERP.CLI/PlanningCommands.cs`; extend setup requests/inquiry output with price, vendor item number, preference and interactive concurrency token.
- Imports: `src/integrations/DERP.DataLoader/{DataSet,DataDirectoryReader,DataSetValidator,LoadPlanner}.cs`; update supplier import comparison and batch payloads, validating required fields and contradictory preferences. Omitted preference on update preserves it; new links default false.
- Demo data/schema: `test-data/schemas/v1/supplier-items.schema.json`, `test-data/test-companies/v23/data/supplier-items.json`, schema tests as needed. Update examples to explicit prices/SKUs, not silent parser defaults.
- Guidance: new `src/business-configuration/DERP.FunctionalDesign/Definitions/purchase-supplier-pricing.md`; module READMEs, `src/business-configuration/README.md`, `docs/{purchase-to-pay,planning-interfaces,purchase-proposals}.md`, DataLoader README and test-company documentation.
- Tests: Purchasing, Accounting, Web, CLI, DataLoader, FunctionalDesign and Migrations test projects (listed below).

## Reuse
- `SupplierItemSetup.Apply/SetInTransaction` in `src/operations/DERP.PurchasingOperations/SupplierItemSetup.cs`: shared guarded, authorized batch setup; no independent import CRUD.
- `SupplierItems/SetSupplierItem` in `PurchasingSchedules.cs`: existing bounded inquiry/upsert, inactive-vendor visibility and DTO version.
- `PurchasingAccounting.Run`, `PreviousPurchase`, `RecordPurchase`, `PurchasingSession`: existing atomicity, retry, command replay and immutable evidence.
- `CreateProposalDraftInTransaction` in `ProposalDraftPurchasing.cs`: preserve atomic proposal → draft PO/schedule conversion.
- `AddOrderLine/ChangeOrderLine` in `src/operations/DERP.SalesOperations/OrderWorkflow.cs`: nullable price intent and replay-before-default-resolution pattern.
- `PlanningWorkspace`, `WritePageModel.TryWriteAsync`, Razor validation/antiforgery, stable record links and current master-data Version patterns.
- `sales-line-pricing-v2.md` in FunctionalDesign definitions: existing review-note questionnaire pattern, no new bindings/settings.

## Steps
- [x] Add supplier fields, constraints, preferred uniqueness and PO vendor-item-number snapshot; generate migration and explicit legacy-only backfill.
- [x] Extend shared setup validation, preference switching, concurrency, DTOs and API/CLI/import contracts; update all current callers/fixtures.
- [x] Add supplier lookup/defaulting and sourcing gates to Purchasing workflows/previews/graphs; retain historical definitions and idempotency.
- [x] Extend proposal supplier metadata, editable UI defaults and transactional conversion snapshot/revalidation.
- [x] Upgrade the supplier setup screen to a prefilled edit flow with price, required SKU, lead time, preference, stale-write protection and demo reminder; add vendor/item master entry points and filtered linked inquiries.
- [x] Change PO add-line UI from unrestricted item entry to vendor-linked choices. Show supplier SKU, stocking unit and default price; blank means default, explicit zero remains zero. Preserve buyer-entered overrides on validation failures.
- [x] Update demo JSON/schema, FDD review questions and documentation together with tests.

## Verification
- `tests/DERP.Purchasing.Tests`: field/precision/required-SKU constraints, preferred uniqueness and retained agreed-cost/snapshot behavior.
- `tests/DERP.Accounting.Tests/PlanningIntegrationTests.cs`: authorized setup, stale edits, no-op saves, inactive vendors, preference replacement/concurrent writers, contradictory batches, transaction rollback and retained EF guards.
- Purchasing workflow/proposal tests in `tests/DERP.Accounting.Tests`: missing-link add/change/submit rejection, null/default vs override vs zero, numeric precision, immutable accepted terms, original command replay after catalog changes, original SKU snapshot after maintenance, selection-aware previews and old graph rendering. Update purchasing/credit fixtures to establish valid supplier links rather than weakening enforcement.
- `tests/DERP.Web.Tests`: vendor/item navigation and prefiltering, populated catalog edits, linked-only PO selector, blank/default/zero/override, validation retention, stale saves, antiforgery, eligible preferred proposal source, switching source/defaults without silent override loss and demo warning.
- CLI/API/import tests: required fields, bounded inquiry, explicit zero, conflicting preference data, atomic imports, unchanged detection includes commercial fields and existing import modes continue working. Update `tests/DERP.DataLoader.Tests/{DirectoryTests,LoadTests}.cs` and relevant CLI/Web suites.
- FunctionalDesign tests: new definition loads, stable question IDs and mapping notes, review-note behavior does not pretend to apply prices or verify setup.
- `tests/DERP.Migrations.Tests/MigrationTests.cs`: snapshots current; apply EF and idempotent SQL twice on disposable databases; upgrade pre-feature supplier rows to approved placeholders while leaving all existing PO prices and historical snapshots/evidence unchanged.
- During implementation run `dotnet build`, targeted tests using the repository's supported test commands for each affected project, then the repository full test task (`mise run test`) against disposable test databases. Do not reset the review database.
- Manual: open a vendor/item → maintain SKU/flat price/preference → create PO and choose a linked item → accept an overridden cost → change catalog → confirm old PO stays unchanged; exercise preferred-source proposal conversion and review demo placeholders.

## Execution results
- All seven implementation steps are complete. Existing unrelated working-tree changes were preserved.
- `dotnet build --no-restore`: passed (latest run: no warnings/errors).
- Full `mise run test`: all non-Web suites passed; Web had 283 passing and four failures: `FormAutocompleteTests.All_business_forms_explicitly_disable_saved_profile_autofill` (customer-address checkbox), and the three `PlanningHttpTests.Empty_planning_forms_render_without_database_inquiry` cases. These tests conflict with existing page behavior outside the pricing path; no unrelated forms/DB-free rendering behavior was changed.
- Full affected suites passed at the full run: Accounting 126, CLI 175, DataLoader 51, Purchasing 13, FunctionalDesign 41, Migrations 3. Additional follow-up supplier tests added afterward passed (including inactive preferred source, conflicting import preference and mode-aware preference preservation logic).
- Focused end-to-end Web checks passed for catalog edits/stale saves, PO default/override snapshots, proposal preferred source and purchasing/accounting walkthroughs on isolated migrated databases.
- `node --test tests/DERP.Web.Tests/supplier-prices.test.cjs`: 2 passed.
- `uv run --with jsonschema python -m unittest discover -s test-data/schema-tests`: 7 passed.
- EF and idempotent SQL migration upgrade tests passed with real legacy supplier rows; generated deployment SQL under `/tmp/derp-vendor-pricing-sql` without modifying the review database.
- `git diff --check`: passed.
- No interactive browser walkthrough or deployment migration was performed. Apply the new migration to the intended local database before using the new screens there.
