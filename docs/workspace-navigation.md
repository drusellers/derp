# Role-driven workspace navigation

Workspaces are shared presentation configuration owned by `DERP.UserInterfaceManagement`. **Work as** selects the workspace, work queues and record-layout role. Workspace bindings never grant permissions or assign IAM roles.

Code-owned definitions live in the management module's `NavigationRegistry` and `WorkspaceNavigationRegistry`; only route generation and shell request selection remain host adapters. A workspace destination ID is not a semantic screen address: collection links can reference a separate record screen. See [UI capability discovery](ui-capabilities.md) for the distinction and explorer/API/MCP contracts.

## Everyday use

Use the Work as selector in the application header. In browsers supporting native customizable selects, the enhanced menu shows each role's name and responsibility; the closed control shows only its name. Descriptions come from `ErpRoles`, with name-only labels as a standard-select fallback. With JavaScript, `change` submits only the role form and hides **Apply role**; without JavaScript (or when enhancement cannot initialize), that button remains usable. It stays on the current page/query and preserves the fragment with JavaScript. Save business edits first: role selection reloads the page.

There is no separate workspace picker. Navigation resolves the same `WorkspaceRole.Resolve` value as queues/layouts, including Open Work's explicit `?role=` query ahead of the role cookie. The old `derp.navigation-workspace` cookie is ignored; its selection endpoint and script are removed.

The workspace name sits above two wide, compact links at the top of the sidebar: Overview (Lucide map-pinned) and Open Work (inbox). The anchored sidebar footer has four icon links: All pages (Lucide square-text), Settings, Learning and Documentation. `/pages` searches code-owned page metadata across workspaces, not business records. The documentation hub at `/documentation` links to Modules, ERD and API reference. These fixed footer destinations remain outside editable workspace groups. The signed-in username and Sign out icon button (Lucide log-out) share the first footer row. All four utility links fit in a compact row underneath.

## Manage workspaces

**Settings → Presentation → Work as roles** (`/settings/roles`) lists the built-in roles, their responsibilities and the workspace each role currently opens. It marks fallback workspaces when a role has no active binding. Role definitions are code-owned; workspace bindings are editable from Workspace navigation.

**Settings → Workspace navigation** (`/settings/workspaces`) is a read-only list with workspace names, status, bound roles, order and group/page counts. Open a row for `/settings/workspaces/{id}`, or choose **New workspace** (`/settings/workspaces/new`).

The detail editor maintains one workspace: name, active state, position, groups/links and Work as role bindings. A workspace can serve multiple roles; each role can have at most one explicit workspace binding. Selecting roles and pressing **Save workspace** atomically moves their bindings from other workspaces. The page names the current binding before you select it. Unchecking a role removes its explicit binding. Bindings and navigation changes use one shared aggregate revision; stale editors return a conflict, preserving submitted inputs and the old revision. Reload and reconcile explicitly.

Add/Remove/Move controls change only the posted group/link draft. Save is explicit and authorized. Changing a detail does not post or overwrite other workspace definitions; the owner store merges it against the current snapshot and checks the aggregate CAS. A position changes list order. Deactivate instead of deleting; at least one workspace must remain active. Bindings on inactive workspaces are retained but do not select inactive navigation.

### Starter fallback

| Work as roles | Starter workspace |
| --- | --- |
| Sales, Accounts receivable | Sales & Receivables |
| Purchasing, Accounts payable | Purchasing & Payables |
| Planning, Warehouse | Inventory & Warehouse |
| Accounting | Finance |
| Implementation lead, Administrator | Administration |

Administrator is a **Work as** preference for reaching System Administration, not an IAM role. It does not grant access to database, event, or scheduler diagnostics, and it does not add a business owner contact or work queue.

An active explicit binding wins. Otherwise use the role's active starter workspace, then the first active workspace in configured order if its starter is unavailable. An intentionally empty workspace stays empty; All pages remains available.

## Persistence and boundaries

- `ui.workspace_navigation` remains a singleton audited JSONB presentation aggregate. `roleIds` is an optional additive field on format-1 workspace definitions. Existing saved definitions without it are preserved and use starter fallbacks. No additional database migration, reset or automatic seeding is required for role bindings.
- With no row, code starter definitions include role bindings. The first explicit detail save persists the effective document. All changes affect other browsers on their next request; definitions are database-wide, not private or environment overrides.
- Management uses ReadWorkspaceNavigation / ManageWorkspaceNavigation. Shell reads expose public presentation metadata, without requiring setup permissions. Endpoint authorization remains authoritative.
- Limits remain 32 workspaces, 12 groups and 64 unique destinations per workspace, 200-character names and 256 KiB serialized configuration. Roles must be known, unique within a workspace and unique across the aggregate.
- The typed catalog in `DERP.Web/Navigation` owns destination IDs/labels/categories/targets/known permission gates. A destination can optionally reference a composed screen; it does not make conventional pages dynamic record screens.
- One immutable metadata snapshot is shared per request; the query appears in request SQL diagnostics. No cross-request cache exists. Other workspaces' retired destination IDs are preserved safely during detail edits; the edited workspace must remove unknown destinations before saving. Runtime skips retired destinations.
- Invalid stored metadata uses starter navigation with an editor diagnostic. Repair corrupt storage explicitly before individual detail saves; do not silently overwrite it from fallback defaults.
- Desktop uses a header/title, independently scrolling navigation and anchored Settings/Learning/Documentation icon links. Learning opens `/learning`, a read-only landing page for Business guides, Glossary and Decision graphs; existing reference routes remain unchanged. Mobile uses native disclosure and normal flow. CSS scopes the three-row layout to the new structure, preserving readability for an older running Razor build loading the current stylesheet.
- FDD workspace-navigation v1 is retained as historical reviewed intent. Version 2 adds reviewed role-binding intent. Neither version applies configuration or writes business settings.

## Verification

Run `mise run test tests/DERP.Web.Tests` (or a focused Workspace filter), FunctionalDesign and migration tests using isolated databases. Browser coverage is in `ClientApp/browser-tests/workspace-navigation.spec.ts`, `sidebar.spec.ts`, `open-work.spec.ts` and `llm-management.spec.ts`. Browser editor tests require `ConnectionStrings__Derp` pointing at a migrated disposable database and `DERP_BROWSER_DISPOSABLE=1`, never working company data. Run `npm run test:browser -- --project=shell --project=platform` from `src/hosts/DERP.Host/ClientApp`; workspace-definition edits remain in the globally serial lane. See [browser testing](browser-testing.md) for setup and scheduling.

Role-binding change verification: solution/client builds passed; 78 focused web/regression tests, 103 FunctionalDesign tests and 34 browser checks passed. Checks cover list/detail/create routes, multi-role moves, aggregate concurrency, draft retention, legacy documents/cookies, permission denial, role-query precedence, both themes, four widths and no-JavaScript use. The full web suite was not rerun for this follow-up; its previously reported unrelated proposal-link and sales-tax failures are not represented as fixed. Only disposable test databases were migrated or changed.
