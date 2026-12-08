# OTC/PTP wizard conversion and RTR learning definition

## Agreed scope

- Implement shared navigation-first, read-only, document-attached OTC/PTP wizards.
- Stateless bookmarks and step URLs, not persisted learning sessions or business state.
- Reuse existing authorized lineage, fulfillment, credit, finance and operation-preview queries once per request; no per-step reloads or command handlers in wizards.
- Extract existing order next-step explanations from the Razor PageModels into shared instructional adapters, preserving conventional operation behavior.
- Actual business evidence and progress remain independent from the selected instructional step. Partial quantities, repeated activities, prepayment and concurrent fulfillment/billing/settlement are explicit.
- Process disablement/Independent mode rejects wizard requests before any document lookup. Standard ERP execution remains independent.
- Dru chose RTR **learning-definition** scope: add Return to Refund lessons/map, explicitly unavailable operations, no fake RMA/receipt/credit/refund routes or statuses. Do not confuse ReturnOrder approval correction with merchandise returns. No return accounting or costing is invented.

## Implementation checklist

- [x] Typed process steps, capability-unavailable metadata and reusable context cache.
- [x] Authorized OTC/PTP context adapters, pure evaluations and extracted hints.
- [x] Shared wizard attachment/step UI, generic metrics/destinations, effect/evidence presentation and real ERP links.
- [x] Library/document-screen entry points; stateless return navigation (new-tab links preserve unsaved ERP form input).
- [x] RTR conceptual definition and unavailable capability explanations.
- [x] Unit, HTTP/authorization, feature-disabled and business regression tests; browser checks.
- [x] Documentation and glossary updated to distinguish implemented wizards from optional session persistence and future return operations.

## Verification

- Solution build passes; existing nullable warnings remain in RecordedHistoryTests/StatusBarTests when recompiling the test project.
- Focused acceptance/regression run: **120 tests passed**. Includes both complete OTC/PTP business flows with guided presentation enabled/disabled, actual partial-application wizard progress, closure independent of settlement, authorized real-order attachment, context-cache reuse, one context-resolution trace per request, no writes from learning navigation, root-read denial before queries, and no subject UUID disclosure on denied business-number attachment.
- **9 Playwright tests passed**, with guided presentation explicitly enabled against a uniquely named fully migrated disposable database (removed afterward): existing module/documentation navigation, long-label/mobile diagram geometry, OTC/PTP lesson navigation, and RTR unavailable-capability UX.
- No changes to subsystem or business-operation source, schemas, decision/command identities, accounting rules or sample data. No learning-session persistence or return business capabilities were introduced.
- Full historical suites with previously documented unrelated fixture/assertion failures were not rerun for this change.

## Entry points

Enable `Processes:Enabled` (`Processes__Enabled=true`) and choose Guided or Assisted mode. Use Documentation → Business process library → Start or resume guided walkthrough, or open `/processes/order-to-cash` / `/processes/procure-to-pay`. Attach by exact order number or follow an owning document's guided link. RTR lessons use `/processes/return-to-refund`; static reference remains `/documentation/processes#return-to-refund` even when guided presentation is off.
