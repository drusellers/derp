# Data classification and API capabilities

## Context
Define an explicit classification of ERP resources as configuration, master or transaction data so API and import behavior can be designed consistently. Classification describes business meaning, not file format or change frequency.

## Approach
- Classify resources/aggregates rather than whole modules or individual rows.
- Keep `dataClass` separate from supported capabilities: declarative apply, bulk import, interactive maintenance and business commands.
- Configuration: desired business settings/policy; preview/review/apply through domain-owned validation.
- Master: durable shared identities; interactive maintenance plus validated bulk ingestion where supported.
- Transaction: business documents/events; explicit lifecycle commands, idempotency and immutable posting evidence. Bulk ingestion, if needed, must use the same domain boundaries.
- YAML/JSON and Parquet are adapters, not permissions or substitutes for domain invariants.
- Agreed first pass: code-owned resource metadata and API discovery, supporting developer guidance, client/agent discovery and portability. Cover all currently implemented business resources, including real HTTP, CLI, UI and setup-loader surfaces. Distinguish trusted-local/admin operations. No new import formats, ingestion endpoints or runtime authorization enforcement.

## Findings
- `src/README.md` already separates master data and configuration data from process modules, but folders are not semantic metadata.
- `src/business-configuration/README.md` retains domain ownership of setup; `DERP.Configuration` is technical settings storage, not a universal ERP catalog.
- Existing FunctionalDesign provides reviewed configuration application; DataLoader provides strict JSON setup loading. Prefer extending/reusing these boundaries over parallel mutation engines.
- `src/hosts/DERP.Web/Api/DerpApiEndpoints.cs` exposes `/api/schema`, currently a manually curated list of API groups plus envelope conventions, not a resource catalog. Preserve that existing contract.
- Many masters have Razor/CLI maintenance but no general HTTP CRUD. Discovery must advertise real surfaces rather than invent `/api/mdm/customers` or mark Parquet/YAML supported.
- DataLoader is trusted database administration, not a public upload API. Its existing format is version-1 JSON data directories, with preview/run, exact public-key matching, no implicit deletion and module validation. Surface those limitations in metadata.
- DataLoader covers both setup/configuration and masters, confirming that import method must be independent of classification.
- `Pages/Setup/Api.cshtml.cs` already uses ASP.NET API Explorer to discover real endpoint methods/routes; reuse that for HTTP discovery rather than maintaining another route inventory.
- `Pages/Setup/ErdCatalog.cs` can enumerate persisted business tables without database access, but EF mappings cannot determine semantic class or safe writes. Use it only for coverage verification, not classification inference.
- `OnboardingCatalog` demonstrates explicit code-owned contributions and duplicate/reference validation. Keep the resource contract dependency-light; do not couple discovery to onboarding state.

## Metadata contract

Add dependency-light contracts under `DERP.Abstractions.Resources`:
- `DataClass`: Configuration, Master, Transaction. Serialize these explicitly as `configuration`, `master`, `transaction`, never numeric ordinals; do not globally change existing enum serialization.
- `BusinessResourceDefinition`: stable qualified resource ID, owning module, display name/description, data class, optional parent resource, identity description, related/dependent resource IDs and maintenance caveats. Entity/table coverage is internal metadata, not public database discovery.
- `ResourceSurface`: explicit capability/action ID, channel (`http`, `cli`, `ui`, `data-loader`), access context (`local-development`, `trusted-local-admin` as appropriate), operation effect (`read` or `write`), and channel-specific invocation metadata. Format/version and preview/apply/import semantics belong to individual supported operations, not the data class. A UI page link is navigation, not a machine-callable write contract.
- `ResourceEndpointMetadata`: resource ID(s), action ID and read/write effect attached to actual mapped HTTP endpoints. Projection metadata references source resource IDs without pretending the inquiry is a fourth data class.

Keep this small: records/enums and explicit composition, not a generic CRUD engine, plugin framework, new package or new database tables. No entity marker interfaces or folder-name inference. One aggregate can contain lines, snapshots and receipts without making every table a separately writable resource. Promote a child to its own descriptor only when it has an independently meaningful supported operation.

### Single authority and discovery
- Put the initial semantic inventory in `src/hosts/DERP.Web/Api/ResourceCatalogDefinitions.cs`, alongside existing host composition. Definitions explicitly name the domain owner; this does not relocate entities, policies or settings. Shared contracts permit later module contributions without introducing that framework now.
- Keep non-HTTP surface declarations in `ResourceCatalogSurfaces.cs`; they reference the same stable resource IDs, never duplicate classifications. These are discovery descriptions of existing CLI/UI/loader entry points, not executable command dispatch.
- Derive HTTP methods/routes from API Explorer and the metadata attached at endpoint registration, using the existing API-reference pattern. No second hand-maintained HTTP route list. Metadata describes the primary resource and additional inputs/affected resources where needed; cross-module posting is still the existing coordinator's responsibility.
- Add read-only `GET /api/resources` returning the existing `ApiDocument<T>` envelope. Its data includes `catalogVersion: "1"`, explicit coverage (`all implemented business resources; infrastructure exclusions documented`), deterministically sorted resources and projection descriptions. Keep results bounded by the compiled inventory; no company-row enumeration or database calls.
- Link it from `/api` and `/api/schema`; preserve the existing `/api/schema` resources list, envelope and schema version. This is a catalog, not a replacement OpenAPI document.
- Show resource names/classes on `/documentation/api` using the same catalog/endpoint metadata; retain read-only behavior and encoded output.
- Capabilities mean implemented interfaces, not caller entitlement, runtime readiness or current document-state availability. Keep authorization, antiforgery, concurrency and operation previews authoritative. Never return setting values, credentials, connection strings or customer data. Platform administration such as log levels, health and antiforgery remains outside the business-resource taxonomy; document these exclusions rather than misclassifying endpoints.

## Classification inventory

Cover all implemented business aggregates, including supporting setup and retained business evidence. Use the following decisions; implementation must expand them into stable resource entries and an ownership/coverage map.

| Owner | Configuration | Master | Transaction / evidence |
| --- | --- | --- | --- |
| Customers / Vendors | — | Customers; customer ship-to/bill-to addresses; vendors | — |
| Inventory | — | Items and their packaged measurement profiles | — |
| Warehouse | — | Warehouses and owned bins, including default-bin selection | Physical allocation grants/releases/consumption and command history |
| GL | Accounting periods/open-close controls | Chart of accounts | Journals, postings and close/reopen operation history |
| PaymentTerms | Immutable payment-term definitions: policy/reference vocabulary, not partner identity | — | — |
| Sales / OrderToCash | Sales posting mappings, tax/provider/rates/exemptions, freight offerings/defaults and Ship Via policy | — | Sales orders/lines, schedules, shipments, tax/freight calculations, lifecycle evidence |
| Receivables | Customer financial defaults/credit policy | — | Invoices/tax allocations, cash receipts/applications, captured order terms and funding |
| Purchasing / ProcureToPay | Purchase posting and invoice-charge mappings | Supplier-item relationships (vendor item numbers, prices, lead times, preferences) | Purchase orders/lines, schedules, receipts/bin movements, lifecycle evidence |
| Payables | Vendor financial defaults/credit policy | — | Vendor invoices including expense bills, payments/applications, captured order terms/funding, operation evidence |
| Stock | — | — | Immutable posted stock movements |
| Planning | — | — | Persisted purchase proposals, allocations and refresh/conversion receipts; distinguish from computed shortages/ATP |
| EdiIntegration | Partner enrollment/agreement and inbound mapping policy | — | Reviewed inbound order creation evidence retained by its owning workflow; outbound preview is a projection, not a sent transaction |
| FunctionalDesign | Published interview definitions | — | Sessions/answers, reviews, decisions and immutable application evidence |
| Onboarding | Published module/task definitions and explicit database/company binding | — | Company onboarding progress, snapshotted tasks, entries/attachments, verification and operation history |
| Configuration / Email / Llm / Tax | Scoped technical settings and typed feature policies; LLM connections, approvals, profiles/defaults | External provider/model reference catalog (synchronized, not arbitrary editable CRUD) | Only actual retained workflow evidence; do not invent inference/billing transactions |
| IAM | Authentication/provider policy only if implemented | User identity records; authentication links are security-sensitive owned children | No invented IAM audit resources |

Important distinctions:
- Draft documents remain transaction data. Immutability can depend on lifecycle; avoid a misleading resource-wide `writable` flag.
- Shared masters stay master data even when loaded from JSON/YAML. Configuration is not synonymous with anything in `DERP.Configuration` or `configuration-data/`.
- Reference vocabulary/policy such as payment terms fits configuration within this three-category model. Supplier-item commercial relationships fit master data. State this convention explicitly.
- The period definition/control is configuration; the retained act of closing/reopening is transaction evidence.
- Inquiry surfaces (stock on-hand, shortages, ATP, statements, previews, EDI export previews) have `derivedFrom` links, not persisted-resource classifications. No new API exposure for inquiries that currently exist only in UI/CLI.
- Technical sync state, concurrency fences, migration history and framework infrastructure are explicit coverage exclusions, not unclassified business data. Sensitive identity/connection resources get descriptive metadata only, never credential export promises.

## Portability and capability rules
- Describe current version-1 JSON data-directory loading only for resources/fields the DataLoader actually supports: customers, vendors, items, warehouses/bins, GL accounts, supplier relationships, posting keys and supported financial-default inputs. Do not mark entire mixed resources importable when only selected fields are supported.
- Loader discovery names `data-load validate|preview|run`, supported modes, exact public-key matching, external prerequisite/reference resolution, trusted database-admin context, atomic execution and no implicit deletion. Preview is advisory; run replans. Existing loader retries/unknown-outcome behavior is unchanged.
- Describe scoped settings and host override precedence, immutable payment-term creation, and FDD reviewed apply only where actually supported. An FDD definition that records intent is not an executable settings importer.
- Record existing EDI reviewed 850 draft-order ingestion as a transaction-ingestion exception. Outbound PO 850 is preview/test-only, not a production send capability.
- Include JSON, Markdown and X12 import/export formats only on their actual operations. YAML declarative apply and Parquet master ingestion remain future adapters, documented as future work outside the runtime capability list.
- Portable references use the owning contract's public keys and explicit prerequisite rules; stable database UUIDs remain local relational identities. Do not promise an ERP-wide export/restore or lossless round trip that does not exist today.

## Files to modify

New:
- `src/platform/DERP.Abstractions/Resources/ResourceContracts.cs` — semantic and surface metadata contracts.
- `src/hosts/DERP.Web/Api/ResourceCatalogDefinitions.cs` — complete business inventory, ownership/coverage and explicit infrastructure exclusions.
- `src/hosts/DERP.Web/Api/ResourceCatalogSurfaces.cs` — existing CLI/UI/loader surface declarations and limitations.
- `src/hosts/DERP.Web/Api/ResourceCatalog.cs` — validate IDs/references, combine endpoint metadata, sort immutable discovery output.
- `tests/DERP.Web.Tests/ResourceCatalogTests.cs` and `ResourceCatalogWebTests.cs` — definitions/coverage and HTTP contract checks.
- `docs/data-classification.md` — convention, inventory, examples, discovery contract and future import direction.

Existing:
- `src/hosts/DERP.Web/Api/ApiDocuments.cs`, `DerpApiEndpoints.cs` — additive catalog response/link/endpoint.
- `src/hosts/DERP.Web/Api/{FunctionalDesign,Onboarding,OrderApproval,Payables,Planning,PurchaseProposal,SalesTax,Warehouse}ApiEndpoints.cs` — annotate actual routes with resource/action metadata; no handler behavior changes.
- `src/hosts/DERP.Web/Program.cs` — register the immutable catalog composition.
- `src/hosts/DERP.Web/Pages/Setup/Api.cshtml` and `.cshtml.cs` — display/search classification and resource references from existing endpoint metadata.
- `tests/DERP.Web.Tests/{DerpWebApiTests,ApiReferenceTests}.cs` — compatibility and read-only reference regressions.
- `tests/DERP.Web.Tests/DERP.Web.Tests.csproj` — test-only CLI reference if needed to validate advertised command paths through `CliApp --help`; never add a production Web→CLI dependency.
- `docs/glossary.md`, `src/README.md`, `src/business-configuration/README.md`, `src/hosts/DERP.Web/README.md`, `src/integrations/DERP.DataLoader/README.md` — terminology, links and discovery/portability caveats.

No schema migrations, domain mutation changes, new ingestion endpoints, package installs or generated CRUD.

## Reuse
- `Api/ApiDocuments.cs`: existing response envelope and link convention.
- `Pages/Setup/Api.cshtml.cs` and `ApiReferenceTests.cs`: API Explorer enumeration and metadata inspection.
- `Pages/Setup/ErdCatalog.cs`: design-time EF-model enumeration pattern (no connections). Coverage tests must additionally include contexts it currently omits: PaymentTerms, EdiIntegration, IAM and Onboarding. Do not silently equate the existing ERD's coverage with full business coverage.
- `DERP.FunctionalDesign` and typed settings operations: existing reviewed application boundaries; describe them without replacing or calling them during discovery.
- `DERP.DataLoader/README.md` and `DataLoader.cs`: existing JSON setup contract, limitations and public-key resolution; do not expose the loader as an HTTP upload API.
- `DERP.CLI/CliApp.cs` and existing command builders: verify command paths via help without executing handlers or refactoring CLI dispatch.
- `DERP.Onboarding/OnboardingCatalog.cs`: precedent for explicit IDs, duplicate/reference validation and deterministic snapshots, not a dependency to import wholesale.

## Steps
- [x] Agree on metadata/discovery scope, full business coverage and cross-channel descriptions.
- [x] Inspect existing discovery, API reference, setup/import boundaries and persisted-resource inventory.
- [x] Add the dependency-light contracts and explicit complete inventory, including parent-child ownership and documented exclusions.
- [x] Add honest operation-level CLI/UI/loader surface declarations; document supported fields, prerequisites and access context.
- [x] Annotate real business HTTP routes and projections; validate every resource reference and capture actual methods/routes from API Explorer.
- [x] Compose/validate the immutable catalog and add `/api/resources` plus additive root/schema links.
- [x] Show classification/resource context in the existing read-only API reference.
- [x] Add coverage, metadata consistency, serialization, security and compatibility tests; update domain documentation/glossary.

## Verification
- Unit checks: unique stable resource/action IDs; exactly one valid class per business resource; valid owner/parent/dependency/projection references; deterministic ordering; no invalid cycles; reject unknown resources and conflicting declarations.
- Coverage check: enumerate owner-controlled EF entities/tables with design-time models, excluding cross-module key-only mappings; every implemented business entity maps to a declared aggregate/child or a narrowly justified technical exclusion. Also explicitly account for non-table setup contracts and scoped configuration features; the database alone is not a complete resource inventory.
- HTTP consistency: every advertised HTTP operation exists with its actual method/template; every business route is annotated or explicitly categorized as a projection/platform endpoint. A POST preview remains a read-effect operation. Routes needing multiple resources retain all references.
- Surface checks: CLI command paths resolve through help only; UI GET page routes resolve against registered Razor metadata; loader formats/resource fields agree with the current directory contract. Never execute writes to validate metadata.
- `GET /api/resources` returns camelCase JSON, string classification values and the existing envelope, even with an unavailable PostgreSQL server. Output contains no configuration values, credentials or business rows. Parquet/YAML capabilities and production EDI send must be absent.
- Compatibility: `/api`, `/api/schema` and existing API-reference tests retain prior fields/links/behavior; new fields/links are additive. Existing command responses and protection mechanisms are unchanged.
- Run `dotnet build derp.slnx` and focused tests with `mise run test -- tests/DERP.Web.Tests --filter 'FullyQualifiedName~ResourceCatalog|FullyQualifiedName~DerpWebApiTests|FullyQualifiedName~ApiReferenceTests'`, then `mise run test -- tests/DERP.Web.Tests` and `mise run test -- tests/DERP.CLI.Tests` when practical. Use the existing isolated test infrastructure, not a reset of an existing company database.
- Manual read-only check: follow `/api` → `/api/resources`; inspect customers (master + JSON loader, no invented HTTP CRUD), payment terms (configuration + immutable creation), sales orders (transaction + commands), FDD evidence (transaction, not applied policy), and shortages (projection). Browse `/documentation/api` and verify classification is descriptive rather than an enabled-action/permission claim.

## Execution results

- Implemented 54 business resources and 19 derived inquiries, with explicit primary-operation ownership and secondary resource references; no inferred write capabilities on inputs.
- `dotnet build derp.slnx --no-restore --nologo`: passed (0 warnings/errors on final incremental build). `git diff --check`: passed.
- Focused catalog/API-reference/API-envelope checks through `mise run test`: 36 passed, including EF ownership coverage, actual HTTP/UI registrations, CLI help paths, loader field/schema checks, immutable snapshots and unavailable-PostgreSQL discovery.
- Manual standalone host with unavailable PostgreSQL: `/api` → `/api/resources` and `/documentation/api?q=master` passed; verified customer/payment-term/order/FDD-evidence classes and shortage sources. Temporary host stopped afterward.
- Full Web regression run: 654 passed, 1 failed. `WebWriteTests.Sales_tax_addresses_shipping_and_invoice_posting_work_through_UI_and_API` expects 49.5 but receives 55. No tax calculation or write-handler behavior was changed in this implementation.
- Full CLI regression run: 191 passed, 3 failed in `DataLoadPostgresTests` (`CLI_preview_load_reloads_modes_and_existing_master_inquiries_work_end_to_end` and both `Human_run_reports_committed_results_with_opt_in_detail_and_unchanged_JSON` cases). Current v23 input requests NET30, but these tests do not establish that prerequisite. Existing dataset/fixture work was preserved rather than changed here.
- Existing Warehouse/Ship Via and other worktree changes were preserved. No schema migrations, package additions, new ingestion adapters or domain mutation changes.


