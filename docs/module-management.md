# Module management

## Implemented foundation

`DERP.Abstractions/Modules` defines dependency-light `IModule`, identity, operation/permission/event declarations and host surface contracts. Each non-host source project owns a `*Module.cs` definition. `DERP.ApplicationComposition.DerpModules` explicitly composes them; `DERP.ModuleManagement.ModuleRegistry` validates and freezes the contributions without loading business records or executing operations.

- Stable short keys and assembly aliases remain supported; subsystem modules also expose qualified keys such as `wms.stock`.
- Host applications are separate documentation inventory entries, not fabricated business modules.
- Semantic descriptions/subsystem membership/dependencies come from C# contributions. Web no longer runs `GenerateModuleCatalog` or embeds generated semantic JSON.
- Dependencies shown in the directory/graph are **declared semantic dependencies**, not measured project-reference edges or event topology. The Node/MSBuild script now audits evaluated project-reference facts only; the JSON membership registry has been removed.
- All 59 existing business-resource definitions have moved into 22 owning modules. Existing business resource discovery projects these definitions and retains its resource validation, actual-route discovery, classifications and error conventions.
- Module definitions retain typed operation contracts but never hold executable delegates. Adapters are associated with existing application services; metadata cannot bypass those services.

For stable business intent and its relationship to registered operations and host adapters, see the [business capability identity contract](capability-architecture.md).

## Discovery

```sh
derp modules list --subsystem wms --json
derp modules show wms.stock --json
derp modules schemas module-management modules.list --json
derp modules capabilities --module warehouse-execution --json
```

These metadata-only CLI commands need no database connection. The CLI remains a trusted local administration host, not authenticated remote access.

REST:
- `GET /api/modules?category=platform&limit=50&offset=0`
- `GET /api/modules/{key}`
- `GET /api/modules/capabilities?module=warehouse-execution` (optional module filter)
- `GET /api/modules/{key}/surface`
- `GET /api/modules/{key}/operations/{operationId}/schemas`

All use the existing `ApiDocument`, operational error filter and `Cache-Control: no-store`. Limit is 1–100, offset is 0–100000; search is at most 200 characters. Registered schema export is bounded; callers cannot request arbitrary CLR types. JSON Schema describes shape, not all domain validation or current execution eligibility.

Programmatic access: `ModuleQueries.ListModules`, `GetModule`, `GetModuleSurface`, `GetOperationSchemas`. Development-only MCP tools `list_modules`, `get_module`, `get_module_operation_schemas` use the same services and the existing guarded MCP transport.

`modules.catalog.read` permits general definition inspection only. Web's UI surface provider projects the existing `UiCapabilityQueries` registry and additionally requires `ReadScreenLayouts`; otherwise it reports `ui:denied` and returns no UI definitions. It does not render widgets, read layouts/business values or grant UI execution. The HTTP provider obtains invocations from actual API descriptions and explicit operation binding metadata. CLI bindings come from the commands registered in its command tree. An absent adapter is not advertised as callable. An advertised callable adapter still requires its own execution permissions and domain checks. Module surface discovery includes the [host-scoped interface coverage matrix](capability-architecture.md#interface-coverage-and-parity), with independent evidence and owner expectations for each operation/interface pair.

`/documentation/modules` and `/documentation/modules/graph` retain their URLs and independently label semantic dependency declarations. Every module has a detail page at `/documentation/modules/{key}` (including `event-management`), and each subsystem has a page at `/documentation/subsystems/{key}`. The directory links to both; subsystem pages list their member modules, and module pages show owner descriptions, declared dependencies/dependents, public operations, available screen entry points and widget definitions. Detail links preserve `includeHosts`; unknown keys return 404 and all pages retain module inspection authorization. The directory shows existing navigation/widgets and reviewed application operations. A newly introduced definition still defaults to unreviewed until its inventory is verified.

The [capability reference](capability-architecture.md#capability-reference-and-explorer) is a deterministic definition export shared by CLI, HTTP and the development-only MCP `list_business_capabilities` tool. The same IDs link from the browser explorer at `/documentation/capabilities` to module details.

## Module detail sections and settings

Module detail tabs are ordinary GET views: Overview at `/documentation/modules/{key}`, then
`/screens`, `/widgets`, `/operations`, `/capabilities`, `/interfaces`, `/events`, `/cli`, `/resources`, `/settings` and `/permissions`.
Overview contains the description, declared dependencies and Used by. Only the selected inventory is
rendered; links preserve `includeHosts` and work without JavaScript.

Each owner contributes `ModuleDefinition.Settings` through adjacent `*Settings.cs` metadata. A
`ModuleSettingDefinition` documents its key/field, name, type, description, kind, scope, default/fallback,
validation constraints and maintenance destination. Reuse existing key constants, property names and
policy-role lists rather than inventing configuration keys. Keep business policy with its owner: vendor
financial settings belong to Payables, customer financial settings to Receivables, posting/freight policy
to its operations module, and simulated tax keys to Tax, not to Configuration merely because it stores them.

The Settings tab distinguishes Configuration-backed settings, domain-record settings/policy and startup
deployment policy. Empty inventories say no settings are declared, not that no configurable behavior
exists. Defaults are reviewed code behavior, never saved/effective values, automatic setup or readiness
claims. Sensitive settings are marked and may only declare `Not set` as their default. Documentation
never reads configuration values, credentials or business records. Registry validation/freezing protects
this inventory; the existing authorized module API/CLI/MCP definition exports include the same metadata.
This is read-only documentation, not a generic settings editor, new FDD mapping or new configuration policy.

## Application contracts and host surfaces

Owner C# declarations name exact application methods and signatures. `ModuleOperation.ForMethod` validates those explicit references and exports their real parameter/result contracts; it never scans assemblies for handlers or invokes described methods. Composite parameter schemas describe the programmatic call, not an HTTP envelope. Private schema-only metadata omits CLR optional-default sentinels that have no valid JSON representation; application serialization is unchanged.

Legacy authorization operation strings are mapped to owner-qualified permission identities without changing the resource authorizer's contracts. Resource-dependent checks remain in application services. Static prerequisite lists are not exhaustive permission grants. Transaction/context plumbing (for example an import callback that enlists a DbContext) is not advertised as an independently executable operation. Domain-record assemblies may intentionally have no application commands: their execution is owned by SalesOperations/PurchasingOperations rather than generic record CRUD.

CLI ownership roots are declared by modules; the CLI provider reads its actual command tree, parameter types and registered read/write flags without evaluating defaults or invoking handlers. The HTTP provider reads real API descriptors/resource bindings. A `transport` surface describes that real invocation; it does not invent a generic programmatic dispatch binding. Unknown effects remain explicitly unknown. UI definitions continue to come from the existing separately authorized registries.

## Shared maintenance

Customer, vendor, item, warehouse and account maintenance now use module-owned application services in both Web and CLI. Field presence distinguishes omission from explicit clearing. Web passes the submitted revision; trusted CLI commands retain read/save optimistic concurrency where no revision flag previously existed. Invalid patches are validated before tracked mutation. Item measurement maintenance uses the same authorized owner boundary and independent profile revisions.

Manual journal creation/append/post also share one boundary. **Process/source-tagged journals are protected in every host**, including the trusted CLI: use the owning business coordinator. There is no CLI escape policy. Existing atomic process posting remains unchanged; all ordinary GL balance/period/retention guards still apply.

`AddDerpApplicationServices` and `AddDerpBusinessData` provide common metadata/application/context registration. Hosts supply identity, authorization, optional transports and reviewed accounting mappings; registration never manufactures runtime readiness or posting setup.

The module prerequisite gate is verified with source-project/method inventory, schema/immutability/authorization tests, actual CLI/API/UI discovery coverage, master/profile/concurrency tests and manual-journal protection tests. See `plans/event-management-progress.md` for current execution status and known baseline test failures.
