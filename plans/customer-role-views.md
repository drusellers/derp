# Customer detail role demonstration

Dru requested that Work as stay on the current screen, with open orders for Sales and terms for Accounting.

Implemented native hidden returnUrl + validated LocalRedirect (preserving repeated query values and updating Open Work's explicit role query). JavaScript preserves the current fragment; the native Apply role button remains usable without JS. No document form is submitted; the help warns that a reload may discard edits. Invalid/external targets retain the old safe Open Work fallback.

Added Sales-owned CustomerOpenOrdersInquiry and the compiled Razor sales.customer-open-orders widget. Customer-scoped ReadCustomerSalesOrders is checked by composition, every request-read cache access and the inquiry. One no-tracking projection reads the latest 20 nonterminal orders with bounded lookahead. No order balances/fulfillment are inferred. No schema or business-policy changes.

Verification: 51 focused Web tests, 40 JavaScript tests and 36 Playwright cases passed. Tests cover same URL/query/fragment, external redirect rejection, role-query replacement, customer filtering/terminal-state exclusion/bounds/no tracking, denial, duplicate read reuse, role layouts and existing composition. Browser tests run on a disposable migrated database and drop it afterward.

Local application: restarted the non-watching localhost:5263 dev host with its existing database and diagnostics enabled, without migrations. Sales/Accounting overrides were initially unassigned. Created two inactive presentation layouts through existing audited/antiforgery/CAS APIs, both retaining customer details: Sales adds open orders; Accounting adds AR terms/credit. Only those two role bindings changed; global defaults and business records were not changed. Verified the exact supplied customer URL using HTTP and a real browser, switching Accounting to Sales without leaving detail and seeing only the appropriate module widget. Refresh an already-open tab once to load the new header markup.
