# Runtime hosting and durable scheduling

DERP uses one `derp-host` executable/image. Modules describe business capabilities, features describe enablement, and runtime roles describe hosting responsibility. None grants business authority.

## Role selection

```sh
dotnet run --project src/hosts/DERP.Host -- run --roles all
dotnet run --project src/hosts/DERP.Host -- run --roles ui,api
dotnet run --project src/hosts/DERP.Host -- run --roles scheduler,events
```

`ui` owns Razor/MVC screens, widgets, workspaces, static files and UI-specific AJAX, including `/api/ui/*`. `api` owns public REST/platform APIs, OpenAPI (`/openapi/v1.json`) and Development-only trusted-local MCP. Both use HTTP and may return JSON; ownership is not determined by content type. HTML calls application services directly, never its own API. There are no `html`/`http` role aliases.

Development defaults to all; other environments require explicit roles. YAML → database → environment → CLI configuration precedence is retained. `Runtime:Roles` supports arrays and comma-separated values; `--roles` replaces the entire lower-precedence list. Environment arrays use `Runtime__Roles__0=ui`, `Runtime__Roles__1=api`. Roles and worker identity/grants are frozen until restart. Execution settings are validated only for selected worker roles; UI/API-only processes do not fail because of unused worker settings.

Background-only configurations build the Generic Host and expose no public listener, even when ASP.NET URLs exist. Opt-in `Runtime:OperationalHttp:Enabled=true` maps only probes, defaulting to `http://127.0.0.1:9090`; `Runtime:OperationalHttp:Urls` explicitly overrides that address. It never enables ERP/API/MCP routes.

Run reviewed migrations **once as an explicit deployment action**, never from a runtime:

```sh
# Supply an explicit ConnectionStrings__Derp for update.
dotnet run --project src/hosts/DERP.Migrations -- script
dotnet run --project src/hosts/DERP.Migrations -- update
```

See [single-image Compose deployment](../docker/host/README.md). Combined and split profiles use identical images and database schemas. UI/API Data Protection keys can share `Runtime:DataProtection:KeyPath` (application name `DERP`). These existing local cookies/tokens are not production authentication or signing-key management for an implemented login system.

## Security and scope

This remains an explicitly **local learning ERP**. Browser/API development identity and trusted-local CLI database credentials are not production authentication, multi-tenancy or RLS. Do not publish the sample deployment remotely. Database credentials and cookie keys never belong in job parameters, questionnaires or telemetry.

Every administrative operation uses the shared authorizer. Inspecting definitions, schedules, history and runtimes requires their respective `scheduling.*.read` / `runtime.instances.read` grants; writes require `scheduling.schedules.manage` or `.run`. Scheduling and executing validate job availability and company association. A supplied CompanyId must match the persisted local database binding; null explicitly means global and requires a definition permitting global execution.

Background jobs use an explicit allowlisted system principal, not the initiating person's privileges. Empty grants leave scheduler/events roles explicitly idle. Scheduling needs `scheduling.workers.run` plus the definition's operations in `Scheduling:Worker:AllowedOperations`. Events needs `events.workers.run` plus consumer operations in `Events:Worker:AllowedOperations` (Stock → Planning: `RecordProposalStockChange`). Audit labels are configured separately through `ActorId`. The retired `Events:Worker:Enabled` does not activate processing; its metadata remains solely for interpreting historical FDD v1.

## Definitions, schedules and executions

- Modules contribute typed `IScheduledJob` implementations and code-defined definitions through their module metadata. Stored parameters never select executable CLR types. Registry validation checks ownership, duplicate keys, expression/parameter contracts and prerequisites. Suggested cron expressions create no schedules automatically.
- Administrators own schedules in `scheduling.job_schedules`: job key, name, cron/time zone, enabled state, optional company, typed jsonb parameters, explicit misfire policy and audit/revision evidence. A schedule's job identity is immutable; create another schedule to choose a different job.
- `scheduling.job_executions` retains parameter/company/time-zone/revision snapshots, initiating actor, runtime identity, status/timestamps, safe error/result summary and trace ID. Ownership capabilities are never exported by administrative DTOs. Terminal evidence, request snapshots and history deletion/truncation are protected in PostgreSQL.
- Quartz's pinned PostgreSQL schema is under `quartz.qrtz_*`; it is operational state, not the administrative source of truth. Its reviewed DDL is deployed by the migration executable. Do not edit it through administration.

Runtime Administration is `/administration/runtime`; Job Administration is `/administration/jobs`, with recent execution evidence and separate definition, schedule and execution routes. Runtime Administration links to Job Administration and Events Administration rather than duplicating those workspaces. Each module's documentation has a Scheduled Jobs section showing contributed jobs, current schedules and not-scheduled states. Code navigation defaults include Runtime Administration; customized stored workspaces are preserved and can explicitly add destination `runtime-administration` through workspace maintenance.

## UI, CLI and API

```sh
derp runtime instances list
derp runtime instances describe <instance-id>
derp runtime roles list
derp jobs definitions list
derp jobs definitions describe scheduling.diagnostic
derp jobs schedules list
derp jobs schedules create --file schedule.json --actor operator
derp jobs schedules update --file schedule.json --actor operator
derp jobs schedules pause <id> --expected-revision <revision> --actor operator
derp jobs schedules resume <id> --expected-revision <revision> --actor operator
derp jobs schedules run <id> --request-id <stable-uuid> --actor operator
derp jobs executions list --schedule-id <id>
derp jobs executions describe <execution-id>
```

Use `mise run cli -- ...` in the repository or the image's `/app/cli/DERP.CLI.dll`. Database operations require explicit credentials. Metadata-only role/definition commands do not connect. Lists support bounded limit/offset; `--json` emits structured output. Create/update files accept `SaveJobSchedule` JSON (`--file -` reads stdin):

```json
{
  "id": "d2b5b9b0-2649-4692-84e4-09e2868d0309",
  "jobKey": "scheduling.diagnostic",
  "name": "Runtime diagnostic",
  "cronExpression": "0 0/15 * * * ?",
  "timeZoneId": "UTC",
  "isEnabled": false,
  "companyId": null,
  "parameters": { "delaySeconds": 0 },
  "misfirePolicy": 0
}
```

`misfirePolicy` is 0 = Skip, 1 = FireOnce. Creation omits expectedRevision; update supplies the revision from the latest read. Schedule/job identity cannot silently change. `scheduling.diagnostic` accepts a bounded 0–30-second delay for operational cancellation/recovery checks and changes no business data.

HTTP administration is under `/api/runtime/{instances,roles}` and `/api/jobs/{definitions,schedules,executions}`. Writes retain antiforgery: fetch `/api/antiforgery`, keep its cookie and send the returned token as `X-CSRF-TOKEN`. POST schedules creates intent; PUT schedules/{id} uses expectedRevision. POST schedule/{id}/pause or /resume takes `{id,expectedRevision}`. POST `/api/jobs/schedules/{id}/run` takes `{scheduleId,requestId}` and returns 202 with an execution identity and Location. CLI/UI/API never run job code inline.

Manual requests are durable Pending execution rows. Repeating the same request UUID for the same actor/schedule returns its original receipt, including after restart. Reusing it for different intent conflicts. Pausing affects cron, not an independently authorized manual request. Existing submitted snapshots do not mutate when a schedule is edited. Definitions, features, company binding and worker grants are checked again before execution.

## Execution, concurrency and recovery

One durable Quartz job identity per schedule receives both cron and manual triggers. Clustered non-concurrency and a PostgreSQL active-execution guard prevent overlap of the same schedule by default. Different schedules may run concurrently; business operations still own their invariants and idempotency. Reconciliation is bounded, revision-aware and serialized with a PostgreSQL advisory lock; it polls administrative intent every five seconds. Incompatible/missing definitions cannot execute.

Statuses are Pending, Running, Succeeded, Failed, Cancelled and Interrupted. Hard-kill/unknown outcomes retain evidence and initial job policies mark Interrupted during Quartz recovery, **never blindly replay business work**. Reconciliation also repairs a Running history row whose unique native Quartz fire record no longer exists (for example, a lost terminal write during database failure). It records Interrupted, never infers successful business effects and never recreates that execution. Native fire records still present remain owned; heartbeat expiry alone does not release work. Graceful shutdown signals cooperative cancellation and uses bounded cleanup to record outcomes. Uncooperative code and external effects cannot be made exactly-once by a heartbeat or scheduler lock. Inspect business effects before creating a new request; repeating the original request UUID does not replay it. Future mutating jobs must use owner-defined stable business idempotency keys and recovery policies.

Misfires are explicit: Skip ignores sufficiently old missed cron times, FireOnce coalesces catch-up rather than expanding an unbounded backlog. Quartz's deployment threshold defaults to 60 seconds (`Scheduling:Worker:MisfireThresholdSeconds`, bounds 1–3600); a due time inside that grace window is not yet a misfire. Cron uses Quartz expressions and time zones, not Unix five-field syntax. DST behavior is Quartz-native; avoid switching hours when the business requires a fixed elapsed interval. The Planning check computes its business date once from the scheduled occurrence in the schedule time zone, not the execution wall clock.

## Planning example

`planning.check-shortages` accepts `itemId`, `warehouseId`, `dateOffsetDays` (-365…365, default 0). It calls the existing authorized read-only shortage preview and retains a bounded completeness/shortage/count/policy summary. Shortage/incomplete facts are advisory results, not automatic buying commands.

Opt in explicitly through a schedule and `Scheduling:Features:planning-shortage-check=true`. Grant the scheduler `ReadPlanning`, `ReadStock`, `ReadSupplierItems`, `ReadOrder`, `ReadPurchaseOrder`, `ReadVendor` in addition to `scheduling.workers.run`. Underlying application services authorize each related resource. No proposal refresh, reservations, buying or accounting occurs.

## Operational evidence

`runtime.instances` records per-process-lifetime IDs, host/version/roles, database-time start/heartbeat timestamps. Restart creates a new ID; expired rows remain visible as unavailable. Defaults: heartbeat 15 seconds, unavailable after 60 seconds. Bounds: interval 1–300; expiry at least twice the interval and at most 3600. Shutdown defaults to 30 seconds (1–120). These are `Runtime:HeartbeatSeconds`, `Runtime:UnavailableAfterSeconds`, `Runtime:ShutdownSeconds` startup settings.

A heartbeat is **not** readiness, discovery or proof that an execution is safe to replay. `/livez` checks the process; `/readyz` checks database/schema readiness, not service grants or every business prerequisite. Diagnostics shows local role identity and these distinctions without secrets. Inspect execution history and reconciliation logs for actual scheduler operation.

OpenTelemetry source/meter `DERP.Scheduling` emits correlated execution/schedule/runtime IDs, outcome counts and duration. Configure standard `OTEL_EXPORTER_OTLP_ENDPOINT` (and protocol/headers through standard deployment configuration) to enable OTLP export. Without an exporter the source instrumentation still exists. Error evidence is bounded/sanitized; no SQL parameters, raw payloads or credentials are retained. Do not add secrets to exporter configuration in database-exported questionnaires.

FDD `event-management` v2 records explicit human-reviewed deployment/identity/schedule/recovery decisions using the existing review-note binding. It neither writes settings nor proves readiness. V1 remains interpretable as historical evidence for the retired Worker/Web topology and is not silently upgraded.

## Verification

```sh
dotnet build derp.slnx
mise run db:sql
mise run test -- derp.slnx --no-build -m:1 --blame-hang-timeout 120s --blame-hang-dump-type mini
# Optional fresh-process Web batches for constrained environments:
# node tests/scripts/web-regression-batches.mjs
# After building derp-runtime:dev:
node tests/scripts/runtime-topology.mjs
```

A reproduced single-process Web-suite stall exposed an unowned YAML file-provider/watcher lifetime. Configuration now reuses the host's provider and registers cleanup with the actual Web/Generic Host, including fallback roots, while preserving reload-on-change. After the fix the complete single-process suite passed1,035/1,035 in22minutes. Historical aborted runs are retained as failures, not relabeled as passes. The optional batch runner writes live logs/progress and rejects non-passing TRX results. Use mini dumps to avoid huge full-memory dumps.

The topology script creates a unique validation project and deletes **only its own** containers/volumes in finally cleanup. It exercises combined/split hosting, a shared customer workflow, durable requests without schedulers, two concurrent schedulers, no same-schedule overlap, hard-kill conservative recovery, restart/misfires, stale lifetimes, database stop/start during work and no background listeners. A PostgreSQL test additionally models the business-completion/history-write gap and verifies conservative interruption without replay while preserving live native fires. DST tests cover daily local-time schedules across 23/25-hour days; they do not promise a fixed elapsed interval. Ordinary Compose shutdown retains deployment volumes. No general-purpose queue, workflow graph, dynamic executable jobs, remote lifecycle control, autoscaling or production-security claims are introduced.
