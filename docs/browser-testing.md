# Browser testing

## Commands

Run from `src/hosts/DERP.Host/ClientApp` (Node 24):

```bash
npm run test:browser -- --list                          # one JSON inventory, no host or database work
npm run test:browser -- --project=oms --project=pms      # order ownership only
npm run test:browser -- --project=platform-ui            # shared screen/layout infrastructure
npm run test:browser -- --project=operations             # cross-module workflows
npm run test:browser -- --project=shell --project=platform
npm run test:browser                                    # full regression
npm run test:browser -- --workers=1                     # serial comparison
npm run test:browser -- composition-grid saved-layout    # local presentation fixtures only
npm run test:browser -- --project=pms --headed --debug   # inspector, one worker
```

`--workers` defaults to **4** and applies only to safe files. Preflight and shared-state files always use **one worker globally**. Tests inside each file remain sequential. Each lane finishes and any host it started exits before the next starts. Preflight (empty queues) runs first, safe rendering second, serial state-changing workflows last. Failing lanes are reported and do not prevent the remaining selected lanes from executing; any failure makes the overall command fail. Interruptions notify the Playwright coordinator, allowing it to stop workers and the host; a second interrupt after five seconds breaks stuck teardown before hard-kill escalation. No further lane starts. POSIX host startup replaces the shell with the .NET launcher, and Playwright uses bounded SIGTERM shutdown.

Normal Playwright file/line filters, repeated `--project`, `--grep/-g`, `--grep-invert`, `--list`, `--headed`, `--debug`, `--trace`, timeout/retry/repeat/max-failure options and reporters are supported. `--debug` forces one safe worker. Worker counts must be positive integers. Max-failure/global-timeout limits apply **per lane**, not across the whole command. Scheduling overrides (`--fully-parallel`, `--shard`, alternate configs, UI mode, last-failed selection and custom artifact output) are rejected rather than bypassing lane safety. Empty and unknown selections fail. Direct `playwright test` execution is rejected; use the npm runner. Direct `playwright test --list` remains harmless.

The manifest (`ClientApp/browser-suite-manifest.ts`) lists each file once under `oms`, `pms`, `fms`, `ims`, `mdm`, `wms`, `operations`, `integrations`, `business-configuration`, `processes`, `platform-ui`, `platform`, `documentation` or `shell`. Sales/purchase order document cases are split into their respective owners; their form/creation logic is shared in `browser-tests/support/order-document.ts`. This is test ownership, not a second runtime module registry.

**Choose adjacent coverage deliberately:** order-entry changes often also need `operations` and `fms`; purchasing integrations need `pms` plus `integrations`; master-detail layouts need their business owner plus `platform-ui`; navigation needs `shell` plus `platform`; process/learning presentation needs `processes`. Targeting a project never automatically runs unrelated projects.

## Database and feature prerequisites

Build first, because Playwright starts the host with `--no-build`. It explicitly selects `ui,api` roles; schedulers and event consumers do not run in the browser host. Database-backed lanes start a fresh host at `http://127.0.0.1:5278`, with `reuseExistingServer: false`. Fixture-only selections start **no host**: even UI/API-only hosts retain runtime heartbeat writes, so avoiding startup matters for database safety. Independent simultaneous runner invocations on that port are **not** supported; use separate ports/databases before attempting that workflow.

Prepare a **new, disposable** local database from the repository root (use a unique name for every independent regression run):

```bash
export DERP_DB=derp_browser_your_unique_run
mise run db:migrate
mise run starter:v23            # commercial/finance/Ship Via demo prerequisites; writes only this selected DB
export ConnectionStrings__Derp="$(mise run db:connection)"
export DERP_BROWSER_DISPOSABLE=1 # explicit acknowledgement, not proof of isolation
(cd src/hosts/DERP.Host/ClientApp && npm run build)
dotnet build src/hosts/DERP.Host
(cd src/hosts/DERP.Host/ClientApp && npm run test:browser)
```

The runner refuses database-backed selections without **both** the connection and disposable acknowledgement, before starting a host. It explicitly hosts loopback Development for the authentication HTTP exception. Global setup initializes/signs into real IAM on that disposable database, using `DERP_BROWSER_PASSWORD` or an explicitly test-only password, and writes ignored per-lane `test-results/<lane>/authentication.json` session state. It never resets an existing password; mismatches fail closed. Automatic and manually created browser contexts inherit that state; the authentication spec explicitly starts without it. Treat the state file as a credential and never commit/share it. It does not create, reset, seed or delete databases. Never point these tests at working company data. The repository .NET test runner does not provision Playwright databases. Database-free fixture-only selections and listing require neither variable and start no host.

The v23 setup is the benchmark dataset, **not a promise that all existing tests pass**: legacy tests make incompatible setup/date/route assumptions (see baseline below). The empty-queue preflight requires no sales drafts; do not reuse a dirty database. For repeated comparable measurements, create fresh migrated/seeded databases or explicitly clone a disconnected pristine template. Do not sweep database prefixes during cleanup; inspect and drop only specific disposable names you created.

Optional coverage retains its existing gates:
- `DERP_CUSTOMER_URL`: existing customer route in the selected disposable database; 16 customer-tab cases otherwise skip.
- `DERP_SALES_DRAFT_URL`: existing sales draft route in that database; 16 item-picker cases otherwise skip. Such a draft conflicts with the full empty-queue preflight, so run this targeted OMS coverage separately.
- `Processes__Enabled=true`: enables three guided-process browser cases, otherwise skipped.
- `DERP_EVENT_BROWSER_ISOLATED=1`: explicit event-workflow isolation acknowledgement for three event cases. The database acknowledgement alone does not turn this on.

Existing gates and skip reasons are unchanged. Skipped cases are not passing coverage and must not be counted as a performance improvement.

## Results and extension

Default reporters print normal progress and retain per-test JSON at `ClientApp/test-results/<preflight|safe|serial>/results.json`, with screenshots/traces under each lane's `artifacts/`. `test-results/browser-run.json` records the executed lanes, worker counts, exit codes and elapsed milliseconds. Per-lane results survive later lanes. Custom JSON/HTML/blob reporters use separate per-lane destinations as well. A custom reporter replacing JSON may omit the detailed JSON; the runner summary still records failure status. Artifact files for an executed lane are replaced by the next invocation of that lane; copy results outside `test-results` to retain benchmark history. Unexecuted lanes may contain older results: consult the current runner summary.

Every Playwright test file (`*.spec.*` / `*.test.*` with supported JS/TS extensions) must be classified exactly once. Validation rejects missing, duplicated or unclassified files. Add owner entries with the default **serial** lane; safe-lane admission needs a shared-state/read-dependency audit. Do not add project dependencies to serialize files or use `fullyParallel` to parallelize parameterized cases. Run `npm test` to check manifest completeness, scheduling, selection, failure propagation and interruption handling.

## Scheduling audit

Ownership and concurrency are separate. All cases within one spec stay sequential (`fullyParallel: false`). Safe files run only while no shared-state file is running.

| Lane | Files (without `.spec.ts`) | Audit rationale |
| --- | --- | --- |
| Preflight (one worker) | open-work-queues | Requires an empty sales queue; must precede all writers. |
| Safe (bounded workers) | composition-grid, saved-layout, diagnostic-toggles, diagnostics, sidebar, role-handoff | Local HTML/CSS or intercepted fixture requests; no durable business writes. |
| Safe | role-picker, learning-panel, open-work, sidebar-footer | Live navigation and browser-local role/learning/theme cookies only. Role POST sets preference cookies, not shared workspace definitions. |
| Safe | api-reference, database-reference, erd, modules, viewer, module-widgets, screen-templates, configuration, llm-management, process-documentation, process-drawer, process-wizard, ship-via | Rendering/discovery/filtering only; stable while writers are excluded. Optional guided routes still require their feature flag. |
| Safe | customer-tabs, sales-item-picker | Explicit existing-record prerequisites; edits are never submitted and tests assert no POST. |
| Serial (one worker globally) | account-picker, journal-account-dropdown, vendor-bills, onboarding | Posting mappings, fixed accounts/vendors, retained setup/progress and financial documents. |
| Serial | entity-anatomy, layout-editor, master-records, visual-layout-editor, workspace-navigation | Creates business data and/or edits shared screen-role layouts/workspace definitions. |
| Serial | item-measurements, warehouse, order-documents (split into sales/purchase), order-workspace, vendor-edi, events, edi-upload | Conservative initial classification for data writers, shared configuration and integration workflows. X12 uploads are not persisted, but remain serial until separately admitted. |

Fixed screenshots in diagnostics, composition grid, viewer, entity anatomy, master records and visual layout now use Playwright per-test output paths so lanes/runs cannot overwrite retained artifacts. New specs require manifest classification and default to serial; read-only status alone is not sufficient for admission to the safe lane.

## Verification and measured results

Inventory is unchanged: **267 test identities and expected statuses**, partitioned into **2 preflight, 161 safe and 104 serial** cases. No cases were removed or registered in multiple projects.

For comparison, one serial and three parallel full runs used separate databases cloned from the same disconnected migrated/v23-seeded pristine template. Feature/data flags were unchanged, so **38 cases skipped in every run**. Times below are summed lane wall time (including each host startup), excluding data preparation and the initial inventory query.

| Run | Safe workers | Preflight | Safe lane | Serial lane | Total | Passed / skipped / failed |
| --- | ---: | ---: | ---: | ---: | ---: | --- |
| Phased serial | 1 | 9.8s | 226.3s | 577.6s | 813.7s | 116 / 38 / 113 |
| Parallel 1 | 4 | 9.6s | 133.4s | 545.8s | 688.8s | 117 / 38 / 112 |
| Parallel 2 | 4 | 9.8s | 133.6s | 576.4s | 719.7s | 116 / 38 / 113 |
| Parallel 3 | 4 | 9.5s | 133.1s | 575.4s | 717.9s | 116 / 38 / 113 |

The safe lane is consistently **about 41% faster**. Median total time is **about 12% lower** (13m34s → 11m58s). Parallel run 1 additionally avoided an existing 30-second timeout in the **serial** no-JavaScript PO line-form test; that is not credited as a parallelism improvement. Runs 2 and 3 had exactly the same per-test statuses as the serial comparison. No newly failing identities appeared. Result intervals confirm maximum concurrency of **4 in safe, 1 in serial and 1 in preflight**; lane intervals do not overlap. None of these full runs is green.

The remaining bottleneck is the 9–10-minute serial lane, dominated by existing failing/time-out workflows. The safe process-drawer file is another long-running worker hotspot; this rollout deliberately does not parallelize its individual cases. Further gains require repairing existing tests and isolating shared-state workflows, not just increasing worker count.

Additional verification:
- **18 frontend unit/scheduling tests pass**, including manifest completeness, selection/empty selection, argument forwarding, barriers, failure aggregation, database guard, fixture-only host omission and two-stage cancellation.
- `npm run build` and `dotnet build src/hosts/DERP.Host` pass. The configured TypeScript build covers application `src`; a supplemental standalone strict check of Node/config/test scripts is blocked by the package's existing lack of `@types/node` (no dependency was added).
- Targeted PMS: **5 passed**; targeted OMS: **1 passed, 16 skipped, 5 existing selector failures**; targeted UI fixtures: **12 passed**; one targeted operations check retains its existing legacy-warehouse-route failure. Their project selections include no unrelated suites.
- Final no-database/no-host four-worker fixture run: **34 passed**; report confirms no `webServer` was started.
- Real cancellation immediately after host startup was checked twice: exit **143**, host port released, no subsequent lane. This exposed and fixed a stuck Playwright teardown/orphan-host edge case that simple child-process mocks did not catch. The timing table precedes this shutdown-only hardening; final startup/teardown smoke checks use the hardened lifecycle. A final two-lane OMS/PMS selection passes **6/6**, then releases the host port.
- Existing environment-gated tests remain discoverable and skipped with their original reasons. Empty/unknown selection and missing disposable-database acknowledgement fail nonzero before host startup.

The initial baseline and pristine template databases (`derp_browser_parallel_baseline` and `derp_browser_parallel_template`) are retained for inspection; the five explicitly created benchmark/targeted clones were cleaned up by exact name. The runner itself never provisions or deletes databases.

Local raw benchmark reports and console logs are under `/tmp/derp-browser-{serial,parallel1,parallel2,parallel3}/`; scheduling summaries retain worker counts, lane exit codes and durations. These temporary reports are not committed.

## Baseline before parallel scheduling

Measured 2026-12-10 against a new `derp_browser_parallel_baseline` database, migrated with `DERP.Migrations` and seeded with `DERP_DB=derp_browser_parallel_baseline mise run starter:v23`. Host built with `dotnet build src/hosts/DERP.Host`; `Runtime__Roles=ui,api`. No customer/draft URL, event-isolation flag or guided-process feature flag was supplied.

Original single-worker suite: **267 discovered; 116 passed, 38 skipped, 113 failed; 809.2 seconds** (13m29s). This is not a green regression baseline. Failures include stale sidebar link counts/routes, layout widget/region expectations, order item select-versus-input behavior, missing legacy warehouse route, finance setup/date assumptions, process drawers and viewer selectors. They predate scheduling changes and are not repaired or hidden by this rollout. Empty-queue coverage also ran after state-changing tests in the old alphabetical execution order.

Full raw baseline results were captured locally in `/tmp/derp-browser-baseline-run.json` (not committed; includes rendered responses). Baseline inventory: `/tmp/derp-browser-baseline.json`. Preserve failures as failures; do not add retries or drop cases to improve timings.
