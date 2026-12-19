# Phase 5 — customer role layout editor

Native Razor Pages at `/master-data/customers/{id}/layout`, linked from the authorized detail page. Work as remains a presentation preference. Edit the current role, with add/remove/hide, accessible reorder controls, 12-column width/position and row sizing, and widget-owned contact/credit options. No business reads inside the editor except authorized customer identity; no widget loaders, arbitrary JSON/path/type editor or new frontend framework. Native forms work without JavaScript.

Save is copy-on-write: one transaction checks assignment Version AND the effective source layout UUID/Version, creates an inactive layout with fresh placement UUIDs, and assigns it to this role. Do not edit shared/global templates in place. Keep old profiles as retained alternatives. Reset clears the assignment with CAS, restoring global/code fallback. Cookie-role changes across tabs must not save against the wrong role.

Require customer read and global layout read/manage for every page handler; owner operations independently authorize management and source read. Preserve antiforgery, strict typed validation and same-screen rules. Handle stale/invalid input without losing drafts; never silently discard unsupported placements/configurations.

No new schema/migration, auth, private/company assignments, dashboards or business policy/FDD changes.

## Results
- Solution build passed (two existing nullable warnings in Web tests).
- 71 focused Web tests passed, including five editor scenarios covering real PostgreSQL clone/save/reset, retained source/template isolation, invalid/empty drafts, stale assignment/source/role changes, injected mid-transaction failure rollback, racing saves, independent owner/page permissions, antiforgery, unsupported configuration and no widget data authorization/loading in the editor. After adding source-row locking against direct SQL edits, the five editor cases passed again.
- Seven migration tests passed; no model/schema change was required.
- 41 JavaScript and 44 Playwright tests passed. Eight editor cases cover 320/1440, light/dark and JS on/off, native add/move/resize/hide/options/save/reset, and switching Work as from an unsaved POST response without replaying its handler. Browser databases were disposable and dropped after testing.
- A canonical return-target marker prevents the shared JS enhancement from replacing the editor GET URL with its current POST-handler query. Existing screens continue preserving their current query/fragment.
- Restarted the non-watching localhost:5263 host with its existing database/diagnostics. Verified the supplied customer detail links to the editor and that Sales/Accounting show their existing placements, staying in the editor when roles switch. No existing layout saves, resets or migrations were performed during this live inspection. The final owner-only source-lock refinement passed the editor tests, was loaded by a final dev-host restart, and the live editor returned 200.
- Full Web suite was not rerun; its previously known unrelated sales-tax failure remains out of scope. Older layout profiles are retained; automatic cleanup and editors for other screens remain follow-ups.
