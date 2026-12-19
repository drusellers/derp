# Promote composed customer view to the main record

Canonical GET `/master-data/customers/{id}` now serves CustomersController.Detail, retaining screen key sales.customers.detail and route name customer.detail. The old `/{id}/detail` and `/{id}/detail/layout` aliases have been removed. Customer maintenance is `/{id}/edit`, creation remains `/new`, and layout editing is `/{id}/layout`.

Record navigation from the customer list, EDI, invoices and sales-order documents uses the named canonical route. Explicit maintenance/terms/address links continue targeting Razor Pages Edit and its versioned/antiforgery handlers; address/terms redirects keep their edit-screen fragments. New-record/basic saves stay in maintenance for related setup. Posting to the read-only canonical record returns 405. No legacy mutation forwarding or unsafe redirect of POST bodies was introduced.

Updated routing, composition and agent docs, relevant route/maintenance tests, and the tax test's record-link expectation only (its pre-existing tax calculation failure was not changed). Solution build, 44 focused Web tests and 52 disposable-database browser tests passed. Local host restarted with existing database/diagnostics; verified Customers list → main record → Edit customer → main record → Edit role layout in a real browser. No schema migration, layout changes or business saves performed in live verification.
