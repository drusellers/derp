# Phase 4 — persisted screen layouts

## Agreed scope
Dru selected one explicitly designated **global default per screen**, with multiple saved alternatives and code fallback when no saved default exists. Management is an authorized JSON API; no editor or company/role/user assignments yet.

## Approach
- New small `DERP.UI` persistence capability (no ASP.NET dependency) owns `ui.screen_layouts` / `ui.widget_placements`; migrations remain in DERP.Migrations. This boundary lets the migration host avoid referencing DERP.Web.
- Audited layout aggregate, UUID optimistic Version, global-only Scope and IsDefault partial uniqueness. Atomic full placement replacement and default switching; scoped PostgreSQL advisory lock serializes screen-level writes. Stable placement UUIDs allow repeated widget keys. No entities/DbContext in configuration.
- Code screen/region catalog plus widget-owned typed v1 presentation configuration (contact/credit visibility). Strict JSONB object/config-version/geometry validation; no arbitrary partial names/types/routes in storage. Persist 12-column/row placement coordinates and render validated geometry with native CSS.
- Every resolution probes selected layout ID/version; bounded immutable payload cache is keyed by that revision. Save/default-switch invalidation is immediate across host instances on their next probe, with retry on concurrent probe/payload changes. No saved selection = code defaults; database failures are not disguised as empty configuration.
- API reads/writes enforce layout permissions; writes require antiforgery and expected Version. View composition independently applies visibility, definition/config validation, enabled capability and business authorization before loading. Inspector reports selected layout, revision/cache and exclusions.
- No migrations applied to an existing user database automatically. UI-only presentation settings introduce no business policy/FDD change.

## Verification
Implemented and verified with repository-safe disposable databases:
- Solution build succeeded (two existing nullable warnings in Web tests).
- 49 focused Web tests passed, including typed normalization/cache bounds, native composition, real PostgreSQL API writes, target/prior-default authorization, stale/concurrent saves, rollback, cross-host API/SQL/TRUNCATE invalidation, deep-invalid JSON, database constraints, guarded Down/reapply, zero-record fallback, hidden/denied/duplicate widgets and reserved-root layout diagnostics.
- Seven migration tests passed: current snapshots, fresh application, repeated application and idempotent SQL scripts.
- 38 JavaScript and 26 browser tests passed. Six new saved-layout browser cases cover both themes at 320/768/1440 pixels without JavaScript, grid coordinates, stacking and label/static-content separation.
- Full Web run: 769 passed, two failed. The related trace assertion expected the pre-layout-probe command count; it was corrected and passed in the final focused run. The remaining pre-existing Sales_tax_addresses_shipping_and_invoice_posting_work_through_UI_and_API failure is unchanged (expected 49.5, actual 55). No second full run was claimed.
- Deployment migration is included but was not applied to an existing user database. No layout editor, personal/company/role assignments, deferred loading or business-policy/FDD changes were added.
