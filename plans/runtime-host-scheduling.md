# Runtime host and scheduling foundation

## Context
Make the same DERP image deployable by responsibility: interactive user interface, programmatic API, scheduling and events, independently of module and feature enablement. Confirmed role keys are `ui`, `api`, `scheduler`, `events` and the `all` shorthand. Add durable scheduling administration, Quartz/PostgreSQL execution, runtime heartbeats and UI/API/CLI inspection without building a general job queue or workflow engine.

### Confirmed scope
- Preserve DERP's explicitly local learning security model. Real login, production authentication and signing-key management are not part of this iteration; do not imply that container separation makes existing development identities production-safe.
- First business job: opt-in, **read-only Planning shortage check**, calling the existing authorized preview operation for explicitly configured item/warehouse inputs. No proposal refresh, reservations, buying or accounting.
- Default misfires skip missed runs; offer explicit fire-once catch-up. Interrupted business work is not automatically retried by default. Manual runs may bypass pause, never job availability, manual-execution policy or authorization. Repeated manual request IDs deduplicate.
- This document is the implementation plan, not a claim that the repository already supports these capabilities. No build, install, migration or tests have been run during planning.

## Repository findings and reuse
| Existing implementation | Reuse / implication |
| --- | --- |
| `src/integrations/DERP.ApplicationComposition/ApplicationServiceRegistration.cs` — `AddDerpApplicationServices`, `AddDerpBusinessData` | Extend the existing shared registration; do not create a competing bootstrap. Business-data registration already calls application registration and installs Event Management. |
| `src/hosts/DERP.Web/Program.cs` | Currently mixes HTML, widgets, HTTP/MCP, application adapters and event hosting. Preserve YAML → database → environment → CLI precedence, existing canonical routes and local trust boundaries. |
| `src/hosts/DERP.Worker/Program.cs`; `src/platform/DERP.EventManagement/Delivery/*` | Fold continuous event hosting into the unified host, retaining `EventWorkerHostedService`, dispatcher, leases and executor unchanged except necessary identity integration. Keep explicit finite CLI `events drain`. |
| `DERP.EventManagement/EventServiceRegistration.cs`; `Delivery/EventConsumerExecutor.cs` | Reuse patterns for scoped execution identity, deny-by-default service grants, bounded cancellation, safe errors and PostgreSQL ownership checks; do not reuse event delivery tables as a scheduler queue. |
| `src/platform/DERP.Abstractions/Modules/ModuleContracts.cs`; `DERP.ApplicationComposition/DerpModules.cs`; `DERP.ModuleManagement` | Extend code-owned module contributions and discovery, including assembly coverage and public-operation inventories. Metadata grants no execution authority. |
| `src/hosts/DERP.Migrations/Program.cs`, `ModuleContexts.cs` | Already provide independent `script`/`update`, schema-specific history and design-time contexts. Extend them; no runtime schema creation/migrations. |
| `src/subsystems/ims/DERP.Planning/PlanningOperations.cs` — `PreviewShortages` | Existing read-only REPEATABLE READ operation with per-resource authorization. The new job is a thin adapter, not new planning logic. |
| `src/platform/DERP.UserInterfaceManagement/Composition/UiFeatures.cs` | Explicitly presentation-only. Do not mistake UI feature availability for job/business enablement. |
| `src/platform/DERP.UserInterfaceManagement/Navigation/*`, `WorkspaceNavigation.cs`, `WorkspaceNavigationStore.cs` | Reuse destinations, starter workspaces and versioned administrator-owned navigation. Do not overwrite customized navigation to add a new destination. |
| `src/hosts/DERP.Web/Api/PlanningApiEndpoints.cs` — `OperationHttpFilter`; `Api/ModuleHttpSurfaceProvider.cs` | Preserve antiforgery and operation/error boundaries; discover actual mapped endpoints rather than claim all adapters are available in every role. |
| `docker-compose.yml`, `mise.toml`, `scripts/local-db.sh` | Compose currently hosts PostgreSQL only. Add an application image/topologies, preserve isolated test databases and explicit migration tasks. |

## Confirmed role naming
Use **`ui` and `api`**, rather than `html` and `http` (confirmed during review):
- `ui` owns the interactive browser experience: screens, workspaces, rendering and UI-specific AJAX/JSON endpoints. `gui` is understandable, but `ui` matches existing DERP terminology and does not suggest a desktop executable.
- `api` owns programmatic interfaces: public REST endpoints, OpenAPI and the existing development MCP adapter. JSON is a representation and HTTP is a transport; neither describes the responsibility, and both roles can return JSON over HTTP.
- Keep `IHttpRuntimeRole` as the technical endpoint-mapping contract: both UI and API implement it. Use `UiRuntimeRole` / `Runtime/Ui` and `ApiRuntimeRole` / `Runtime/Api` for the role implementations/folders.
- Use only `ui`/`api` in role selection, configuration, topology labels and tests; do not introduce legacy `html`/`http` aliases for an unshipped feature. Existing `/api/ui` URLs and historical `DERP.Web.*` namespaces do not change merely because role names change.

```text
derp-host run --roles all
derp-host run --roles ui,api
derp-host run --roles ui
derp-host run --roles api
derp-host run --roles scheduler,events
```

Equivalent standard configuration: `Runtime:Roles: [ui, api, scheduler, events]`; environment arrays use `Runtime__Roles__0=ui`, `Runtime__Roles__1=api`, etc.

## Approach

### 1. One executable, explicit role composition
- Move the Web project to `src/hosts/DERP.Host`, name its executable `derp-host`, and retire the separate Worker executable after its tests/configuration move. Retain existing `DERP.Web.*` adapter namespaces and Razor import/resource identities initially to avoid a gratuitous mass namespace rewrite. Update assembly-qualified references, compiled view discovery, content-root assumptions and project paths deliberately.
- Keep `RuntimeRole`, `RuntimeOptions`, `RuntimeComposer`, `IRuntimeRole`, `IHttpRuntimeRole` and `Runtime/{Ui,Api,Scheduling,Events}` in the host. Put transport-independent `IRuntimeContext` in Abstractions. No role-specific assemblies.
- Accept `derp-host run --roles all`, CSV role lists, `Runtime:Roles` arrays and environment configuration (`Runtime__Roles__0`, etc.). Normalize through one parser before choosing the builder; reject empty/unknown roles and ambiguous `all` combinations, deduplicate known roles. Omitted roles default to all in Development; require explicit roles outside Development. Roles are immutable until restart.
- Strip the `run`/`--roles` convenience syntax before standard configuration processing. A CLI role selection replaces lower-precedence role arrays wholesale, avoiding .NET's indexed-array merge surprises. Use one equivalent configuration bootstrap for both builder types, preserving repository precedence and deployment environment names.
- Use `WebApplication` only for UI/API or explicitly enabled operational HTTP; otherwise `Host.CreateApplicationBuilder` with no public listener or ASP.NET endpoint activation. Health-only HTTP maps no ERP/API/UI/MCP routes.
- Register common modules, data access, clocks, application adapters and configuration once. Pull remaining non-presentation adapters from Program into explicit shared composition without silently creating empty posting mappings or external providers. Existing independently authored CLI transaction/operation factories need not be rewritten wholesale.
- Register the existing event loop only for `events`; remove `Events:Worker:Enabled` as an alternate activation mechanism. Document that `all` now includes events and scheduler; default event/job grants remain empty.

### 2. UI versus API responsibility boundary
Create an executable route/service ownership inventory and test it:
- **UI (`ui`):** Razor/MVC screens, static assets, screen resolution/middleware, render filters, widgets, workspaces, browser-specific layout/composition/AJAX adapters. This includes `/api/ui` endpoints despite JSON responses. The UI calls application services directly, including new scheduling administration.
- **API (`api`):** public business/platform APIs, module/event/runtime/job APIs, API discovery, OpenAPI and trusted-local development MCP. Existing API descriptions are not a full OpenAPI document; add actual OpenAPI generation restricted to mapped API-role surfaces.
- **Shared:** application services, authorization contracts, operation translation and necessary request protections. Extract `/api/antiforgery` from Planning registration so either HTTP-capable role can expose the token exchange without enabling Planning APIs. Keep current HTTP write antiforgery behavior; no security weakening to ease split deployment.
- Extract general operation filters from Planning-specific endpoint registration. Middleware and error handlers must work without Razor in API-only mode and without public APIs in UI-only mode. Do not infer role ownership from `/api` prefixes or content type.
- Runtime-sensitive discovery and generated links expose actual local adapters, while module definitions remain visible independently of topology. Remove dead cross-role links or clearly identify unavailable local surfaces; do not add internal HTTP calls.

### 3. Platform ownership and contracts
- Add `src/platform/DERP.Scheduling`: administrative operations/read models, job registry, execution history and persistence. Quartz adapters/hosted reconciliation stay in Host's scheduling runtime folder.
- Add `src/platform/DERP.RuntimeManagement`: heartbeat persistence and bounded runtime queries, with heartbeat lifecycle driven by the host. These are platform capabilities, not assemblies per runtime role. Both receive module definitions, reviewed permissions/operations and composition coverage.
- In `DERP.Abstractions/Scheduling`, introduce DERP-owned `IScheduledJob`, `JobExecutionContext`, `IJobRegistry`, `IJobScheduler`, typed schedule IDs, definitions and policy enums. Follow existing UUID/string-key conventions. Keep Quartz types out of modules and platform contracts.
- Extend module definitions with scheduled-job contributions; adapt a typed registration builder (`Register<TJob>`) into immutable contributions validated against the owner. Reject duplicate keys, invalid owner/type/default cron/parameter contracts at startup. Register job implementations as scoped services once. Definitions remain code-defined; default cron is a suggestion, not an auto-created enabled schedule.
- A definition declares manual execution, bounded parameter validation, required service operations, availability requirements and recovery policy. Add a small transport-neutral job availability evaluator backed by explicit configuration/owner requirements. Validate at administration and again immediately before execution; unknown requirements deny execution. Do not build a new general feature-flag platform or depend on UI feature services.

### 4. PostgreSQL administrative state and explicit migrations
- `scheduling.job_schedules`: requested fields (UUID, job key, name, cron, time zone, enabled state, optional company, jsonb parameters, misfire policy, timestamps), plus optimistic-concurrency revision and initiating/updated actor evidence.
- `scheduling.job_executions`: requested history fields and immutable parameter/company snapshots, plus durable request identity, schedule revision, occurrence identity, execution ownership metadata and a small bounded safe result summary for diagnostic/shortage outcomes. `StartedAt`/instance are nullable until execution begins. Cron initiators are explicitly system; manual initiators are retained separately from the executor principal.
- Pending manual rows **are** durable execution requests, not a general queue. Add a unique caller request UUID with request fingerprint; same UUID/different request conflicts. Unique cron occurrence identity deduplicates a schedule/fire-time pair. Terminal records and history are never overwritten by a retry.
- `runtime.instances`: proposed fields with unique per-process-lifetime instance ID, host/version, roles, start and last heartbeat timestamps. Heartbeat every 15 seconds; unavailable after a configurable 60 seconds using database time. A restarted host gets a new instance ID. This is inspection, not discovery or proof that a job is safe to replay.
- Enforce lifecycle/status, JSON object/size and policy checks, foreign keys and appropriate pending/history/heartbeat indexes. Timestamps use `timestamptz`; JSON stays jsonb. Bounded pagination/redaction applies to parameters, results and diagnostics; no credentials in job parameters.
- Add EF models/design-time contexts and migrations to the existing migration executable. Add the pinned Quartz version's official PostgreSQL schema through an explicitly reviewed migration in `quartz`, using a schema-qualified table prefix. Do not map Quartz operational rows as DERP entities or let the runtime create tables. Verify package API/schema compatibility before implementation and pin versions together.

### 5. Quartz execution, reconciliation and recovery
- Configure PostgreSQL persistent clustered Quartz with one scheduler name/store, unique scheduler-instance IDs, supported serialization and bounded worker concurrency. All scheduler instances use identical definitions and Quartz configuration. Non-scheduler processes do not instantiate/start Quartz.
- One durable Quartz job identity per DERP schedule. Cron and manual one-shot triggers target that same job, so Quartz's non-concurrent-job behavior covers both. DERP also guards the Pending→Running transition and active schedule execution in PostgreSQL across adapter/restart races. Active execution ownership is released only with a recorded outcome or confirmed interrupted-owner recovery, not by an elapsed administrative heartbeat alone.
- Reconcile DERP intent on startup and periodically (initially five seconds): serialize reconciliation across schedulers with a PostgreSQL advisory lock, use deterministic job/trigger keys, reconcile bounded pages and reread revisions so edits converge. Update/resume/pause cron triggers from current intent; unknown/unavailable definitions are surfaced as non-runnable and never dispatched. Only modify DERP-owned Quartz identities.
- Manual submission commits its Pending record before any Quartz interaction. A scheduler dispatches it with a deterministic trigger ID tied to the execution ID. Repeated dispatch after a crash is harmless; the job atomically claims the same execution. Do not mark the request terminal merely because trigger creation succeeded. Pausing disables cron, not independently authorized pending/manual triggers.
- Cron dispatch creates/claims a uniquely identified occurrence, snapshots current intent, and rechecks availability/company/permissions before invoking the job. Pending manual parameters retain their submitted snapshot; changed availability/grants can still block them. Define race semantics: a pause prevents subsequent admitted cron work, not cancellation of work already running.
- `Pending → Running → Succeeded|Failed|Cancelled|Interrupted`; validation/grant failures can terminate Pending as Failed with a safe category and reason. Work is never executed on CLI/UI/API threads. Database writes for history use short transactions, not one transaction held around arbitrary job execution.
- Scope job identity before resolving business services. Use an explicit allowlisted scheduler system principal, initiating actor evidence, cancellation token, trace/execution IDs and explicit company context. Combined hosts resolve background overrides before Web development identity fallback. Validate optional company against the existing single-database company binding; null means intentionally global, not ambient company. No multi-tenant isolation claim.
- OpenTelemetry activities/metrics and structured logs correlate runtime, schedule and execution. Store sanitized bounded errors, not raw SQL/exception data. Validate time zones and cron with the pinned Quartz implementation; document DST behavior. Support explicit Skip and FireOnce misfire policies, not unbounded catch-up.
- Graceful shutdown stops admitting work, signals cancellation and waits for a configured bounded interval. Use an independent bounded cleanup token to record terminal cancellation. Hard kills/unknown outcomes become Interrupted using Quartz cluster recovery/ownership evidence plus execution metadata. Quartz recovery callbacks must not blindly rerun module jobs. Initial definitions use mark-interrupted-only; any future replay must explicitly opt in and use a stable business idempotency key with a new linked execution record.
- Do not claim exactly-once business effects. Uncooperative or partitioned jobs cannot be made safe merely by leases/heartbeats; fail closed on uncertain ownership, retain ambiguous evidence and require explicit recovery. Idempotency remains the business operation's responsibility.

### 6. Administration and example jobs
- Shared authorized operations: definitions list/describe; schedules list/create/update/describe/pause/resume/run; executions list/describe; instances list/describe; runtime roles list. Validate inputs, company, availability, grants and optimistic concurrency before committing intent. No remote runtime lifecycle controls or executable-job editing.
- Extend `DERP.CLI` with the requested `runtime` and `jobs` command trees, JSON output and existing cancellation/error conventions. CLI uses shared application services/database operations, never executes a scheduled job or requires local Quartz.
- Add HTTP `/api/runtime/instances`, `/api/runtime/roles`, `/api/jobs/definitions`, `/api/jobs/schedules` and `/api/jobs/executions` with real detail/action routes and module metadata. Manual run returns accepted execution identity/status location. No generic entity CRUD for execution history or Quartz tables.
- Add canonical HTML pages under `/administration/runtime`, with `/instances/{id}`, `/diagnostics`, `/jobs/definitions/{key}`, `/jobs/schedules[/{id}]`, create/edit routes and `/jobs/executions[/{id}]`. Preserve direct-load behavior and 404 unknown identities. Filter/pagination state may use queries; entity selection does not.
- Reuse composable screens/widgets for instance/role/heartbeat summaries, schedule maintenance and execution history. Link existing Event Bus administration rather than rebuild it. Display heartbeat availability separately from actual readiness and scheduler/reconciliation diagnostics; do not infer “Healthy” solely from a fresh heartbeat.
- Add Runtime Administration beneath the existing System Administration navigation area. Extend code defaults and offer explicit addition to customized workspaces; do not rewrite stored administrator choices. Module detail pages gain a Scheduled Jobs section with definitions, actual schedule summaries and “not scheduled” states, independently of local scheduler presence.
- Diagnostic job: records execution/trace/instance evidence without business changes. Planning job (`planning.check-shortages`): explicit item/warehouse and bounded date-offset parameters, date derived once from scheduled occurrence in the schedule time zone; call `PlanningOperations.PreviewShortages`, record only bounded shortage/completeness summary. Shortage or incomplete facts are advisory results, not buying commands. Both have no automatic enabled schedule and mark-interrupted-only recovery.

## Files to modify
Critical paths (new files/directories are identified explicitly):
- `src/hosts/DERP.Web/` → `src/hosts/DERP.Host/`: project/Program/configuration, existing `Api/*`, `Controllers/*`, `UserInterfaceManagement/*`, `Pages/Setup/ModuleDetails*`, logging/diagnostics/MCP and new administration pages/widgets.
- New `src/hosts/DERP.Host/Runtime/{Ui,Api,Scheduling,Events}/*`, composer/options/context, shared bootstrap and heartbeat activation.
- Retire `src/hosts/DERP.Worker/*`; update host references/inventory in `DERP.ApplicationComposition/DerpApplications.cs`.
- `src/integrations/DERP.ApplicationComposition/{ApplicationServiceRegistration,DerpModules,EventHostConfiguration}.cs` and explicit common adapters extracted from Program.
- New `src/platform/DERP.Abstractions/{Runtime,Scheduling}/*`; extend `Modules/ModuleContracts.cs`; new `src/platform/DERP.{Scheduling,RuntimeManagement}/*`.
- `src/platform/DERP.ModuleManagement/*` validation/discovery; `src/platform/DERP.UserInterfaceManagement/Navigation/*` destinations/defaults; existing module/permission/resource coverage tests.
- `src/subsystems/ims/DERP.Planning/{PlanningModule,PlanningPublicSurface}.cs`, new `Scheduling/CheckShortagesJob.cs` and README.
- `src/hosts/DERP.CLI/{CliApp,CommandReference,CliModuleSurfaceProvider}.cs`, new `RuntimeCommands.cs` and `JobCommands.cs`; regenerate the existing CLI reference artifact by its established mechanism.
- `src/hosts/DERP.Migrations/ModuleContexts.cs`, project references and new scheduling/runtime/Quartz migrations.
- `derp.slnx`, host/test project references, `mise.toml`, `scripts/local-db.sh`, `scripts/stop-web.sh`, source-audit assumptions and any hard-coded Web content/resource paths found by reference search.
- New application Dockerfile and `.dockerignore`; combined/split Compose configuration with an explicit one-shot migration service, localhost-bound UI/API ports and no background ports by default. Migrations run once before the selected deployment, never inside runtime startup.
- Existing `tests/DERP.Web.Tests` (retain name initially), CLI/Planning/Modules/Migrations/EventManagement tests; new Scheduling and RuntimeManagement tests plus process/topology integration tests.
- `README.md`, `src/README.md`, host docs, event operations docs, `docs/web-routes.md`, new runtime/scheduling operator guides and feature/configuration questionnaires where existing documentation contracts require them.

## Steps
- [x] 1. Lock down existing route/service ownership with characterization tests and search all Web/Worker build, resource and deployment references.
- [x] 2. Rename/evolve the host, introduce configuration/role parsing and common bootstrap; preserve all existing routes in combined mode.
- [x] 3. Extract UI/API registrations/mappings and event activation; test every role combination and health-only hosting. Retire Worker after event regression parity.
- [x] 4. Add runtime/scheduling contracts, module contributions and fail-closed scoped job identity/availability/company integration.
- [x] 5. Add administrative/heartbeat persistence and explicit migrations, including version-matched Quartz schema; verify offline SQL and upgrades.
- [x] 6. Add clustered Quartz adapter, reconciliation, durable manual dispatch, guarded lifecycle/history, cancellation and conservative interruption recovery.
- [x] 7. Add diagnostic and read-only Planning jobs with opt-in schedules, bounded results and module self-description.
- [x] 8. Add shared administration operations, CLI/API adapters, HTML screens/widgets and Runtime Administration navigation.
- [x] 9. Add the single application image and combined/split deployments with separate migration execution.
- [ ] 10. Exercise complete topology/failure matrix, run regressions and document operation, constraints and security scope.

## Verification
### Fast checks and existing regression coverage
- `dotnet build derp.slnx`; `mise run db:sql` (review scripts, no database mutation); run `mise run test -- tests/<project>` for affected Web, CLI, Planning, Modules, Migrations, EventManagement and new platform tests. Then `mise run test -- derp.slnx` for full regression, using existing disposable test-database isolation.
- Unit tests: parser CSV/arrays/environment/CLI replacement semantics, invalid roles, immutable context, duplicate module/job registration, parameter/date/time-zone/cron/policy validation, availability, grants, null/invalid company, UUID fingerprint conflicts and revision conflicts.
- NUnit/PostgreSQL integration tests use repository PostgreSQL 18 infrastructure. Fresh migrations and upgrade an existing migrated database without data loss; second migration is a no-op. Runtime startup under non-DDL credentials never creates/migrates schemas; missing schema fails visibly.

### Hosting matrix
- All five canonical `derp-host run --roles ...` examples above, plus `scheduler`, `events`, invalid/empty roles and configuration-source precedence.
- UI-only renders/screens/widgets/workspaces and UI JSON work without public business APIs, OpenAPI or event/scheduler loops. API-only exposes business/runtime/job APIs/OpenAPI/MCP restrictions without Razor/static files/render services. Combined mode preserves existing routes, antiforgery and error contracts.
- Background-only hosts start on no public port, even with incidental ASP.NET URL settings; optional health-only endpoints expose no ERP surfaces. Each role writes a unique heartbeat; stale rows are unavailable, restarted processes do not overwrite a prior lifetime.
- Discovery/resource/module catalogs describe actual mapped local surfaces. UI links/direct loads, unknown instance/schedule/execution/job IDs, module job sections and customized navigation preservation receive route tests.

### Scheduling, failures and topology acceptance
- Create/edit/pause/resume schedules and submit idempotent manual requests through UI, CLI and API **while only UI/API roles are running**. Pending state survives submitter termination; starting a scheduler processes it and exposes history everywhere.
- Assert no job code runs inside CLI/UI/API-only processes. Explicit service grants and per-resource authorizers are exercised in all and split modes; browser identity never leaks into jobs/events. Disable a required feature between submission and execution and verify rejection with history.
- Run two scheduler processes against one persistent clustered store: one cron occurrence, durable manual deduplication, no cron/manual overlap per schedule, schedule edit/pause races converge, and independently scheduled work may run concurrently.
- Kill at durable-request commit, Quartz dispatch, claim, business completion-before-history, and graceful shutdown boundaries. Verify pending requests are not lost, terminal claims are not rerun, ambiguous work is Interrupted rather than silently retried, and event lease regressions remain green.
- Stop schedulers across scheduled times: Skip performs no backlog execution; FireOnce catches up once. Test invalid cron/time zones, DST transitions, long-running overlap, cancellation, database loss and reconciliation recovery. Verify sanitized errors and trace/execution correlation.
- Build **one** host image, explicitly migrate a disposable database, and run combined profile then split UI/API/scheduler/events profile on the same schema. Exercise identical business/UI/API workflows and Planning job histories. Background containers publish no port; bind local-learning endpoints to loopback. Confirm no dependency on a shared local filesystem for the selected workflows.

## Limits retained
No general-purpose job queue, automatic buying, workflow graphs, dynamic executable jobs, worker affinity, autoscaling, service discovery, remote instance control or separate scheduler microservice. Runtime heartbeats do not establish distributed execution ownership; Quartz clustering does not promise exactly-once effects; current company binding and development identities do not establish production tenancy/authentication.
