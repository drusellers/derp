# Role-based Open Work

## Context
Keep the existing Overview intact. Add Open Work immediately beneath it in Workspace navigation, with a header role selector that changes the next-work view. Business roles are a presentation lens, not permissions.

## Findings
- `ErpRoles.All` already defines Sales, Purchasing, Planning, Warehouse, Accounts receivable, Accounts payable, Accounting and Implementation lead.
- `/setup/roles` explains those responsibilities and explicitly separates them from IAM/security.
- The shared layout has room beside the dev/test label and theme toggle; desktop/mobile navigation share `_Navigation`.
- Overview is a static Razor page and should remain unchanged.
- Existing list pages use bounded EF `AsNoTracking` queries; order details already distinguish lifecycle, fulfillment, billing and credit. Do not instantiate detail PageModels or run per-record flow/preview calls for dashboard rows.
- Proposal list reads are currently scoped to item/location and authorize retained evidence; functional-design lists are bounded and authorized. Any cross-scope queue reads must retain these authorization semantics.
- Web tests provide both database-free shell checks (`WorkspaceLayoutTests`) and disposable PostgreSQL integration fixtures. UI direction calls for native Razor/CSS, real record links and presentation-only suggestions.

## Approach
- Reuse existing role IDs, names, icons and colors.
- Add a dedicated role-aware Open Work page; retain current operation boundaries and link to owning records for execution.
- Confirmed: support all eight existing roles; changing role opens Open Work and remembers the selection; use live counts and record queues, not shortcuts alone.
- Preserve all navigation and permissions. Keep queue recommendations separate from command approval.
- Confirmed: default to Sales; show company-wide work, not personal assignments; use the ownership split below.

### Role selection and layout
- Add a labeled native role select in the header, populated from `ErpRoles.All`. Reuse `_RoleBadge` for the selected role on Open Work (native options remain text).
- Submit selection to an antiforgery-protected Open Work POST handler, save a validated role ID in a non-sensitive browser preference cookie (`SameSite=Lax`, HttpOnly, Secure on HTTPS), then redirect to `/open-work?role={id}`. JavaScript submits on change; retain an explicit Open work button without JS. No arbitrary return URL.
- Resolution: explicit valid query role, then valid cookie, then Sales. Reject invalid explicit roles with 400; ignore invalid saved cookies. Explicit GET links need not write preferences.
- Add Open Work directly after Overview in both navigation copies. Keep Overview, brand destination and all existing navigation unchanged; do not filter screens by role.
- Selection navigates away like any other navigation; it must not submit or execute the current document form. State clearly that the role is a workspace view, not a permission or login.

### Initial live queues
All queues are company-wide, read-only suggestions. Show a concrete action, record number/name, applicable date and reason; links open existing records/forms. Empty queues say no matching work, not that every ERP responsibility is complete.

| Role | Live work and primary destinations |
| --- | --- |
| Sales | Draft orders to complete/submit; rejected orders to review/revise. Prominent Create sales order link; no invented CRM/leads pipeline. |
| Purchasing | Non-superseded proposals with `Quantity > ConvertedQuantity`; draft/rejected POs to review; accepted POs with overdue outstanding supply to follow up; fully received/billed accepted POs to review for closure. |
| Planning | Accepted SO/PO lines with outstanding quantities and missing schedules; overdue outstanding scheduled demand/supply. Link to owning order's Schedule action and shortage/proposal workbenches. Do not calculate global shortages automatically. |
| Warehouse | Accepted sales orders with ordered quantity minus immutable shipments > 0; accepted POs with ordered quantity minus immutable receipts > 0. Show schedule/date or Schedule needed; open Ship/Receive forms, never label these rows approved or stock-ready. |
| Accounts receivable | Accepted orders with quantities not already covered by noncancelled invoices; draft customer invoices and receipts; posted invoices with positive total minus applications; posted receipts with unapplied amounts. Prioritize overdue invoices. |
| Accounts payable | Received PO quantities not already covered by noncancelled matched invoices; draft vendor invoices/payments; posted invoices with positive total minus applications; posted payments with unapplied amounts. Prioritize overdue invoices. |
| Accounting | Draft manual journals. Keep trial balance/reconciliation entry links separate from counted work; never treat unposted integration journals as manually postable tasks. |
| Implementation lead | Existing Draft functional-design interviews, linked to interview details. Include Start/review setup links without inventing missing setup tasks or treating DatabaseConfigured as runtime readiness. |

### Read implementation and limits
- Add a small web-owned `OpenWorkQuery` with typed section/row/link DTOs, not a task persistence subsystem or generic workflow engine. Query only the selected role; reuse existing module DbContexts and NpgsqlDataSource composition.
- Use server-side correlated/grouped sums for shipments, receipts, invoice coverage and applications. Keep per-line differences independent before grouping to owning orders; draft invoices reserve quantities, cancelled drafts release them. Never derive settlement from document status alone.
- Return 20 rows per section plus exact matching count, with independently validated per-section pagination and deterministic ordering (overdue/date first, document number/UUID tie-breakers). Counts refer to documents, except explicitly labeled planning line tasks. Keep completed/cancelled records out; partial work remains.
- Execute section count/page reads in a consistent read snapshot where needed; batch label resolution. Do not load whole entity graphs, issue per-row database queries, call write operations or run automatic proposal refreshes on GET.
- Cross-scope proposal and draft-interview queues need narrow owner-level read methods for filtered count/page results; reuse existing session/query/authorization helpers. Preserve proposal item/location/document/evidence checks and functional-design list/document checks. Denied reads fail closed with an unavailable section, no leaked count or labels. Apply equivalent existing resource-read checks to other queue sources; selecting a role never grants access.
- No schema migration, assignment model, login, notification engine, automatic buying, business policy changes or new FDD interview is required. Preference storage is presentation only.
- Use existing CSS tokens, compact control sizes, visible labels and native Razor/CSS. Keep queues scannable with headings/rules and responsive lists or contained tables; render unavailable reads differently from empty queues.

## Files to modify
- `src/hosts/DERP.Web/Pages/Shared/_Layout.cshtml`
- `src/hosts/DERP.Web/Pages/Shared/_Navigation.cshtml`
- New `src/hosts/DERP.Web/Pages/OpenWork.cshtml` and `.cshtml.cs`.
- New `src/hosts/DERP.Web/Processes/OpenWorkQuery.cs` and `WorkspaceRole.cs` (typed query results and preference resolution).
- `src/hosts/DERP.Web/Program.cs`: scoped query registration.
- New `src/hosts/DERP.Web/wwwroot/js/workspace-role.js`; `wwwroot/css/site.css` for header and queues.
- `src/subsystems/ims/DERP.Planning/PurchaseProposalOperations.cs`: authorized cross-scope outstanding summary query.
- `src/business-configuration/DERP.FunctionalDesign/FunctionalDesignOperations.cs`: authorized filtered draft summary query.
- New `tests/DERP.Web.Tests/OpenWorkTests.cs`, role-selection JS tests and browser checks; extend `WorkspaceLayoutTests.cs` and relevant owner read tests.
- `docs/ui-design.md` and `src/hosts/DERP.Web/README.md`: role lens, ownership and queue limits.

## Reuse
- `src/platform/DERP.Abstractions/ErpRoles.cs`: role catalog.
- `src/hosts/DERP.Web/Pages/Shared/_RoleBadge.cshtml`: visual role identity.
- `Pages/OrderToCash/Orders/Details.cshtml.cs`, `Pages/ProcureToPay/Orders/Details.cshtml.cs`: existing `?operation=` GET forms and workflow distinctions; reuse destinations, not PageModels as services.
- `Processes/WebBusinessOperations.cs`: established Npgsql/module composition; no posting-account configuration required for work inquiry.
- `DERP.Planning/PurchaseProposalOperations.cs`: `Read`, `Require`, `AuthorizeEvidence` and retained proposal semantics; `PlanningDbContext` ignores computed `Remaining`, so filter mapped quantity fields explicitly.
- `DERP.FunctionalDesign/FunctionalDesignOperations.cs`: authorized List/Detail query patterns and `DesignSummary`; Draft vs DatabaseConfigured status.
- Module invoice/application, shipment/receipt and schedule entities: authoritative balances and remaining quantities.
- `tests/DERP.Web.Tests/PurchaseProposalWebTests.cs`, `WebWriteTests.cs`: disposable PostgreSQL fixtures and existing end-to-end document setup helpers.

## Steps
- [x] Confirm UX behavior, all eight roles, Sales default, company-wide scope and work ownership.
- [x] Inspect existing role catalog, read patterns, document hints, authorization and web test harness.
- [x] Add typed role preference resolution, header form/POST handler and navigation; test validation and no-JS behavior.
- [x] Implement selected-role-only read queries and narrow authorized proposal/interview summaries; verify sums and counts with fixtures.
- [x] Render all eight role views with bounded pagination, existing action links, empty and unavailable states.
- [x] Add lifecycle/partial-quantity/settlement tests and browser interaction checks; document the presentation-only role lens.

## Implementation notes
- Implemented protected role preferences, header/navigation, typed read-only queues, owner read summaries and linked/paged Razor sections.
- Additional files: `_WorkLink.cshtml`, `WorkspaceRoleTests.cs`, `OpenWorkWorkflowTests.cs`, Node tests and two Open Work browser specs.
- Combined duplicate Scripts sections in the sales-order detail page; they caused document GETs to return HTTP 500. Both existing scripts are retained.
- Scoped the GL guide's read-only-content assertion to main content, excluding the global preference form.
- Verification: build succeeded (one existing nullable warning); focused web checks 30/30; full web suite 341 passed / 6 unrelated failures (autocomplete scan, three database-free planning forms, two workflow-copy/hint assertions). PurchasingAccounting 62/62, FunctionalDesign 43/43, Planning 6/6, Node 12/12, browser 12/12 passed.
- Browser runs used freshly migrated disposable databases, removed after each run. No live company data was changed.

## Verification
- Run `dotnet build` and `dotnet test tests/DERP.Web.Tests/DERP.Web.Tests.csproj`; run relevant Planning/FunctionalDesign owner-read tests and new Node role-selector tests. Integration tests use existing disposable PostgreSQL setup; do not change live company data.
- Test all role IDs, Sales default, cookie reload/navigation persistence, explicit query precedence, invalid query/cookie handling, antiforgery, disabled cookies and no-JS submit. Assert only Open Work is current in both responsive nav copies; Overview remains unchanged.
- Seed and advance real workflows: draft/rejected/accepted/completed/cancelled orders; partial shipping/receiving; draft/cancelled/posted invoice coverage; partial/full applications; overdue and missing schedules; superseded/partially converted proposals; Draft/DatabaseConfigured interviews. Assert exact counts, reasons, ordering, per-section page bounds and meaningful canonical record links.
- Include empty databases, more than 20 matches, date boundaries with TimeProvider, duplicate line aggregation, restricted read authorization and unavailable reads. No count/data leaks; count is not just the displayed row count.
- Check bounded query execution and no per-record database loads; role selection and all GETs must leave domain documents, movements, journals and operation evidence unchanged.
- Browser-check 320/390/768/1440 widths in both themes, keyboard select/focus, no page-level overflow, no-JS behavior, remembered role and navigation from an existing document without submitting its form. Role switching never changes audit actor, permissions or business rules.
