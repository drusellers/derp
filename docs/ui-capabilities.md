# UI capability discovery

DERP.UserInterfaceManagement owns the code-defined UI registry graph, navigation metadata, discovery contracts and existing audited layout/workspace storage. The Web host contributes route discovery, link generation, entity context adapters, widgets/compiled views, Tag Helpers, HTTP and MCP transport. The module does not reference DERP.Web or business screen models.

UI capabilities and context capabilities are distinct from [business capabilities](capability-architecture.md). A UI action can explicitly reference an application operation, but a screen or context key is not a business capability ID.

This is **definition inspection**, not an agent, form generator, command dispatcher, permissions system or readiness verifier. Conventional screens remain valid. Most are inventory-only; missing adoption is explicit rather than inferred from a URL.

## Screen key ownership

Explicit screen keys are `const string` contracts declared by the feature providing the UI, not by the shared platform registry or the underlying data model. The current screens are Web-host implementations: `CustomerScreens` lives alongside customer widgets; `VendorScreens`, `ItemScreens` and `WarehouseScreens` alongside master-record widgets; `ProcessScreens` alongside process presentation; and `SettingsScreens` alongside settings pages. Consumers reference these declarations; existing key values remain stable for URLs and saved layouts. Conventional inventory-derived keys do not need constants. Workspace navigation retains references to these contracts, checked against the owning declarations in tests.

`RecordScreenDefinition.EditorRequiresScreenKey` is contributed route metadata: shared record editors require a `screenKey` route value, while the customer-specific editor does not. The platform does not branch on a business screen's identity.

## Vocabulary and ownership

| Name | Meaning |
| --- | --- |
| Registry | Code-owned keyed definitions and registration invariants |
| Definition | A declaration, independent of current rendering |
| Snapshot / Summary | Immutable read result |
| Resolver | Context-dependent navigation, context or layout selection |
| Validator | Validation/normalization, not another registry |
| Store | Authorized persistence boundary |

UI-owned former catalogs are now RecordScreenRegistry, NavigationRegistry, WorkspaceNavigationRegistry and ScreenLayoutValidator. UiCapabilityRegistry aggregates them through UiCapabilityQueries; responses are UiCapabilitySnapshot. FinanceActionRegistry retains existing enum-keyed cash/invoice action-panel presentation copy; those unadopted controls are not advertised as machine-executable semantic actions. Unrelated business ResourceCatalog and module-catalog tooling retain their names.

The former DERP.UI assembly is now DERP.UserInterfaceManagement under `src/platform`. Only mapped entities and UiDbContext retain their `DERP.UI` CLR identities for historical EF compatibility. Schema `ui`, migration IDs/history, stored JSON, layout/workspace IDs, screen keys and operation semantics are unchanged. No data migration or new tables are involved.

## Inventory versus addressability

Four identities serve different purposes:

- Inventory ID: a discovered MVC action or Razor page source identity; aliases are grouped.
- Semantic screen key: an explicit stable navigation contract, not a source-derived promise.
- Composition key: an opt-in registered screen/region/widget host; not every addressable screen is composable.
- Workspace destination ID: a curated navigation entry, often a collection. It may reference a detail screen without being that detail screen's address.

ScreenInventoryProvider discovers ASP.NET destinations; ScreenRegistry merges that inventory with explicit ScreenAddressDefinition registrations. It retains old inventory-derived lookup keys for the adopted settings page. Startup validation rejects duplicate keys and dangling references without reading business or layout storage.

Current semantic addresses:

```json
{ "screen": "settings.sales-posting", "context": {} }
```

```json
{
  "screen": "sales.customers.detail",
  "context": { "customerId": "11111111-1111-4111-8111-111111111111" },
  "tab": "orders"
}
```

The customer ID must identify an actual authorized customer; it is never a fabricated sample. The resolver binds customerId to route id and generates the canonical local URL through LinkGenerator, including PathBase. Tabs use the same feature/capability/permission checks as normal composition. Unknown/extra/duplicate arguments, malformed UUIDs and unavailable screens/tabs are rejected. No arbitrary URL or CLR type is accepted.

CustomerContextAdapter constructs the existing typed CustomerScreenContext using RequestDataLoader. Authorization happens before the query and again on reuse. Only a request-scoped detached entity is reused; no global business cache is added. Normal customer navigation uses this same adapter. A context resolution adds a `data.read` span/cache miss to diagnostics; widget-read checks remain independent. Sales Posting's context is host-scoped: callers cannot choose an environment, and discovery/address resolution does not load accounts/settings.

## Exploring definitions

Settings shows one **User interface management** entry under Presentation. Its `/ui` hub contains screens, templates, widgets, workspace navigation and the **UI capability explorer** at `/ui/capabilities`; child tools are not repeated on Settings. Screen/Widget Management link to the same definitions, schemas and relationships. The explorer filters by kind, module, context, adoption and text, and offers an explicit read-only address check. Its definition listing never renders widget models or reads layout/business records; existing saved-layout inspection remains a separate explicit database-backed management action. Shell navigation retains its existing workspace reader.

`ReadScreenLayouts` permits inspecting definitions even if the inspector cannot execute their business capabilities. Required permissions are shown separately. A concrete address check additionally enforces resource/tab permissions. Availability states are:

- Available: applicable global permission/feature checks passed; not an execution grant.
- Denied / Disabled: the current caller lacks a global requirement or a required feature is disabled.
- NeedsContext: resource-dependent availability has not been evaluated. Never authorize a record by checking Guid.Empty.
- NotDeclared: the definition has not adopted that contract.
- NotImplemented: described future behavior has no execution implementation.

Discovery exposes no customer entities, configuration values, credentials, widget models, delegates or partial-view paths. The current development authorizer remains permissive; these hooks are not production authentication.

## HTTP

- `GET /api/ui/capabilities?kind=widget&context=customer&limit=50&offset=0`
- `GET /api/ui/capabilities/screen/settings.sales-posting`
- `GET /api/ui/capabilities/field/screen:settings.sales-posting:revenue-account`
- `POST /api/ui/capabilities/resolve` with ScreenAddress JSON

All return the existing ApiDocument envelope; snapshot schemaVersion is `1`. Supported kinds are screen, widget, field, action, context, template, region and composition. Limit is 1–100, offset 0–100000, search at most 200 characters, module/context filters at most 120. Context arguments are bounded to 2048 characters and exact declared parameters. Responses use no-store. As with existing HTTP operations, POST requires the antiforgery cookie/header from `/api/antiforgery` (`X-CSRF-TOKEN`) even though resolution writes nothing.

Schemas are generated only from registered DTOs/configuration types using .NET JSON schema support. They describe shape, not all domain validations or current business state. Widget configuration parsing retains its own strict version/size/depth checks. The non-executable transient schema spells out PlacementWrite-equivalent fields to avoid the .NET schema exporter's unsupported optional Undefined JsonElement default.

## MCP

[Documentation → MCP reference](/documentation/mcp) lists the registered tool contracts without running them. The Development-only, loopback-protected `/mcp` endpoint exposes three structured, read-only UI tools on hosts with both the API and UI roles:

- `list_ui_capabilities`: same bounded filters as HTTP.
- `get_ui_capability`: kind and exact key from list results.
- `resolve_ui_address`: `{ "address": { "screen": "settings.sales-posting" } }`.

They call the same query/resolution services and return the same definition/result contracts (without the HTTP envelope). They do not navigate a browser or execute the action definitions. MCP remains absent outside Development; its existing browser/nonloopback protections are unchanged.

## Semantic fields and actions

UiTargetRegistry owns fields/actions independently of rendering. Public target keys are owner-qualified (`screen:settings.sales-posting:revenue-account`); local Razor keys remain readable. A field describes input/display semantics, value kind, requirements and conditional presence. An action distinguishes UI navigation/dialog behavior from an existing business operation. Its input schema is descriptive; no discovery adapter can invoke it.

```razor
<select asp-for="Input.Revenue" derp-field="revenue-account"></select>
<button type="submit" derp-action="settings.sales-posting.save">Save posting accounts</button>
```

Tag Helpers emit encoded screen/field/action identity without replacing IDs, labels, binding or validation. Widget child ViewData carries region/widget/instance scope, distinguishing repeated placements via saved placement ID or request-local code placement index. Definitions do not promise that an element exists in the active DOM: feature flags, tabs, layout visibility and widget configuration still apply. The helpers perform no queries or authorization and introduce no field-level security. Shared account-picker attributes opt out when null/empty; nonempty unknown keys fail clearly.

The pilot describes all five Sales Posting account mappings and their select/create mode/new number/new name controls. Mappings use **account numbers, not UUIDs**. Role types and required flags come from SalesPostingPolicy. ExpectedVersion remains a concurrency requirement, not an editable field. Save remains SalesPostingSettingsOperations.Save, with existing ReadConfiguration/WriteConfiguration and per-new-account CreateAccount checks, atomic account creation/settings, audit, validation and stale-snapshot protection. Saving does not post journals or certify runtime readiness.

Customer details and AR terms expose display identities; edit links are navigation actions. AR terms is not an inline form. Existing customer-details/customer-terms/customer-open-orders widgets declare display-oriented portability with typed context, registered-region and authorization requirements.

## Deferred composition/interactivity

WidgetUsageDefinition distinguishes Display/Input/Action/Composite and conservative NotDeclared defaults, host portability, standalone support and optional form ownership/antiforgery/concurrency/validation/redirect requirements. Contradictory declarations are rejected. Portability does not imply standalone support.

Transient overlay/standalone requests are **contract-only**. The descriptor advertises executionSupported=false, at most 128 placements and 16 KiB per configuration, plus future authorized user/session ownership and bounded expiry requirements. There is no accepting render/preview/store endpoint, session persistence, saved-layout override or interactive widget extraction. Sales Posting remains a conventional form, not a newly invented widget. Guidance runtime, runtime contributions and business-state conditions remain deferred.

## Event workspace adoption

`events.workspace` is the `/administration/events` Razor workspace with the registered `event-workspace` typed context/semantic address. Twelve owner-shared widgets contribute summary/throughput, contract catalog, modules/topology, recent/detail/causal history, subscriptions, deliveries/dead letters and typed entity history. Distinct Razor routes select only their own reads, without query-string page switching; each page renders resource-specific filters. Summary/throughput share an authorized request read. Business models/payloads remain outside definition discovery. Item records implement `IEventEntityContext` and contribute a fixed Event history tab, not a copied query.

Subscription/delivery widgets honestly declare composite submission metadata and their registered action target; each row owns a native confirmed antiforgery form to the existing shared control boundary. UUID/revision/reason checks remain authoritative, and standalone rendering is unsupported. Read-only widgets declare display usage. Scope/resource checks precede metadata totals and payload requires an independent permission. See [Event Management](event-management.md).

## Adopting another capability

1. Reuse an existing owner registry/operation and contribute typed definitions through DI; do not add a parallel catalog.
2. Add an explicit address with a registered context contract/adapter and typed route bindings; never accept an authoritative serialized entity.
3. Register fields/actions before adding Razor identities; describe actual permissions, value kinds and conditional presence.
4. Declare interaction/portability honestly; keep unsupported paths explicit.
5. Add invariant, restrictive-authorizer, semantic markup and API/MCP parity tests. Keep static discovery database-independent and preserve business write boundaries.
