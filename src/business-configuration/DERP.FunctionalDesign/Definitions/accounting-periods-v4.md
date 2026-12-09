# Financial books and fiscal setup

A legal entity owns financial books. The primary ledger identifies the chart, fiscal calendar, functional currency and accounting basis. First initialize books at `/finance/books`, then maintain accounts and fiscal periods through their owner commands. This interview reviews existing setup; it creates no books, years, balances or posting permissions. Versions 1, 2 and 3 remain unchanged for retained interviews.

```fdd-definition
{"formatVersion":1,"id":"accounting-periods","version":4,"bindingVersion":1,"title":"Financial books and fiscal setup"}
```

## financial-books
Have you reviewed the configured legal entity and primary ledger?

**Mapping notes:** `financial-books` is a live prerequisite plus explicit confirmation. Exactly one active financial legal entity and supported primary ledger must exist. Ledger, legal entity, chart and calendar identities/versions enter the reviewed fingerprint. No setting key is written. Missing setup links to `/finance/books`; questionnaire completion is not setup execution or production readiness.

```fdd-question
{"id":"financial-books","kind":"boolean","required":true,"binding":"financial-books"}
```

## functional-currency
Which functional currency do these books require?

**Mapping notes:** USD is the only executable currency. This records a supported decision, never an FX configuration or currency change. Other currencies block application.

```fdd-question
{"id":"functional-currency","kind":"single","required":true,"binding":"functional-currency","options":[{"id":"usd","label":"USD, two-decimal books"},{"id":"other","label":"Another currency (unsupported)"}]}
```

## accounting-basis
Which accounting basis is required?

**Mapping notes:** Only accrual is supported. The accounting policy label is descriptive and does not certify compliance. No basis conversion is performed.

```fdd-question
{"id":"accounting-basis","kind":"single","required":true,"binding":"accounting-basis","options":[{"id":"accrual","label":"Accrual"},{"id":"cash","label":"Cash basis (unsupported)"}]}
```

## calendar
Which fiscal calendar does the business require?

**Mapping notes:** First-class calendars currently define twelve calendar months. Unsupported calendars block application; no substitute is created.

```fdd-question
{"id":"calendar","kind":"single","required":true,"binding":"accounting-calendar","options":[{"id":"calendar-months","label":"January–December, twelve monthly periods"},{"id":"other-fiscal-year","label":"Another fiscal calendar (unsupported)"}]}
```

## setup-year
Which calendar year should be checked? Enter digits from 1 to 9999.

**Mapping notes:** `accounting-year` checks all twelve ledger periods and fingerprints their identities/versions. Create missing years explicitly at `/finance/periods` or with `gl period create-year --year <year> --command-id <UUID>`. New months start Future. Explicitly Open each month before ordinary posting. Restricted accepts adjustment-intent journals only with separate PostAdjustments permission; Closed requires Reopen, and PermanentlyClosed cannot reopen. These are mandatory owner controls, not FDD defaults or configurable bypasses. Existence does not imply that posting is allowed. FDD apply never changes period status.

```fdd-question
{"id":"setup-year","kind":"text","required":true,"binding":"accounting-year"}
```

## opening-period-review
Document which months should accept postings and which historical balances or unposted activity require review.

**Mapping notes:** Human-reviewed notes only. No balances, opening journal, fiscal state transitions, subledger reconciliation or close certification are inferred from prose. Explicit financial commands remain authoritative even when guidance is disabled.

```fdd-question
{"id":"opening-period-review","kind":"essay","required":true,"binding":"review-note"}
```
