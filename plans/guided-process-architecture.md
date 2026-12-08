# Guided processes: removable training wheels

## Scope

Implement the supplied brief incrementally, starting with Phases 1–3. Returns, persisted learning sessions, OTC/PTP wizard conversion and authoritative-fact evaluations are later phases. Business execution must not require a learning runtime or session.

## Repository findings and decisions

- Existing OrderToCash/ProcureToPay assemblies are business operations, including transaction sessions, posting, approvals, freight, settlement and public command contracts. Relocate them intact to `src/operations/DERP.SalesOperations` and `DERP.PurchasingOperations`; do not rewrite transactions.
- Preserve the public `DERP.OrderToCash` / `DERP.ProcureToPay` namespaces, coordinator names, schemas, command IDs, operation/decision identities and JSON contracts for source/integration compatibility. Assembly/project identities change to accurately describe responsibility; compiled consumers must rebuild.
- WarehouseManagement and Planning currently depend on these execution coordinators. Retain those shared-transaction dependencies, now pointing to operations, not guided processes.
- Add one dependency-free `DERP.Processes` project for definition/evaluation contracts, validation and discovery. No separate abstractions assembly or empty process implementation projects yet.
- Reuse ProcessMap definitions and existing widgets, layouts, authorization, request data loader and diagnostic spans. `instructional` is an optional region, not a separate renderer. Initial contributions are orientation-only customer/vendor examples; they do not claim live business completion.
- Add an opt-in presentation switch `Processes:Enabled` (default false). Old conventional pages with `/order-to-cash` and `/procure-to-pay` routes remain operational pages; hiding them would remove required ERP functionality. Dedicated process discovery is separate.
- Global disablement precedes process context loading, widget applicability/authorization/loading, drawer resolution and rendering. Required warnings, previews, errors and operation controls remain operational.

## Delivery checklist

- [x] Phase 1: relocate execution, references and host factory; preserve behavior and compatibility namespaces.
- [x] Phase 2 foundation: typed definitions, registry, scoped typed context/evaluation, feature switch and reusable orientation map. Concrete OTC/PTP evaluators remain Phase 4–5.
- [x] Phase 3: optional instructional region, independently configurable orientation widgets and diagnostic integration.
- [x] Architecture, framework, composition, feature-disabled UI and business regression tests added. Complete browser OTC/PTP flows pass both feature states; accounting regression passes 247 tests. See verification notes below.
- [x] Update source map, glossary and usage documentation with implemented scope and deferred work.

## Verification

- `dotnet build derp.slnx`: passes (two existing nullable warnings in Web tests on a fresh test compilation).
- Final focused Web/architecture/framework/composition/layout/enablement regression: **84/84 passed**, including full OTC/PTP browser flows in both feature states, request-local evaluation reuse, customer/vendor instructional configuration and disabled rendering/query behavior.
- Full `DERP.Accounting.Tests`: **247/247 passed**. The 47 relocated execution `.cs` files are byte-for-byte unchanged from their original sources.
- Consumer suites: EDI integration **35/35**, DataLoader **77/77**, FunctionalDesign **104/104**, Planning **21/21**.
- Module catalog Node tests **5/5**, diagnostic JS tests **14/14**.
- Modules Playwright tests **4/4**, using a uniquely named, fully migrated disposable database that was removed afterward. An initial run against the unmigrated default local database failed on missing `ui.workspace_navigation`; no application database was modified.
- Broad Web run: 861 tests, 855 passed initially. Five feature-integration failures (new layout rows/configuration/regions, expected composition counts and explicit opt-in for a teaching fixture) were corrected and covered in the final focused run. Continuing the corrected sales-tax fixture reaches a separate total assertion: expected 49.50, actual 55.00. The purchase-proposal fixture also expects a vendor `/edit` URL where the page links to its canonical record. These broader assertions remain unresolved; a fully green full Web run is not claimed.
- Broad CLI run: **193/196 passed**. Three `DataLoadPostgresTests` fail because sample customer `0002` references a shared payment term not present in those fixture databases. This change does not alter payment-term validation to bypass the issue.

No business rules, sample data or application database contents were changed to force the remaining broader assertions to pass.

## Later work

Phases 4–5 are now implemented as stateless OTC/PTP evaluators and shared navigation-first walkthroughs; see [wizard delivery](guided-process-wizards.md). Persisted learning sessions and embedded operation forms remain optional future work. RTR has a learning-only definition with explicit unavailable capabilities. Context resolvers must use authorized, batched authoritative projections; independent and repeated activities must not become a mandatory sequence. Sessions remain optional bookmarks, never business state. Phases 6–7 require independent return/credit/refund capabilities and explicit costing limits before adding learning flows.
