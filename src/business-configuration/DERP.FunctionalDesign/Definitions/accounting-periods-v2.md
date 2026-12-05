# Accounting period setup

An accounting period groups activity by its accounting date. DERP supports January–December years with twelve calendar months. The chart of accounts is master data; journals and postings are transaction data. Period definitions and locks are configuration; close/reopen receipts are transaction evidence.

Routine setup remains Finance → Accounting periods (`/finance/periods`). This interview checks existing setup and retains reviewed intent only. It never creates, closes or reopens periods. Version 1 remains unchanged for retained interviews.

```fdd-definition
{"formatVersion":1,"id":"accounting-periods","version":2,"bindingVersion":1,"title":"Accounting period setup"}
```

## calendar
Which fiscal calendar does the business require?

**Mapping notes:** `calendar-months` records the supported calendar decision only. Other choices block application because custom fiscal calendars are not implemented. No setting key is written and no calendar is silently substituted.

```fdd-question
{"id":"calendar","kind":"single","required":true,"binding":"accounting-calendar","options":[{"id":"calendar-months","label":"January–December, twelve monthly periods"},{"id":"other-fiscal-year","label":"Another fiscal year or custom calendar (unsupported)"}]}
```

## setup-year
Which calendar year should be checked? Enter the four-digit year, for example `2026`. For a fresh v23 demo, use the year selected from today's UTC date by `mise run starter:v23`.

**Mapping notes:** The existing `accounting-year` prerequisite accepts years 1–9999 and checks all twelve `gl.accounting_periods` rows. Missing periods block application. For ordinary setup, explicitly create a year in Finance or through `gl period create-year --year 2026 --command-id <UUID>` with an audit actor and connection.

For a fresh v23 demo, the starter instead creates the current UTC year through that same operation, then closes only elapsed, empty opening months through versioned `gl period close` commands. In November 2026, January–October start empty/closed and November–December open. No opening journals or balances are created. Creation history fixes the original opening month for recovery; reruns preserve manual period decisions and do not become a monthly-close job. Existing operator-created years are preserved. Starters are separate commands, not one atomic company initialization; do not run them concurrently with operational posting.

The starter is an explicit demo command, not an FDD apply binding. Applying this interview creates no year, leaves closed periods closed, and writes no configuration keys. Period identities/versions enter the reviewed fingerprint; later changes require a fresh plan.

```fdd-question
{"id":"setup-year","kind":"text","required":true,"binding":"accounting-year"}
```

## opening-period-review
Which months should accept postings at this company's opening date, and have the earlier months been checked for existing journals? For a fresh demo, confirm elapsed months are empty/closed and the current and future months are open. For an established ledger, document the actual reviewed policy instead of resetting its history.

**Mapping notes:** `review-note` records a human-reviewed decision only. Supply explicit review notes. The essay never derives a date, closes a month, creates balances or proves the ledger is empty. The year prerequisite checks period existence, not journal counts or reconciliation. Inspect `/finance/periods` and journals before confirming an established company's policy; close/reopen remains an explicit authorized operation.

```fdd-question
{"id":"opening-period-review","kind":"essay","required":true,"binding":"review-note"}
```

Review and apply a fresh plan. Complete year setup is not proof that every month is open, that operational documents are posted, or that subledgers reconcile. Closing a month changes its posting lock, not its balances.
