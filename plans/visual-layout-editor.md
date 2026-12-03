# Visual customer role layout editor

## Scope
Progressively enhance the existing Razor role layout form, not a dashboard framework or a replacement persistence boundary. No migrations, layout seeds, business queries, new API, dependencies or authorization changes.

## Interaction
- Code-defined Summary/Main/Aside drop zones; repeated occurrences are individual named boxes.
- Grip-based Pointer Event movement and bottom-right width-only resize; 12-column snap based on each region's content width/gaps.
- Mouse, pen, touch, keyboard reorder/resize and native form alternatives. Escape, outside/unsupported drops, lost capture and pointer cancellation preserve original draft state.
- One real set of native controls per occurrence. Selected box reveals settings below the canvas; native JS-off view remains fully functional.
- Preserve unsupported configuration for explicit removal, disabled features, visibility, typed settings, height and other occurrences. Movement deliberately clears only the moved occurrence's explicit starts. Preview is schematic for row position/height, not business data.
- Reindex names/IDs/labels, action indexes and end-of-form hidden false-checkbox fields together. Native validation reveals the first invalid hidden panel and opens its position details.
- Existing Add/Remove draft posts, Save copy-on-write/CAS and Reset assignment CAS remain unchanged. No autosave/network calls from gestures.

## Verification
Completed: solution build (zero warnings/errors), 9 focused Web tests, 45 JavaScript tests and 56 disposable-database browser tests passed. Inspected desktop/light and mobile/dark canvas screenshots.

Pure JavaScript snap/drop tests; existing native and JS-enhanced layout/anatomy browser coverage; additional real mouse and CDP touch drag/resize tests in both themes and desktop/mobile. Includes Escape rollback, forbidden regions, keyboard operations, hidden validation, repeat-specific false checkbox/configuration persistence across draft posts, unique field IDs, saved/reloaded region/width and reset. Run all browser checks on disposable migrated databases. Live verification must not save layouts or business records.
