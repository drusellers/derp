# Subsystem-scoped API routes

Operational HTTP paths are prefixed by their owning subsystem, using the same primary resource / explicit inquiry-owner classification as the API reference. Existing adapter tags and related effects do not determine ownership.

- OMS: sales-order commercial commands, approvals and immutable fulfillment results.
- WMS: facilities/bins, stock, execution and order-context allocations.
- FMS: existing Payables interfaces.
- PMS: purchase-order commercial commands, receipts, supplier items and scheduling.
- IMS: planning inquiries and proposals.
- MDM: existing customer-address interfaces.

Supporting endpoints retain their paths: root/status/schema/resources, antiforgery, UI metadata, logs, FDD, onboarding and process-owned demo freight offering catalogs. No TMS subsystem is invented. Razor/MVC, health and MCP routes are unchanged.

## Scope

- [x] Explicitly update endpoint route/group declarations; no hidden route rewriting.
- [x] Update discovery/schema links, HTTP callers, test requests, browser references and documentation.
- [x] Preserve the registered operation count and all methods/contracts/resource metadata.
- [x] Remove old operational paths without aliases/redirects.
- [x] Retain antiforgery, permissions, version fences, command UUID retries and atomic posting protections.
- [x] Add exhaustive ownership-prefix/legacy-absence metadata tests and bill-options/read/write/retry coverage.

This is a breaking pre-production URL change, not a database migration. CLI workflows use the existing direct-database module boundaries; their verbs/contracts are not renamed.

The before-change API Explorer inventory contains 126 operations: 83 operational-subsystem endpoints and 43 supporting endpoints. A before/after comparison of the live reference confirms the exact same method/path inventory after removing only the new subsystem segment: no lost, added or duplicate operations.

Verification: solution build and TypeScript check pass; 67 focused Web/HTTP tests and 7 browser tests pass. Coverage includes FMS bill options/create/post/pay/apply/retries, MDM address versions, OMS/PMS approval contracts, planning, warehouse work, permission denial and antiforgery. Live checks confirm canonical `/api/fms/payables/bill-options` returns 200, legacy `/api/payables/bill-options` returns 404, and `/api/antiforgery` remains available. Tests used isolated disposable databases; no company/development database migration or reset was performed.
