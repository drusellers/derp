# Company onboarding

Onboarding retains setup progress, requirements, decisions and discoveries. It does **not** own GL, Inventory or other operational configuration, execute settings from prose, or replace Functional Design (FDD).

## One setup journey, distinct responsibilities

- **Onboarding:** What does this company need, what work remains, and what has a reviewer verified?
- **[Functional design (FDD)](functional-design.md):** Which structured setup choices were reviewed, what supported changes were applied, and what evidence was retained?
- **Owning modules and settings screens:** Where are the actual accounts, periods, masters and routine settings maintained?

Keep broad discovery and implementation requirements here. When an FDD already captures the detailed setup choices, link the interview or its application receipt rather than copying all its answers into onboarding. Retain the item-specific verification rationale here; an FDD application is not onboarding verification.

An interview reference identifies guided work, not proof of application. An application receipt identifies a particular reviewed application, not current runtime readiness. Linking either changes no configuration and completes no item. Each item's retained allowed-reference rules still apply: GL chart/period tasks require GL evidence, not an interchangeable FDD reference.

The current integration is explicit evidence linking, not an automatic start/resume or synchronization workflow. See the [harmonization plan](../plans/onboarding-functional-design.md) for overlaps and the proposed accounting-period handoff.

## Local workbench

1. Apply migrations with the normal worktree-aware workflow, e.g. `mise run init`.
2. Run `mise run starter:company`, or `mise run starter:v23` which runs it first. This explicitly initializes one persistent company UUID in `onboarding.local_company_binding`; reruns preserve it. Existing single-company onboarding history is reused if no binding exists. Conflicting history fails closed.
3. Start Web with `mise run web`, open **Setup → Company onboarding** (`/onboarding`) and start. No company selector or environment variable is required.
4. Web reads the saved identity on each request; running the starter does not require a host restart. It does not start onboarding, create operational masters or apply an FDD. Runtime reads do not seed the database.

Legacy `DERP_ONBOARDING_COMPANY_ID` remains an optional restriction for existing local hosts: a mismatch denies access and never rebinds saved data. Prefer the company starter; remove the legacy override when no longer needed.

This is a local development association, **not** a company master or production authentication. Operational GL/FDD data remain single-company. The saved UUID identifies the single company whose data the database contains. The database is not safe for independently owned operational companies; other company references fail closed. Do not relabel/rebind an existing database to share its operational data.

## In-app guidance

Open `/onboarding/learn` for the read-only workflow guide. The shared learning panel and contextual links open help without submitting a command or discarding unsaved input. Named action sections show the implementation-lead responsibility as orientation, never a permission grant. Failed graph gates are displayed alongside retained form input.

## Working through setup

Discovery → Requirement → Decision → Configuration → Verification is guidance, not five mandatory workflow states.

- Record an independent discovery against a module, or a note/answer/decision on an item. Select the target module deliberately; contributing-module metadata is provenance, never permission.
- Promote a discovery once to a question, task or decision in a retained section. Supply its title, requiredness and rationale. The original note stays unchanged.
- Configure operational records through their owner. Link the resulting validated stable UUID as evidence. Links never create/apply configuration.
- Verify an item explicitly, recording rationale. Required answers/decisions, completed dependencies and any required configuration reference are checked again.
- Complete onboarding explicitly once every required item is verified. Optional skips are counted separately and never satisfy dependencies. Zero-required onboarding still needs explicit completion.

Required items cannot be skipped. Reopen completed dependents before reopening their prerequisite. Reopen completed/skipped items before editing answers or evidence. Completed/cancelled onboarding is read-only; start a new instance for subsequent work. Only one nonterminal initial onboarding per company is allowed. A second start reports the existing instance; resume it instead.

GL contributes a chart-review task requiring an active account reference, an optional calendar-year accounting-period review task and a revenue-policy decision. One active account is representative evidence, **not proof of chart-wide correctness**: the reviewer must record that broader assessment. Section v2 / fiscal-year item v2 now link actual GL accounting periods; existing v1 instances retain their documentary fiscal-year snapshot unchanged. Create the January–December year explicitly at `/finance/periods`; a referenced month is representative evidence, not proof that all months are open or reconciled. The `accounting-periods` FDD checks all twelve months without creating/reopening them. Custom fiscal calendars and automatic revenue recognition remain unsupported.

## Definitions and historical meaning

Module contributors register through `IEnumerable<IOnboardingContributor>`:

```csharp
services.AddDerpOnboarding();
services.AddGeneralLedgerOnboarding();
// The host must also register NpgsqlDataSource, ICurrentActor,
// IOperationAuthorizer and IOnboardingCompanyAuthorizer.
// Register ownership-aware IOnboardingReferenceValidator implementations.
```

The shared contracts are in `DERP.Abstractions.Onboarding`. GL references only those contracts and shared infrastructure, not `DERP.Onboarding`. The engine has no knowledge of GL or FDD implementation assemblies.

Identifiers/versions are stable. A validated, deterministically ordered catalog (sections, versions, item metadata/options/requirements/dependencies) and hash are frozen at start; each item also retains its own definition/hash. Missing/cyclic dependencies, duplicate IDs, invalid versions/options and unsupported kinds fail before insertion. Existing instances remain readable and use retained answer/reference requirements even when contributors change or disappear. There is no silent upgrade or definition-resync command. Promoted items have instance-local `discovery.<entry UUID>` definitions at version 1.

Answer kinds: text, boolean, decimal-compatible JSON number, single choice, multiple choice. False is a valid answer; empty/unknown/duplicate choices are not. Notes and decisions are nonempty text stored in typed JSONB entry envelopes. Entries are limited to 16000 characters and JSON depth 16. Catalog limits: 100 sections, 1000 contributed items, 100 options/dependencies per item.

Corrections append new answers/decisions, optionally naming the superseded entry. It must be the same company/root/item/module/type and not already superseded. Current content is the latest sequence of its type; prior content remains retained. Status, assignment, reference and verification changes also append history. Actor/time are service-stamped, not accepted as client-authored audit fields.

## Module discovery example

```csharp
// Registered with AddGeneralLedgerOnboarding; this class lives in DERP.GL.
await recorder.Record(companyId, onboardingId, commandId, expectedVersion,
    "The customer needs lot-tracking costs discussed with Inventory.",
    targetModule: "INV", ct: cancellationToken);
```

The target must exist in the instance's snapshot (register an Inventory contributor before starting such an instance). This example uses the shared application service, never writes onboarding tables, and does not configure lot tracking.

## HTTP and Razor contracts

Razor: `/onboarding`, `/onboarding/{id}`, `/onboarding/{id}/items/{itemId}`. Native antiforgery-protected forms work without JavaScript. Each command form carries an independent command UUID and the expected root version. Failed inputs are retained; stale snapshots require reload. History/items are independently paged.

API base: `/api/companies/{companyId}/onboarding`.

| Method | Relative path | Purpose |
| --- | --- | --- |
| GET | `/definitions`, `/` | Current authorized definitions; saved instances |
| POST | `/` | StartOnboarding (CommandId, OnboardingId) |
| GET | `/{id}`, `/{id}/items`, `/{id}/items/{itemId}` | Snapshot/detail/items |
| GET | `/{id}/history?itemId=...` | Append-only history |
| GET | `/{id}/progress?moduleId=...` | Required/optional/skipped/dependency-blocked counts |
| GET | `/{id}/preview/{Verify\|Complete\|Cancel}?itemId=...` | Read-only advisory graph evaluation |
| GET | `/{id}/entries/{entryId}/attachments` | Authorized metadata only |
| POST | `/{id}/entries`, `/{id}/promotions` | RecordOnboardingEntry; PromoteDiscovery |
| POST | `/{id}/items/{itemId}/status` | ChangeOnboardingItem (also assignment) |
| POST | `/{id}/items/{itemId}/reference` | LinkOnboardingReference |
| POST | `/{id}/items/{itemId}/verify` | OnboardingCommand with verification reason |
| POST | `/{id}/complete`, `/{id}/cancel` | OnboardingCommand with rationale |

See typed command records in `src/platform/DERP.Abstractions/Onboarding/Contracts.cs`. API uses the existing `ApiDocument<T>` envelope and HTTP JSON enum conventions. Mutations require the cookie/token pair from `GET /api/antiforgery` and header `X-CSRF-TOKEN`. Reads return no-store. Page limits are 1–200, offsets 0–1000000; requests with declared Content-Length over 64 KiB are rejected, with service-level content bounds applying independently. There is no entity CRUD/history replacement API.

Stable command UUIDs identify retries: identical canonical request and actor return the original result after authorization; reuse with different company/root/item/request/actor conflicts. Every mutation requires the expected **root** version except start. Root row locks and SERIALIZABLE transactions make progress/history/receipts atomic. Transient serialization/deadlock failures retry the whole transaction at most four times with fresh contexts; stale user versions do not retry. A receipt failure rolls back all changes. Previews take ordinary read-only REPEATABLE READ snapshots and reserve nothing.

## References, authorization and attachments

Every read/write checks company access and resource permissions; reads also require access to each retained module to avoid partial-history/count disclosures. Target-module write checks apply to contributions. AssignedTo and SourceModuleId never grant permission. The core requires host-supplied authorizers; it has no permissive default.

Definitions can restrict allowed reference module/kind pairs (the GL chart task only accepts GL accounts); those restrictions are snapshotted too. Reference envelopes store module, kind, stable UUID and trusted retained label/version. Exactly one validator must prove company ownership and owner read permission. Unknown/missing/ambiguous adapters reject references. Verification rechecks retained versions; relink changed evidence deliberately. A validator check is point-in-time evidence, not a lock or guarantee that another module remains unchanged afterward.

Local types: `GL/account`, `GL/accounting-period`, `FDD/interview`, `FDD/receipt`. FDD receipts must be application receipts; links resolve to the owning interview. FDD remains responsible for reviewed, authorized, atomic configuration application. Linking one does not apply it or interpret DatabaseConfigured as production readiness.

Attachment metadata registration is available only through the application service. A trusted external-storage adapter must attest company/entry/object ownership; no adapter means denial. At most 100 files per entry. Object contents are never stored in PostgreSQL. Upload/download endpoints, providers, public arbitrary-key registration and cleanup orchestration are not implemented.

## Persistence and safety

Schema `onboarding` owns onboarding, item, entry, attachment, dependency, operation-receipt and local binding tables. Composite FKs prevent cross-company/root child references; supersession additionally checks same item/module/type. EF guards enforce service-only writes and immutable snapshots/history. Deployment triggers reject retained-history UPDATE/DELETE/TRUNCATE, root/item deletion, snapshot/scope mutation and binding changes. Down migration refuses to discard an existing onboarding.

Direct SQL INSERT bypasses application permissions/verification. Migration/admin users can change schema protections: database roles and authenticated production host adapters remain deployment responsibilities. Do not expose this context as generic CRUD.

Discovery may contain personal or commercially sensitive information. Read permissions and retained-history policies apply; do not store credentials or secrets. A future redaction process needs explicit audited policy, not silent edits.

No generic workflow designer, operational-data ownership, company-master retrofit, authentication rollout, definition migrations, uploads, automatic readiness monitoring, CLI/MCP or Open Work integration is included.
