# First-class documentation process routes

## Context
Dru wants business process documentation to use real pages (`/documentation/processes/order-to-cash`) rather than fragment or query-string pseudo-pages, and an application-wide audit for similar routing choices.

Guidance audit: root `AGENTS.md` contains PostgreSQL architecture guidance only. `AGENT.md` explicitly requires separate Event routes and says query strings filter the current resource, but scopes that rule to Events; no global routing rule exists. `docs/prompts/` has no routing instruction pushing fragments. `ProcessDocumentationTests`, browser tests and `plans/guided-process-wizards.md` explicitly preserve fragment URLs, reinforcing the existing implementation. `docs/ui-design.md` deliberately uses customer-editor fragments to preserve unsaved form state; that is a legitimate exception.

Dru selected: fix other clear pseudo-page cases in this change, not just report them.

Audit findings:
- Process reference library renders every full topic through `_ProcessLibrary`; hub links and walkthrough breadcrumbs use fragments.
- Walkthrough lessons select distinct content through `?step=`.
- Decision-graph definitions select process/operation through query strings.
- Printable outbound packing slips select a separate read-only view through `?packingSlip=true`.
- Module dependencies and widget owner links still jump into the module directory despite existing module detail routes.
- Keep short ERP-role directory cards, guide tables of contents, skip links, module category navigation, customer-editor tabs, order-workspace action selection, filters/pagination, diagnostics, interview edit state and document attachment context as legitimate in-page/context state. Existing screen-query compatibility already redirects to proper detail routes.

## Approach
- Add a Razor detail page at `/documentation/processes/{processKey}` for each registered process (OTC, PTP, expense bills, RTR). Render only the selected topic with its own title, heading, breadcrumbs, diagram and entry points. Unknown keys return 404. Reference pages remain available without a database or guided presentation.
- Keep `/documentation/processes` as a concise linked topic index, not a stack of full pages. Extract a single-topic partial from the existing library and reuse it where the guided learning index still needs full summaries. Update topic navigation there to canonical reference routes.
- Give walkthrough steps `/processes/{processKey}/steps/{step}` paths, decision graphs `/setup/decision-graphs/{process}/{operation}` paths (retain `version` as a revision parameter), and packing slips `/warehouse/outbound/{id}/packing-slip`. These must be genuine route-selected views, not client-side scroll or query toggles. Preserve existing authorization, feature gates, validations and command boundaries.
- Replace module dependency/widget owner fragment destinations with existing `/documentation/modules/{key}` routes, preserving `includeHosts` context.
- Redirect valid legacy query-selected destinations to canonical paths while preserving supported context; reject invalid or conflicting selectors. Old process fragment bookmarks still load the library; retain small slug-identified index entries with links to the canonical topic (fragments never reach the server, so no server-side fragment redirect).
- Add a global route rule in `AGENTS.md`, reference it in `AGENT.md` and document the legitimate exceptions in `docs/web-routes.md`. Update active docs that advertise obsolete URLs; historical plans remain historical.

## Files to modify
- Guidance: `AGENTS.md`, `AGENT.md`, `docs/web-routes.md`, `docs/guided-processes.md` (and active docs advertising the replaced URLs).
- Process reference: `src/hosts/DERP.Web/Pages/Setup/Processes.cshtml{,.cs}`, `Setup/Documentation.cshtml`; new `Setup/ProcessDetails.cshtml{,.cs}`; `Pages/Processes/_ProcessLibrary.cshtml` and new single-topic partial.
- Walkthrough routing/links: `Pages/Processes/Details.cshtml{,.cs}`, `Views/Processes/_Orientation.cshtml`; update any shared guided link builders found by URL/route-key search.
- Other destinations: `Pages/Setup/DecisionGraphs.cshtml{,.cs}`, `Pages/Warehouse/Outbound/Details.cshtml{,.cs}` plus a read-only packing-slip page/shared rendering, `Pages/Setup/_ModuleDetails.cshtml`, `Pages/WidgetManagement/{Index,Details}.cshtml`.
- Route aliases/canonical link precedence where needed: `src/hosts/DERP.Web/Program.cs`; reuse existing Razor route conventions rather than URL-rewriting middleware.
- Tests under `tests/DERP.Web.Tests/`: `ProcessDocumentationTests.cs`, `ProcessWizardHttpTests.cs`, `ProcessWizardWebTests.cs`, `DecisionGraphPageTests.cs`, `ErpRolePageTests.cs`, `WarehouseExecutionWebTests.cs`, `ModulePageTests.cs`, `WidgetRegistryPageTests.cs`, relevant screen/workspace registry assertions.
- Browser tests under `src/hosts/DERP.Web/ClientApp/browser-tests/`: `process-documentation.spec.ts`, `process-wizard.spec.ts`, `viewer.spec.ts`, `modules.spec.ts`.

## Reuse
- `Pages/Processes/ProcessLearningEntry.cs`: existing registry-to-operational-entry mapping; do not duplicate the mapping or process definitions.
- `Pages/Shared/_ProcessDiagram.cshtml`: current process diagrams; preserve learning-only/unavailable capability disclosures.
- `Pages/Processes/Details.cshtml.cs`: existing wizard validation, attachment resolution, feature gate and authorized evaluations.
- `Pages/Setup/DecisionGraphs.cshtml.cs`: existing graph catalog, version resolution and read-only graph rendering.
- `Pages/Warehouse/Outbound/Details.cshtml.cs`: existing warehouse inspection and related-record authorization; extract only the minimal shared read/print model and rendering, with no duplicated business rules or write handler on the packing-slip route.
- `Pages/Setup/_ModuleDetails.cshtml`: existing canonical module-name-to-key resolution used outside the directory.
- `Pages/ScreenManagement/Index.cshtml.cs`: precedent for legacy query-to-detail redirects.
- `Program.cs`: existing `AddPageRoute`/link-generation precedence conventions for compatible Razor routes.

## Steps
- [x] Inspect guidance, documentation implementation and tests.
- [x] Inventory application fragment/query navigation and classify findings.
- [x] Add global first-class-page routing guidance with explicit legitimate-anchor/query exceptions.
- [x] Extract reusable single-process content; implement process index/detail routes and update incoming links, headings and breadcrumbs.
- [x] Move walkthrough lesson and decision-graph identity into paths; update generated links and legacy query redirects without weakening validation or authorization. Keep bare walkthrough entry behavior (first/recommended lesson) and bare graph entry behavior (default graph).
- [x] Implement a genuine read-only packing-slip route and update links/legacy query compatibility; keep shipment writes on the existing route.
- [x] Point module dependency/widget owner links at existing module detail pages.
- [x] Update tests and active documentation; record final audit classifications and any additional ambiguous candidates rather than mechanically replacing every `#`/`?`.

## Verification
- Run `dotnet build derp.slnx` and focused `dotnet test tests/DERP.Web.Tests/DERP.Web.Tests.csproj --filter 'FullyQualifiedName~ProcessDocumentationTests|FullyQualifiedName~ProcessWizard|FullyQualifiedName~DecisionGraphPageTests|FullyQualifiedName~WarehouseExecutionWebTests|FullyQualifiedName~ModulePageTests|FullyQualifiedName~WidgetRegistryPageTests|FullyQualifiedName~ErpRolePageTests'`; include relevant screen registry/workspace tests and broader web suite as practical. Inspect DB fixture prerequisites before running integration tests; never substitute an application DB for a disposable test DB.
- Process reference tests: all four direct routes return 200 with exactly the selected topic and canonical index/hub links; unknown slugs return 404; no business commands/forms; unavailable RTR status and existing operational links preserved. Repeat with guided disabled, Independent and Guided modes against the deliberately unavailable test connection.
- Walkthrough tests: route-selected lessons, previous/next/bookmark links, context preservation, missing/invalid steps, duplicate/conflicting selectors, disabled/Independent 404 before subject lookup, and existing authorized attachment behavior. Legacy query bookmarks redirect to canonical lesson paths.
- Decision graphs: each catalog entry/version renders the same definition, canonical links use paths, invalid process/operation/version keeps current error behavior, and old query links redirect safely.
- Packing slip: direct path shows authorized retained shipment/carton data without command forms, includes a return link, and rejects POST; legacy flag redirects. Existing shipment command tests still pass.
- Module/widget links resolve real canonical keys (including host-module context) and retain inspection authorization.
- Run the affected Playwright specs using the existing ClientApp scripts/environment; manually navigate from `http://localhost:5263/documentation`, refresh/copy each detail URL, and check narrow-screen layout, headings and breadcrumbs.
- Finish with a repository search for obsolete generated process fragments and page-selector queries, classifying remaining occurrences as compatibility tests, historical notes, or legitimate state.

## Execution results
- Implemented the approved routes, compatibility redirects, canonical link generation and global routing guidance. No unrelated database-reference work was overwritten.
- `dotnet build derp.slnx --no-restore`: passed (two existing nullable warnings in RecordedHistoryTests/StatusBarTests).
- Expanded focused web tests: **101 passed**, including real-order walkthroughs, warehouse picking/packing/dispatch, read-only packing-slip POST rejection and authorization parity, graph versions/redirects, process references, module/widget links and screen/workspace registries.
- Process Playwright specs: **5 passed**, covering documentation hub → index/detail navigation, direct page reload, guided lesson paths, RTR limitations and narrow-screen layouts.
- Broader affected Playwright run: **12 passed, 4 failed**. Failures: module directory mobile overflow (two tests), graph success-node shape count and hover successor expectations (two tests). Canonical module navigation and graph route/version rendering passed their assertions before those failures. These outstanding UI/graph assertions were not changed to hide failures.
- Browser verification used the configured test host at port 5278 with a newly migrated, uniquely named disposable browser database, removed afterward. Nothing was listening on the user's port 5263. The default browser host database lacks `ui.workspace_navigation`; it was not modified.
- Final source search found no generated process-reference fragments, packing-slip selector links or module-owner/dependency fragment links. Remaining legacy selectors are compatibility handlers/tests or historical plans.
- Kept genuine guide/role/section anchors, editor tabs, filters/pagination, revision/diagnostic/attachment parameters and workspace action/edit state. Additional reviewed cases: LLM catalog query parameters prefill a new approval (existing approvals use UUID paths); UI capability Kind/Key remains an inline metadata inspector next to results/address checking, with a standalone inspector page noted as a possible follow-up in `docs/web-routes.md`.
