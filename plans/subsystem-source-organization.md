# Subsystem-oriented source organization

## Scope

Reorganize the 31 source projects present at baseline `605bd3f` without new assemblies, namespaces, schemas, migrations, commercial features or dependency inversion. TMS remains embedded in OrderToCash. This supersedes the earlier capability/process folder layout in `erp-source-organization.md`.

## Completed phases

- [x] Relocate 13 operational modules under six subsystem directories: OMS, WMS, FMS, PMS, IMS and MDM.
- [x] Place OrderToCash/ProcureToPay under processes and FunctionalDesign/Onboarding under business-configuration; keep integrations/platform/hosts and flat test projects.
- [x] Update solution folders, all project references, linked paths, active documentation and relative module README links.
- [x] Preserve and verify WMS dispatch, staging, allocation/direct-shipping protection and migration boundaries.
- [x] Add the code-owned subsystem/module registry and expose membership in the existing module catalog/directory/Mermaid graph.
- [x] Document ownership and existing cross-subsystem/process dependencies, explicitly retaining WMS → OrderToCash and Planning → ProcureToPay exceptions.

## Metadata contract

`src/subsystems/catalog.json` declares subsystem key/name and stable module key/assembly for the 13 operational modules. Recursive discovery still evaluates MSBuild descriptions, assembly names and direct ProjectReference metadata for all 31 source projects, including unhosted modules. Supporting projects have no operational subsystem. Discovery rejects duplicate/stale/misplaced memberships, missing descriptions and references outside the discovered catalog.

Metadata is descriptive. It does not reconfigure onboarding, workspace navigation, IAM permissions, feature settings or screen composition. The hierarchy ERP → subsystem → module → capability → operation is documented vocabulary; capabilities/operations are not new registry entities.

## Verification

- Solution build succeeds (two existing nullable warnings in Web test code).
- All 31 direct project-reference adjacency lists match the pre-move baseline.
- All 181 relocated C# source files are byte-identical to baseline; namespace/domain/transaction implementations are unchanged.
- Module catalog Node tests: 5 passing.
- Web module/resource/warehouse integration tests: 26 passing.
- Warehouse execution/allocation/legacy fulfillment rollback integration tests: 27 passing.
- Stock tests: 44 passing; Warehouse tests: 40 passing; migration tests: 7 passing.
- Module graph/directory Playwright tests: 2 passing, including zoom, subsystem grouping, optional hosts, no-JavaScript directory and narrow viewport.
- Warehouse, Stock and WarehouseManagement EF models report no pending migration changes.

The initial standalone browser attempt encountered an unmigrated default development database (`ui.workspace_navigation` missing). The successful browser run used a uniquely named disposable PostgreSQL database with existing migrations applied, then removed only that database. No development/company database migration, reset, seed or configuration change was performed. The full solution-wide test suite was not rerun for this relocation.

See `src/README.md` for the current map and explicit dependency exceptions.
