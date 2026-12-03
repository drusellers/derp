# Phase 5 first slice — Work as role overrides

Use the existing public workspace preference (`WorkspaceRole.Resolve`, shared `ErpRoles` catalog), not identity/claims. Preserve the selector's antiforgery POST/cookie/Open Work redirect and its existing query precedence.

- Role override is a per-screen/role assignment to an existing saved presentation layout. Do not clone layouts, merge placements or change global defaults. Templates remain shared/public presentation metadata.
- Effective precedence: selected role assignment → global default → code defaults; an explicitly assigned empty layout remains empty. Validate role IDs from the existing catalog. Invalid/missing cookies retain the current Sales fallback.
- Add audited/versioned `ui.role_layout_overrides`, unique screen/role and a composite FK enforcing same-screen layout references. Nullable LayoutId means inherit; retain cleared rows/Versions to prevent ABA races through the API. Screen/role identity is immutable.
- GET/PUT `/api/ui/screens/{screenKey}/roles/{roleKey}/layout`: read requires global ReadScreenLayouts; write requires global ManageScreenLayouts and target ReadScreenLayouts. Do not infer either permission from the workspace cookie. Preserve antiforgery/optimistic concurrency and per-screen transaction locks.
- Probe effective selection on every request in one EF command, then cache immutable shared payloads by layout UUID/Version only. Do not cache role selection or authorization. Inactive saved alternatives can be assigned. SQL assignment changes are visible on the next probe without event invalidation.
- Inspector reports resolved workspace role and selection source, including on the reserved root when span details truncate. No business policy/FDD change, auth implementation, layout editor, company/user assignments or auto-seeding.

## Results

Implemented the scoped slice above. Solution build succeeded with the two existing nullable Web-test warnings. Seventy focused Web tests and seven migration tests passed; after extending the native selector case with an actual Open Work GET and a default-Sales-assignment assertion, that case passed again. Coverage includes precedence/empty layouts, invalid cookie/query behavior, role/global payload sharing without selection leakage, two-host refresh, API/SQL changes, stale/concurrent writes, tombstone clear/reassign, Accounting without management/business/feature privileges, target read permission, FK/uniqueness/audit and Phase 4-preserving upgrade/guarded Down.

Thirty-nine JavaScript tests and 36 Playwright cases passed. The live Open Work browser suite initially failed against the uninitialized default business database; rerunning all selected browser cases against a newly created/migrated disposable database passed, with native JavaScript/keyboard/no-JavaScript selector behavior unchanged. The longer role/layout inspector header exposed a 320px overflow, fixed by wrapping composition metadata. The disposable browser database was dropped afterward.

No existing user database was migrated, no role bindings were seeded and no auth/editor/private assignments were added. Full Web suite was not rerun for this slice; the previously known sales-tax failure remains outside scope. API examples are in docs/composable-ui.md.
