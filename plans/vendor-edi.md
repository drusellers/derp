# Vendor EDI setup and purchase-order X12 preview

## Context
- Purchase orders need a vendor-aware EDI action: view X12 when configured, otherwise a setup callout.
- Trading partners currently have no customer/vendor relationship.
- Existing `DERP.EDI` is a dependency-free generic codec and file-based profile library, not a typed PO adapter. Existing `/edi/partners` screens can be extended rather than replaced.
- Scope: vendors and purchase orders now; customer/sales-order integration later.

## Confirmed decisions
- Generated outbound 850 preview only; no durable documents or delivery.
- PostgreSQL-backed setup in a new integration DLL.
- Vendor enrollment only for now; explicit Vendor role, customer support deferred.
- One linked profile per vendor, including inactive profiles (reactivate/edit rather than create duplicates).
- Bounded DERP demo 850 mapping for 00501 / 005010; no real partner-guide compliance claim.
- Explicit preview-and-confirm import of the existing server-local catalog; preserve UUIDs, leave source files untouched, and require manual vendor assignment.

## Approach

### Ownership and persistence
- Keep dependency-free `DERP.EDI` and its CLI/profile JSON format intact. Add `src/integrations/DERP.EdiIntegration/` for database-backed enrollment and PO preview orchestration; it references EDI, common data/abstractions and the necessary vendor/purchasing/inventory read models. Business modules do not reference EDI.
- Own an `edi` schema through `EdiDbContext`. Store stable profile UUID, normalized case-insensitive unique code, name, envelope agreement/allowlist, active flag, explicit role, nullable VendorId, and shared audit/concurrency fields. Persist profile fields through an explicitly mapped owned structure (including allowlist), not an opaque vendor flag.
- Database checks permit `Vendor` only with VendorId and `Unlinked` only without it; Unlinked is reserved for imported legacy profiles. Restrictive cross-schema FK and unique non-null VendorId enforce one profile per vendor. Customer is not an offered role yet. Retain/deactivate rather than delete.
- Typed setup/query operations enforce validation, explicit authorization via existing abstractions, current actor stamps, optimistic version checks and atomic saves. Reuse codec profile validation and export the original portable `TradingPartner` shape without ERP-only metadata. Existing dev authorization remains permissive, not production IAM.
- Register the new context with shared audit infrastructure and standalone migrations after Vendors. No startup migration, seeding or implicit import.

### Setup and navigation
- Add `/edi` overview with setup steps, Trading partners and X12 document support. Give EDI its own navigation heading, moving the current scattered partner/support links under it; retain `/edi/partners`, `/edi/partners/edit/{id?}` and `/edi/documents` routes.
- Extend the existing partner list/editor rather than build another enrollment screen. Show relationship type and linked vendor number/name as a record link. New enrollment requires an active vendor; existing inactive vendors remain visible for history and cannot silently switch relationships. Once linked, retain that vendor relationship; reassigning a profile is outside this slice.
- PO/vendor contextual links preselect VendorId, suggest code/name only (never invent ISA/GS identifiers), and preserve a validated source PO/vendor return target through save. If that vendor already has a profile, open it instead of offering a duplicate. No arbitrary return URL.
- Add the same partner status/setup link to the saved vendor editor; no customer/sales UI changes.
- Add an explicit local-catalog import preview/confirmation page. Only read the fixed server-owned catalog path, with bounded input and safe error messages; no user-supplied filesystem path. Validate all rows, display the proposed unlinked records and bind confirmation to a source-content fingerprint. Re-read on POST, fail on changed input or UUID/code conflicts, and import all-or-nothing through the setup boundary with antiforgery. Exact repeated imports skip identical legacy rows without overwriting edited/linked database profiles; conflicting rows require manual resolution. Preserve original stamps as legacy provenance separately from current import auditing. Never write/delete the source catalog.

### PO action and preview
- Place a compact EDI section adjacent to the order workspace, separate from accounting actions. Unlinked vendor: “Set up this vendor as an EDI trading partner” callout. Linked vendor: “View X12 doc” plus partner link. Inactive/incomplete/unsupported setup leads to clear blockers and an edit link, not a fresh enrollment or misleading enabled export.
- Add `/edi/purchase-orders/{id}/x12` with PO/vendor/profile links, segment-per-line HTML-escaped text and a `.preview.x12` download of the same generated content. Recheck all prerequisites on direct view/download requests, not only in the PO UI.
- Read a consistent, authorized snapshot of the PO, profile, vendor and needed item/UOM data; do not call purchasing write operations or change lifecycle, audit versions, stock, GL or configuration. Allow previews of nonempty POs in any lifecycle state and show the current state prominently; draft/cancelled/rejected previews are not commitments.
- Support only an active Vendor-linked profile permitting 850 with ISA 00501 and GS 005010. Preview always uses `T`, even if the saved agreement says P/I; display this override, validate against a test-only copy of the agreement, and never change the saved profile. Use fixed demo control numbers with matching trailers, no sequence allocation, and an explicit “Preview only — do not send” warning outside the raw payload.
- Define the limited mapping in code/docs: ISA/GS local sender → remote vendor, ST 850, BEG original standard order with retained PO number/date, PO1 ordered line number/quantity/agreed unit cost, retained vendor item number as VP when present, and a validated supported stocking-UOM mapping; CTT and computed SE/GE/IEA counts. Use actual stocking units, never assume EA. Do not fabricate currency, postal addresses, delivery dates or vendor item references. Omit unsupported optional data.
- Use invariant decimal/date formatting without rounding source values. Reject unsupported UOMs, field lengths, non-ASCII or X12 delimiter characters (including component/repetition separators in scalar fields) with actionable errors; never strip/truncate or substitute IDs. Pass output through `X12Codec.Write/Read` and outbound `TradingPartner.Validate`.
- Update capability text to distinguish this limited outbound demo mapping from typed reading, partner-guide validation, delivery or ERP ingestion. Do not mark the full 850 checklist complete.

### Documentation and guided setup
- Add enrollment FDD v2 with stable question IDs and explicit vendor-role/linkage, database/import and demo-preview mapping notes. Preserve v1 source and answered sessions; both remain review-only, with no executable values inferred from essays.
- Update glossary, module/source map, migration/setup docs and AGENT EDI guidance to reflect the new boundary and storage while retaining transport/customer deferrals.

## Files to modify
- New `src/integrations/DERP.EdiIntegration/`: project, enrollment entity/configuration, `EdiDbContext`, DI, setup/import/query operations and demo 850 mapper/preview service, README.
- `derp.slnx`; `src/hosts/DERP.Web/{DERP.Web.csproj,Program.cs}`; `src/hosts/DERP.Migrations/{DERP.Migrations.csproj,ModuleContexts.cs,Migrations/Edi/}`.
- `src/hosts/DERP.Web/Pages/Edi/Index.cshtml{,.cs}` (new), `Partners/{Index,Edit}.cshtml{,.cs}`, `Partners/Import.cshtml{,.cs}` (new), `PurchaseOrders/X12.cshtml{,.cs}` (new), `Documents.cshtml`.
- `src/hosts/DERP.Web/Pages/Shared/_Navigation.cshtml`; `Pages/ProcureToPay/Orders/Details.cshtml{,.cs}` and `_Edi.cshtml`; `Pages/MasterData/Vendors/Edit.cshtml{,.cs}`.
- `src/business-configuration/DERP.FunctionalDesign/Definitions/edi-partner-enrollment-v2.md` (new); preserve existing v1. Update FDD catalog/binding tests as required by version discovery.
- New `tests/DERP.EdiIntegration.Tests/`; `tests/DERP.Web.Tests/EdiWebTests.cs`, PO/vendor tests and database fixtures; `tests/DERP.Migrations.Tests/`; FDD tests; browser test under `src/hosts/DERP.Web/ClientApp/browser-tests/`.
- `src/integrations/DERP.EDI/README.md`, `src/README.md`, `AGENT.md`, `docs/{database-migrations,glossary,settings-screens,purchase-to-pay}.md`. No change to generic CLI serialization contracts.

## Reuse
- `TradingPartner.Validate` in `src/integrations/DERP.EDI/TradingPartner.cs`.
- Existing partner enrollment/edit/export UI in `src/hosts/DERP.Web/Pages/Edi/Partners/`.
- Existing X12 support checklist in `src/integrations/DERP.EDI/README.md` and `/edi/documents`.
- PO `OrderDate`, stable vendor reference, ordered lines and retained `VendorItemNumber` in `src/subsystems/pms/DERP.Purchasing/Entities/PurchaseOrder.cs`; no ship-to or currency fields to fabricate.
- Separate-context migration runner in `src/hosts/DERP.Migrations/ModuleContexts.cs`; schema must run after Vendors.
- Versioned review-only enrollment definition at `src/business-configuration/DERP.FunctionalDesign/Definitions/edi-partner-enrollment.md`; add a new version rather than rewriting answered v1.
- `tests/DERP.Web.Tests/EdiWebTests.cs` already covers save/export/staleness/deactivation/antiforgery; port it to database-backed setup.

## Steps
- [x] Confirm scope and inspect existing codec, profile editor, PO data, persistence and migration patterns.
- [x] Resolve demo version/guide and explicit legacy-file import.
- [x] Add integration project, database model/constraints, setup boundaries and reviewed migration/snapshot.
- [x] Port partner maintenance/export to the database; add explicit atomic legacy import.
- [x] Add EDI overview/navigation, vendor role/linkage and contextual enrollment/return flow.
- [x] Add bounded demo mapper and read-only PO view/download with clear blocker states.
- [x] Add tests, versioned FDD and documentation; preserve unrelated working-tree changes.

## Implementation results
- Added `DERP.EdiIntegration`, PostgreSQL migration, vendor enrollment/import, EDI navigation and contextual PO/vendor links, and read-only demo 850 view/download. The EDI panel is the first content at `#order-workspace` in both funding and billing modes.
- Build succeeds. Passing checks: integration 18, codec 38, CLI EDI 5, FDD document tests 18, migrations 4, targeted web/navigation 16, browser 2 (JavaScript on/off; mobile/desktop and light/dark).
- Full web suite: 584 passed / 8 failed (592 total). All eight failures reproduced on untouched HEAD: autocomplete convention, two empty planning-page cases, and five older purchasing/planning assertions. No unrelated fixes included.
- Reviewed generated idempotent SQL, verified fresh install/reapply on disposable databases, applied the additive migration to the selected local worktree database, and restarted port 5263. Requested PO and `/edi`, `/edi/partners/edit` return 200; browser screenshots confirm the PO enrollment callout is visible immediately at `#order-workspace` for its currently unlinked vendor. No real partner enrollment/import was performed.
- Browser review uses the separate `derp_edi_browser_review` database; no reset of the user database. Temporary baseline worktrees were removed.

## Verification
- Unit/DB tests: role/FK/check/uniqueness constraints (including simultaneous duplicate links/codes), stale updates, authorization denial, audit stamps, retention/deactivation and unchanged portable JSON export. Imported profiles stay unlinked until explicitly assigned.
- Import tests: absent/invalid/oversized catalog, changed confirmation fingerprint, duplicate/conflicting UUID/code, repeated import, rollback on any conflict, preserved provenance and untouched source file; GET never mutates.
- Mapper fixtures: local sender/remote receiver, PO date/number, ordered lines and retained costs/vendor item numbers, fractional quantities/costs, multiple UOMs, free lines, correct counts/control matching, test override on P/I profiles, round-trip codec/profile validation. Missing item codes/UOM mappings, delimiter injection, Unicode, overlength values and unsupported agreements must fail clearly.
- Web tests: no partner → preselected enrollment → save → return to originating PO → view/download; vendor editor/list links, imported unlinked profile assignment, inactive vendor/profile, missing 850, unsupported versions, empty orders, invalid IDs, stale edits and missing antiforgery. Direct preview/download must enforce the same checks as the visible action.
- Assert preview/download performs no database writes or control allocation; show lifecycle caveats for Draft/Rejected/Cancelled/Closed. Ensure escaped HTML and safe download filenames.
- Run targeted integration, Web, EDI/CLI, FDD and migration tests; build the solution. Generate/review idempotent migration SQL and test clean install/reapply using disposable PostgreSQL databases only. Check context snapshots and fixture initialization include EDI.
- Add/run a browser happy-path test and manually review the requested PO at `http://localhost:5263/procure-to-pay/orders/f6fa239a-45d8-4650-9a6a-579de8586050#order-workspace`, `/edi`, `/edi/partners/edit` and `/edi/documents`. Apply reviewed migrations explicitly before UI testing; never reset the user's database.
- Existing working tree contains substantial unrelated changes, including target PO/navigation/FDD files; preserve them and review only this feature's diff. No implementation or tests were run during planning.
