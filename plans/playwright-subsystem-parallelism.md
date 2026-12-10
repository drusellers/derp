# Subsystem-scoped parallel browser testing

## Context
The Playwright suite runs on one worker against one host (`src/hosts/DERP.Host/ClientApp/playwright.config.ts`). Growing UI coverage increasingly slows feedback. Dru wants both targeted subsystem runs and faster full regression, using a practical incremental rollout rather than a host/database per suite.

The working tree has an in-progress host reorganization. Implement against current `DERP.Host` paths and preserve unrelated changes. No application behavior, authorization, or route changes are needed.

### Findings
- The six operational owners are OMS, PMS, FMS, IMS, MDM and WMS (`src/README.md`). Supporting capabilities need explicit suites too.
- Browser isolation is not database isolation: native/visual layout tests change shared Sales bindings; workspace editing changes shared navigation; account-picker tests change posting mappings; onboarding uses account `1000`; vendor bills use `VEND-THREAD`.
- `open-work-queues.spec.ts` requires an empty sales queue, so even this read-only file cannot overlap order creation or run after it on a dirty database.
- Presentation fixtures already render local CSS/HTML without business writes: composition grid, saved layout, diagnostic toggles, diagnostics, sidebar and role-handoff tests. These are strong initial parallel candidates. Audit role-picker's mixed fixture/live checks before admitting it.
- Other navigation/rendering files may be parallel-safe only while no shared-state writers run. Start conservatively; explicitly classify every file.
- Environment-gated coverage exists for customer tabs, sales item picker, guided processes and events. Preserve the prerequisites and report skips honestly.
- The host defaults to all runtime roles in Development. Browser runs should select `ui,api` explicitly, avoiding background event/scheduler activity.
- Existing npm invocation is the browser entry point; `mise.toml` has no browser task. The .NET disposable database wrapper is not a Playwright database runner.

## Approach
### 1. Separate ownership from scheduling safety
Add a small, explicit suite manifest mapping every spec to exactly one owner project and an execution lane. Keep specs in place initially: several load CSS via paths relative to their current location, and moves add no execution benefit.

Initial ownership map (all current files accounted for):

| Suite | Specs (without `.spec.ts`) |
| --- | --- |
| `oms` | sales-item-picker, ship-via |
| `pms` | Owner project available when mixed order coverage is split below; do not add placeholder tests |
| `fms` | account-picker, journal-account-dropdown, vendor-bills |
| `ims` | item-measurements |
| `mdm` | customer-tabs |
| `wms` | warehouse |
| `operations` | order-documents, order-workspace |
| `integrations` | edi-upload, vendor-edi |
| `business-configuration` | onboarding |
| `processes` | process-documentation, process-drawer, process-wizard |
| `platform-ui` | composition-grid, entity-anatomy, layout-editor, master-records, module-widgets, saved-layout, screen-templates, visual-layout-editor |
| `platform` | configuration, diagnostic-toggles, diagnostics, events, llm-management |
| `documentation` | api-reference, database-reference, erd, modules, viewer |
| `shell` | learning-panel, open-work, open-work-queues, role-handoff, role-picker, sidebar, sidebar-footer, workspace-navigation |

Extract the independent sales/purchase document cases from `order-documents.spec.ts` into OMS/PMS specs using their existing form-post/creation helpers. Keep genuinely cross-module settlement/fulfillment workflows in `operations`; keep mixed screen-management tests in `platform-ui`. Do not duplicate tests under multiple projects. Document adjacent projects to include when changing cross-module behavior.

### 2. Bounded parallel execution, globally exclusive shared-state execution
- Generate named Playwright projects from the manifest; subsystem selection uses normal `--project` options.
- Keep `fullyParallel: false`. Initially parallelize spec files, not individual cases in a file. Default to four workers for the safe lane; allow a CLI override and `--workers=1` for comparison.
- Add a small Node runner behind `npm run test:browser` that applies the same project/file selection to each lane, executes lanes sequentially and aggregates failures. Safe-lane files may overlap each other; shared-state files never overlap any other lane and use one worker globally, not one worker per subsystem.
- Run empty-database precondition checks first as an explicit serial preflight, safe files next, and shared-state workflows last. Do not rely on alphabetical filenames for the empty-queue guarantee. Existing seed/data prerequisites remain explicit; do not claim these tests work against arbitrary dirty databases.
- Do not use project dependencies that pull unrelated shared-state suites into a targeted subsystem run. Omit unselected/empty lanes without treating a wholly unmatched user selection as success.
- Preserve familiar file filters, `--project`, `--list` and debugging options; validate unsupported scheduling/filter combinations rather than silently changing their meaning. `--list` lists selected coverage once, without starting the host. Preserve nonzero failure status, handle interruption and retain distinct per-lane artifacts/results.
- Reuse Playwright's `webServer` startup/teardown per executed lane; retain `reuseExistingServer: false`. Explicitly use `--roles ui,api`. No new long-lived host manager, database provisioning system or package dependency.
- Use a manifest/config check to reject unclassified, duplicate or missing specs. New tests default to serial until their shared-state behavior is reviewed. No automatic admission to the parallel lane based solely on being read-only.

### 3. Clear commands and safety boundaries
Document examples from `ClientApp`:
- `npm run test:browser` — full phased suite.
- `npm run test:browser -- --project=oms --project=pms` — selected subsystem coverage.
- `npm run test:browser -- --project=platform-ui` — UI infrastructure coverage.
- `npm run test:browser -- --workers=1` — serial comparison.
- `npm run test:browser -- --list` — coverage inventory.

Require the existing migrated disposable database connection for database-backed lanes; never silently fall back to working company data. Keep customer/draft URL and events-isolation prerequisites explicit. Document that this rollout accelerates audited-safe files, not every state-changing business workflow; independent concurrent browser invocations still need different host ports/databases and are not enabled by this change.

## Files to modify
- `src/hosts/DERP.Host/ClientApp/playwright.config.ts` — manifest-driven projects, lane selection, bounded workers and explicit host roles.
- `src/hosts/DERP.Host/ClientApp/package.json` — runner entry point; retain existing frontend tests.
- `src/hosts/DERP.Host/ClientApp/browser-suite-manifest.ts` — new ownership/lane declarations and validation.
- `src/hosts/DERP.Host/ClientApp/run-browser-tests.mjs` — new thin phased runner.
- `src/hosts/DERP.Host/ClientApp/tests/browser-suites.test.ts` — manifest and scheduling/argument tests, using the existing Node/tsx test command.
- `src/hosts/DERP.Host/ClientApp/browser-tests/order-documents.spec.ts`, new OMS/PMS document specs and shared test-support helper — extract existing cases without coverage loss.
- Other existing specs only where audit finds cleanup/artifact collisions necessary; use Playwright `testInfo.outputPath` instead of fixed screenshot paths when changing those cases.
- `docs/browser-testing.md` — new ownership, prerequisites, commands, scheduling and timings.
- `docs/composable-ui.md`, `docs/workspace-navigation.md`, `README.md` — link the canonical browser-test instructions and update affected command examples.

## Reuse
- Existing Playwright specs, viewport/theme/JavaScript matrices and `webServer` lifecycle.
- Existing ownership vocabulary in `src/README.md`; no second runtime module registry.
- Existing `hidden`/form-post/creation helpers in `browser-tests/order-documents.spec.ts`; extract only the code needed by split specs.
- Existing `tsx --test tests/*.test.ts` test command; no Vitest migration or additional dependency.
- Existing migration/connection commands in `scripts/local-db.sh` and `mise.toml` for documented disposable-database preparation; do not repurpose the .NET fixture runner.

## Steps
- [x] Capture baseline discovery, pass/fail/skip results and elapsed time on documented disposable data; record pre-existing failures separately.
- [x] Finalize per-file lane audit, including read dependencies on shared UI settings, empty queues, fixed data and screenshot paths.
- [x] Extract independently owned document cases and add complete ownership/lane manifest with coverage checks.
- [x] Implement manifest-generated projects and thin phased runner with selection, failure and interruption handling.
- [x] Enable four safe-lane workers; keep shared-state execution globally serial and empty-queue checks first.
- [x] Document commands, adjacent-suite selection, prerequisites and measured speedup/remaining serial bottlenecks.

## Verification
- Unit-test manifest completeness/uniqueness, unknown suites, empty selection, lane ordering, worker limits, argument forwarding, failure aggregation and interruption/child cleanup with stubbed subprocesses.
- Compare normalized test inventories before/after (ignore changed file/project prefixes): no dropped or duplicated cases, including feature-gated tests. Verify `--list` starts neither host nor database work.
- Run existing frontend tests and TypeScript/build checks.
- Run OMS, PMS, UI and cross-module selections independently; confirm they do not run unrelated subsystem suites.
- On equivalent freshly prepared disposable databases, compare full runs with one versus four safe-lane workers. Run parallel regression at least three times; investigate collisions rather than adding retries or sleeps.
- Confirm safe files actually overlap, serial/preflight files never overlap other lanes, host background roles are disabled, failures remain nonzero and artifacts survive both phases.
- Confirm missing database prerequisites fail clearly before database-backed execution, and existing feature/data skips remain visible. Report passed/skipped/failed counts and serial versus parallel wall time; do not count skipped coverage as a speed improvement.

## Scope limits
No per-subsystem databases/hosts, CI sharding, broad business-test rewrites, reduced viewport coverage, retries to mask flakes or production code changes. Further parallelization of shared-state workflows requires a separate isolation step after this rollout provides timings.
