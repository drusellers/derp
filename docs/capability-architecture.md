# Business capability architecture

A **business capability** names what DERP enables a business to do. A registered **operation** is a specific application command or query with its own contract and execution rules. A **business process** such as Order to Cash sequences work across capabilities and owners; it does not own their identities or replace their transaction boundaries. See the [glossary](glossary.md#capability).

This document defines the identity contract for incremental adoption ([#8](https://github.com/drusellers/derp/issues/8)). The [module registry](module-management.md) inventories application operations and host surfaces. It now projects business capability declarations for the examples below. Runtime attribution is implemented for the operations in those slices. Interface parity reporting and database correlation remain separate work.

## Identity and ownership

- Declare a capability in code alongside the operations of the module that owns the business intent and application boundary. Use the module's canonical `ModuleDefinition.QualifiedKey` at minting time, followed by a dot and a stable business name (for example `wms.warehouse-execution.confirm-pick`). The full ID is globally unique in the business-capability namespace. New IDs use lowercase ASCII dot-separated segments, with hyphens within segments; avoid display labels, host names, paths, database identifiers and generated CLR names.
- Reuse an existing operation key as the capability ID when it already names the same business intent and is a good stable identity. Equal strings do not make capability and operation the same kind of identity: the relationship is declared explicitly, not inferred from names or prefixes. Keep existing operation keys and their module addresses unchanged.
- A capability can group multiple registered operations when they serve the same intent. For primary attribution, a participating operation names one capability owned by the same module. Cross-module workflows call each module's operations under their own identities; shared resources, events and process steps do not imply a capability assignment. Distinguish deliberately infrastructure-only operations from operations that have not yet adopted capability metadata. Neither gets a fabricated business capability.
- Treat published IDs as compatibility contracts. Copy changes, new adapters, compatible operation changes and internal refactors do not rename a capability. If responsibility moves, preserve the published ID and explicitly migrate its ownership; do not regenerate it from the new location. For a split, merge or materially different intent, give new meanings new IDs, document replacement relationships and retire old IDs without reusing them. Historical evidence keeps the identity recorded at execution time. This is lifecycle guidance, not an implemented alias or retirement mechanism.

## Representative slices

| Area | Owner key | Example capability ID | Existing registered operations |
| --- | --- | --- | --- |
| OMS — submit a sales order | `sales-operations` | `sales-operations.submit-sales-order` | `sales-operations.sales-accounting.submit-order` and `sales-operations.sales-accounting.submit-order-2` (two application signatures for the same business intent) |
| WMS — confirm a pick | `wms.warehouse-execution` | `wms.warehouse-execution.confirm-pick` | `wms.warehouse-execution.warehouse-execution-operations.confirm-pick` |
| FMS — run a trial balance | `fms.general-ledger` | `fms.general-ledger.gl-reports.trial-balance` | `fms.general-ledger.gl-reports.trial-balance` (reuse of a suitable existing key) |

OMS describes the business area in the first example, not the declaring module's subsystem membership: the operation boundary belongs to SalesOperations, not the Sales record module. Confirming a pick is not dispatching the shipment. Running a trial balance is a query, not posting a journal.

## Registry projection

Declare `BusinessCapabilityDefinition` in the owner's `ModuleDefinition.BusinessCapabilities` and set `ModuleOperationDefinition.BusinessCapabilityId` on each participating operation. The existing `ModuleRegistry` rejects duplicate capability IDs, links outside the declaring module, definitions without a linked operation, and infrastructure operations with a capability link. Ownership comes from the declaration, not the ID prefix.

`ModuleRegistry.BusinessCapabilities` and `GetBusinessCapability` return read-only registrations with the owner key and the same operation definitions exposed by module discovery. The module operation inventory remains complete: `IsInfrastructure` marks deliberately technical operations; an operation with no capability link and no infrastructure flag is unadopted. No adapter or execution status is inferred from either state.

## Discovery and evidence

- **Interface surface** is a concrete entry point on a channel such as a Razor action, HTTP endpoint, CLI command or MCP tool. **Exposure** is the relationship between an entry point and a registered operation, with the kind of access it provides. Declared relationships and verified adapter bindings are distinct. A browseable screen, a generated schema and a navigation link are not evidence of a command adapter.
- **Coverage** compares verified exposure with the operation/interface pairs explicitly expected for the assessed scope. Unassessed is not missing, and excluded or not-applicable interfaces do not count as missing. **Parity** compares equivalent business behavior and safeguards where multiple interfaces are intended to support the same operation, not transport syntax or universal availability on every channel.
- **Attribution** links an observed execution to its registered operation, capability (if adopted) and origin. Record attribution at the application boundary; never infer it from a route, table, SQL fingerprint or method name. Unknown attribution stays unknown. **Traceability** is the ability to follow those explicit links from business intent through operations, adapters and documentation to retained runtime evidence, and back.
- Build projections from `ModuleOperation`, `DerpModules`, the module registry and actual surface providers. [UI discovery](ui-capabilities.md) still owns UI capabilities and context requirements. [ResourceCatalog](data-classification.md) still describes resources, projections and their resource capabilities. Link these definitions explicitly where useful; don't reinterpret their keys as business-capability IDs or create a competing operation inventory.

Discovery does not execute operations, generate adapters, grant authority, check record-level eligibility or prove readiness. Authorization, validation, concurrency, audit and transactions remain in the existing execution boundaries. The foundation is code-owned and requires no new database tables.

## Runtime attribution

The instrumented application entry point wraps its awaited work in `OperationExecution.BeginOperation`, passing the same `ModuleOperationDefinition` the owner contributes to the registry. Adapters don't assign operation IDs. For example, confirming a pick through the browser and HTTP produces the same operation and capability IDs. The two sales-order submission overloads have distinct registered operation IDs but share one capability ID.

`OperationExecution.Current` is an immutable snapshot of the current attribution. It works even when no activity listener samples the operation. `DERP.Operations` publishes `operation.execute` spans through the host's existing ActivitySource/OpenTelemetry pipeline, using `derp.module.key`, `derp.operation.id`, `derp.capability.id`, `derp.interface`, and `derp.host`. Dimensions are code-owned keys or bounded labels (`http`, `browser`, `cli`, `mcp`, `scheduled-job`, `event`, `unknown`; host `server`, `cli`, or `unknown`). The tags contain no business arguments, entity IDs, SQL, host instance IDs, or credentials. No new metrics are emitted.

Registered web adapters set browser/MCP origin through endpoint metadata; the HTTP operation filter and CLI invocation set their own origins. Quartz and event consumption reset the operation identity; they never inherit the business operation of a submitter or publisher. Only an instrumented application call within those scopes claims a registered operation. Nested instrumented calls replace the operation/capability in the current async flow and restore the outer attribution on exit. Work in uninstrumented methods has no separate attribution; within an instrumented call it remains part of that enclosing operation. A programmatic call without an explicit origin has an unknown interface and host. Missing identity is `null` in the snapshot, `unknown` on spans; do not guess it from a trace parent.

### Handoff to PostgreSQL correlation (#3)

At command **start**, capture `OperationExecution.Current` in `DerpCommandInterceptor`/`DERP.Data` for EF and at the Npgsql command execution boundary for direct or EF-backed commands. Retain that snapshot for completion so a retry, nested operation or closed scope cannot change which operation initiated the command. When both layers see the same execution, do not double count. Use the existing Activity hierarchy for trace linkage, not as the source of operation identity: unsampled activity and background work still have an explicit snapshot. Keep screen/widget and trace evidence separate from metric dimensions. Runtime attribution does not change fingerprints, establish `pg_stat_statements.queryid` correlation, collect SQL arguments, or implement any DBA view.
