# Business data classification

DERP classifies **resources and aggregates**, not modules, folders, rows or file formats.
Use `GET /api/resources` to discover the code-owned inventory and currently implemented interfaces.
The [API reference](/documentation/api) shows the same classifications beside actual HTTP endpoints.

| `dataClass` | Meaning | API/design default |
| --- | --- | --- |
| `configuration` | Rules, defaults and policy governing behavior | Typed maintenance or explicit preview/review/apply where supported |
| `master` | Durable identities or reference catalogs used across business activity | Maintain identities; validated bulk import only through supported adapters |
| `transaction` | Business activity, documents and retained decision evidence | Intent-level commands with lifecycle, concurrency, audit and posting protections |

These are design defaults, **not automatically enabled capabilities**. Configuration can change often;
masters can be small; transactions can arrive in batches. Classification is not sensitivity,
authorization, retention policy, update frequency or an estimate of data size.

## Classify meaning, then describe capabilities

A resource capability describes an action or interface for a resource or projection. A [business capability](capability-architecture.md) identifies business intent and may involve several operations and resources. Resource and action IDs are not business capability IDs.

- A GL account is **master** data even if loaded from a setup file.
- A payment-term definition is **configuration**: within this three-class convention it is policy/reference vocabulary, not a counterparty identity. Definitions are immutable; use a new code to change a rule.
- A supplier-item relationship is **master** data, including its flat price, preference and lead time.
- An unposted invoice is still **transaction** data. Editable draft and immutable posted states belong to its lifecycle, not different data classes.
- Period definitions and posting locks are **configuration**; retained close/reopen operation history is **transaction** evidence.
- Tax rates and shipping policies are **configuration**; retained tax calculations and freight quotes are **transaction** evidence.
- An FDD interview/decision/application receipt is **transaction** data even though it lives in a setup module. Published interview definitions are configuration; actual settings remain with their business owner.
- Customer financial defaults are configuration owned by Receivables, not fields/balances in the shared customer master. Captured order terms and funding assignments are transactions.
- Warehouse/bin identities are masters; allocation grants/events are transactions. The module contains both.

Derived inquiries have **sources**, not a fourth business-data class. On-hand, shortages, ATP,
statements, previews and outbound EDI previews use `derivedFrom` references. They are not editable
balance tables. A preview transported with POST still has a `read` effect; existing antiforgery
requirements do not disappear because it is read-only.

## Discovery contract

`GET /api/resources` uses the existing `{ data, meta, links }` envelope. `meta.schemaVersion` remains
`0.1`; `data.catalogVersion` is independently `"1"`. `/api` and `/api/schema` link to the catalog;
the existing `/api/schema` resource-group list is unchanged.

`data` contains:

- `catalogVersion`, `coverage`, `caveats`, `exclusions`;
- sorted `resources`: `id`, `owner`, `name`, `description`, `dataClass`, `identity`,
  `relatedResources`, `caveats`, optional `parentResource`, and `surfaces`;
- sorted `projections`: `id`, `name`, `derivedFrom`, `caveats`, and `surfaces`.

A resource can have **no surfaces**: IAM identity records are inventoried without creating a public
identity API. A child descriptor does not imply independently writable CRUD.

Each implemented surface describes:

| Field | Meaning |
| --- | --- |
| `actionId` | Stable action label, scoped by channel/invocation and resource |
| `channel` | `http`, `cli`, `ui`, or `data-loader` |
| `effect` | `read` or `write`; never infer it solely from HTTP method |
| `accessContext` | Existing `local-development` or `trusted-local-admin` context, not a grant |
| `invocation` | Actual HTTP route template, CLI command path, UI page template or loader command |
| `httpMethod` | Present only for HTTP surfaces |
| `format`, `formatVersion` | Only where a format/version is actually supported |
| `fields` | Explicit field subset for partial setup-loader support, relative to its input record |
| `relatedResources` | Additional inputs/effects, not write capabilities on those resources |
| `notes` | Scope, prerequisites and operation limitations |

UI surfaces are **navigation only**, with a `read` effect: opening the page never executes its forms.
The `/edi/upload` page is a view-only X12 inspector, not a sales-order import surface.

HTTP methods/templates come from ASP.NET API Explorer and metadata on actual route registrations,
not a second list of guessed endpoints. The first resource in endpoint metadata owns the operation;
additional resources describe inputs/effects. A vendor referenced by expense-bill creation does not
thereby acquire a vendor-write HTTP API. Multi-resource business operations retain their existing
coordinator and transaction boundaries.

**Implemented interface is not permission, readiness or current availability.** This host retains
its permissive development authorization; the CLI/loader are trusted database administration.
Actor labels are auditing, not authentication. Domain authorizers, antiforgery, concurrency tokens,
command IDs, previews and posting rules remain authoritative. Discovery never evaluates an individual
record's allowed actions, contacts providers, exposes setting values or executes a command.

## Inventory and ownership

The complete runtime inventory is in
[`ResourceCatalogDefinitions.cs`](../src/hosts/DERP.Host/Api/ResourceCatalogDefinitions.cs).
Related child lines, snapshots and evidence are accounted for without manufacturing a CRUD resource
for every table.

| Area | Configuration | Masters | Transactions |
| --- | --- | --- | --- |
| Shared identities | — | Customers/addresses, vendors, items/measurements, warehouses/bins | Physical allocations and their history |
| General Ledger | Periods/posting controls | Accounts | Journals, postings, period operation evidence |
| Payment terms | Immutable definitions | — | Captured terms belong to the consuming document |
| Sales / OrderToCash | Posting, tax, freight and Ship Via settings | — | Orders/lines/history, schedules, shipments, tax/freight calculations |
| Receivables | Customer financial defaults/credit limits | — | Invoices/taxes, cash receipts/applications, captured order finance |
| Purchasing / ProcureToPay | Posting and invoice-charge mappings | Supplier-item commercial relationships | POs/lines/history, schedules, physical receipts/bin movements |
| Payables | Vendor financial defaults/credit limits | — | Matched invoices/expense bills, payments/applications, captured finance, shared operation evidence |
| Stock | — | — | Immutable movements |
| Planning | — | — | Persisted proposals, allocations, refresh/conversion evidence |
| EDI | Partner enrollment/agreements and supported inbound mapping | — | Reviewed order creation evidence remains with Sales; outbound preview is not a sent document |
| FunctionalDesign | Published versioned definitions | — | Sessions/answers/reviews and immutable operation receipts |
| Onboarding | Published definitions and explicit database/company binding | — | Progress, snapshotted tasks, entries/attachments and verification/history |
| Platform capabilities | Scoped technical settings, email, LLM connections/approvals/profiles/defaults | Synchronized provider/model catalog; IAM users/authentication children | No invented inference, billing or IAM audit resources |

Coverage tests use owner-controlled design-time EF models, including PaymentTerms, EDI, IAM and
Onboarding (not all appear in the existing ERD). Cross-module key-only mappings are excluded.
Technical synchronization state, concurrency fences and migration history are explicitly outside
business-resource coverage. Health, dynamic logging, antiforgery and discovery itself are platform
interfaces, not misclassified business resources. Internal table ownership maps are never serialized.
Non-table typed policies and published definitions are explicit entries; database tables alone do
not define the inventory.

## Portability today

The existing [DataLoader](../src/integrations/DERP.DataLoader/README.md) supports a **version-1 JSON
input directory**, not individual Parquet files or an HTTP upload. The catalog describes supported
fields on customers, vendors, items, warehouses/bins, GL accounts, supplier items, selected posting
mappings and partner financial defaults. It does not declare whole aggregates importable merely
because some fields can be loaded. Measurement profiles, transactions, period setup and payment-term
definitions are not part of that company directory contract.

- `data-load validate`: offline shape and dataset-contained reference checks, not target-state validation.
- `data-load preview`: database-backed advisory plan, no reservations or writes.
- `data-load run`: replan current state and commit the supported setup atomically.
- Preview/run support `upsert`, `insert-only`, `update-only` and retain existing skip/retry/unknown-outcome semantics.
- Exact public keys identify records; they do not renumber UUID identities. Relationships in the database still use UUIDs.
- References and external prerequisites must resolve. Terms must already exist; account type/active/distinctness and Cash agreement checks remain authoritative.
- Missing records in an input file are **not deleted**. Omission/null semantics follow the individual contract.
- Saved configuration scopes can differ from effective host values due to environment/command-line overrides and reload timing.

FDD supports versioned Markdown interview import/export and reviewed apply for exact implemented
bindings. It is not a company backup or a universal declarative reconciler. Decision-only interviews
do not configure an unavailable adapter. Purpose-built settings screens remain normal maintenance.

Transactions can also be ingested: the existing reviewed X12 005010 original 850 flow creates draft
sales orders through the normal Sales boundary with duplicate guards. It never accepts/posts them
automatically. Outbound PO 850 remains **test-only preview**, not production send or acknowledgment.

## Future adapters, not current capabilities

Kubernetes-style YAML configuration apply and Parquet master ingestion are sensible future adapters.
They should call owner validation/operations, resolve portable references, preview changes, preserve
concurrency/audit and make atomicity, scope, ownership and deletion semantics explicit. A file absent
from a manifest must not silently imply deletion or continuous reconciliation.

Neither format is advertised as supported today. Classification does not select a transport,
create a generic CRUD API, guarantee bulk loading, or promise a lossless ERP-wide export/restore.
No persistence models, configuration behavior or FDD bindings were changed by this discovery feature.

## Extending the catalog

1. Add a stable qualified resource ID, class, domain owner, identity and caveats to the definitions.
2. Account for owned storage or a non-table policy contract. Add only narrow, explained technical exclusions.
3. Attach metadata to real HTTP registrations; classify primary ownership, inputs/effects and projections explicitly.
4. Add only existing CLI/UI/loader surfaces, with supported fields/formats and limitations.
5. Keep IDs/references valid and parents acyclic; preserve existing IDs as contracts evolve.
6. Run resource catalog, API-reference and CLI regression tests. They check EF coverage, real route/page registrations,
   CLI paths via help only, immutable output, loader field/schema agreement and database-independent discovery.
