# Purpose-built settings screens

## FedEx sandbox setup

`/settings/freight/fedex`, linked from Settings and Freight, stages FedEx sandbox credentials in
DERP.Configuration. SalesOperations owns `FedExOptions` validation and `FedExSettingsOperations`.
Keys are `Freight:FedEx:Sandbox:AccountNumber`, `Freight:FedEx:Sandbox:ApiKey` (client ID) and
`Freight:FedEx:Sandbox:ApiSecret` (client secret). No migration or bootstrap configuration is needed.

This is **setup-only support**, not a FedEx freight adapter. No connection test, OAuth, rates, labels,
purchases or production-mode switch exists. FedEx is not inserted into the simulated rate catalog;
existing orders, demo services and Ship Via behavior are unchanged. Partial setup is allowed.

Credentials use existing plaintext configuration storage, not encryption or a vault. Restrict database
and backup access. The page and typed read boundary expose only set/unset status and source scope;
configuration diagnostics redact all three values. Blank inputs preserve saved/inherited credentials;
explicit clear masks inheritance in the running host's environment. Saves require ReadConfiguration and
WriteConfiguration, are audited/atomic, preserve metadata and unrelated values, and reject stale snapshots
including global/inactive/deleted changes. Environment variables/CLI can override database values;
periodic reload does not activate an adapter. Do not enter production credentials.

The `fedex-sandbox-setup` v1 FDD records reviewed responsibility only. It reads/writes no configuration
or credentials and makes no readiness claim. Existing published freight interviews remain unchanged.

## Simulated freight

`/settings/freight` maintains demo carriers, service levels, active flags, fixed per-order USD charges,
optional calendar-day estimates, default origin and default service. `Freight:Carriers` holds the typed
catalog; `Freight:DefaultService` is an active level ID (built-in three-day), and
`Freight:DefaultOriginWarehouseId` is an active addressed WarehouseFacility UUID. Carrier/catalog edits and delivery
defaults have independent forms; catalog plus its default save atomically. The only installed provider is
simulated. Demo Postal First Class has no promised date; Demo Express offers Next Day / Two Day / Three Day.
`FreightSettingsOperations` owns authorized, audited, atomic scoped saves through `DerpConfigurationStore`.
See [carrier configuration](freight-carriers.md) for the catalog shape, scope/override behavior and both API paths.

Maintain addresses in Warehouses; select origin overrides on individual orders. Versioned snapshots include
inherited/inactive/deleted settings and warehouse address fingerprints. Stale saves must be reloaded; unrelated
settings/scopes/metadata are preserved. The screen shows saved sources and loaded runtime values with override/
polling caveats. FDD uses the same owner validation and reviewed apply semantics. Neither path reprices documents.

**Configuration is storage; typed feature screens are the everyday user interface.**
FDD is guided onboarding and retained decision history, not the only way to edit settings.

Email is the first example: `/settings/email`, linked from navigation and Home.
LLM connections now belong to **Setup → LLM management** at `/llm/providers` (OpenAI, Kimi and Jev); `/settings/llm` is a compatibility GET redirect.
Sales posting accounts are maintained at `/settings/sales-posting`; posting errors link directly to this screen. It also adopts semantic address `settings.sales-posting` and registered fields/select-create controls/save metadata, inspectable at `/ui/capabilities`. Account references are numbers, not UUIDs; no save/validation/audit boundary changes. See [UI capability discovery](ui-capabilities.md).

## Pattern

1. Keep technical values in DERP.Configuration; no host appsettings additions or feature-specific settings tables.
2. Own the key names, supported options and validation in the capability (`DERP.Email.EmailOptions` here).
   Runtime consumption, FDD mappings and the screen reuse these rules; none invent arbitrary keys or adapters.
3. Put database maintenance behind a typed capability boundary (`EmailSettingsOperations`).
   Razor is a thin adapter, not an EF/key-value editor. Persist through `DerpConfigurationStore.SetManyAsync`,
   the same storage boundary used by FDD application.
4. Authorize reads/writes independently, use the current audit actor, preserve metadata and unrelated keys,
   and commit related values atomically. Restore inactive/deleted target entries deliberately rather than duplicating them.
5. Show the target scope, inherited/default sources and host override/reload limitations. Email edits the running host's
   environment scope, determined server-side, not a posted scope. It does not remove overrides or modify global settings.
6. Bind saves to a fresh database snapshot (including inherited values, missing rows and inactive/deleted rows).
   Serializable whole-attempt retries handle database races; stale forms stay stale and require a reload.
   An unchanged scoped value is not rewritten. These are audited settings edits, not immutable workflow receipts.
7. Preserve antiforgery, encoded output, validation feedback and disabled operator-profile autocomplete.
   Link the screen visibly; use business-readable labels rather than making operators know configuration keys.
8. Keep FDD coverage for configurable behavior. New direct edits do not rewrite interview decisions/history;
   re-preview the interview to see drift. FDD apply and direct edits invalidate one another's stale review snapshots.

Do not build a generic schema-driven settings UI or route everyday edits through hidden FDD interviews.
Share actual owner validation and configuration persistence instead.

## Payment terms

`/settings/payment-terms` under Setup lists immutable shared definitions and creates new codes. This is domain-owned setup in `payment_terms.terms`, not arbitrary Configuration storage. Web and trusted-local CLI use `DERP.PaymentTerms.PaymentTermOperations`; existing `PaymentTerm` validation and database uniqueness remain authoritative. Separate `ReadPaymentTerms` / `CreatePaymentTerm` checks, audited inserts, antiforgery and stable definition UUID replay checks protect creation. Definitions cannot be edited or deleted; no migration, default change or document repricing occurs.

Customer/vendor financial settings select a default and now link to this catalog. Invoice overrides select from the saved catalog, with blank meaning the order’s captured term. Due-date overrides remain separate. See [payment terms and credit](payment-terms-and-credit.md) for FDD mapping and supported rules.

## Runtime configuration diagnostics

The web host resolves the configuration database connection from YAML plus environment/command-line
overrides **before** creating the database provider. Final setting precedence remains YAML → database →
environment → command line. This keeps the provider and settings editors on the same selected database.
Changing the database connection requires restarting the host.

Provider logs identify the database host/port/name and environment at startup, successful load/reload counts,
and optional load failures. Debug logs show each polling attempt. Credentials and setting values are never
logged. A tolerated database failure retains the last loaded settings and polling retries normally.

## Sales posting accounts

- `/settings/sales-posting` is the routine editor; posting validation errors link here, not to an FDD interview.
- `DERP.OrderToCash.SalesPostingSettingsOperations` owns authorized, audited, atomic scoped saves through
  `DerpConfigurationStore`. Required mappings are Receivables, Revenue and Cash; optional mappings are
  ShippingRevenue and TaxPayable. Blank optional selections explicitly mask inherited mappings in this scope.
- Active account dropdowns are filtered by role type. `SalesPostingPolicy` shares role definitions and validation
  with FDD: distinct accounts, active/correct types, Cash agreement with Purchasing, and no changing an AR
  control account with posted activity. Required accounts cannot be omitted on this screen.
- Snapshot versions include inherited/inactive/deleted configuration and account versions. Stale forms must be
  reloaded. Other settings/environments and existing metadata are preserved; unchanged rows are not rewritten.
- The existing `sales-tax-and-posting` v1 questions cover these exact keys and account prerequisites. No new
  configuration keys, policy defaults or interview semantics are introduced. Direct saves invalidate stale FDD
  review fingerprints; they do not rewrite decisions or claim tax/provider readiness.
- The “Currently loaded account” column compares runtime values with database values/sources and explains polling/host overrides.
  Saving never posts documents. Receipt posting means cash actually received (Cash debit / AR credit), not a
  promise to pay, card processing, order funding assignment or invoice application. Expected receipts can stay draft.

## Purchasing posting accounts

- **Setup → Purchasing posting accounts** (`/settings/purchase-posting`) maintains the four core
  mappings: Inventory (Asset), ReceivedNotInvoiced (Liability), Payables (Liability) and Cash (Asset).
  All are required and distinct; Cash must agree with Sales when configured.
- `PurchasePostingSettingsOperations` owns authorized, audited, atomic environment-scoped saves.
  It reuses the account picker, including explicit account creation in the same transaction.
  Inherited/inactive/deleted configuration and account versions participate in stale-save checks.
  Metadata, unrelated settings and other environments remain unchanged; no-op saves preserve versions.
- Inventory, receipt-accrual and AP mappings with posted activity cannot be moved here. A separate
  accounting migration/reconciliation plan is required. Saving does not post documents, activate
  inventory costing or verify runtime readiness. Loaded values, scope, inheritance and override/
  polling limitations are displayed just as on Sales setup.
- New `purchasing-posting` FDD v1 maps these exact four keys and uses the same owner policy,
  including shared Cash and posted-control protection. Direct saves and FDD apply invalidate stale
  reviews in either direction. Existing published interviews are not upgraded or rewritten.
- Missing/inactive core mappings link to this screen from purchasing receiving, vendor invoices
  and payments. Freight/tax expense failures link to the separate invoice-charge screen.
  Rule failures also offer the relevant setup destinations; retry uses the original command UUID.

## Purchase invoice charges

- **/settings/purchase-invoices** maintains separate active Expense accounts for inbound freight
  and nonrecoverable tax actually billed by vendors. No rates, tax provider, carrier estimate,
  recoverable-tax policy or landed-cost allocation is inferred.
- PurchaseInvoiceChargesSettingsOperations owns authorized, audited, atomic environment-scoped
  saves through DerpConfigurationStore. Version snapshots include global/scoped/inactive/deleted
  values and GL account versions. Unchanged saves preserve versions and metadata; stale saves
  require reload. Runtime loaded values, inherited sources and polling/override caveats are shown.
- PurchaseInvoiceChargesPolicy is shared with purchase-invoice-charges FDD v1. It checks active
  Expense types and distinct freight/tax mappings; direct edits and reviewed FDD application
  invalidate affected stale snapshots without rewriting decision history.
- Keys: Purchasing:Accounts:FreightExpense and Purchasing:Accounts:PurchaseTaxExpense.
  Existing base purchasing mappings are preserved. Nonzero invoice charges require eligible
  accounts when posting; legacy zero-charge invoices need no new mapping.

## Select or create posting accounts

Sales posting and purchase invoice settings share `_AccountPicker.cshtml`. Each role shows its
Select existing / Create new choice first, then its fixed required type and common US
number ranges. Creation fields are Number, then Name. Ranges are guidance, not enforced numbering.
Inactive accounts are excluded from selection; creation always produces an active account.

Creation is an explicit part of Save settings, not an independent AJAX insert. The owning
settings operation checks ReadConfiguration, WriteConfiguration and CreateAccount, fences the
original snapshot, derives type from the role, validates the resulting complete mappings,
and inserts accounts plus configuration in one audited serializable transaction. Errors,
duplicates, stale forms and denied access cannot leave orphan accounts or partial mappings.
Existing AR-history and shared-Cash restrictions still apply. Select mode ignores creation
fields; failed saves retain the attempted mode/number/name. No nested forms are used.

Without JavaScript, both sets of fields are visible and the explicit mode still selects which
ones are used. JavaScript only reveals the relevant fields and adjusts browser-required flags;
it neither allocates a number nor submits a form. The standalone New account screen uses
Type → suggested ranges → Number → Name, with live range guidance and all hints available
without JavaScript. Existing account types and numbers remain immutable.

FDD mapping notes: these are the same sales-tax-and-posting v1 and purchase-invoice-charges v1
bindings described above; creation supplies their GL-account prerequisite rather than adding a
new policy, setting key, automatic default or interview option. Existing reviewed plans become
stale when account versions change and must be refreshed.

## Simulated sales tax

- `/settings/tax` is linked from Setup, Home, sales posting and order delivery/tax. Two independent forms separate **Rate components** (percentage rows and shipping taxability) from **Customer exemptions** (customer/reason rows). Each has its own save, validation feedback, antiforgery and optional preview. Save one section before editing the other; a page reload does not preserve unsaved edits in the other form. Use the existing sales-posting editor for the tax-payable liability account.
- Matching components are additive, never compounded. Unscoped rows apply everywhere; optional paired country/region codes select rows by ship-to destination. When scoped rows exist, an unmatched destination blocks calculation. Per-line/component rounding is unchanged. Empty rates mean simulated zero tax, not an exemption.
- `TaxSettingsOperations` owns independently authorized reads/writes, scoped atomic audited persistence, inherited/inactive/deleted snapshot fencing and existing-customer validation. `StubTaxOptions` shares validation with runtime and FDD. Metadata/unrelated keys are preserved and unchanged scoped values are not rewritten.
- `Tax:Stub:Exemptions` is a JSON array of `{customerId, reason}`. Unique existing customer UUIDs and explicit single-line reasons (1–500 characters) are required. Inactive customers can retain exemptions. An exemption zeroes merchandise and shipping taxable amounts and retains configured rates plus customer/reason in calculation evidence. No certificate verification, expiry or legal exemption determination is performed.
- `SaveRates` writes only rates/shipping; `SaveExemptions` writes only exemptions. Section-specific snapshot tokens include inherited/inactive/deleted entries for that section; exemption tokens also include customer choices. Editing one section does not stale the other or pin its inherited values into the environment. Same-section stale saves remain conflicts. Existing full-settings saves retain combined validation and concurrency checks. Both commands currently retain the existing configuration read/write authorization; no new permissions or tax policy are invented.
- Remove a row to revoke it on save. Each Preview / add row uses unsaved values from its own form and saved database values from the other section, never unsaved edits in another form or runtime overrides. It writes no configuration or document history. Percentage inputs are converted to fractional configuration rates; the diagnostic table shows saved sources and currently loaded values. Existing FDD definitions/keys remain unchanged; section saves still invalidate affected FDD review snapshots.
- Web and CLI compose exemptions into the provider. Polling/host overrides still apply. Changes affect subsequent explicit calculations only; review/recalculate draft orders. Accepted orders and historical invoices retain their original evidence.
- Original sales-tax-and-posting v1 remains unchanged; the supplemental `simulated-tax-exemptions` v1 FDD covers the new key, prerequisites and explicit clearing. Direct saves and FDD reviews invalidate one another's stale snapshots without rewriting decision history.

## Email behavior

- Do nothing: `Email:Provider=null` (literal string); deliberately discards email.
- Save files: `Email:Provider=filesystem` plus an explicit absolute `Email:Directory`.
- Switching to Do nothing preserves the previous directory, ignoring the inactive submitted field.
- SMTP supports required STARTTLS/implicit TLS, optional password authentication, write-only credentials and bounded send timeouts. Existing configuration storage is plaintext; encrypted sensitive settings are deferred.
- Send test email is a separate antiforgery-protected, authorized, rate-limited action against freshly saved configuration plus deployment overrides. Server acceptance does not guarantee inbox delivery; errors are sanitized, and retries are explicit.
- Save does not create directories, send test email or claim delivery readiness.
- The page shows both current database-resolved values/sources and the running host's loaded configuration.
  A saved database value can be overridden or not yet reloaded. No auto-send or automatic filesystem probes.
- Configuration writes carry common audit/concurrency fields. FDD history is not a full settings-edit history.

Tests cover antiforgery, invalid input/unsupported adapters, scope/metadata preservation, permissions,
inherited-value concurrency, stale saves and interoperability with FDD plans.

## LLM management

LLM policy is more than settings: `DERP.Llm` owns schema `llm` for durable catalog metadata/prices, multiple approved models per provider and named environment-scoped System One/System Two profiles. The selected default profile supplies the default System One. Connections alone remain in DERP.Configuration, preserving secret redaction, inheritance, blank-preserves/explicit-clear behavior and optimistic saves.

The management section is nested under Setup with overview, provider, model/price and profile subitems. Browsing is database-only; refresh explicitly through `llm catalog refresh`. Paid diagnostics select an approved saved model, require independent `TestLlmConnection` authorization and antiforgery, and retain bounded public-HTTPS-only transport without retries. Saving policy never calls inference.

FDD v3 records reviewed policy intent only; v1/v2 retain legacy provider-preference mappings, not profile defaults. No automatic model approval or default backfill. See [LLM management](llm-management.md) for operations, migration and security boundaries.


## EDI vendor setup

`/edi` owns EDI navigation, trading-partner maintenance and the X12 support guide. This is domain-owned setup in `edi.partners`, not Configuration key editing. `DERP.EdiIntegration.PartnerOperations` owns authorized, audited, optimistic saves and atomic explicit imports; vendor links are UUID-based and unique. PO and vendor records link to contextual enrollment. FDD `edi-partner-enrollment` v2 records review intent only; v1 stays unchanged. See [integration limits](../src/integrations/DERP.EdiIntegration/README.md).
