# Standalone expense vendor bills

## Agreed scope

- Enter vendor bill lives on Vendor invoices under Procure to Pay.
- Expense-only lines; no PO or physical receipt, asset coding, automatic tax, recoverable tax, inventory valuation, credits or email processing.
- MCP uses the existing Web host with Streamable HTTP, local dev/test only.
- All adapters call PurchasingAccounting. Draft creation never posts automatically.

## Shape

Extend the existing Payables Invoice with an explicit kind (existing receipt-matched = 0, expense bill = 1), nullable PO identity and a separate expense-line table referencing GL accounts. Keep receipt lines/foreign keys untouched. Both kinds share numbering, vendor invoice duplicate protection, AP reports, payment application, posting/cancellation history and immutable posted documents.

Creation accepts a stable caller invoice UUID, active vendor, external bill number, invoice date, optional terms/due-date override and 1–100 positive two-decimal expense lines. Capture vendor/terms evidence and account UUIDs. Draft content is captured atomically; cancel/recreate to correct it in this initial slice. Future email importers can supply reviewed draft requests and stable IDs through the same interface, never arbitrary SQL or automatic posting.

Expense-bill posting debits each coded expense and credits configured AP. Validate active Expense accounts again at posting. No receipt-accrual/Inventory/freight-tax mappings needed for expense bills. An ordinary posted payment settles either invoice kind. Order-assigned payments cannot settle unrelated standalone bills.

## Implementation/checklist

1. Invoice model, expense-line guards and additive migration, preserving existing data/history.
2. Authorized/idempotent create, preview, post, cancel, read/list/lookups; shared AP settlement and reports.
3. Versioned create/post expense-bill graphs; retain old receipt-posting graphs exactly.
4. Vendor invoice list/New/detail UI with multi-line coding, precise copy, input retention and learning content.
5. HTTP operation endpoints using current envelopes/antiforgery. CLI invoice create --file and existing post/cancel/payment commands.
6. Official MCP SDK endpoint with explicit tool allowlist, local/Host/Origin checks and no browser-cookie authority. Read/create/preview/post/cancel/payment/application tools, no automatic execution.
7. Disposable-database tests for accounting, duplicate/retry identity, denied access, stale state, precision, missing/inactive accounts, migration upgrade and all transports; browser checks. Never migrate or mutate Dru's running company automatically.

## Implementation status and verification

Implemented the model/migration, shared bill/post/cancel/settlement boundary, UI and learning content,
HTTP API, explicitly registered SDK MCP tools and CLI. See `docs/vendor-bills.md` for use and deployment.

Final sequential checks passed: 11 bill accounting tests, 9 UI/API/MCP/security tests, 20 CLI/parsing
checks, 4 migration checks, 4 Payables tests, and 2 full browser flows (JS and no-JS, both themes and
320/390/768/1440). Earlier complete Accounting and CLI suite runs each passed 190 tests.
The wider Web suite is not green: unrelated navigation, planning and autofill assertions remain.
A parallel final repeat stalled and was cancelled; sequential feature checks were rerun successfully.
No claim of a green full solution test run is made.

The migration has **not** been applied to Dru’s running company database, and the existing server
has not been restarted by this implementation. All integration/browser writes used disposable DBs.

## Configuration/FDD

No new policy/configuration keys. Expense coding is transaction data; AP uses existing Purchasing:Accounts:Payables. Existing purchasing posting configuration remains authoritative; there is no purchasing-posting FDD definition to claim or modify. Payment-term defaults use the existing payment-terms-and-credit definition; expense coding is transaction data, not an interview answer. No required inventory/receipt setup for standalone bills. MCP transport is a local host interface, not a business policy selection.
