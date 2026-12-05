# ERP onboarding system

## Context
- Add persistent, modular company onboarding: discovery, requirements, decisions, configuration references and verification.
- Repository is an existing .NET modular ERP with PostgreSQL, shared contracts in `DERP.Abstractions`, module-owned contexts and centralized migrations.
- Existing `DERP.FunctionalDesign` already owns versioned configuration interviews and immutable application receipts. Onboarding must complement it, not duplicate configuration application.
- Current host uses explicitly permissive development identity; company-level isolation needs inspection before deciding integration.

## Approach
- Add focused onboarding contracts, domain/persistence and application services targeting existing .NET 10, EF Core/Npgsql and PostgreSQL 18; modules retain ownership of operational settings.
- Snapshot contributed definitions on initialization; retain append-only history and cross-module discovery.
- Confirmed: complement FDD; include HTTP API and Razor Pages UI in the first delivery.
- Confirmed: company-scoped authorization/reference adapters, without retrofitting ERP operational tables for multi-tenancy. No existing CompanyId/company master was found in `src`; unknown company/reference ownership must fail closed.
- FDD interviews are environment-scoped, not company-scoped. Explicit company association is required before onboarding can link one safely; do not infer ownership from an interview UUID.
- Existing `FunctionalDesignDbContext` guards workflow writes and immutable receipts. Reuse the pattern, not its domain tables or hardcoded configuration bindings.
- Confirmed: explicit local database-to-company binding for GL/FDD adapters; explicit verification before required-item completion; required items cannot be skipped; attachments are metadata/storage contracts only, without uploads.
- `DerpDbContext` already discovers `IEntityTypeConfiguration<T>` and applies audit/concurrency conventions. GL registration is `AddDerpGl`; API and Razor adapters already share operation services, error handling and stable command/version fields.
- Use existing NUnit/PostgreSQL migration fixtures and isolated `mise run test` wrappers. No code, build outputs, installations or database changes during planning.

### Contracts and module registration
- Add dependency-light contracts under `DERP.Abstractions.Onboarding`: `IOnboardingContributor` with the requested `ModuleId`/`GetSections()` shape, immutable section/item definitions, known enums, typed commands/results and `IOnboardingService`.
- Define stable section/item identifiers and positive versions, ordering, requiredness, typed answer metadata (text, boolean, number, single/multiple choice), dependency IDs and optional reference requirement. Keep flexible entry payloads as bounded JSON, not arbitrary executable schemas.
- Implement a catalog over `IEnumerable<IOnboardingContributor>`. Validate duplicates, invalid versions, missing dependencies, cycles, invalid answer options and unsupported metadata before creating any rows. Dependencies may cross modules. Deterministic ordering and a canonical snapshot hash identify the exact catalog used.
- Register contributors explicitly through DI, not assembly scanning. GL depends only on abstractions; onboarding never references GL or FDD implementation projects. Reads and updates of existing instances use their stored snapshots even if a contributor is changed or removed.

### Domain and persistence
- Add `DERP.Onboarding` under `src/configuration-data`, with a `DerpDbContext` subclass and separate `IEntityTypeConfiguration<T>` mappings in schema `onboarding`.
- Store the requested `onboarding`, `onboarding_item`, `onboarding_entry`, `onboarding_attachment` tables. Add `onboarding_item_dependency`, `onboarding_operation` for atomic command receipts/idempotency, and `local_company_binding` for the explicit local-host association. These support onboarding, not a generic workflow engine.
- Root: requested company/status/timestamps, immutable definition-catalog snapshot/hash (including section titles/order/versions), audit actor and concurrency `Version`. Start immediately sets InProgress/StartedAt. Allow only one nonterminal initial onboarding per company using a partial unique index; start with another command while active returns a conflict with the existing instance identity. Terminal history is retained; a subsequent explicit start may create a new instance.
- Items: requested fields plus section identity, requiredness, order, answer/reference requirements, immutable definition snapshot/hash, concurrency version, optional source discovery entry and optional current workflow stage. Store definition identity/version for both contributed and promoted items; promoted items use a distinct instance-local stable definition ID/version 1 with their own snapshot.
- Entries: immutable typed envelopes for Note/Answer/Decision/StatusChange, bounded JSONB content, target ModuleId, optional contributing module metadata, source/superseded entry references, author from `ICurrentActor`, timestamp and deterministic database-generated sequence. Stage/intent metadata distinguishes discovery/requirement/decision/configuration/verification without conflating stage with item status. Correct answers/decisions by appending superseding entries, not rewriting. Derive current answers/decisions from their sequence; preserve full history.
- Attachments: immutable requested metadata, creation audit and optional validated size/checksum. Files stay outside PostgreSQL. A storage contract must attest the company/entry/object association before metadata registration; default adapter denies, and no upload/download endpoint or provider is added.
- Use composite keys/FKs to ensure item-entry references, dependencies, promotion origins, superseded entries and attachments belong to the same company/onboarding (and same item where applicable). Nullable ItemId permits independent notes. Restrictive deletion, enum/check constraints, nonempty bounded values, unique contributed-definition IDs per instance and indexes on company/status, onboarding/module/status, entry item/sequence and entry attachment identity.
- EF guards restrict writes to the service, prevent history UPDATE/DELETE and freeze definition/scope fields. Deployment triggers also reject history UPDATE/DELETE/TRUNCATE, deletion of retained roots/items and changes to snapshot/identity/binding fields. Direct SQL inserts still bypass application permissions/verification; document that boundary and do not expose generic CRUD.

### Company authorization and operational references
- Require a company-aware authorization contract for every read/write, in addition to resource-specific permission checks through `IOperationAuthorizer`. Authorize before returning existence, counts, history, attachments or retry results; verify each requested child belongs to the route company/root. Never trust submitted AuthorId or treat AssignedTo as a grant of access.
- The core has no permissive authorization/reference defaults. Use typed reference envelopes (`ModuleId`, entity kind, stable ID; optional retained label/version) persisted as JSONB. Dispatch only to registered module/host reference validators; reject missing/ambiguous validators, unknown types, inaccessible records and cross-company ownership. Revalidate references when linking and verifying; preserve the version/label actually checked.
- Local Web adapter takes an explicit bootstrap company UUID (`DERP_ONBOARDING_COMPANY_ID`). First authorized start atomically pins it in immutable singleton `local_company_binding`; missing configuration or mismatch with an existing binding blocks onboarding writes/reference validation. No silent UUID generation, rebinding, startup seeding or broad company-master changes. UI shows the bound UUID as diagnostic identity, not a fabricated company name.
- Local GL and FDD adapters may attest ownership only for that binding, then use their owners' read services/permissions. GL reference checks never mutate GL; FDD links to existing interviews or application receipts without creating/applying them or claiming DatabaseConfigured means runtime readiness. Other companies/types fail closed. This remains a local dev/test integration, not production IAM or multi-tenant ERP certification.
- Source module metadata is provenance, not a security principal. Cross-module contributions require write access to the target company/module; users may intentionally select a target module. Never infer permissions from a supplied source ModuleId.

### Application service and workflow rules
- Implement explicit async methods for definitions/start/list/detail/progress, append answer/note/decision, promote discovery, assign item, link configuration, change nonterminal status, verify item, complete/cancel onboarding, and register attachment metadata. Keep adapters thin; all invariants apply equally to modules, HTTP and Razor.
- Every mutation takes a stable command UUID and expected aggregate version (except creation); serialize root mutations within a transaction so completion cannot race promotion/status changes. Receipts retain canonical request fingerprint, actor, resulting IDs/versions, before/after state and decision evaluation. Retry with identical command/request/actor returns the original result after reauthorization; incompatible reuse conflicts. Retry only transient PostgreSQL serialization/deadlock races with fresh contexts and a bounded policy; never retry validation or stale user versions automatically.
- Record state changes, assignment, reference changes, promotions, verification and cancellation with reasons/evidence atomically with current-state updates and the receipt. Failed history insertion rolls everything back. Use shared versioned `DecisionGraph`/`OperationPreview` contracts for lifecycle gates; retained evaluations identify the exact graph version. No configurable workflow designer or graph-renderer expansion.
- Starting/resuming never re-aggregates definitions into an existing instance. No automatic definition upgrades or resynchronization; future migration is explicit and out of scope.
- Promote a discovery Note exactly once into an actionable item in a snapshotted module section. Require title/kind/requiredness/rationale, retain the origin entry and append promotion evidence in one transaction. The unique origin constraint plus command receipt prevents duplicate tasks. New discoveries can exist without an item. No automatic tasks/configuration inferred from prose.
- Use the requested item status enum. Nonterminal edits can move NotStarted/InProgress/NeedsReview; only `VerifyItem` can set Completed. Verification requires permission, rationale, valid required answer/decision, all dependencies Completed and any snapshotted required reference validated. Questions and decisions need explicit verification too; a reference is not required for a documentary decision unless its definition says so.
- Required items cannot be Skipped. Optional skips require a reason and do not satisfy a dependency. Reopen completed/skipped items explicitly with a reason while the root is active; refuse reopening a prerequisite until completed dependents have been reopened in reverse dependency order. Editing a completed item's answer/reference requires reopening first. No edits after root completion/cancellation.
- Completion is explicit: all required items Completed, with verification evidence; zero-required onboarding is eligible but never automatically completed. Report required and optional counts separately, including skipped/blocked counts, so optional skips cannot inflate required progress. Completion means the recorded setup was verified then, not perpetual operational readiness. Completed/cancelled roots remain read-only; new work uses another explicit onboarding instance.
- Discovery → Requirement → Decision → Configuration → Verification is a documented progression supported by entries, promoted items, configuration links and verification evidence, not a mandatory five-state generic engine.

### GL example, API and UI
- Add `GeneralLedgerOnboarding` and a small GL discovery recorder using only `IOnboardingService`. Demonstrate GL-origin discovery targeted to GL and another registered module in tests. Register via an explicit `AddGeneralLedgerOnboarding` extension.
- Include `gl.fiscal-year`, `gl.chart-of-accounts` and `gl.revenue-policy`. Fiscal-year setup is documentary in this repository: no fiscal-period entity/route is invented. Require a verified chart-of-accounts task and document what existing-account evidence proves (not chart-wide business correctness). Revenue policy is a retained decision, not executable accounting policy.
- Add `/api/companies/{companyId}/onboarding`: bounded definitions/list/progress reads; start; instance detail/history/items; entry, promotion, assignment, status, reference, verification, completion and cancellation commands; advisory operation preview. All child routes include instance identity; history/items use bounded paging and stable ordering. Attachment metadata has a service boundary only, not a public arbitrary-object-key API.
- Reuse `OperationHttpFilter`, `ApiDocument<T>`, antiforgery and established error/status conventions. Unknown IDs return nondisclosing errors after company authorization; stale versions/command reuse return conflicts. Reject unbounded JSON/text, unknown enum values and invalid typed answers. No delete/PUT-history routes.
- Add Razor Pages `/onboarding`, `/onboarding/{id}`, `/onboarding/{id}/items/{itemId}` with company scope supplied/validated by the local binding. Index supports explicit start/resume and module progress; detail shows snapshotted sections, required blockers and paged discovery/history; item page supports answers, decisions, assignment, promotion/reference/status forms and explicit verification.
- Give each form its own command UUID/version and antiforgery protection, retain invalid submitted values and use post/redirect/get on success. Show immutable history, actual dependency blockers and truthful GL/FDD owner links. No secrets, raw HTML execution or invented entity destinations; normal Razor encoding for prose/labels. Add Setup navigation, use existing CSS tokens, accessible native forms and no-JavaScript paths. Do not add a frontend framework, uploads, CLI/MCP endpoints or Open Work integration in this slice.

## Files to modify
- New `src/platform/DERP.Abstractions/Onboarding/{Definitions,Contracts,Authorization,References,Attachments}.cs`.
- New `src/business-configuration/DERP.Onboarding/DERP.Onboarding.csproj`, `Domain/*`, `EntityFramework/{OnboardingDbContext,OnboardingModelConfiguration,OnboardingServiceCollectionExtensions}.cs`, `OnboardingCatalog.cs`, `OnboardingService.cs`, `OnboardingQueries.cs`, `OnboardingGraphs.cs`, `README.md`.
- New `src/subsystems/fms/DERP.GL/Onboarding/{GeneralLedgerOnboarding,GeneralLedgerDiscoveryRecorder,GeneralLedgerOnboardingExtensions}.cs`.
- New `src/hosts/DERP.Web/Onboarding/{LocalCompanyBinding,LocalOnboardingAuthorizer,GlOnboardingReferences,FunctionalDesignOnboardingReferences}.cs`, `Api/OnboardingApiEndpoints.cs`, `Pages/Onboarding/{Index,Details,Item}.cshtml` and page models.
- Modify `src/hosts/DERP.Web/{Program.cs,DERP.Web.csproj}`, `Pages/Shared/_Navigation.cshtml`; extend existing CSS only if needed.
- Modify `src/hosts/DERP.Migrations/{ModuleContexts.cs,DERP.Migrations.csproj}`; new onboarding initial migration/designer/snapshot under its existing `Migrations/` layout, including retention triggers.
- New `tests/DERP.Onboarding.Tests/` project with catalog/domain/service/PostgreSQL tests; new `tests/DERP.Web.Tests/OnboardingWebTests.cs`; extend `tests/DERP.Migrations.Tests/MigrationTests.cs` table/schema expectations and add onboarding retention tests.
- Modify `derp.slnx`, `src/README.md`, `src/business-configuration/README.md`, `README.md`, `docs/{glossary,web-routes,database-migrations,functional-design}.md`; add `docs/onboarding.md`. Document the bootstrap binding in the Web README rather than inventing ordinary business settings/FDD questions.

## Reuse
- `src/platform/DERP.Data/EntityFramework/{DerpDbContext,DerpModelBuilderExtensions,DerpDataServiceCollectionExtensions}.cs`: EF configuration discovery, PostgreSQL registration, shared audit/concurrency conventions.
- `src/platform/DERP.Data/Auditing/AuditingSaveChangesInterceptor.cs`, `Abstractions/IAuditedEntities.cs`: actor/time/version stamping; do not soft-delete historical onboarding records.
- `src/platform/DERP.Abstractions/BusinessOperations.cs`: `IOperationAuthorizer`, `DecisionGraph`, `DecisionEvaluation`, `OperationPreview`; `Identity/` actor contracts.
- `src/business-configuration/DERP.FunctionalDesign/{FunctionalDesignOperations,FunctionalDesignDbContext,DesignSession}.cs`: established snapshot, authorized transaction/retry/receipt and guarded-write patterns, without referencing implementation from core or reusing configuration bindings.
- `src/hosts/DERP.Web/Api/PlanningApiEndpoints.cs`: `OperationHttpFilter`; `Pages/WritePageModel.cs`, `Pages/FunctionalDesign/*`: existing errors, antiforgery, command/version forms and adapter conventions.
- `src/hosts/DERP.Migrations/ModuleContexts.cs`, `tests/DERP.Migrations.Tests/MigrationTests.cs`: per-schema migrations and all-module model/SQL verification.
- `tests/DERP.FunctionalDesign.Tests/FunctionalDesignOperationsTests.cs`, `tests/DERP.Web.Tests/FunctionalDesignWebTests.cs`: GUID-isolated migrated databases, actor/authorizer fakes, HTTP form/antiforgery helpers.
- `docs/decision-graphs.md`, `docs/ui-design.md`, `voice.md`: explainable verbs, canonical owner links, Razor/native CSS and precise instructional copy.

## Steps
- [x] Resolve company isolation, FDD relationship, UI/API scope, verification and attachment expectations.
- [x] Inspect existing persistence, authorization, migrations, UI and test patterns.
- [x] Add shared definitions/service/adapter contracts and catalog validation tests.
- [x] Implement domain invariants, snapshotted dependencies, EF mappings and guarded writes.
- [x] Add migration/context factory, relational/retention constraints and migration tests.
- [x] Implement company-authorized transactional commands, typed answers, promotion, receipts, queries/progress and versioned lifecycle previews.
- [x] Add GL contributor/discovery example and explicit local company/GL/FDD adapters.
- [x] Implement HTTP API, Razor workflow and Setup navigation over the shared service.
- [x] Add end-to-end/security/concurrency tests and documentation; run focused checks and full regression checks when practical.

## Verification
All executable checks below happen only after plan approval. Do not build/install/migrate while planning.
- Run `dotnet build` and `mise run test -- tests/DERP.Onboarding.Tests`, then focused `DERP.GL.Tests`, `DERP.FunctionalDesign.Tests`, `DERP.Web.Tests` and `DERP.Migrations.Tests`; run the full isolated suite when practical. Existing Web builds can invoke frontend restore/build targets; no new frontend dependencies are required.
- Catalog: duplicate IDs/versions, missing/cyclic cross-module dependencies, answer metadata validation; new version/contributor removal leaves existing instance metadata, validation and rendering unchanged.
- Service/PostgreSQL: start/resume/one-active race, promoted-item provenance and duplicate prevention, itemless discoveries, append-only answer/decision supersession, assignment/reference history, optional skips, dependency gating/reopening, explicit verification, completion/cancellation and frozen terminal instances. Cover zero-required progress and required/optional denominator accuracy.
- Isolation: denied company reads/writes/counts/history/retries, foreign ItemId/EntryId/dependency/superseded references, forged authors, unknown validators, inaccessible/wrong-company GL/FDD references, missing/mismatched company binding and unsupported attachments. Use at least two company IDs and registered fake modules to exercise extensibility independently of local single-company adapters.
- Concurrency/atomicity: simultaneous first starts, note promotion, verification versus item edits, completion versus discovery promotion, stale versions, identical retries and conflicting command reuse; inject receipt failure to prove rollback. Ensure previews/reads do not save or acquire command locks.
- Migrations: no pending model changes; apply all contexts and generated idempotent SQL twice to fresh GUID-named PostgreSQL databases. Direct SQL UPDATE/DELETE/TRUNCATE on history and mutation of snapshots/binding must fail; composite FK/check violations must fail. Existing FDD/GL data remain untouched.
- HTTP/Razor: antiforgery rejection, authorization, bounded pagination, correct conflict/error status, failed-input retention, encoded discovery content, separate command IDs, native forms and real owner links. Verify missing binding shows actionable unavailability rather than weakening authorization.
- Manual end-to-end in an explicitly bound disposable local database: start GL onboarding → record a GL discovery via the example service → promote it → record requirement/decision → configure an account through GL → link validated evidence → verify required tasks → complete → inspect retained history after reload. Separately link an existing FDD interview/receipt without changing/applying it.
- Browser checks at 320/390/768/1440 widths in both themes, keyboard-only and JavaScript-disabled: no horizontal page overflow, readable blockers, accessible forms, preserved task flow. If browser/PostgreSQL tooling is unavailable, report exactly which checks were not run.

## Execution results
- Implemented contracts/catalog, PostgreSQL persistence and retention, transactional services, GL/FDD adapters, HTTP API and Razor Pages.
- `dotnet build` succeeds (two existing nullable warnings in Web tests); `git diff --check` is clean.
- Focused suites: 17 onboarding, 4 onboarding HTTP/Razor, 5 migration, 14 GL and 77 FDD tests pass (117 total).
- Playwright passes the native discovery → promotion → GL configuration reference → verification → completion flow, plus 16 width/theme/JavaScript combinations across index/detail/item pages.
- Full isolated regression completed; its 14 failing Web tests reproduce with exactly the same names on untouched HEAD (navigation/autofill/planning/process presentation expectations). No new failure names. The temporary baseline worktree and browser databases were removed.
- Attachment provider/uploads, production IAM/multi-tenant operational integration and generic workflow features remain intentionally excluded.

## Rebase integration

- Rebased the uncommitted implementation onto local main `d432c5f` (EDI enrollment/help, accounting periods, dependency updates and the feature checklist).
- Preserved upstream EDI navigation, glossary terms, FDD period checks and GL posting protections while resolving stash-application conflicts.
- New GL section/fiscal-year definition v2 references real GL accounting periods; v1 snapshots remain untouched. The task stays optional, and reference verification does not reopen a closed period.
- Aligned the onboarding test dependencies with main and adopted shared learning/action components plus explicit workflow-page coverage from the feature checklist.
- Post-rebase build succeeds on .NET 10.0.400. Focused onboarding/operation/navigation checks pass (18 service/catalog tests and 33 Web checks), and the browser workflow/help check passes across widths, themes and JavaScript modes.
- Full rebased regression: 1,546 passed and 8 pre-existing Web failures, all names already present in the earlier baseline; upstream fixed the six navigation failures. No new failure names.
- The pre-rebase backup remains in the named stash `onboarding before rebase onto main`.

## Boundaries and follow-up
- No general-purpose workflow engine, definition migration tool, operational configuration writes, company-master retrofit, authentication rollout, notifications, concrete object-storage adapter, uploads or automatic readiness monitoring.
- Local company binding cannot make the existing ERP truly multi-tenant. Production hosts must supply authenticated company authorization and ownership-aware module validators before wider use.
- Immutable discovery can contain personal/business-sensitive information: document access, retention and prohibition on storing secrets; future redaction requires a separately designed, audited policy rather than silent edits.
