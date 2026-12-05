# Accounting period setup

An accounting period groups activity by its accounting date. DERP supports January–December years with twelve calendar months. Create each year explicitly before posting. Close blocks new postings in that month; reopen with a reason to post corrections. Neither action changes posted balances or certifies that subledgers are reconciled.

Routine setup: Finance → Accounting periods (`/finance/periods`). This interview checks existing GL setup and retains reviewed intent only. It does not create periods, change their state, write configuration keys, or generate financial statements. Periods belong to this single-company database, not to an interview environment scope.

```fdd-definition
{"formatVersion":1,"id":"accounting-periods","version":1,"bindingVersion":1,"title":"Accounting period setup"}
```

## calendar
Which fiscal calendar does the business require?

**Mapping notes:** `calendar-months` records the supported calendar decision only. Other selections block application because custom fiscal calendars are not implemented. No setting key is written and no calendar is silently substituted.

```fdd-question
{"id":"calendar","kind":"single","required":true,"binding":"accounting-calendar","options":[{"id":"calendar-months","label":"January–December, twelve monthly periods"},{"id":"other-fiscal-year","label":"Another fiscal year or custom calendar (unsupported)"}]}
```

## setup-year
Which calendar year should be checked? Enter digits, for example `2026`.

**Mapping notes:** The typed `accounting-year` prerequisite accepts years 1–9999 and checks all twelve `gl.accounting_periods` rows for that year. Missing setup blocks application. Create the year using Finance → Accounting periods or `gl period create-year --year 2026 --command-id <UUID>` with an explicit connection and audit actor. Refresh and review the plan afterward. Applying the interview creates no year and leaves closed periods closed. Period identities and versions enter the reviewed fingerprint; later changes require a fresh plan.

```fdd-question
{"id":"setup-year","kind":"text","required":true,"binding":"accounting-year"}
```

Review and explicitly apply a fresh plan. All twelve periods existing is a setup check, not proof that they are open, that all business documents are posted, or that financial statements are complete. Balance sheet, profit and loss, and cash flow statements remain future work.
