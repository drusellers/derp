# Composable UI — diagnostics-first foundation

## User Interface Management and discovery

Reusable definitions, registries, layout validation and request-read services now belong to `DERP.UserInterfaceManagement`; host-specific composition adapters live in `DERP.Web/UserInterfaceManagement`. See [UI capability discovery](ui-capabilities.md) for the shared registry graph, semantic addressing, field/action identities, HTTP/MCP and administrator explorer. Transient composition execution remains deferred. The `ui` schema and mapped `DERP.UI` CLR identities are preserved.

Build an ERP with composable screens, not a UI framework containing an ERP. Phase 1 established screen identity and diagnostics. Phase 2 added code-defined composition; Phase 3 added code-owned availability, structured decisions, authorized request read reuse and EF command diagnostics. Phase 4 adds persisted global layouts and typed/versioned presentation configuration. The first Phase 5 slice adds Work as role overrides; conventional Razor Pages continue working without composition metadata or UI database records.

## Decisions and repository reconciliation

- Razor Pages remain the default. The composed MVC view has been promoted to the canonical customer record at `GET /master-data/customers/{id:guid}`; the old `/detail` URL is an alias of that same screen. Maintenance is now explicitly `/{id}/edit`, creation stays `/master-data/customers/new`, and layout editing is `/{id}/layout` (old `/detail/layout` retained). Native forms, handler isolation, antiforgery and concurrency remain intact; list/document/EDI record links open the main view, while financial/address maintenance links open the editor.
- Route name `customer.detail` is distinct from stable screen identity `sales.customers.detail`. Use dot-separated route names; hyphens can occur inside a segment (such as `abc-def.detail`). `[Screen]` is native endpoint metadata, not a registry or routing engine. Named-route links use ASP.NET Core's existing link generation.
- `CustomersController` checks existing `ReadCustomer` authorization before querying. It reads one no-tracking Customer and passes a request-local `CustomerScreenContext` to a compiled Razor view. Widgets/renderers must treat detached entities as read-only. No DbContext, lazy loads or entity serialization into configuration.
- Customer masters have no company association; the pilot does not invent one. The controller resolves only the shared customer. Module widgets own additional reads; there are no address or finance queries in the customer controller/view.
- The MVC view explicitly reuses `Pages/Shared/_Layout.cshtml`, theme and navigation. No runtime Razor compilation or frontend framework is introduced.
- `DERP.UserInterfaceManagement` owns reusable UI metadata, registries and persistence; host-local `UserInterfaceManagement/` adapts routing, contexts and rendering. `Diagnostics/` independently owns collection/access/retrieval. Native widget/rendering implementations remain host-local.
- No persisted ERP feature manager or authenticated personal-layout assignment exists to reuse. Phase 3 uses an explicit, replaceable code-defined UI capability policy rather than inferring enablement from onboarding or configuration receipts. The host now supplies verified request identity through [local authentication](authentication.md), but workspace roles/layouts are presentation, not permission grants. Authenticated business authorization remains permissive; never deploy this learning host publicly.

## Phase 2: customer detail composition

The existing MVC customer detail screen now uses:

```cshtml
<screen-region name="main" aria-label="Customer information" />
```

Its code-defined default places `sales.customer-details` in `main`. The widget preserves the former details/contact fields; the screen still owns the heading, customer links and editing handoff. The maintenance editor remains conventional Razor Pages.

### Optional instructional contributions

Master record screens also declare `instructional`, rendered by the existing composer/region tag helper. Process-owned orientation widgets are gated by `Processes:Enabled` before applicability, authorization or loading; empty instruction emits no markup outside developer-grid mode. Typed `InstructionalConfiguration` and the existing layout editor support independently hiding contributions and showing learning objectives. Screens do not reference specific process implementations. See [guided processes](guided-processes.md) for feature switches, ownership diagnostics and the boundary from business operations.

### Boundaries and extension points

- `CustomerScreenContext` implements `ICustomerContext`. Widgets depend on that small capability, not the customer-detail screen class. Context is still resolved/authorized once by the controller, no-tracking and request-local.
- `Widgets/Customers/CustomerScreenWidgets.cs` registers immutable `WidgetDefinition` metadata, the scoped `CustomerDetailsWidget` loader and a `DefaultWidgetPlacement`. Metadata belongs beside the customer UI adapter; business assemblies remain free of ASP.NET references. No generalized module-contribution system is introduced.
- Metadata includes stable key, display name, module, required UI capability, required context interface, permission/resource selector, supported regions and compiled partial path. The typed `IWidgetLoader<TContext,TModel>` boundary ensures loaders consume capabilities and produce view models. Phase 4 adds widget-owned typed configuration versions and persisted grid dimensions through `IConfiguredWidgetLoader<TContext,TConfiguration,TModel>`; unconfigured widgets retain the simpler loader.
- `WidgetRegistry` freezes registrations at startup and rejects duplicate keys, missing permissions, unknown widget references and unsupported region placements. Default ordering is SortOrder then ordinal WidgetKey, preserving registration order for exact ties. It performs no database work.
- The opt-in MVC `ScreenCompositionFilter` runs only for a successful ViewResult with Screen metadata and registered defaults. `ScreenComposer` checks required capability availability and context applicability, then `IOperationAuthorizer` for the resolved resource **before resolving or invoking a loader**. Mismatched/denied widgets are omitted, not loaded or rendered.
- The first widget reuses `ReadCustomer`; there is no invented production IAM policy. Its data-loading step projects the already-authorized customer into `CustomerDetailsModel`, with no additional entity query. Future loaders making additional queries must independently enforce the authorization for that data.
- All preparation finishes before Razor rendering. Loading is sequential, so shared scoped EF contexts are never used concurrently. Cancellation propagates. A load/render failure fails the request through the existing error pipeline, with sanitized diagnostic failure codes; there is no silent fallback showing partially authorized data.
- `ScreenRegionTagHelper` preserves static child HTML and supplied attributes, then renders only prepared widgets for its screen/region through typed compiled partials. It does no data retrieval or authorization. An unconfigured region remains a container except for empty `instructional`, which is suppressed; conventional views/Pages need not opt in.

Code defaults still require zero layout records. Phase 4 can explicitly replace them with a selected global saved layout; it does not mutate registries or introduce personalization, database-defined routes or deferred loading.

## First cross-module contribution: AR terms and credit

Receivables independently registers `receivables.customer-terms` through `Widgets/Receivables/ReceivablesScreenWidgets.cs`. Its code-defined placement follows customer details in the existing `main` region (SortOrder 100). It depends on `ICustomerContext`, not `CustomerScreenContext`. Neither the customer controller/view nor the Customers widget registration references AR.

The contribution's business read lives in `DERP.Receivables.CustomerTermsInquiry`; only the Razor/DI adapter lives in the Web host. One no-tracking joined SQL read returns the selected shared payment term and the customer credit limit. It avoids loading the entire term catalog or opening a posting/accounting session. `ReadCustomerFinancialSettings` is enforced by both composition and the AR inquiry; it covers that customer's selected term/limit, not a grant to browse the full catalog (`ReadPaymentTerms`). A denied contribution is omitted before loader construction and does not hide customer details. Each widget's normal load/render spans identify its stable key.

The read-only partial shows payment code/description, Prepay versus NetDays timing and the credit limit, and links to the existing customer's Terms and credit tab. PREPAY means full order funding before fulfillment, not Net 0; zero credit is not unlimited. These are defaults for new orders, not a credit-availability calculation or changes to retained order/invoice terms.

Existing migrations already seed PREPAY / zero financial settings on customer creation. The read never inserts or updates them. For a resolved legacy customer lacking a row, it reads the same PREPAY / zero fallback used by the new-order workflow and labels that state. Required term definitions must exist; missing term data fails closed.

This concrete cross-module contribution now uses the Phase 3 read cache and capability gate below. No schema, durable settings, FDD policy changes, new endpoints or reverse business-module dependencies are introduced.

## Phase 3: availability, decisions, read reuse and SQL

### Code-defined UI capabilities

Dru explicitly selected code-first availability rather than new database flags. Owner registration declares a capability and widget metadata requires it:

```csharp
builder.Services.AddCustomerScreenWidgets();
builder.Services.AddReceivablesScreenWidgets(enabled: false); // Explain/omit AR contributions; do not disable AR commands.
```

The default host enables both. `CodeUiFeatures` freezes the explicit `UiFeature` registrations at startup; duplicate/invalid keys fail startup and unknown requirements fail closed. `IUiFeatureAvailability` is the replaceable policy boundary for a future real feature manager. Neither onboarding completion, workspace role, an audit actor nor mere settings presence constitutes enablement. These capabilities govern UI contributions only, independently of business authorization, module installation and API/command availability. There are no new durable policy/configuration keys, so no FDD policy change is introduced.

Module definitions remain registered when their UI capability is disabled so composition can explain the exclusion. Phase 4 first checks layout visibility, definition/region validity and typed configuration, then feature → context → permission → load. Owner defaults and saved layouts must target code-declared regions actually present in the native view.

### Explainable composition

`layout.resolve` measures selection of the code default (`code.default`) or the persisted global default, including its revision probe and optional payload read. `screen.compose` emits a sanitized `composition.decision` event per configured occurrence: Included, FeatureDisabled, ContextMismatch, PermissionDenied or Failed. Records include stable widget/module/region/feature keys and a one-based placement occurrence index. Rendering spans carry that index; render failures override the inspector's corresponding Included outcome to Failed.

The inspector shows this decision list and selected default. Decisions are metadata, never data models or exception messages. At most 128 decision details are retained; total counts/truncation are explicit. Phase 4 additionally explains HiddenByLayout, DefinitionMissing, RegionMismatch and ConfigurationInvalid, with stable persisted placement UUIDs. Deferred loading and user-specific choices remain unimplemented.

### Request-scoped read reuse

`RequestDataLoader` stores completed DTO reads only for the current DI request scope. Keys include the stable query name, typed immutable/equality-based arguments, result type, required permission and resource UUID. Arguments must describe **all** query parameters, including company/user filters if relevant; never use mutable entities or DbContext as keys/results. Principal/database scope must remain fixed for the display request.

Every call, including a hit, independently checks the resource permission before returning cached data. The underlying module inquiry still authorizes its query on a miss. AR uses `receivables.customer-terms` plus the customer UUID; two occurrences load two widget view models but execute only one AR inquiry. A new HTTP request always reads afresh.

Authorization and factories run sequentially behind a request-owned gate, including concurrent callers, so a shared EF context is never accessed concurrently by these factories. Factories must not reenter the same loader (explicitly rejected). Failed/cancelled loads are not cached; caller cancellation propagates. At 128 entries, additional reads proceed uncached and flag capacity rather than failing business work. Hits/misses/capacity are measured, with a `data.read` span per request for data. There is no automatic batching, cross-request/business cache, implicit arbitrary-SQL deduplication or write invalidation model; these screens/widgets are read-only.

### Central EF command observation

`DerpDbContext.OnConfiguring` installs one shared `DerpCommandInterceptor`, covering both DI and explicitly constructed DERP contexts without UI dependencies. Outside an explicit `DbRequestDiagnostics.Begin()` scope it does not fingerprint SQL or start command spans. The Web host opens that observation scope only for an allowed, selected debug capture.

Reader/scalar/nonquery execution, synchronous and asynchronous, produce `DERP.Data` / `db.command` spans and command count, EF execute duration, failure/cancellation and potential-repeat summaries. Counts include execution attempts/retries. Durations cover EF command execution, **not** connection opening, transaction operations, subsequent result streaming, raw Npgsql or pre-screen routing/bootstrap work. These are observed screen-scope EF totals, not claims to count all database/network activity.

Only an opaque process-keyed HMAC of the exact SQL template is retained: no SQL text, parameters, connection strings, values or exception details. Matching templates with different parameter values can be legitimate; potential repeats are diagnostic hints, **not** proof of redundant identical data or permission to cache it. Parameter values are never fingerprinted.

Per observation scope: 256 active command records, 256 template fingerprints, and a 65,536-character SQL hashing limit. Exceeding detail limits marks truncation while business execution continues. Incomplete commands are flagged on request finalization. Root SQL/cache totals are attached to the reserved HTTP span as well as screen execution, so even a one-span trace budget preserves totals; dropped SQL/decision details remain visibly limited.

## Phase 4: saved global layouts

`DERP.UserInterfaceManagement` owns `ui.screen_layouts` and `ui.widget_placements`; migrations/snapshots live in `DERP.Migrations/Migrations/UI`. Apply deployment migrations explicitly using [database migrations](database-migrations.md). Startup never migrates or seeds layouts. Zero layout records works after schema deployment; a database/schema failure is not disguised as missing configuration.

### Selection, configuration and rendering

- `ScreenDefinition` declares code-owned screen/region keys; `WidgetRegistry` freezes them alongside widget definitions. Storage cannot define endpoints, context types, partial paths or executable implementations.
- Multiple named alternatives may exist. Exactly zero or one can be the **global default** for each screen; PostgreSQL enforces uniqueness. Global means database-wide, not environment/company/role/user-specific.
- No selected layout uses code defaults. A selected layout **replaces the entire placement list**, without merging code defaults; an empty list intentionally shows no widgets. Omitted widgets have no configured occurrence. Explicit `IsVisible=false` occurrences produce HiddenByLayout.
- Saved placements have stable UUIDs; repeated widget keys are allowed. Ordering is SortOrder then UUID, including deterministic ties. Default-code ordering remains unchanged.
- Version-1 customer options are `{"showContactDetails":true}`; AR options are `{"showCreditLimit":true}`. Omitted configuration defaults to `{}` and code defaults. Unknown members, wrong types, unsupported versions, unknown definitions/regions and invalid geometry are rejected on writes. These options affect presentation, not financial policy or business permissions.
- Support is capped at 128 placements and 16 KiB/object, depth 8. Configuration never contains business entities, resolved context, DbContext, credentials or arbitrary render paths. Runtime missing definitions, invalid configurations/regions and hidden placements are skipped/explained before loader activation; selected oversized aggregates fail a bounded read rather than silently showing defaults.
- Optional ColumnStart/RowStart are positive, one-based positions; null means automatic placement. ColumnSpan defaults to 12 (maximum 12); RowSpan defaults to 1 (maximum 1000), with end positions bounded by the grid. Validated numeric geometry becomes native CSS Grid, scoped to prepared widget containers. Static Razor content and diagnostic region labels stay outside that grid. Narrow screens stack widgets without requiring JavaScript.

### Atomic management API

All routes use the normal API document envelope and `Cache-Control: no-store`:

| Method/path | Contract |
| --- | --- |
| GET `/api/ui/screens/{screenKey}/layouts?limit=50&offset=0` | Names, UUIDs, selected state and Versions; limit 1–100. Requires ReadScreenLayouts with global resource UUID. |
| GET `/api/ui/layouts/{id:guid}` | Saved layout/configuration and Version; requires ReadScreenLayouts for the layout. |
| PUT `/api/ui/layouts/{id:guid}` | Create/update/full placement replacement, requiring ManageScreenLayouts for the target and any previous default being deselected. |

Get the normal antiforgery cookie/header pair from `GET /api/antiforgery`; send the returned token in `X-CSRF-TOKEN` for PUT. Use a new nonempty layout UUID and null ExpectedVersion to create; use the returned Version as ExpectedVersion for updates. GET output is not the write DTO. Missing/stale expectations on existing layouts return 409; denied operations return 403; invalid input/token returns 400. Unknown write fields (including not-yet-supported scopes) are rejected.

Example PUT body (replace placement UUIDs when creating another layout):

```json
{
  "screenKey": "sales.customers.detail",
  "name": "Compact customer",
  "isDefault": true,
  "expectedVersion": null,
  "placements": [
    {
      "id": "11111111-1111-4111-8111-111111111111",
      "widgetKey": "receivables.customer-terms",
      "regionKey": "main",
      "sortOrder": 0,
      "columnSpan": 6,
      "configurationVersion": 1,
      "configuration": { "showCreditLimit": false }
    },
    {
      "id": "22222222-2222-4222-8222-222222222222",
      "widgetKey": "sales.customer-details",
      "regionKey": "main",
      "sortOrder": 100,
      "columnSpan": 6,
      "configurationVersion": 1,
      "configuration": { "showContactDetails": false }
    }
  ]
}
```

Setting IsDefault=true atomically deselects the prior global default; saving an inactive alternative does not change selection. Setting the current default false restores code fallback if no other default is selected. Per-screen PostgreSQL transaction locks serialize supported writes; optimistic UUID Versions prevent stale updates. Placement IDs cannot move between layouts. All changes roll back together on denial, concurrency or constraint errors. Common audit columns are retained; database triggers generate revisions and modification timestamps/actors, including direct SQL edits. Downgrade refuses to drop populated layout storage.

There is no editor, delete endpoint, assignment system or business-policy/FDD change in this phase. This remains a local learning host with permissive development business authorization, not a production authentication implementation.

### Cache correctness and diagnostics

Each composition request queries the selected UUID/Version **before** accessing the immutable metadata cache. The cache belongs to one host/database data-source lifetime: at most 256 entries, one-minute expiry and an estimated 2 MiB budget; entries over an estimated 64 KiB are not retained. No business models, contexts, feature decisions or authorization results are cached there.

Parent and child INSERT/UPDATE/DELETE, plus placement TRUNCATE, advance the aggregate revision in PostgreSQL. Saves, selection switches, deletion and SQL edits therefore invalidate other hosts on their next revision probe; no distributed invalidation service is required. A concurrent probe/payload mismatch retries up to three times. A cache hit represents the selection at the probe; a later edit is seen on the next probe. Phase 5 must revisit metadata authorization/cache scoping before adding private assignments.

The inspector shows `database.{layout UUID}` or `code.default`, revision, payload-cache hit/miss, stable placement IDs and exclusion reasons. Names/configuration values are not diagnostic tags. Selected-layout metadata survives a one-span trace budget on the reserved root.

For the normal two-widget customer screen: **3 EF commands** with no saved default (customer + selection probe + AR), **4** for a cold saved layout (adds payload), **3** for a warm saved payload. Duplicate AR placements still add a request-read cache hit, not another AR query. Hiding/denying AR removes its read; caching metadata never bypasses widget or underlying read authorization.

## Phase 5 first slice: Work as role overrides

The existing **Work as** picker selects the presentation role. It uses the native antiforgery POST and HttpOnly preference cookie, then returns to the same local screen with query values preserved (and fragment when JavaScript is available). The handler validates the return URL to prevent external redirects. On Open Work only, it updates the explicit role query so it does not override the new cookie. Unsaved document fields are never posted by the role form, but reloading can discard unsaved edits; the picker help states this. This is not login, impersonation, an IAM role or permission. Both native header and composition use the same `WorkspaceRole.Resolve`: known cookie → Sales fallback, with explicit role-query precedence only on Open Work. An arbitrary `?role=accounting` on customer detail does not change its layout.

Effective precedence is **Work as role assignment → global default → code defaults**. No assignment/cleared assignment inherits. An assigned empty layout stays empty, and hidden/denied/disabled widgets do not trigger fallback or merging.

Assignments reference saved shared layouts, including inactive alternatives (`isDefault:false`). They do not clone templates, edit contents or change global-default flags. Assigning the current global layout pins that UUID for the role even if the global default later changes. Editing a shared template affects every role assigned to it. These remain public presentation templates; no private user/company configuration is introduced.

### Concrete customer role views

The Sales adapter registers `sales.customer-open-orders` without changing global/code defaults. Put customer details plus this widget in an inactive saved Sales layout, and details plus `receivables.customer-terms` in an Accounting layout; assign them through the API below. Assignments apply to the customer-detail screen for all customers, while data is always filtered to the resolved customer.

`DERP.Sales.CustomerOpenOrdersInquiry` independently requires `ReadCustomerSalesOrders` for the customer UUID. This grants the minimal order summary (number, date, lifecycle status), not AR settings or an unshipped/unpaid balance. One no-tracking query selects at most 21 rows to display the latest 20 with a more-results hint. Open means not Closed/Cancelled, including drafts, rejected and pending-approval orders. Each number links to its order document. Empty results are explicit; no fake orders are created. The request data loader reauthorizes hits, allowing duplicate placements without duplicate owner queries.

The local Sales/Accounting examples were explicitly configured through the audited API, not seeded automatically. Other roles and global/code defaults are unchanged.

### Assign or clear an override

Use the normal API envelope and the same cookie/`X-CSRF-TOKEN` pair as layout management:

- **GET** `/api/ui/screens/sales.customers.detail/roles/accounting/layout` returns ScreenKey, RoleKey, LayoutId and assignment Version. Null/omitted Version means no existing assignment.
- **PUT** the same path with `{"layoutId":"<saved-layout-uuid>","expectedVersion":null}` creates an assignment.
- For subsequent changes, use the **assignment** Version from GET/PUT as ExpectedVersion, not the template's Version.
- Clear with `{"layoutId":null,"expectedVersion":"<assignment-version>"}`. The retained row/Version prevents a stale client recreating an assignment with null ExpectedVersion. There is no assignment DELETE endpoint.

First save a named alternative with `isDefault:false` using the Phase 4 API above, then assign its UUID. Valid role IDs are the existing catalog: sales, purchasing, planning, warehouse, receivables, payables, accounting and setup. Unknown/case-mismatched roles or screens, missing/wrong-screen target layouts and unknown write members are rejected.

GET requires global ReadScreenLayouts. PUT requires global ManageScreenLayouts and ReadScreenLayouts on the target template. The selected browser role grants neither permission. All widget permissions, feature availability and underlying data authorization still run for every request, including metadata-cache hits.

### Persistence and caching

`ui.role_layout_overrides` retains common audit fields and database-generated UUID Versions. Unique screen/role keys prevent ambiguous selection; a composite FK requires the referenced layout to belong to that screen and restricts deleting templates still in use. Screen/role identity is immutable. Per-screen transaction locks serialize assignment/template writes; stale or racing assignments return 409. Downgrade refuses to drop populated override storage. The migration preserves Phase 4 profiles and seeds no assignments.

The effective role/global selection is probed **on every request in one EF command**, then immutable shared payloads are cached only by layout UUID/Version. Role selection and permission decisions are never cached. Assignment updates, clears, SQL edits/deletes and target-template edits are visible on the next probe in every host. Sharing a public payload across roles does not share selection or authorization.

The inspector and reserved root show WorkspaceRole and LayoutSource (`role`, `global`, `code`), including under a one-span budget. The role-aware probe replaces the earlier global probe, so it does not add another EF command. Real authentication, private assignments and company/user precedence remain separate follow-ups; the customer editor below supplies the first native editing UI.

## Phase 5: customer role layout editor

From customer detail choose the **Edit role layout** gear beside the configurable view label in the footer, or open `/master-data/customers/{id}/layout`. The editor targets the current **Work as** role and clearly states that it affects everyone using that presentation role, across customer-detail screens. It does not edit customer records or grant business permissions.

Native Razor forms support:
- Add/remove repeated widget occurrences; show/hide each placement.
- Move up/down with keyboard-accessible buttons, preserving typed settings while indexes change.
- Width (1–12 columns), row span and optional explicit row/column starts. Mobile rendering continues to stack widgets.
- Customer contact visibility and AR credit-limit visibility through their typed configuration; no arbitrary JSON, partial/type/path editor.
- Save the role layout, cancel without persistence, reload, or **Use global default** (which falls through to code defaults when no global selection exists).

With JavaScript, the native form is progressively enhanced into a visual Summary/Main/Aside canvas. Each box contains the widget name, a move grip and a bottom-right width handle. Pointer capture supports mouse, pen and touch; width snaps to the region's 12-column grid. Dragging reorders or moves to a supported region; unsupported drops and Escape/pointer cancellation do not alter the placement. Moving clears only that occurrence's explicit row/column start, while resizing preserves its other settings. The preview shows widths/order and explicit column starts, not live business data or literal row heights/positions.

Select a box to reveal its original native controls in the settings panel. Grip Up/Down keys reorder, corner Left/Right (or Home/End) keys resize, and ordinary Region/Move/Width controls remain a single-pointer and keyboard alternative. Hidden widgets stay visible as clearly labeled draft boxes. Repeated occurrences keep independent settings. Draft edits never fetch widget data or autosave; Add/Remove still post a draft, and only Save/Reset persist through the existing authorized CAS handlers. Input names, IDs, labels, action indexes and Razor's end-of-form false-checkbox inputs are reindexed together before draft/save posts. Invalid hidden settings are revealed for native validation rather than blocking save invisibly. The sidebar's small accessible SVG region map remains a reminder.

All operations still work without JavaScript using the native form. No UI library, client persistence, new endpoint or schema is needed. The Work as picker returns to the canonical editor GET route even after an Add/Move POST, so changing roles does not replay a form handler. It reloads the new role's editor; the existing unsaved-edit warning still applies.

The page requires ReadCustomer for its route UUID and global ReadScreenLayouts/ManageScreenLayouts on every handler; the customer-detail link is hidden without management permissions. Owner commands independently check management/read/source-template permissions. Editing reads only authorized customer identity and presentation metadata—never widget loaders, business inquiries or their caches. Managers can configure metadata without personally having the underlying widget's data permission; actual rendering still authorizes independently.

**Save is atomic copy-on-write.** `GetRoleLayoutEditState` loads a repeatable-read metadata snapshot. `SaveRoleLayoutEdit` checks the assignment Version and effective source layout UUID/Version under the existing per-screen transaction lock, creates an inactive profile with fresh placement UUIDs, then assigns it to this role in the same transaction. It never edits a global/shared template in place, even when multiple roles reference it. Older alternatives remain retained; automatic cleanup is not implemented. A stale assignment, changed source/global selection, or a Work as change across tabs blocks save rather than silently overwriting. Rollback leaves neither a partial profile nor a partial assignment.

Reset uses the existing assignment CAS and retains its concurrency tombstone. Invalid geometry/settings and stale edits remain in the form for recovery; unsupported widget/region/configuration occurrences are explicitly marked and must be removed or reset, not silently dropped. Disabled feature placements can be retained but cannot be newly added. There is a 128-placement/form-size bound. No schema migration, runtime seeds, private/company assignments, dashboard builder or business-policy/FDD change was added.

## Master record rollout and Screen Management

Vendors, items and warehouses now join customer detail as composed master records. Their module adapters register typed context capabilities, compiled fact widgets, a default Overview view and code-owned `RecordScreenDefinition` navigation/ownership metadata. The widgets project the authorized detached entity already resolved by the controller: no repeat lookup, fabricated quantities or cross-module inquiry loading. Vendor contacts/workflow links, item stocking unit/standard-price/description and warehouse status/origin address are actual stored facts. Existing maintenance and business inquiries remain behind explicit links. Item has no invented active-status field.

The shared `EntityLayoutPageModel` and `_EntityLayoutEditor` serve all four master editors, keeping one implementation of source/assignment CAS, copy-on-write, typed options, antiforgery and role-change protection. `RecordIdentityReader` authorizes an identity-only projection for the editor; it never executes widgets or inquiry services. New screens use EmptyWidgetConfiguration; customer options remain typed/versioned and unchanged. Catalog normalization also rejects a widget whose context capability cannot apply to a declared record screen. No database migration or runtime profile seed is required; each new screen starts from its own code defaults.

**Configuration → Screen Management** (`/ui/screens`) is a read-only catalog, not a centralized assignment editor. The index now discovers all routed Razor pages and MVC screens from action descriptors, grouping aliases and showing declared templates and presentation capability with bounded metadata search/paging. APIs, probes, partials and non-routed views are excluded. Each entry links to `/ui/screens/{screenKey}`; conventional pages have source-derived keys and metadata-only details. Composable detail pages still use WidgetRegistry and contributed record metadata to show owners, route patterns/names, context, regions, tabs, widget features/permissions/configuration versions, default placements, exact saved-layout counts, selected global default, role targets/revisions and bounded saved placement inspection. The all-screen registry does not enroll conventional pages in widget composition. Registration/feature availability is not a claim of business authorization.

The page requires ReadScreenLayouts on every request, including its bounded uncached store catalog read. At most 64 distinct composable screen keys are accepted per layout-store catalog snapshot; this limit does not cap the separate all-screen registry. Index discovery performs no layout-store reads, and composable details request only their own screen's snapshot. Counts/defaults and role bindings use two metadata queries, not widget/business queries. Saved template pages fetch 51 to display 50 plus an honest next-page indication; explicit payload inspection reuses per-layout read authorization, a 129-row guard and same-screen validation. Unknown definitions/payloads return 404, invalid pagination returns 400, and POST is not a management operation. No profile payload, role/permission selection or business model is cached by this catalog. To open an editor, choose a real record from the owning list; no UUID/sample record is manufactured.

## Configurable customer collection

The Razor customer list at `/master-data/customers` is a real role-layout composition (`customers.list`), not a footer override. Its separately authorized `customers.list-results` widget owns the existing bounded customer query, record links, honest counts, empty/invalid states and search-preserving pagination. Hidden widgets do not load customer rows. Search, validation, identity and New customer remain code-controlled.

`CollectionScreenRegistry` declares collection context/ownership without abusing record metadata or manufacturing a record identity. The Razor Page composition filter opts in only registered collection screens; Screen metadata alone does not enroll unrelated Razor pages. Saved placements are context-validated for both record and collection definitions. Screen Management and the footer recognize both catalogs using already prepared metadata.

The gear opens `/ui/screens/customers.list/layout`. This native collection editor uses the existing layout store's role/global/code precedence, atomic copy-on-write, assignment/source version checks, Work as guard, permissions and antiforgery. It supports add/remove/reorder, visibility and grid geometry for compatible empty-configuration collection widgets; it never executes business loaders. Unsupported placements must be removed or reset rather than silently losing configuration. Other lists remain conventional. No schema migration or runtime layout seed is introduced.

## Entity anatomy and code-defined view contributions

The first anatomy rollout covers customer detail, the customer role editor, and the sales-order document; see [UI anatomy](ui-design.md#entity-screen-anatomy). It does not convert every entity screen or add UI schema tables.

- Customer declares the structural region keys and the default Overview tab. Sales registers its own `ScreenTabDefinition` with customer-context capability, UI feature, permission/resource selector and fixed widget placements.
- `ScreenTabRegistry` freezes code registrations and validates unique keys, one default role-layout tab, supported regions and known widgets at startup. `ScreenTabSelector` authorizes applicable tabs and chooses the request view before `ScreenComposer` runs. Unknown/denied/disabled tabs return 404; malformed/repeated tab selections return 400.
- `?tab=overview` (or no tab) uses the existing role/global/code placement list. This preserves the Sales open-orders widget where a role already placed it on Overview; that visible occurrence is legitimately loaded. `?tab=orders` uses only Sales' fixed code placements, does not resolve saved Overview layouts, and never loads AR/other inactive-view widgets. There is no persistent tab layout or merging between views.
- Native GET view links preserve other query values, work without JS, and use aria-current rather than a misleading in-page tablist. Widget availability/authorization and underlying read permissions remain independent of presentation roles.
- The role editor now chooses Main/Aside/Summary where each widget supports them, using the existing RegionKey column. It edits Overview only and never rewrites old placement records during deployment.
- `entity-section` is a reusable presentation helper, not a widget loader or database type. Optional grouping, headings, description, native collapse, section content/actions and explicit empty/loading/error states can be used around fields or widgets. Widgets can also render directly in a region.
- The inspector retains tab.key / TabKey and code.tab.orders selection. A default customer capture now contains three region render spans (summary/main/aside). SQL costs for Overview are unchanged; Orders with no other contributions observes two commands (customer + authorized order summary).
- The sales-order transaction template reuses extracted native line/action/history partials, preserving workflow commands, antiforgery/version IDs and Purchasing's existing shared document wrapper. It does not claim that its single Document view is a new deferred business tab.

Notes/attachments/tasks/activity services, generic entity references, authenticated-role/company/user assignments and broader persisted section/tab editing remain follow-ups, not invented current functionality.

## Try the inspector

With a migrated database and an existing customer:

```bash
DERP_UI_DIAGNOSTICS=true mise run web
```

Open the saved customer editor, follow **View customer details**, then append `?debug` to its URL. A native **Screen inspector** disclosure retrieves the completed request after page load. Reload without the query key to stop collecting/rendering diagnostics for that request, even if the cookie remains.

When the local diagnostic gate is open, the shared header shows a **Trace** toggle and the footer shows a **Grid** toggle. They are independent native GET forms, with active/pressed state taken from the actual request features. Each reload preserves the current path/base, other query flags, repeated filter values and the browser fragment; no JavaScript, preference cookie or new endpoint is required. They are disabled with an explanation on conventional pages without Screen metadata. Rendering the buttons alone does not activate a mode or create a diagnostic session.

Access requires **all** of:

1. Explicit bootstrap/environment opt-in and Development environment.
2. Literal `localhost`, `127.0.0.1` or `[::1]` Host and a real loopback peer (null fails closed).
3. Same-origin/direct navigation browser metadata; cross-site/same-site-but-not-same-origin requests are rejected. Origin, when present, must match scheme/Host/port.
4. A random five-minute Data Protection-protected local diagnostic session cookie, issued only on an allowed screen GET with a `debug` or `grid` query key. It is HttpOnly, SameSite=Strict, Secure on HTTPS.

This is **trusted-local developer authorization**, not ERP authentication. Do not use reverse proxies/forwarded headers to bypass the direct-peer gate. A trace ID alone, audit actor, workspace role or `?debug` is not authority. Future real user authorization can replace the local gate without changing metadata or snapshot contracts.

Debug HTML and retrieval use `Cache-Control: no-store`. No credential/session token is embedded in markup or query strings. The browser only receives the current trace ID and uses same-origin credentials for retrieval. Local session expiry can make a trace unavailable before its retention expires.

## Composition outlines (`?grid`)

Append bare `?grid` to a metadata-bearing screen such as `/master-data/customers/{id}/detail?grid`. It uses the same explicit host opt-in, Development/loopback/origin checks and protected local session as the trace inspector, and is GET-only. A cookie alone never enables outlines on a later request. Grid responses are no-store.

The server renders labeled, theme-aware boundaries for the current **Screen → Region → Widget** hierarchy: the screen key, region names (including empty regions) and rendered widget keys. Native HTML sections without region metadata are not invented as regions. Fields/controls are not yet registered composition elements and are not assigned fabricated identities.

Labels are encoded HTML in normal flow, with distinct border styles/colors, so they do not cover controls. Outlines intentionally add a little spacing for readability. This adds no business reads, new permissions, layout configuration or client framework; denied widgets remain absent and are not advertised by the overlay. Without the flag, the labels/wrapper/stylesheet are not emitted.

`?grid` alone does not collect an in-process trace or load the waterfall script. Use `?grid&debug` to enable both. Existing business authorization remains independent of either diagnostic flag.

## Collection and lifecycle

A host-started/disposed ActivityListener observes `DERP.UserInterfaceManagement`, `DERP.Data` and `Microsoft.AspNetCore`. It snapshots only selected requests, never retains Activity/HttpContext/entities, and does not alter distributed W3C IDs or require an external exporter.

```text
HTTP request
└── screen.execute
    ├── screen.resolve
    ├── context.resolve
    │   └── db.customer.get
    │       └── db.command
    ├── screen.compose
    │   ├── layout.resolve
    │   ├── widget.discover
    │   ├── widget.authorize
    │   └── widget.load
    │       └── data.read
    │           └── db.command
    └── screen.render
        └── region.render
            └── widget.render
```

Middleware after routing supplies execution/identity timing; the controller times resolution/querying; an opt-in MVC result filter times Razor execution, including layout rendering. Composition and widget preparation are sibling activities before rendering; region/widget render activities are nested under Razor rendering. Stable widget/region keys identify the actual spans. Applicability/authorization spans retain their baseline tags; the composition activity also records the structured final per-occurrence decisions described above. Generalized action/field contributions remain deferred; the narrow code-defined entity-tab contribution is described above. Failures/cancellation record safe status/codes, never exception text. The explicit `db.customer.get` span times that query call, **not** SQL command counting or network-only database time.

The ASP.NET request activity begins before screen middleware. Selection reserves its identity, and its stop callback later copies the root snapshot. The collector tracks eligible child starts/stops; the trace becomes completed only after root stop and all tracked children close. Expiration cleans up abandoned requests. Children beyond the bounded span budget are dropped with a truncation flag, rather than creating unbounded outstanding-span state.

Captured ancestors are matched using both trace ID and the actual server-request span, excluding sibling requests. The store never merges traces on client-supplied `traceparent`. Retrieval resolves only captures owned by the local session; multiple captures with the same distributed trace ID in one session fail closed as ambiguous. Session A cannot inspect session B's capture even with the same distributed ID.

Snapshots contain IDs, parent IDs, stable operation names, UTC starts, durations, safe status, allowlisted scalar tags and allowlisted events. Limits: 20 tags and 16 ordinary warning events per span, up to 128 composition decision events, 160 characters per tag string. Raw URLs/query strings, customer/contact data, cookies, baggage, SQL/parameters, credentials, exception messages/stacks and status descriptions are not copied. Unrecognized activity names become `operation` and the request name becomes `HTTP request`.

## Bounds and configuration

No database trace storage, migrations or persistent UI configuration are introduced. Defaults are five-minute retention, 500 active+completed captures, 500 total recorded/reserved spans per capture. Root capacity is reserved; truncation is explicit. Capacity evicts the oldest capture, and expiry applies to pending and complete requests. Periodic cleanup and all accesses use an injected TimeProvider.

Optional **bootstrap** settings (YAML, environment or command line, not DERP.Configuration business settings):

| Setting | Default | Validation |
| --- | --- | --- |
| `DERP_UI_DIAGNOSTICS` | false | explicit host opt-in |
| `UiDiagnostics:Retention` | 00:05:00 | 1 second–1 hour |
| `UiDiagnostics:MaximumTraces` | 500 | 1–5000 |
| `UiDiagnostics:MaximumSpans` | 500 | 1–5000 |

Environment examples use `UiDiagnostics__MaximumTraces`. Invalid bounds fail startup. Instrumentation is compatible with ordinary ActivitySource listeners/exporters; the in-process store is optional local tooling.

## Retrieval contract

`GET /api/_diagnostics/traces/{traceId}` uses MVC and the existing JSON-under-/api convention, rather than the brief's root `/_diagnostics` example. It has no Screen metadata and is not collected.

- 404: gate/session denied, foreign/missing/expired/evicted capture, or ambiguous ID.
- 400: malformed/all-zero trace ID **after** the caller passes access checks.
- 202: owned capture still pending.
- 200: completed immutable JSON snapshot, including truncation indicator.

The client waits for page load, retries 202 at most 20 times (250 ms delay), and aborts after eight seconds or navigation. Other statuses stop polling. No request fan-out. The waterfall uses one shared millisecond ruler and continuous gridlines, with parent-indented rows and rounded bars positioned by actual start/duration. Request, screen and data colors identify categories, not success or performance budgets; errors have a distinct color. Near-zero spans retain a visible marker and exact timing remains available. Fractional .NET timestamps preserve sub-millisecond offsets. Missing parents/truncation remain visible, and descendants extending beyond their root expand the time domain rather than disappearing.

Select a span with a mouse or keyboard to inspect its raw operation name, start offset, duration, status, span/parent IDs and sanitized tags. **Copy summary** copies the trace ID and indented timing summary; clipboard denial has an explicit fallback. The chart scrolls horizontally on small screens instead of breaking the common timeline. Native disclosures, textContent and theme-aware CSS keep the inspector accessible and injection-safe. SQL/cache summaries and a composition-decision section are backed by actual capture data; empty Context tabs and invented metrics are not added to match a mockup.

The inspector displays actual screen/server/context/composition/load/render timing. Widget spans show their stable widget key; selecting them reveals sanitized decision and region tags. The additional EF command and authorized-read cache summaries are measured independently of those operation spans; operation durations must not be confused with SQL command counts. Uncollected or truncated details are explicitly labeled.

## Follow-ups, not implemented

Persisted feature management, company/user or authenticated-role assignments, editors for additional screens, dashboards and deferred loading remain later phases. Public Work as role overrides and the customer role layout editor are implemented above. Phases 1–5's customer layout slice and the entity anatomy pilot are implemented, including global saved layouts/JSONB presentation configuration, code-defined availability, composition decisions, scoped business-read deduplication and EF diagnostics. Add these only around concrete business needs; keep screen identity stable and context authorization separate from personalization. Deferred requests must reconstruct/reauthorize context; add ScreenInstanceId correlation then. Budget warnings, browser timing, metrics and OpenTelemetry export are also follow-ups.

No new Workspace/Surface abstractions, generalized contribution engine, custom controller base, custom routing or database-defined endpoints.

## Verification

```bash
dotnet build derp.slnx
mise run test -- tests/DERP.Web.Tests
mise run test -- tests/DERP.Data.Tests
mise run test -- tests/DERP.Migrations.Tests
node --test tests/DERP.Web.Tests/diagnostics.test.cjs
(cd src/hosts/DERP.Host/ClientApp && npm run test:browser -- --project=platform-ui --project=platform)
```

For browser tests, follow [browser testing](browser-testing.md): select a migrated disposable database with `ConnectionStrings__Derp` and acknowledge it with `DERP_BROWSER_DISPOSABLE=1`. Rendering fixtures run concurrently; persisted-layout edits remain globally serial. For .NET tests, use the repository disposable database runner, not direct legacy-default database tests. Composition tests cover cross-context reuse, deterministic defaults, startup validation, denial/mismatch without loader construction, cancellation/failure diagnostics, static region fallback and typed/encoded partial rendering. Customer HTTP tests verify the full compose → load → Razor → region → widget hierarchy, one entity lookup and independent widget denial. Store/access/listener tests cover bounded concurrency, expiry, root completion, cross-host/session isolation and sanitization. Customer HTTP tests render the compiled MVC view/shared layout and retrieve the completed owned trace; TestServer supplies a loopback peer in test-only middleware rather than weakening production checks. The deterministic Playwright waterfall fixture verifies ruler/bar geometry, keyboard inspection, tiny spans and mobile overflow in both themes at 320/768/1440 pixels, without business data or bypasses in application code.
