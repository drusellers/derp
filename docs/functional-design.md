# Functional design documents (FDD)

An FDD is a **versioned configuration interview and retained decision artifact**. It captures structured setup choices, checks prerequisites and supports explicit reviewed application—not general company progress tracking or configuration guessed from prose.

## Warehouse setup

Published `warehouse-setup` v1 checks an active warehouse and its exact active owned default bin (`WAREHOUSE/BIN`), and records fixed manual-allocation/direct-bin-receiving intent. It creates no masters, default selections, allocations, postings or feature flags. Unsupported automatic/staging workflows block apply. Current owner/bin versions enter the reviewed fingerprint. Maintain records in Warehouse → Warehouses and bins; refresh before review/apply. See [warehouse management](warehouse-management.md).

## Opening fiscal year

[Accounting-periods v2](../src/business-configuration/DERP.FunctionalDesign/Definitions/accounting-periods-v2.md) retains the calendar/year prerequisites and adds a human-reviewed opening-period policy question. `starter:v23` explicitly initializes the current UTC year (elapsed empty months closed; current/future months open) using existing GL commands. The interview only checks existing periods and records review; applying it never creates/closes/reopens months or writes opening balances. Version 1 is retained unchanged. See [v23 starter behavior](../test-data/test-companies/v23/README.md).

## Relationship to onboarding

[Company onboarding](onboarding.md) is the company implementation checklist: discovery, requirements, outstanding work and explicit verification. FDD is the structured setup interview and reviewed application boundary. Owning modules and purpose-built settings screens remain responsible for operational setup and routine maintenance.

Capture detailed setup choices once in the relevant FDD; onboarding can retain a validated interview or application-receipt reference and its own verification rationale. Do not duplicate the questionnaire in an onboarding answer or treat an interview link as evidence that it was applied. A receipt records a particular application; it does not certify current runtime readiness or automatically verify the onboarding item. Retained item reference restrictions still apply.

Onboarding neither creates/applies an interview implicitly nor treats its answers as operational configuration. FDD interviews have no CompanyId: the local adapter permits links only through the explicit persisted database/company binding. Production integration needs ownership-aware authorization. Automatic start/resume, answer synchronization and completion propagation are not implemented. See the [harmonization plan](../plans/onboarding-functional-design.md) for the proposed first handoff.


## Freight and warehouse-address setup

The supplemental [simulated-freight v1](../src/business-configuration/DERP.FunctionalDesign/Definitions/simulated-freight.md)
covers fixed outbound freight, default origin/service, sample customer ship-to readiness and freight revenue.
It leaves existing sales-tax-and-posting v1/v2 interviews unchanged. Origin references use exact normalized
warehouse codes and resolve to stable UUIDs. An origin must be active and have a complete postal address;
FDD links to Warehouses maintenance rather than fabricating addresses.

Only `Freight:DefaultOriginWarehouseId`, `Freight:DefaultService` and the existing
`Sales:Accounts:ShippingRevenue` mapping are written. Rates are fixed: one-day/$30, two-day/$20,
three-day/$10, with three-day as the built-in default. Provider intent maps to no invented key.
FedEx/USPS/UPS intentions block apply instead of activating or silently substituting adapters.
Reviewed fingerprints include warehouse versions/address fingerprints; apply stabilizes referenced rows.
Direct edits in `/settings/freight` invalidate stale FDD reviews and vice versa.
Host overrides/polling still apply. Existing orders/receipts are not rewritten.

## Interview workflow

FDD is not a generic key/value editor or an AI agent that guesses settings from prose.

```text
Published Markdown questionnaire
    → draft interview / typed answers
    → data and capability prerequisites
    → current configuration diff + review fingerprint
    → explicit authorized application
    → retained answers, source definition and execution evidence
```

The module is `DERP.FunctionalDesign` under `src/business-configuration`; it is a supporting coordinator, not an operational subsystem. It owns interviews and decision/application
history in PostgreSQL schema `functional_design`. Configuration still belongs to `DERP.Configuration`; GL,
customer addresses and other business setup remain owned by their existing modules.

For everyday settings maintenance, use purpose-built screens such as `/settings/email`.
They share capability-owned validation and database configuration persistence without creating interviews or
rewriting retained FDD decisions. See [settings screens](settings-screens.md); re-preview an interview after direct edits.

## ERP roles and contacts

Setup → **ERP roles** (`/setup/roles`) explains Sales, Purchasing, Planning, Warehouse,
Accounts receivable, Accounts payable, Accounting and Implementation lead responsibilities.
Shared `ErpRoles` metadata defines stable IDs, colors and Font Awesome duotone icons used by
the role directory, decision-graph business-owner badges and process-map lanes. These are
orientation labels, not IAM roles, authorization rules or historical execution evidence.

Start **ERP roles and contacts** (`erp-roles-and-contacts` v1) in Functional design.
Each role requires a primary name (up to 200 characters) and one email address (up to 254
characters; no display names or recipient lists). One person may cover several roles.
The compiled `role-contact-name` and `role-contact-email` text bindings validate and retain
decisions only: they write no configuration keys, create no users and send no messages.
Existing interview fingerprint, review/apply, import/export and immutable history protections apply.
Contacts remain scoped to their interview, not a live directory or notification routing list;
exports and retained history contain personal data. Prior interviews are not upgraded.

The web layout loads the supplied Pro+ kit `68fe9709d9`; allow the deployed domain and
duotone icons in the Font Awesome kit settings. Text labels and color markers remain when the
external kit cannot load. Graph success/blocked colors remain independent from role colors.

## Email sending questionnaire

[How do you send email?](../src/business-configuration/DERP.FunctionalDesign/Definitions/email-sending-v2.md)
(`email-sending` v2) selects deliberate discard (`null`), local `.eml` output (`filesystem`) or TLS SMTP.
It maps `Email:Provider`, the conditional absolute `Email:Directory` and non-secret SMTP connection settings in DERP.Configuration.
Username/password are excluded from facts/plans/exports: maintain credentials and send an explicit test in Settings → Email.
The SMTP prerequisite is a human declaration, not runtime verification. Historical v1 retains its SMTP blocker. Existing directory values/answers remain
when switching away from filesystem. No host appsettings, files or test emails are written by the interview.
Email setup does not depend on Sales posting prerequisites. See [email infrastructure](../src/platform/DERP.Email/README.md)
for runtime reload, overrides, filesystem permissions and usage.

## Sales tax questionnaire

Current source: [`Definitions/sales-tax-and-posting-v2.md`](../src/business-configuration/DERP.FunctionalDesign/Definitions/sales-tax-and-posting-v2.md).
Version 2 has fourteen questions covering:

- Business assumptions (essay, optional; explicit human review when supplied).
- Sandbox versus live-tax requirements (multiple choice).
- Whether the chart has been loaded (yes/no plus actual account validation).
- AR, revenue, Cash, tax-payable and conditional freight-revenue account selections.
- Manual shipping intent and a sample customer's active ship-to prerequisite.
- Stub, TaxJar or Avalara intent; only the stub is currently executable.
- Explicit simulated rate JSON, additive per-component rounding, and shipping taxability.
- Customer exemptions by existing UUID and single-line reason; explicit `[]` clears scoped exemptions.

Routine maintenance and unsaved previews live at `/settings/tax`; posting mappings at `/settings/sales-posting`.
Version 2 applies `Tax:Stub:Exemptions` alongside the existing sales/tax settings in one reviewed atomic plan.
It reuses binding v1 validation. Exemptions zero merchandise and shipping taxable amounts while retaining rates
and customer/reason evidence; they are simulation assumptions, not verified certificates. No jurisdiction lookup,
certificate expiry/validation, filing, remittance or purchase tax is implemented.

[Version 1](../src/business-configuration/DERP.FunctionalDesign/Definitions/sales-tax-and-posting.md) remains unchanged
with thirteen questions. Existing interviews are not upgraded. The supplemental `simulated-tax-exemptions` v1
remains available for exemption-only setup, including alongside an existing sales v1 interview.

**No** does not mean unanswered. Missing active required answers block application. Inactive conditional answers
are retained but ignored; choosing a different branch does not delete existing settings or alter documents.
TaxJar/Avalara and live-tax requirements remain valid recorded intentions with explicit blockers, not silently
substituted stub settings. There is no fictitious `Tax:Provider` or `ShippingEnabled` configuration key.

Required data is a first-class plan result: missing/wrong-type/inactive accounts and missing customer ship-tos
produce actionable prerequisite messages and links. This first slice guides users to DataLoader, GL or address
maintenance and revalidates the result; it **does not automatically import data or fabricate master records**.
The sample customer verifies one setup path, not every customer's readiness.

## Structured Markdown contract

Questionnaires are reviewed repository source, embedded in the library. They cannot be uploaded/published by
answer import. Their full source is snapshotted into each interview, together with its identity, version and
SHA-256 hash. Existing interviews are never silently upgraded to new question wording or mapping semantics.

A source file contains exactly one header:

```fdd-definition
{"formatVersion":1,"id":"sales-tax-and-posting","version":1,"bindingVersion":1,"title":"Sales tax, shipping and posting"}
```

Each question has a stable Markdown heading, readable question/mapping notes, and typed metadata:

````markdown
## shipping-taxable
Should the stub apply its test rates to shipping charges?

**Mapping notes:** Yes writes Tax:Stub:ShippingTaxable=true; no writes false.
This is simulated tax, not a jurisdiction-specific legal determination.

```fdd-question
{"id":"shipping-taxable","kind":"boolean","required":true,"binding":"shipping-taxable","when":[{"questionId":"tax-provider","equals":"stub"}]}
```
````

Supported kinds: `single`, `multiple`, `boolean`, `reference`, `essay`, `json`, `text`.
Text is bounded single-line input for explicit technical settings, not an essay or an inferred decision.
Choice options have stable IDs/labels. References use exact public account/customer numbers, never ranked
search guesses; customer keys normalize to uppercase while GL account-number case is preserved. `when`
conditions match earlier active answers exactly; forward/cyclic dependencies are rejected.

Bindings are **compiled, whitelisted, versioned handlers**, not arbitrary keys, scripts, SQL or executable
Markdown. Binding version 1 supports the documented sales/tax mappings and prerequisite checks, plus explicit email provider/directory bindings. New capability
bindings require reviewed code and tests. Unknown bindings, metadata fields, duplicate JSON properties,
invalid types/options and unsupported document/binding versions are rejected. Documents are bounded to one
million characters, 100 questions/answer blocks, bounded JSON depth and bounded individual answers.

### Question/answer exchange

Export produces readable question/answer pairs, options and mapping notes, with an identity/scope/version header:

````markdown
```fdd-response
{"formatVersion":1,"definitionId":"sales-tax-and-posting","definitionVersion":1,"definitionHash":"HASH","sessionId":"UUID","sessionVersion":"UUID","name":"Implementation design","environmentName":"Development"}
```

## shipping-taxable
Should the stub apply its test rates to shipping charges?

```fdd-answer
{"questionId":"shipping-taxable","value":true,"reviewed":false,"notes":null}
```
````

Edit answer blocks, not the header. Null explicitly clears an answer. Omitted blocks preserve existing answers;
exports include all questions, with null for unanswered ones. Single-choice/reference/essay values are strings;
multiple-choice values are arrays of option IDs; booleans are real JSON booleans; rate input is an explicit JSON array.
Import verifies the interview ID, name, scope, definition identity/version/hash and expected interview version.
It saves answers atomically and **never applies configuration**. Imported prose/question wording cannot change
published metadata, mapping targets or binding behavior. Export/import are not a mechanism for running instructions.

## Essays and human decisions

Essays retain business context and reviewed rationale. No AI interpretation, NLP, script or template interpolation
turns them into configuration. A supplied essay blocks application until an authorized reviewer explicitly marks
it reviewed and supplies rationale. Review requires `ReviewFunctionalDesignDecision`; it is independently checked
from answer/write permissions. This approval acknowledges a human decision, not a legal/compliance certification.
Do not put secrets, credentials or sensitive tax-provider tokens in FDDs. Future secret questions must use secret
references, not plaintext answers/configuration.

## Preview, review and application

`Preview` reads a REPEATABLE READ, read-only snapshot with no saves or command locks. It reports:

- Active/inactive/unanswered questions, retained decisions, manual-review and data/capability blockers.
- Exact target server/database and explicit database configuration environment (blank means global).
- Inserts/updates/restores/unchanged values, current scoped and database-effective values/fallback source.
- Reference identities/versions and a deterministic plan fingerprint.

`Apply` requires a stable command UUID, expected interview version and the fingerprint the operator reviewed.
It reauthorizes, reloads current facts and recomputes the plan inside a SERIALIZABLE transaction. It rejects
changed answers, reference/config versions, readiness or fingerprints. Referenced setup rows are stabilized for
command execution; previews take ordinary reads. Serialization/deadlock/unique/concurrency races retry the whole
attempt with fresh contexts, at most four attempts. No non-idempotent external action is retried here.

Supported configuration writes use `DerpConfigurationStore.SetManyAsync` on the shared transaction. Only known
mapped keys are changed; unchanged values are not rewritten, existing metadata is preserved, and unrelated
keys/scopes remain untouched. No deletes, master-data creation, document edits, provider network calls or
implicit migrations/seeding occur. Configuration changes, interview outcome and operation receipt commit together;
a receipt failure rolls everything back. Stable command retries return the original result after checking current
permissions; changing the request or actor with a reused command UUID conflicts.

Account checks enforce active/type-correct/distinct Sales roles, including preserved optional mappings. Existing
Purchasing Cash must agree. A previously configured AR control account with posted activity cannot be replaced
by this interview, even if its configuration row was later inactivated/soft-deleted; an explicit accounting
migration/reconciliation plan is required instead.

### What success does—and does not—mean

`DatabaseConfigured` records that the reviewed database changes were successfully applied. It is **not live
runtime health or production readiness**. Another actor may later change setup; re-preview to inspect drift.

- Host environment variables/command-line providers override database values.
- The web host's environment-specific database scope may override global answers.
- Configuration polling currently defaults to 30 seconds; running hosts may not observe new values immediately.
- Provider composition must actually match the intended adapter; FDD does not install or activate unavailable code.
- Tax settings affect subsequent calculations. Existing drafts must be explicitly reviewed/recalculated through
  the Sales tax workflow; accepted orders/posted invoices are never silently re-rated.

Verify effective host configuration and a representative draft order after application. This workbench remains
local dev/test with a fixed audit actor and permissive dev authorizer; no production IAM/security claim is added.

## Persistence and history

`functional_design.sessions` retains descriptive name, immutable scope and definition snapshot/hash/version,
latest structured answer snapshot, concurrency version, last applied fingerprint and last recorded status.
`functional_design.operations` retains immutable ordered create/answer/import-as-answer/apply receipts, canonical
request, actor/time, resulting version, graph evaluation and evidence. Answer changes preserve previous answers
in history; clearing an answer does not erase its audit trail. Import is recorded as one atomic answer-batch operation.

SQL retention triggers forbid deleting/truncating interviews, rewriting operation history or changing an existing
interview's identity/scope/definition. EF saves reject direct mutations outside the workflow. Like other modules,
trusted raw SQL INSERT is not an authorized business API. Definitions/binding v1 semantics must remain available
for retained artifacts; new interview versions are explicit, not in-place migrations of old decisions.

## UI

Open `/functional-design` from **Configure DERP (FDD)** in navigation/home. Create an interview with a questionnaire
version, descriptive name and explicit database configuration scope. The interview page:

1. Presents Markdown question/mapping text and typed controls without guessing defaults.
2. Retains draft answers and human review rationale.
3. Shows current prerequisite failures and configuration diffs.
4. Allows explicit application only when the plan is ready.
5. Exports/imports answered Markdown and displays recorded decision/application history.

GL-account questions interrogate existing database configuration in the interview's explicit scope, with active,
nondeleted global fallback. The plan's `existingConfiguration` reports the saved number, source scope and current
validation separately from draft answers. Existing mappings are **Completed** only when the referenced account
exists, is active, has the required type and satisfies distinct-role/shared-cash/used-AR checks. Missing or invalid
mappings show **Needs attention**. Valid existing mappings satisfy otherwise unanswered account questions without
creating answers, changes or human-review evidence. Inactive conditional questions remain inactive.

**Change** opens the account dropdown with the saved value selected; unavailable values stay visible rather than
being silently replaced. Dropdowns offer active accounts of the required type and a new-account link. Changes still
require explicit saving, review and application. Completion describes database setup only, not runtime overrides or
production readiness. Every preview/apply rechecks configuration and master-data versions through the existing
fingerprint and concurrency protections.

Postal/tax setup links back to this workflow. Forms keep antiforgery, answer concurrency versions, stable command
UUIDs and disabled operator-profile autocomplete. Displayed Markdown is encoded text, not executable/raw HTML.

## API

All paths below are under `/api/functional-design`. Success uses `data/meta/links`, except Markdown export.
Unsafe requests require the cookie and `X-CSRF-TOKEN` from `GET /api/antiforgery`. Responses are `no-store`.

| Method | Path | Inputs / result |
| --- | --- | --- |
| GET | `/definitions` | Published definition headers/hashes (offline) |
| GET | `/definitions/{id}/{version}` | Source Markdown and parsed typed questions |
| GET | `/graphs/{verb}` | Optional `version=1`; CreateDesign, SaveDesignAnswers or ApplyDesign |
| GET | `/sessions` | `limit=50` (1–200), `offset=0` |
| POST | `/sessions` | `commandId`, `sessionId`, `name`, `definitionId`, `definitionVersion`, `environmentName` |
| GET | `/sessions/{id}` | Retained interview, definition and history |
| GET | `/sessions/{id}/markdown` | Question/answer Markdown (`text/markdown`) |
| POST | `/sessions/{id}/answers` | `commandId`, `expectedVersion`, `answers` array |
| POST | `/sessions/{id}/import` | `commandId`, `markdown` |
| GET | `/sessions/{id}/plan` | Advisory plan and review fingerprint |
| POST | `/sessions/{id}/apply` | `commandId`, `expectedVersion`, `planFingerprint` |

Answer item example: `{"questionId":"shipping-taxable","value":true,"reviewed":false,"notes":null}`.
Essay approval example: `{"questionId":"business-context","value":"Sandbox assumptions...","reviewed":true,"notes":"Reviewed by implementation lead; no legal tax determination."}`.

Incomplete plans return 200 with `canApply=false`. Invalid input/import is 400; denied access 403; missing artifacts
404; blocked/stale/conflicting writes 409 (blocked commands include their graph evaluation). Infrastructure failures
remain server errors. Definition/catalog reads are public metadata; interview/fact/config/master writes and reads
have distinct resource-aware authorization hooks. Missing related access fails the plan closed, not partially green.

## CLI

```bash
mise run cli -- fdd definitions --json
mise run cli -- fdd definition sales-tax-and-posting --version 2 > questionnaire.md
mise run cli -- fdd operations --json
mise run cli -- fdd graph ApplyDesign
mise run cli -- fdd create --id SESSION_UUID --command-id COMMAND_UUID --name 'Sales implementation' \
  --definition sales-tax-and-posting --definition-version 2 --environment Development --actor consultant --json
mise run cli -- fdd export SESSION_UUID > answers.md
# Edit fdd-answer blocks, retaining the header; no changes are applied by import.
mise run cli -- fdd import SESSION_UUID --command-id COMMAND_UUID --file answers.md --actor consultant --json
mise run cli -- fdd answer SESSION_UUID --question shipping-taxable --value-json true \
  --version INTERVIEW_VERSION_UUID --command-id COMMAND_UUID --actor consultant --json
mise run cli -- fdd preview SESSION_UUID --json
mise run cli -- fdd apply SESSION_UUID --version INTERVIEW_VERSION_UUID --fingerprint REVIEWED_FINGERPRINT \
  --command-id COMMAND_UUID --actor consultant --json
mise run cli -- fdd show SESSION_UUID --json
```

Catalog/definition/graph/help are offline. Other commands require a selected database; writes require an actor.
Actor labels are auditing, not authentication. `--file -` imports stdin. Export is raw Markdown unless `--json` is
requested (then a JSON string). Single string answers need a JSON-quoted string; null explicitly clears.
Incomplete/blocked previews exit 2, stale versions 4; normal CLI missing/usage/infrastructure conventions apply.

## Extending FDD coverage

Use the [authoring checklist/template](prompts/functional-design-questionnaire.md). Every feature introducing
business configuration, durable policy/defaults, external-provider selection or required setup data must include
FDD questions and mapping notes in the same change. Extend coverage incrementally rather than pretending
unimplemented modules or settings exist. Ordinary per-command filters/UUIDs are not universal business policies.

Do not move domain entities into FunctionalDesign or make modules depend on its implementation. Add reviewed
capability-specific binding/check code that invokes supported owner boundaries, with explicit transactional and
retry semantics. First-slice data requirements are checks/manual actions; automatic imports/domain setup need
their own authorized, atomic or explicitly staged adapters and retained execution evidence.

Apply migrations with `mise run db:migrate`; schema is applied after the existing module contexts. Tests use only
uniquely generated disposable databases. Run `mise run test -- tests/DERP.FunctionalDesign.Tests` or the full suite.
