# LLM management

## Context
- Promote LLM configuration into a first-class management capability: approved models per provider, catalog pricing/capabilities, and reusable System One/System Two configurations.
- Existing `DERP.Llm` supports OpenAI, Kimi and Jev, one configured model per connection, protected credentials, and explicit paid diagnostics.
- `LlmModelCatalog` already downloads models.dev, but keeps only provider/model names in process memory for six hours. No durable catalog, prices, approval policy, profiles, or general inference runtime exists.

## Confirmed requirements
- System One is the frontline orchestrator; System Two entries are specialists it may delegate to later.
- This increment manages configuration and resolves validated profiles only; no general inference or delegation runtime.
- Multiple named environment-scoped profiles; one default profile provides the default System One.
- Each profile has one System One and multiple allowed System Two model/effort combinations. The same model may occupy both roles.

## Approach

### Ownership and scope
- Extend `DERP.Llm`; add an EF context and module-owned tables in PostgreSQL schema `llm`. Keep the catalog shared across environments; approvals, profiles and default-profile selection are explicitly environment-scoped, with no implicit cross-environment inheritance.
- Retain supported connections `openai`, `kimi`, `jev`. Importing a catalog provider does not enable its adapter. Existing endpoint/key configuration stays in `DERP.Configuration`; no duplicate credential store. Preserve environment/CLI override precedence and explain saved-vs-effective connection state.
- Approvals bind to a connection's normalized API root as well as provider and exact model ID. An endpoint change invalidates the binding until explicitly reviewed; host overrides must not silently redirect an approved profile to another endpoint.

### Durable catalog and refresh
- Persist catalog providers/models, typed commonly used metadata, full bounded source metadata (JSONB), source URL/content hash, last successful refresh and attempt status. Stable identity is `(catalog provider ID, exact model ID)`; native provider IDs may already contain slashes and must not be split heuristically.
- Keep prices provider-specific. Expose decimal input/output/cache-read/cache-write rates with explicit currency/unit from documented source semantics; models.dev token rates are USD per million tokens (verify against upstream schema/docs during implementation). Preserve tiers and additional pricing dimensions verbatim; flag non-flat prices instead of pretending base prices are complete. Unknown is not free. Rates are catalog estimates, not account invoices or actual usage charges.
- Capture context/input/output limits, modalities, reasoning and effort options, tool calls, structured output, temperature support, release/update dates and status. Preserve absent vs false. Only text-output models are offered for these profiles; the catalog can retain other models for inspection.
- `derp llm catalog refresh` explicitly fetches models.dev and atomically publishes a validated snapshot; `derp llm catalog status` reports freshness/counts/last failure. Reuse CLI `--connection`, `--actor`, `--json`, cancellation and exit-code conventions. Refresh requires an actor; status is read-only. No approval/profile CLI in this increment.
- Download/parse outside the database transaction. Keep timeout, size bound and fixed public URL; no credentials/connection details go upstream. Serialize refresh publication across processes so a delayed request cannot overwrite a newer snapshot. Repeated identical content is a no-op for model metadata. Failed/empty/malformed/oversized downloads preserve the last good snapshot and return failure, not false success; cancellation leaves data intact.
- Retain disappeared catalog entries with an unavailable marker instead of deleting referenced identities. Refresh never grants/revokes approvals or overwrites manual overrides. Web reads persisted data only, with no hidden download or provider call. CLI refresh is the refresh mechanism for this increment; no scheduler.

### Approved models and custom metadata
- Store environment/provider/endpoint/model approval records with stable UUIDs, audit actor/timestamps and optimistic versions. Multiple models can be approved for each provider. Retain revoked records; no hard-delete of referenced selections.
- Catalog-to-connection mapping must be explicit and endpoint-compatible. Reuse current OpenAI mapping and API-root matching for Moonshot/Jev; never match a router model by nickname or transplant a price from another serving provider.
- Allow explicit custom models absent from models.dev, including Jev: exact model ID, manual capability/effort declarations and optional manual prices. Show field provenance (`catalog`, `manual override`, `unknown`), with an explicit reset-to-catalog action. Validate bounded strings, nonnegative decimal prices and supported effort values. Manual declarations are operator claims, not verified account access.
- Catalog disappearance/deprecation produces a warning, not automatic revocation. Capability changes are revalidated during profile resolution. Revocation or incompatible endpoint/capability changes leave profiles visible but invalid and block resolution; never silently substitute a model.

### Named profiles and resolution
- Tables: `profiles`, `profile_entries` and `environment_defaults`, referencing approved-model UUIDs. Profiles have unique normalized names per environment, stable UUIDs, version/audit data and active state. One environment-default row optionally points at an active profile in the same environment; that profile's System One is the default System One. No second competing default-model setting.
- Each active profile has exactly one System One selection and zero or more explicitly named System Two entries. Allow a System-One-only profile. A System Two entry chooses one approved model and one explicit effort or provider-default effort; multiple entries may reuse the same model with different efforts (`openai/sol5-low`, `openai/sol5-high`). The same model may also be System One.
- Effort is optional and per entry, not an intrinsic role. Preserve source-supported labels rather than imposing a universal low/high enum. Explicit efforts must be in the effective catalog/manual effort allowlist; `reasoning=true` alone is insufficient evidence. Omitted effort means provider default, not an invented `medium` value. Future callers may only select configured entries, not arbitrary effort strings.
- Public typed contracts express the requested shape without adding a string-expression parser or an inference engine. Illustrative API: `Resolve(environment, profileName?) -> { SystemOne, SystemTwo[] }`; omitted name selects the environment default. Each result contains exact provider/model ID, endpoint identity, effort, capability/price provenance and policy version; never keys. `jev` alone is not a model: the UI must select an approved Jev model.
- Resolve using a consistent database snapshot and validate current approval, profile state, endpoint binding and requested capabilities/efforts. Return structured actionable failures for absent defaults, inactive/revoked selections or invalid efforts. Missing credentials are reported separately from policy validity; no paid readiness inference. No network access, routing, fallback, token billing ledger or actual delegation.
- Use same-environment foreign-key/operation checks, unique constraints for profile names/entry aliases and one-System-One enforcement. Atomic saves, expected versions and bounded serializable retries protect default switching and concurrent revocation/profile edits. No-op saves preserve versions. Revalidate at resolution; resolution is not an indefinite authorization token for a future executor.

### Management application
- Per Dru's execution-time update, nest **LLM management** under **Setup** with overview/provider/model/profile subitems. Add `/llm` overview, `/llm/providers`, `/llm/models`, `/llm/profiles` plus profile details/edit routes. Overview shows actual saved defaults, invalid profiles and catalog freshness, not invented usage metrics.
- Providers: existing connection/key editing, endpoint-bound approvals and explicit diagnostics. Models: searchable/paged provider catalog, price/capability/provenance detail, approve/revoke, custom model and manual overrides. Profiles: System One selector, multiple named System Two model/effort entries, validation and explicit default selection.
- Extend paid diagnostics to select an approved saved model explicitly rather than a provider's obsolete single-model field. Submit provider/model identity and expected snapshot only; resolve saved connection/model inside the authorized boundary. Preserve one bounded request, no retries, sanitized results and current SSRF protections. Saving/approving/resolving never calls inference.
- Existing `/settings/llm` GET redirects to `/llm/providers`; remove obsolete single-model/default-provider controls from the active editor. Do not redirect an old POST into a new mutation: reject with a reload message and retain antiforgery coverage.
- Reuse Razor/native CSS patterns, read/write page helpers, no-store handling, separate test forms and error-time key scrubbing. Add explicit read/manage/catalog-refresh permission checks; retain existing configuration permissions for connection secrets and `TestLlmConnection` for billable diagnostics. Current permissive development authorizer remains a development limitation, not production authentication.

### Compatibility and FDD
- Leave historical `Llm:DefaultProvider` and `Llm:Providers:*:Model` values intact but mark them legacy/non-authoritative for profiles. Never auto-approve or create a default from them. Show legacy values as suggested candidates requiring explicit review; legacy diagnostics are replaced by approved-model diagnostics.
- Keep base URLs/API keys and their inheritance/blank-preserves/explicit-clear behavior intact. Introduce a connection-only save contract; the old settings saver must not remain a bypass that writes profiles or changes their policy.
- Add version 3 of `llm-configuration`; preserve immutable v1/v2 definitions and historical mappings. New questions record System One/System Two intended use, approval ownership, custom capability/price review and desired default-profile intent using stable decision-only bindings/options (reuse reviewed notes where suitable). Mapping notes explicitly say these answers do not approve models, create profiles or set a runtime default; link to management for those authorized operations. No model IDs, credentials or executable selections are inferred from essays, and FDD apply makes no network call. Update legacy wording to distinguish old provider preference from current profile policy without rewriting old source definitions.

## Files to modify
- `src/platform/DERP.Llm/LlmModelCatalog.cs`, `LlmOptions.cs`, `LlmSettingsOperations.cs`, `README.md`; new catalog DTO/import/persistence, approval/profile operations, resolver, connection contracts and registration files in the same module.
- `src/platform/DERP.Llm/DERP.Llm.csproj` as needed for explicit data/EF dependencies.
- `src/hosts/DERP.Migrations/ModuleContexts.cs`, `DERP.Migrations.csproj`, new `Migrations/Llm/` migration/snapshot, migration README.
- `src/hosts/DERP.Web/Program.cs`, new `Pages/Llm/` Razor slices, `Pages/Settings/Llm.cshtml[.cs]`, `Pages/Shared/_Navigation.cshtml`, `Pages/Index.cshtml`.
- `src/hosts/DERP.CLI/LlmCommands.cs` (new), `CliApp.cs`, `DERP.CLI.csproj`, `README.md`.
- `src/business-configuration/DERP.FunctionalDesign/Definitions/llm-configuration-v3.md` (new), `DesignPlanning.cs` and definition registration/tests as required for versioned decision-only bindings.
- `tests/DERP.Web.Tests/Llm*Tests.cs`, new focused catalog/persistence/profile tests, `tests/DERP.CLI.Tests/` LLM command tests and existing migration/FDD test suites.
- `docs/web-routes.md`, `docs/settings-screens.md`, `docs/database-migrations.md` and new `docs/llm-management.md` for ownership, compatibility and operational workflow.

## Reuse
- `src/platform/DERP.Llm/LlmModelCatalog.cs`: fixed models.dev URL, bounded downloads, provider/API-root mapping; refactor the in-memory cache rather than keep parallel caches.
- `src/platform/DERP.Llm/LlmSettingsOperations.cs`: scoped configuration reads, secret-status DTOs, expected snapshots, authorized saves, serializable retry and no-op persistence patterns.
- `LlmHealthCheck.cs` and `LlmHttpTransport.cs`: bounded paid diagnostics and destination security; not a general inference engine.
- `DERP.Data.DerpDbContext`, `AuditingSaveChangesInterceptor`, existing entity configurations and `LocationsDbContext` for schema/audit/concurrency/retention patterns.
- `src/hosts/DERP.CLI/CliApp.cs`: `BindHost`, `CommandResult`, output and exit-code conventions.
- `src/hosts/DERP.Migrations/ModuleContexts.cs`: standalone factories, per-schema history and ordered migration registration.
- Existing `WritePageModel`, navigation/CSS tokens and `LlmHttpTestHandler`/connectivity/settings tests.
- `DesignDocuments` and `DesignBindings`: stable versioned questions, reviewed non-executable decisions and preserved historic definitions.

## Steps
- [x] Add module-owned `llm` persistence, constraints, DI and standalone migration context; verify offline migration generation.
- [x] Expand models.dev parsing and add atomic durable refresh/status, metadata provenance and fixtures including tiers/unknown fields.
- [x] Add environment-scoped approvals, custom metadata/price overrides and endpoint binding with audited concurrency-safe operations.
- [x] Add profile/default operations and pure-network-free typed resolution with structured validation results.
- [x] Refactor connection maintenance and diagnostics away from legacy single-model selection without moving or exposing secrets.
- [x] Add `llm catalog refresh|status` to the existing CLI using shared operations.
- [x] Build dedicated management routes/navigation and compatibility redirect; implement approval/custom-model/profile workflows.
- [x] Add FDD v3 decision questions/mapping notes, retain v1/v2 and document legacy migration by explicit operator review.
- [x] Complete automated and manual checks below; update module/CLI/UI/migration documentation.

## Verification
- Build with `dotnet build derp.slnx`; run focused Web, CLI, FDD and migration suites, then broader solution tests when practical. All external requests mocked; PostgreSQL tests use disposable databases only.
- Catalog: exact provider-specific IDs and endpoint matching, flat/cache/tiered/missing/zero prices, effort variants, absent capabilities, nontext filtering, unknown metadata, malformed/empty/oversized downloads, cancellation, unchanged content, cross-process refresh races and preservation of last good data/local approvals/overrides. Fetch live catalog only for read-only exploratory validation, not automated tests.
- Persistence: clean migration and upgrade preserving existing connection secrets/settings; idempotent migration scripts; environment isolation, FKs/uniqueness, stale saves, no-op versions and atomic default switching.
- Profiles: multiple approved models/provider, both roles using one model, System-One-only set, multiple System Two entries using one model at low/high effort, unsupported effort rejection, no default, revoked approval, endpoint change/host override, deactivation and missing credentials. Confirm no silent fallback or cross-environment selection and no network/key leakage on resolution.
- Web: independent permission denials, antiforgery on every write/test, saved-vs-unsaved diagnostic targeting, key-preserve/clear/inheritance and redaction after validation/concurrency failures. Check deep links, paged catalog, keyboard/no-JavaScript editing, narrow-screen layouts and light/dark themes.
- CLI: missing connection/actor, JSON/human status output, refresh failure nonzero exit, cancellation, identical-content refresh and subsequent web reads seeing the committed catalog without restarting the host.
- FDD: v1/v2 still render and retain old mappings; v3 uses known typed decision bindings and no profile/default/approval mutation, secret export or billable calls.
- End-to-end: CLI refresh → view catalog in management → approve two provider models plus a custom Jev model → create named profile with Jev System One and low/high System Two entries → set default → resolve → revoke a referenced model → retained profile becomes visibly invalid and resolution is blocked.

## Execution results
- Implemented all nine steps; navigation follows Dru's update: Setup → LLM management with subitems.
- Solution build passes (one existing nullable warning in `StatusBarTests.cs`). Focused LLM Web tests: 75 passed; CLI LLM tests: 5 passed; FDD suite: 42 passed; migration suite: 3 passed. Idempotent migration SQL generated offline.
- Browser check passed for all six management routes at 320/390/768/1440px, light/dark, with JavaScript disabled. HTTP tests exercise custom approval, low/high profile entries, default selection and explicit paid-test targeting using mocks.
- Manual public-catalog CLI smoke test imported 232 providers and 9,141 models and read status from a second process, using a disposable database that was dropped afterward. No inference calls were made.
- Broader solution test run reported four failures outside LLM: customer-address autofill source check and three planning-page HTTP checks against missing test setup. These unrelated files were not changed to suppress failures.
- Existing application database has not been migrated or seeded. Apply deployment migrations explicitly before opening management; legacy selections still require explicit review/approval/default selection.

## Catalog discoveries
- Live `https://models.dev/api.json` includes cost input/output/cache-read/cache-write, tiered pricing, context/output limits, modalities, tool calls, structured output, reasoning and explicit `reasoning_options` effort values, release/update dates and deprecation status.
- Retain complete metadata alongside typed commonly queried fields; do not flatten tiered/experimental prices into misleading single rates. Missing values are unknown, not zero. Never infer a role or supported effort from a model name.
- Existing CLI `CliApp.BindHost` enforces explicit connection, audit actor for writes, structured output and exit codes; migrations are registered centrally in `ModuleContexts`.

## Decisions resolved
- Keep only OpenAI/Kimi/Jev connection adapters now.
- Custom model approval supports manually declared capabilities/efforts and optional price overrides with provenance.
- CLI scope is catalog refresh/status; manage approvals/profiles in the application.
- Revocation retains referenced profiles but invalidates them and blocks resolution; no silent replacement.
