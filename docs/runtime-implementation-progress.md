# Runtime host and scheduling verification record

The ten-step foundation is implemented. Operational guidance: [runtime hosting and scheduling](runtime-and-scheduling.md), [container deployment](../docker/host/README.md). The original ownership characterization remains in [surface inventory](runtime-surface-inventory.md).

## Delivered

1. Characterized existing routes/services and inventoried Web/Worker references.
2. Unified `DERP.Host`/`derp-host`, canonical ui/api/scheduler/events roles, immutable runtime context and shared configuration/bootstrap. Existing Web CLR/resource identities deliberately retained.
3. Independent UI/API adapters, background Generic Host, explicit event activation, optional probes-only listener; retired Worker with event regression parity.
4. Code-owned typed job contributions, immutable registry, strict bounded parameters, fail-closed availability/company/service identity and scoped execution.
5. PostgreSQL schedule/execution/heartbeat persistence, durable lifecycle/retention constraints and explicit migrations including pinned Quartz3.22.13 schema. No runtime migrations.
6. Clustered Quartz, serialized/revision-aware reconciliation, durable manual requests, guarded claims/completion, cancellation and conservative interruption. Missing native fire ownership repairs lost terminal evidence without replay; heartbeats never establish execution ownership.
7. Opt-in diagnostic and read-only Planning shortage jobs, suggested—not automatically enabled—schedules, bounded safe results and mark-interrupted-only recovery.
8. Shared authorized operations, CLI/API adapters, canonical administration screens, typed widgets, module Scheduled Jobs sections, preserved customized navigation and database-time heartbeats.
9. One non-root application image containing Host/CLI/Migrations; explicit migration service and combined/split Compose profiles, retained database/key volumes and loopback UI/API ports.
10. Representative topology/failure matrix, regression coverage and operational/security documentation completed as recorded below.

## Regression evidence

- Solution build succeeds; final build reports0 warnings/errors; `git diff --check` is clean.
- Sequential full solution run passed all28 non-Web projects:1,264 cases, including Accounting285, CLI217, migrations23 and the original scheduling15. Later additions also pass: scheduling now20 (including native misfire/DST and lost-terminal-outcome coverage), plus the FDDv2 explicit-reviewed-rationale/no-config-write test.
- The original monolithic Web run passed733 cases, reported8 assertion failures, then hit its inactivity watchdog. **That historical run was aborted, not passed.** A fresh isolated retry reproduced the stall after742 passing cases with no assertion failures. Managed stacks showed host startup waiting while a file-configuration change callback recursively re-registered an already-cancelled token.
- Corrected schema/API/navigation inventories and assertions for current decision-graph/glossary links, adopted customer collection layouts, static-page grid behavior and conditional operation-form classes. No baseline-failure attribution is made.
- Fresh-process Web continuation passed all7 batches:57+44+55+54+38+61+9=318 case executions. Coverage reconciliation against discovery and actual passing TRX results accounts for **all1,033 discovered Web cases with zero missing**:715 previously passing cases outside rerun methods plus318 batch passes. Parameterized methods with failures rerun all cases; completed flags alone do not count failures as passes.
- After the final recovery fix, focused runtime/admin/role/options Web checks pass25/25 and scheduling passes20/20. Frontend Node regression passes52/52; module-catalog and isolated local-database shell checks also passed.
- Fixed a YAML file-provider lifetime leak in `RuntimeConfiguration`: `SetBasePath` allocated an unowned PhysicalFileProvider whose native watchers outlived disposed test hosts. YAML now reuses the environment's file provider; an explicit disposable hosted-service lifetime belongs to the actual Web/Generic Host and also covers fallback roots. Two regression cases verify provider sharing, configuration rebuilding and disposal for normal/fallback roots. Reload-on-change remains enabled.
- **The complete single-process Web suite now passes:1,035/1,035, zero failures/skips,22.0383 minutes.** This includes both guided-walkthrough cases and the two new lifetime regression cases. The independent events-process test also passes, including occupied HTTP port and SIGTERM shutdown. Fresh retry/fixed-run logs, managed stacks and TRX are under `artifacts/runtime-validation/web-single-*` and `web-single-fixed-*`.
- The bounded runner `tests/scripts/web-regression-batches.mjs` remains optional for constrained environments, not a required workaround. Historical abort/batch evidence remains retained; the new complete single-process pass supersedes the unresolved-hang caveat.

## Final-image topology and fault evidence

`tests/scripts/runtime-topology.mjs` builds on `tests/scripts/compose.runtime-validation.yml`; the final rebuilt `derp-runtime:dev` image passed with a runtime database login lacking database/schema CREATE privileges. Explicit migrations use separate credentials. These image/topology results precede the subsequent configuration-lifetime follow-up; that follow-up was verified by the complete Web suite and the standalone background events-process test.

- Same image across combined and split ui/api/scheduler/events, shared PostgreSQL schema and shared customer creation/rendering workflow; role-inappropriate UI/API routes return404.
- Durable/idempotent manual submission remains Pending with no scheduler; starting schedulers completes it without CLI/UI/API inline execution.
- Two scheduler processes serialize executions of one schedule; queued requests execute once. Distinct schedules remain independently schedulable.
- Hard-killed owning process produces Interrupted evidence without automatic replay. Restart and later explicit work succeed.
- Scheduler downtime tests Skip without old backlog and bounded FireOnce catch-up. Native policy tests additionally cover coalescing and daily local06:00 across23/25-hour DST days.
- Database stop/start during claimed work retains ambiguous outcome without replay; native ownership reconciliation and subsequent work recover. A separate PostgreSQL test models the business-completion/history-write gap and verifies live native fire records are not prematurely interrupted.
- Heartbeat expiry retains old process lifetimes as unavailable; current roles remain visible. Background containers publish no ports and refuse inherited ASP.NET8080 connections.
- Unique validation project's containers, networks and volumes were removed in finally cleanup. Ordinary deployment shutdown retains its volumes; the normal development database was not reset.

The matrix combines real process/database failures with modeled durable boundaries; it is not an exhaustive proof of arbitrary distributed interleavings or exactly-once business effects. Uncooperative/partitioned business code still requires owner-defined idempotency and explicit recovery review.

## Scope and evidence locations

This remains a local learning ERP: no production authentication, multi-tenancy/RLS, general queue/workflow engine, automatic buying, remote lifecycle control or service discovery. Event FDDv1 remains historical; v2 records human deployment/recovery review only and neither grants authority nor starts processes.

Local validation logs and coverage reconciliation are under ignored `artifacts/runtime-validation/`; the reproducible scripts/tests and operator instructions are tracked. Full-run failure/abort evidence is retained alongside successful continuation results rather than overwritten. No commits were created by the agent.
