# Simulated freight and location addresses

## Context
DERP is a learning ERP. Add an understandable fake freight provider: 1 day/$30, 2 days/$20, 3 days/$10. Capture location postal addresses for freight receipt details, and include address prerequisites and freight choices in FDD.

## Approach

### Small fixed-rate provider
Keep a small `IFreightProvider` contract and `SimulatedFreightProvider` in `DERP.OrderToCash` for this outbound-only slice; do not introduce a carrier framework or separate project. Inject it in Web and CLI composition.

| Stable service ID | Delivery duration | Fixed order charge |
| --- | --- | --- |
| `one-day` | 1 calendar day | $30.00 |
| `two-day` | 2 calendar days | $20.00 |
| `three-day` | 3 calendar days | $10.00 |

The built-in default is simulated freight with `three-day`. Prices are fixed USD charges per order, independent of weight, dimensions, distance, quantity or split shipments. Planned ship date defaults to today in UTC through the existing `TimeProvider`; users may change it. Estimated delivery date is planned ship date plus service days, not an actual shipment promise. No holidays, cutoff times, carrier purchase, label, tracking, carrier payable or automatic schedule changes.

### Location address and setup
- Locations owns a nullable normalized postal address: name/addressee, line 1, optional line 2, city, region, postal code and two-letter country code. Match the existing customer postal shape/limits using a small Locations-owned value type; do not depend on Customers or refactor all postal models.
- Existing locations remain addressless and usable for inventory. Address edits are all-or-none and preserve auditing/version checks. Simulated freight requires an active origin with a complete address and an active customer-owned ship-to.
- Add `/settings/freight`: a read-only service table, default origin dropdown, default service selector and clear future-carrier hints. The only provider executable here is simulated; FedEx/USPS/UPS cannot be selected as working adapters.
- Proposed supported keys: `Freight:DefaultOriginLocationId` (stable UUID), `Freight:DefaultService` (one of the three IDs; built-in `three-day`). No provider key is needed for a single installed provider. Shared typed validation checks active/address-complete origin rows, including current row versions. Preserve configuration scope, inheritance, overrides, metadata and stale-save behavior using the existing settings pattern.
- Default origin is required in freight setup; individual orders may override it. If no usable default exists, give an actionable setup link and allow explicit selection of a complete origin rather than guessing one.

### Order quote/receipt and existing accounting
- Add an explicit simulated-delivery command alongside existing manual `SetOrderDelivery`. The server derives the charge from the selected service; ignore/reject caller-supplied simulated prices. Save delivery snapshots, freight charge and retained receipt in one authorized/idempotent transaction through `SalesAccounting`.
- Store immutable `sales.sales_order_freight_calculations` and a nullable current receipt reference on the order. Snapshot provider/version, simulated flag, service ID/label, days, amount/currency, origin UUID/code/name/address/version, destination UUID/address/version, planned/estimated dates, actor/time and input/result evidence. Enforce same-order receipt ownership, immutable EF/SQL retention and financial precision, following tax-calculation patterns.
- Render a readable printable HTML receipt on the order (shared partial, browser print; no PDF dependency), with current versus historical markers. It is a simulated quote/receipt, not evidence of payment or a purchased carrier service.
- Requoting appends history. Manual delivery clears the current simulated receipt but retains history. Address/default changes never rewrite saved orders or receipts; an explicit resave/requote is required. Before applying a prepared quote, compare order and address versions. Replay of a stable command returns its original evidence even if defaults/master data later change.
- Both simulated and manual delivery invalidate current tax via existing `SetDelivery` behavior. Fixed freight does not depend on lines, so line edits need only the existing tax invalidation. Freeze accepted/historical order content as today.
- Reuse `ShippingAmount`, tax-on-shipping, split-invoice freight allocation and shipping-revenue GL posting unchanged. Freight is charged once per order, not once per invoice/shipment. No migration reprices legacy orders or invents historical addresses/receipts.
- Update both order-details inline delivery and the Charges page through their shared form. New unsaved delivery defaults to simulated; existing manual orders remain manual until explicitly changed. Preserve submitted inputs, antiforgery, stable command IDs and error recovery. Manual freight (including explicit zero) remains available.

### FDD
Publish supplemental `simulated-freight` v1; retain existing sales-tax-and-posting v1/v2 definitions and bindings unchanged. Questions cover provider intent (`simulated`, future FedEx/USPS/UPS as explicit blockers), default origin by exact location code, default service, sample customer ship-to readiness, and freight-revenue posting readiness. Mapping notes enumerate the two supported keys, stable IDs, fixed rate table/calendar-day policy and prerequisites. Location addresses are maintained in Locations, not created from interview prose.

Add whitelisted location/provider/service bindings and exact location reference normalization. Extend facts, resource authorization, fingerprinting and apply-time row stabilization with location address completeness/version. Reuse current customer and posting-account validation; no fabricated configuration or carrier activation. New freight changes use the existing atomic reviewed apply boundary. Direct settings edits stale affected FDD plans and vice versa. FDD completion means database setup only, not runtime carrier readiness.

Preserve existing uncommitted changes; this planning phase changes Markdown only.

## Files to modify
- Locations: `src/master-data/DERP.Locations/Entities/Location.cs`, new `LocationAddressData.cs`, `EntityFramework/LocationConfiguration.cs`; `src/hosts/DERP.Web/Pages/MasterData/Locations/Edit.cshtml{,.cs}`; `src/hosts/DERP.CLI/LocationCommands.cs`.
- Data loading: `src/integrations/DERP.DataLoader/{DataSet,DataDirectoryReader,DataSetValidator,LoadPlanner}.cs` and README: optional location address object, omitted preserves/null clears, existing files remain valid. Extend representative `test-data/test-companies/` location data with clearly fictional postal addresses.
- Freight owner (new): `src/operations/DERP.SalesOperations/{FreightProvider,FreightSettingsOperations,SalesOrderFreightWorkflow}.cs`; extend `SalesOrderTaxWorkflow.cs`, `AccountingDecisions.cs` and `SalesProcess.cs` for history/manual clearing/new graph verbs. New graph semantics receive new versions while old evidence remains renderable.
- Sales persistence: `src/subsystems/oms/DERP.Sales/Entities/{SalesOrderCharges,SalesOrderFreightCalculation}.cs`, `EntityFramework/SalesDbContext.cs` and new freight EF mapping. Migrations/snapshots under `src/hosts/DERP.Migrations/Migrations/{Locations,Sales}/`; update runner dependencies only if needed.
- UI: new `src/hosts/DERP.Web/Pages/Settings/Freight.cshtml{,.cs}` and `Pages/Shared/_FreightReceipt.cshtml`; extend `Pages/OrderDeliveryForm.cs`, `Pages/Shared/_OrderDeliveryActions.cshtml`, `Pages/OrderToCash/Orders/{Details,Charges}.cshtml{,.cs}`, setup navigation and `Processes/WebBusinessOperations.cs`/`Program.cs` composition.
- Adapters: `src/hosts/DERP.Web/Api/SalesTaxApiEndpoints.cs`, API discovery in `DerpApiEndpoints.cs`; `src/hosts/DERP.CLI/SalesTaxCommands.cs` and its sales workflow composition. Add simulated-freight command/read access without breaking manual delivery contracts.
- FDD: `src/business-configuration/DERP.FunctionalDesign/Definitions/simulated-freight.md` (new), `DesignDocuments.cs`, `DesignPlanning.cs`, `FunctionalDesignOperations.cs`, project reference to Locations, and reference controls in `src/hosts/DERP.Web/Pages/FunctionalDesign/` where needed.
- Documentation: `docs/{sales-tax-and-shipping,functional-design,settings-screens,database-migrations,glossary,web-routes}.md`, relevant CLI/module READMEs and `AGENT.md` location/current-scope notes.
- Tests: extend Locations, Sales, Accounting, FunctionalDesign, DataLoader, CLI, Web and Migrations suites with focused freight/address coverage.

## Reuse
- `src/operations/DERP.SalesOperations/SalesOrderTaxWorkflow.cs`: authorization, stable-command replay, address ownership, snapshots and compare-and-apply pattern.
- `src/operations/DERP.SalesOperations/AccountingSession.cs`: already includes Locations in the shared transaction; no new transaction infrastructure.
- `src/subsystems/oms/DERP.Sales/Entities/SalesOrderCharges.cs`: `SetDelivery`, `Reprice`, tax invalidation.
- `src/operations/DERP.SalesOperations/InvoiceChargeAllocation.cs`: retain current split-invoice behavior.
- `src/subsystems/mdm/DERP.Customers/Entities/CustomerAddresses.cs`: established postal shape/normalization conventions.
- `src/operations/DERP.SalesOperations/TaxSettingsOperations.cs` and `src/hosts/DERP.Web/Pages/Settings/Email.cshtml.cs`: typed scoped settings, audited persistence and stale form pattern.
- `src/business-configuration/DERP.FunctionalDesign/{DesignDocuments,DesignPlanning,FunctionalDesignOperations}.cs`: embedded catalog, exact references, reviewed fingerprints, apply locks and immutable evidence.
- `src/hosts/DERP.Web/Pages/Shared/_OrderDeliveryActions.cshtml`: shared delivery form used on both order surfaces.

## Steps
- [x] Add nullable validated location addresses, maintenance/CLI/loading support and non-fabricating migration.
- [x] Implement the fixed provider, typed settings/defaults and shared validation; add settings page and composition.
- [x] Add immutable freight persistence/current reference, retention migration, domain guards and quote/read workflow with versioned decision evidence.
- [x] Integrate simulated/manual selection and receipt display on both order surfaces; expose equivalent API/CLI operations.
- [x] Add supplemental FDD definition/bindings, exact location references, prerequisite facts/authorization and apply-time stabilization.
- [x] Add focused tests, update learning/setup documentation and run verification. Review diffs against pre-existing work.

## Verification
- Unit tests: exact service IDs/rates, invalid service/provider rejection, date arithmetic across weekends/month/year/leap boundaries, deterministic UTC today and postal validation.
- PostgreSQL tests: nullable legacy addresses, all-or-none updates, receipt immutability/cross-order FK protection, atomic rollback, draft-only writes, master/order concurrency, current/historical receipts and same-command replay/conflict. Requoting/manual mode clears current tax; failed quoting leaves the order untouched.
- Regression: each fixed amount enters tax and split invoices exactly once with residual rounding; posted invoices balance AR/revenue/freight/tax; accepted orders and old manual/addressless orders are unchanged. A quote creates no shipment, payment, carrier bill or GL entry.
- FDD/settings tests: import/export round-trip; unsupported carriers block; missing/inactive/addressless origins and invalid customer/account setup block with real links; permissions fail closed; address/config changes stale fingerprints; direct saves and apply preserve scope/metadata/unrelated keys; old definitions still work.
- Adapter tests: Web antiforgery and forged price rejection, both delivery surfaces, retained inputs/errors, receipt uses snapshots after master edits, API/CLI parity; DataLoader omission/null and old fixture compatibility.
- After approval: `dotnet build`; focused `mise run test -- --filter 'FullyQualifiedName~Freight|FullyQualifiedName~Location|FullyQualifiedName~SalesTax|FullyQualifiedName~Design'`, then full `mise run test`. Use repository-isolated test databases, not production data. Review generated migration SQL with `mise run db:sql` and test upgrades/retention in Migrations tests.
- Manual: enter a fictional origin address → choose origin/default service in freight setup or FDD review/apply → create sales order → select destination → save default 3-day/$10 receipt → try 2-day/$20 and 1-day/$30 → calculate tax → accept → split-invoice and post. Check snapshots, dates, receipt history, totals and GL. Confirm manual zero remains available and future-carrier hints do not imply real shopping.

## Confirmed decisions
- Outbound sales only.
- Save a simulated quote/receipt on the order, not a carrier purchase or shipment-posting receipt.
- Default to 3-day/$10, with calendar-day estimates.
- Configure a default origin location and allow per-order override.
- Retain manual freight as an explicit alternative.
- Editable planned ship date defaults to today; receipt shows estimated arrival.

## Execution results
- Implemented all six steps. Added two additive migrations; generated SQL without applying it to the shared database.
- `dotnet build` succeeds (two existing nullable warnings in Web tests).
- Final focused verification: **137 passed**, including Web/API/CLI freight, FDD/settings stale reviews, location parsing, rates/dates, quote history, invoice allocation and migration application.
- Full suite ran on a separate disposable PostgreSQL 18 container at port 54339. Eight failures remain outside freight: hard-coded default-port LLM catalog test; two planning pages requiring the unavailable default database; customer-address autocomplete assertion; four pre-existing purchasing/planning/inventory UI-copy assertions. Freight-specific checks and all four migration tests passed.
- Shared PostgreSQL could not start due to Docker filesystem exhaustion. Its data/volume was not modified or reset. Temporary test container is removed after verification.
- Browser workflows were exercised by HTTP integration tests; no real carrier calls or production migration/application occurred.
- Reviewed targeted diffs and `git diff --check`; preserved unrelated work already present in the checkout.

## Findings so far
- `SalesOrderTaxWorkflow.SetOrderDelivery` already snapshots customer addresses and freight and invalidates tax; Charges currently requires a manually entered amount.
- Locations currently have only code/name/active state; master edit uses audited EF saves plus expected-version checks.
- FDD has compiled whitelisted bindings and versioned reference facts in `DesignPlanning.cs`; new location prerequisites must join fact loading, authorization, fingerprints and apply-time stabilization, not just questionnaire prose.
- Keep old sales-tax-and-posting definitions unchanged. A supplemental freight questionnaire can cover the new setup without changing retained interviews.
