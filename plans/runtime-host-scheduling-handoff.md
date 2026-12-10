# Historical runtime host/scheduling execution handoff

**Superseded by final verification:** the background batches completed, all1,033 Web cases are accounted for, final scheduling20/runtime Web25 checks and rebuilt-image database-outage/topology validation pass. See `docs/runtime-implementation-progress.md` for the current state. The checkpoint below is retained as execution history, not remaining work.

## Approved plan and status
- Approved plan: `plans/runtime-host-scheduling.md`; steps **1–9 marked complete** using Plannotator. **Step 10 remains unchecked.** Call `plannotator_mark_done({step:10})` only after finishing verification/documentation.
- User requested continuation after the initial 1–7 checkpoint, then noticed apparent silence/hanging and warned about context size. Do not imply final validation is complete yet.
- Canonical roles confirmed by user: **ui, api, scheduler, events**, plus all. No html/http aliases.
- No commits. Large working tree includes Web→Host rename and Worker retirement from previous turn. **Do not touch unrelated `plans/authentication.md`.**

## Implemented during continuation
- `src/platform/DERP.Scheduling/JobOperations.cs`: shared authorized schedule CRUD-style intent operations (Save with CAS), pause/resume, durable deduplicated manual requests, bounded history/read DTOs. Execution ownership tokens/fingerprints never exported. JobCatalog has definition/schema inspection. IJobScheduler uses durable operations, never executes jobs.
- Runtime queries, database-time heartbeat writer/service and schema readiness under RuntimeManagement/Host. UI/API tolerate unused malformed worker execution settings; selected worker roles validate their own settings. Heartbeat defaults 15s/60s, shutdown30s; bounded configurable options.
- CLI `RuntimeJobCommands.cs`: runtime/jobs trees, JSON, explicit actor/write identity, file-based create/update, stable request UUID for run, expected revision for pause/resume. Shared database services, no inline job execution. CLI reference snapshot regenerated.
- API `RuntimeJobApiEndpoints.cs`: `/api/runtime/*`, `/api/jobs/*`; shared authorization/antiforgery; run returns202+Location.
- Real route Razor pages under `Pages/Administration/Runtime`, typed runtime/schedule/execution widgets with query-free partials, System Administration navigation default. Customized stored workspaces preserved. Module details Scheduled Jobs section includes code definitions and actual schedules/not-scheduled states. Edit/new canonical route generation tested.
- One non-root image `docker/host/Dockerfile` contains Host/Migrations/CLI. `compose.runtime.yml` has separate explicit migration service and combined/split profiles. Shared Data Protection key path/application name DERP, loopback UI/API ports, no background/database published ports. Build succeeded and both topologies ran.
- OpenTelemetry1.21 source/meter/export wiring in RuntimeTelemetry; standard OTLP endpoint opts into export. Diagnostic job now accepts bounded optional `delaySeconds`0–30 for cancellation/recovery validation; no business changes.
- Explicit human-reviewed FDD `event-management`v2 retains v1 history/hash and uses review-note bindings only. No grants/configuration/migration inference from essays. Historical Events:Worker:Enabled flag marked retired/ignored for activation.
- Operator guide: `docs/runtime-and-scheduling.md`; image guide `docker/host/README.md`. Existing filesystem references in README/src map/docs updated to Host.

## Strong acceptance evidence already obtained
- `tests/scripts/runtime-topology.mjs` + `tests/scripts/compose.runtime-validation.yml` passed **twice**, latest with a runtime PostgreSQL login having DML but **no CREATE privilege** on database/schema.
- Script creates a unique disposable Compose project and tests: combined image roles; shared customer creation/rendering; split UI/API 404 across role boundaries; durable/idempotent manual requests Pending without scheduler; two scheduler containers on same database; same-schedule non-overlap; hard-kill owning scheduler; Interrupted evidence with no automatic replay; future work/restart; cron Skip/FireOnce bounded misfires; expired heartbeats; no worker listeners even with inherited ASP.NET URLs; same image digest for every role.
- Latest successful topology log: `/tmp/derp-topology-final-validation.log`, copied to `artifacts/runtime-validation/`.
- Cleanup bug in initial script (profileless down only removed postgres) was FIXED: finally down activates combined/split/migrate profiles. All unique validation containers/volumes cleaned, including manual `derp-runtime-check` project. Normal `derp-postgres` untouched.
- Current image tag `derp-runtime:dev` was built before latest metadata/schema-catalog fix and unused-worker-option isolation fix. Rebuild once before final delivery if claiming final-source image. These later changes do not alter tested scheduler engine; final smoke recommended.
- Scheduling tests **19 pass**, including persistent execution/restart/serialization, features, graceful cancellation, native misfire coalescing and 23/25-hour DST daily-wall-clock behavior. Log `/tmp/derp-final-policy-tests.log`.
- New FDD v2 review test **passes**, including explicit rationale and no configuration writes. Log `/tmp/derp-fdd-runtime-v2-test.log`.
- Module tests17 pass; CLI metadata/reference6 pass; Node/frontend tests52 pass; local-db shell tests pass. Split UI/API/CLI admin integration and denial tests pass.

## Full regression and why a background run still exists
1. Ran full solution sequentially, isolated DBs:
   `mise run test -- derp.slnx --no-build -m:1 --logger 'console;verbosity=minimal' --blame-hang-timeout 120s`
2. **All 28 non-Web test projects passed: 1,264 tests.** Web passed733 tests and reported8 failures, then its long-lived test host hit120s inactivity with an11GB hang dump. Active case: `WebWriteTests.Guided_walkthrough_attaches_real_orders_from_standard_screens_and_reuses_authorized_context(False)`.
3. That guided test (both cases) **passes in isolation** (13s). Do not claim root cause proven; long-run accumulation appears implicated. The single-process Web run was ABORTED, not a pass. Its log is `/tmp/derp-full-runtime-regression.log`, copied under artifacts.
4. Eight failing assertions were fixed and are covered in the first successful resumed batch:
   - API endpoint count186→200 for14 added runtime/jobs adapters.
   - DatabaseSchemaCatalog now declares runtime/scheduling and Quartz ownership.
   - Decision graph test no longer expects duplicated shell links; checks actual `/pages` destination and real graph route.
   - Glossary related navigation no longer assumes a self-link from duplicated shell navigation.
   - Navigation count71→73 with Runtime Administration entry.
   - Operation source test recognizes existing conditional Razor decision-action class.
   - Screen registry test covers adopted configurable customer collection plus a genuinely static vendor collection, rather than obsolete count4/static-customer assumptions.
   - Grid disabled-toggle test uses conventional glossary instead of now-adopted customer collection.
5. Added `tests/scripts/web-regression-batches.mjs` to discover actual FQNs with VSTest and run bounded fresh-process groups. Optional resume uses completed blame-sequence cases plus original failure log; failed/new/unfinished methods rerun all their parameter cases. No failure is treated as passed by Completed flags. Uses TRX validation, watchdog and **mini** dumps.
6. **CURRENT BACKGROUND RUN (do not start another or rebuild its referenced binaries until finished):**
   - PID **78606** (Node runner; original loaded version buffers child output per batch).
   - Summary `/tmp/derp-web-batches-final.log`.
   - Batch logs/TRX directory: `/var/folders/yw/d9fk1f795cj6_m3x9_0yg59h0000gn/T/derp-web-regression-oMGfhq`.
   - Discovered1,033 cases, selecting184/559 methods (remaining/new/previously failed).
   - As of checkpoint: batch01 **57 pass**, batch02 **44 pass**, batch03 **55 pass**; batch04 running. Seven batches expected (30 methods each).
   - Earlier failed batch directory `.../derp-web-regression-yXvtTj` is obsolete; its two assertion failures were fixed before current run.
   - Current runner invocation:
     `node tests/scripts/web-regression-batches.mjs --resume tests/DERP.Web.Tests/TestResults/4668fc77-6fd4-47b2-8566-2236e299f1f1/Sequence_64901a12b03346378d5d21cbc44abd3f.xml --failed-log /tmp/derp-full-runtime-regression.log`
   - Sequence XML retained. Only the huge dump **we generated** was deleted to reclaim11GB.
   - Script SOURCE subsequently improved to stream live logs and print a15-second progress heartbeat; running PID retains old buffered implementation. `node --check` passes. Future runs show progress rather than apparent silence.
   - Latest user was told batch2 completed and run is progressing; keep updates short and factual.

## Next actions
1. Poll current summary/process. If a batch fails, inspect its `.log`/TRX; do not hide/skip it. If rerunning, avoid rebuilding binaries while another testhost uses them.
2. Finish remaining validation and record exact aggregate coverage (single-process run was aborted; bounded continuation covers failures/new/unfinished cases).
3. Rebuild final image after latest source changes; optional fresh smoke. Compose config already validates and topology/fault script passed with non-DDL credentials.
4. Finish current documentation:
   - Root README still has initial in-progress banner saying admin/container incomplete; replace with accurate implemented state and link operator guide after verification.
   - Host README similarly says administration/rollout under implementation; update.
   - `docs/runtime-implementation-progress.md` has historical checkpoint plus steps8/9, but still needs final step10 results/caveat and current batch counts.
   - Operator guide currently lists monolithic test command; add mini-dump flag and bounded Web runner alternative/recommendation (resource issue observed). Do not claim raw full command passed.
   - Add runtime/admin routes to `docs/web-routes.md`; source map/README can point to scheduling/runtime guide.
   - Optional minor discovered issue, NOT implemented: API root still advertises payablesMcp in Production even though MCP only maps in Development. Existing behavior; consider conditional link while completing runtime-sensitive discovery, with targeted test if changed.
5. Run final build/diff check and affected tests if code changes. Preserve explicit migration ownership and local-only security caveats. Do not create commits unless asked.
6. Mark step10 with Plannotator immediately when actually complete; final response concise, with any remaining test-host caveat.

## Useful commands
```sh
tail -12 /tmp/derp-web-batches-final.log
ps -o pid,etime,stat -p 78606
ls -lt /var/folders/yw/d9fk1f795cj6_m3x9_0yg59h0000gn/T/derp-web-regression-oMGfhq | head
# Final-source image build (does not touch host test binaries):
docker build -f docker/host/Dockerfile -t derp-runtime:dev .
# Reproducible isolated topology/fault validation (about2min):
node tests/scripts/runtime-topology.mjs
```
