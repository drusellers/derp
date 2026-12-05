# Workspace navigation and sidebar footer

## Context
The global sidebar currently hard-codes 13 groups and roughly 50 links in `_Navigation.cshtml`. Daily work, configuration, learning and technical references compete for space. Introduce configurable workspaces and a bottom-anchored sidebar footer inspired by shadcn's sidebar anatomy, keeping the native Razor/CSS stack.

## Findings
- `_Layout.cshtml` owns desktop/mobile navigation and the existing Work as role picker. That picker already affects Open Work and composed record layouts; workspace navigation must not silently change its meaning or permissions.
- `site.css` currently scrolls the entire desktop sidebar. Split it into header, independently scrolling content, and a non-scrolling footer rather than overlaying fixed-position content.
- `RecordScreenCatalog` describes registered composable record screens; Screen Management inspects those definitions and saved layout metadata. A navigation destination is not automatically a dynamic/composed screen. Navigation must also support conventional Razor pages and MVC destinations.

## Approach

### 1. Code-owned destination catalog
Add a small typed catalog under `DERP.Web/Navigation`, with stable destination IDs, code-owned labels/descriptions/categories, typed Razor-page or named-route targets, explicit active-route rules and optional known permission/feature requirements. Use framework URL generation, not stored URLs. Validate IDs and targets at registration; do not generate record-specific links without an entity context.

Migrate every existing sidebar destination, including conventional pages. Preserve both document and process-workspace routes but disambiguate their labels (for example Sales orders versus Sales order process workspace). Match Razor and composed MVC detail/edit routes explicitly, with deterministic most-specific precedence and at most one current destination per navigation landmark. An optional screen key connects a destination to existing composition metadata; neither catalog depends on the other being exhaustive.

Apply known navigation permissions before rendering the sidebar, directory or Settings index; destination handlers remain authoritative. Do not invent permissions for currently permissive pages. Workspace visibility never grants access.

### 2. Shared workspace definitions in DERP.UI
Introduce a UI-owned workspace configuration aggregate, not raw DERP.Configuration keys and not screen-layout placements. Store a single bounded versioned shared document in `ui.workspace_navigation`, using an audited `Entity<Guid>` parent, database-generated revision, and typed/versioned JSONB presentation payload. The payload contains stable workspace UUIDs, names, active flags and ordered groups of destination IDs. Set explicit bounds: 32 workspaces, 12 groups per workspace, 64 destinations per workspace, 200-character names and 256 KiB payload. Allow a destination in multiple workspaces but reject duplicates within one workspace. Reject arbitrary URLs, unknown IDs/fields and unsupported payload versions on writes.

Keep persistence/contracts/validation in DERP.UI without ASP.NET dependencies; supply code-owned destination/default knowledge through a narrow interface implemented in DERP.Web, following `IScreenLayoutCatalog`. Save the aggregate atomically with expected-version compare-and-swap and transaction locking, common auditing and revision triggers. Require `ReadWorkspaceNavigation` for management reads and `ManageWorkspaceNavigation` for saves. Ordinary shell reads expose public presentation metadata without requiring management access. No metadata cache initially; resolve one bounded immutable snapshot per request and share it across layout/partials.

When no aggregate exists, use five code defaults; the first explicit editor save persists the full effective document. No runtime seeding or automatic migrations. An intentionally empty workspace remains empty. A destination removed from code is omitted safely at runtime and flagged in the editor rather than breaking the shell. Unsupported/corrupt stored payloads produce a clear diagnostic and safe code-default navigation, never execute arbitrary targets. Do not silently replace stale edits with fresh versions.

Starter mapping (all retain global Overview, Open Work, All pages):
- **Sales & Receivables:** sales documents/approvals, order process workspace, customer invoices/receipts, customers.
- **Purchasing & Payables:** purchasing documents/approvals, purchase process workspace, vendor invoices/payments, vendors, vendor items/prices.
- **Inventory & Warehouse:** inventory, items, proposals, shortages, facilities/bins, bin stock, allocations.
- **Finance:** ledger overview, accounts, journals, trial balance, periods.
- **Administration:** onboarding, functional design, EDI destinations, documentation and learning. Routine configuration is consolidated under Settings.

Keep every existing destination in All pages regardless of whether a workspace includes it. Categories remain code-owned; workspace/group names and ordering are shared editable presentation.

### 3. Selection and editor
Add `/settings/workspaces`, linked from a new conventional `/settings` index. The index groups existing configuration links, workspace management and screen management without moving existing routes. Keep the index itself available; filter protected children individually.

The native editor supports create, rename, reorder, deactivate/reactivate, group naming/order and adding/removing/reordering catalog destinations. Use ordinary fields/selects and explicit submit buttons, not drag-and-drop or autosave. Keep edits in the posted draft until explicit Save; validate Add/Remove/Move operations without persisting. Show shared scope, code-default versus saved source, revision, validation errors and save confirmation. Treat labels as encoded text. Deactivate instead of delete; enforce at least one active workspace. No personal definitions, role bindings or configurable landing pages in this slice.

Use a separate validated HttpOnly/SameSite browser cookie for selected workspace UUID. First-time fallback is Sales & Receivables; if inactive/missing, use the first active workspace by configured order. The selector uses an antiforgery-protected explicit POST, then a local-only redirect back to the current page/query/fragment; never auto-submit changes. Match the existing canonical return URL pattern and disclose reload/unsaved-edit implications. Selection changes only navigation, not Work as, Open Work semantics, permissions or screen layouts. Visiting an out-of-workspace page does not silently switch workspaces.

### 4. Sidebar anatomy and directory
Desktop: non-scrolling workspace selector and global links; independently scrolling workspace navigation (`min-block-size: 0`); non-scrolling bottom footer containing **Settings only**. Use flex/grid within the existing sticky viewport-height sidebar, not a fixed-position overlay. Leave Work as and theme controls in the header.

Retain an accessible native mobile disclosure. Its content and Settings footer use normal flow rather than consuming a full mobile viewport. Avoid duplicate element IDs and hidden focusable controls across responsive copies.

Add `/pages` as a conventional All pages directory, with bounded GET text search and category filtering over code metadata (not business records), encoded descriptions, ordinary links, explicit empty state and no JavaScript requirement. It is neither a dynamic record screen nor a new widget/layout feature. Directory visibility ignores workspace membership but respects known capability/permission gates.

### 5. Configuration guidance
Document scope, defaults, validation, immediate next-request visibility and independence from Work as. Add a versioned workspace-navigation FDD questionnaire using the existing explicitly reviewed `review-note` binding to capture intended audiences/grouping and direct operators to `/settings/workspaces`. Mapping notes must state that FDD records reviewed intent only: it does not create or apply workspace definitions. Register it as a no-setting definition so generic planning never proposes unrelated sales settings. Test review/disposition and import/export behavior; do not add arbitrary JSON configuration application.

## Confirmed decisions
- Persist shared workspace definitions and provide an in-app editor in this slice; no role defaults or personal definitions.
- Workspace selection is independent of Work as. Leave the role picker and its effects unchanged.
- Only Settings belongs in the sidebar footer. Keep All pages discoverable outside the footer; learning/documentation remain catalog destinations.
- All pages starts as a conventional searchable directory, not a composed screen.
- The referenced shadcn documentation describes SidebarFooter as sticky bottom content for settings/actions. Reproduce that anatomy in native Razor/CSS, without adopting React.
- Editor supports creating, renaming, reordering and deactivating shared workspaces plus editing their link groups. No hard deletion.
- Switching workspaces stays on the current page and requires explicit submission.
- Ship the five proposed workspaces; default to Sales & Receivables. Overview, Open Work and All pages remain global links.

## Further findings
- `Processes/WorkspaceRole.cs` and `OpenWorkModel.OnPostSelectRole` already demonstrate validated browser-cookie selection, antiforgery-protected POST, and local-only return URLs. Reuse the pattern, not its role cookie or role semantics.
- `UiComposition/RecordScreenCatalog.cs` requires a record context, record route pattern and registered widget composition. It is not an appropriate universal destination registry.
- UI persistence is owned by `src/platform/DERP.UI`, with migrations under `src/hosts/DERP.Migrations/Migrations/UI`. Inspect its existing stores and revision conventions before defining workspace persistence.

## Files to modify
- New `src/platform/DERP.UI/WorkspaceNavigation.cs`, `WorkspaceNavigationStore.cs`; extend `UiDbContext.cs` and module README.
- New UI migration/designer and updated snapshot in `src/hosts/DERP.Migrations/Migrations/UI/`; migration README.
- New `src/hosts/DERP.Web/Navigation/` catalog, defaults, selection and request-scoped resolution/registration components; wire in `Program.cs`.
- `src/hosts/DERP.Web/Pages/Shared/_Layout.cshtml`, `_Navigation.cshtml`; new small footer/selector partials as needed.
- New `Pages/Settings/Index.cshtml[.cs]`, `Pages/Settings/Workspaces.cshtml[.cs]`, `Pages/AllPages.cshtml[.cs]` (explicit `/pages` route), and selection handler.
- `src/hosts/DERP.Web/wwwroot/css/site.css`; minimal selection enhancement JS only if needed for return fragments, modeled after `workspace-role.js`.
- New workspace/catalog/store/web tests in `tests/DERP.Web.Tests/`; update `WorkspaceLayoutTests.cs`, navigation-dependent assertions in other web tests, and migration tests.
- `src/hosts/DERP.Web/ClientApp/browser-tests/sidebar.spec.ts`; new workspace navigation/editor/directory browser coverage and affected existing sidebar assertions.
- New `src/business-configuration/DERP.FunctionalDesign/Definitions/workspace-navigation.md`; definition allowlists in `DesignPlanning.cs` and FunctionalDesign tests.
- `docs/ui-design.md`, new `docs/workspace-navigation.md`, `src/hosts/DERP.Web/README.md`, `docs/glossary.md` and `AGENT.md` guidance as necessary.

## Reuse
- `Processes/WorkspaceRole.cs`, `Pages/OpenWork.cshtml.cs::OnPostSelectRole`, `wwwroot/js/workspace-role.js`: cookie validation, local-return handling and optional fragment preservation. Leave existing role behavior intact.
- `DERP.UI/ScreenLayoutStore.cs`, `ScreenLayouts.cs`, `UiDbContext.cs`: audited aggregate persistence, typed snapshots, catalog validation interface and explicit expected-version conflicts. Workspace storage remains separate.
- UI migration revision/audit trigger and populated-downgrade protection patterns in `20261202221247_RoleLayoutOverrides.cs`.
- `Pages/Settings/Email.cshtml.cs`, `WritePageModel`: explicit authorized saves, submitted-input retention and concurrency messages.
- `UiComposition/RecordScreenCatalog.cs`: optional screen references only; do not extend its record-specific contract to every page.
- Existing Razor URL generation, CSS tokens, mobile disclosure and sidebar/browser test setup.
- FunctionalDesign `review-note` binding for explicit human-reviewed intent; no new executable configuration binding.

## Steps
- [x] Build the typed destination catalog and all five starter definitions; prove complete coverage of existing links and distinguish process/document destinations.
- [x] Add workspace aggregate contracts/validation/store and reviewed migration; test auditing, payload limits, atomic CAS and code-default fallback.
- [x] Implement request-scoped effective navigation, browser selection and framework-generated active-route matching.
- [x] Add Settings index and explicit shared workspace editor with native draft controls.
- [x] Replace global sidebar with selector/global links, workspace content and anchored Settings footer; preserve mobile fallback.
- [x] Add All pages directory, configuration documentation and reviewed-intent FDD.
- [x] Update affected assertions and run focused plus regression checks before reporting results.

## Verification
- Build: `dotnet build derp.slnx`. Run focused and full relevant tests through `mise run test` with disposable isolated databases; never reset a working database.
- Catalog tests: unique IDs, resolvable targets, every previous destination retained, disambiguated labels, unknown target rejection, MVC/Razor detail/edit active states and deterministic overlap handling.
- Persistence/migration tests: empty database defaults, first save, aggregate limits, inactive workspaces, intentional empty workspace, invalid/duplicate IDs, revision/audit changes, stale concurrent saves, rollback and preserved screen-layout data. Inspect generated SQL and protected downgrade behavior.
- Management security: denied reads/writes, antiforgery, encoded input, no arbitrary URLs, stale draft/version retained. Ordinary navigation remains usable without management permission; direct endpoint authorization stays independent of navigation.
- Selection: valid/invalid/missing cookies, fallback after deactivation, local-only redirects, query/fragment preservation, out-of-workspace direct links and independent Work as/layout behavior.
- Editor end-to-end: create/rename/reorder/deactivate/reactivate; group/link operations; no writes before Save; failed saves preserve draft; changes appear on the next request in another browser/client.
- Directory/Settings: filter/search/reset/empty states, existing route reachability and protected-link filtering; workspace omission does not remove All pages entries.
- Browser checks at 320/390/768/1440 widths in both themes, keyboard-only and JavaScript disabled. Long sidebar content scrolls independently with Settings visible at the bottom before/after page scrolling; short content still bottom-aligns the footer; no overlap or horizontal overflow. Mobile disclosure stays content-sized.
- Re-run Open Work, role-layout, master-record, diagnostics and existing navigation-dependent tests. Report existing failures separately rather than claiming a green full suite.
- FDD tests: definition parsing/import/export and explicit human review; mapping/application produces no workspace or unrelated business-setting writes.
