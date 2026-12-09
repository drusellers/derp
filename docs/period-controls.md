# Ledger period controls

FiscalYear/FiscalPeriod define immutable calendar months. LedgerPeriod owns each month's posting state. Calendar dates and financial history are not rewritten by a transition.

| State | Posting | Outgoing commands |
| --- | --- | --- |
| Future | None | Open |
| Open | Standard or authorized Adjustment | Restrict, Close |
| Restricted | Authorized Adjustment only | Open, Close |
| Closed | None | Reopen, Permanently close |
| PermanentlyClosed | None | None |

`CreateYear` creates twelve **Future** months, never implicit posting permission. Explicitly open each required month. Existing Open/Closed rows retain their states on deployment; old operation receipts/graph versions remain unchanged. Enum values for existing Open/Closed states are retained for wire compatibility.

Open releases a Future/Restricted month; Reopen releases a Closed month. These distinct commands have distinct permission names. Close may move Open or Restricted to Closed. Permanent close accepts only Closed and is terminal. The Web form requires an irreversible-action confirmation; API/CLI use the explicit command, stable ID, expected version and reason. This is a posting lock, **not close certification**, automatic reconciliation, closing entries or retained-earnings rollforward. Unposted journals remain visible as warnings, not a claim that all source workflows are complete.

## Adjustment intent is not a bypass

JournalPostingIntent is retained and immutable from creation: Standard or Adjustment. Create an adjustment through the explicit owner operation (`JournalMaintenance.CreateAdjustment`), CLI `gl journal create --intent Adjustment`, Web posting-intent selection, or POST `/api/fms/gl/adjustment-journals`.

Adjustment creation/post/replay and adjustment reversal require separate **PostAdjustments** authorization scoped to the ledger, in addition to normal journal/ledger permissions. Posting uses GlPosting's actual authorization and an internal context authorization marker; direct EF posting cannot assert an approved adjustment by changing a boolean. Period eligibility reads the retained intent, never an untrusted skip-period flag. Restricted does not accept ordinary subledger postings. Adjustment intent cannot bypass balances, active accounts, ownership, Closed or PermanentlyClosed.

Validation is still advisory and does not reserve eligibility. A formerly validated journal can be blocked by restriction/closure at posting. Reversal preserves the original intent, accounts and amounts; a Standard reversal therefore requires Open, while an authorized Adjustment reversal may use Restricted. Source-owned corrections remain with the source financial module. There is no generic manual override, approval workflow or arbitrary source adjustment mode.

## Commands and evidence

Existing `gl period create-year|list|show|history|close|reopen` remain. Added `open`, `restrict`, `permanently-close`:

```text
gl period create-year --year 2027 --command-id <UUID>
gl period list --year 2027
gl period open <period-id> --version <UUID> --command-id <UUID> --reason "Begin posting"
gl period restrict <period-id> --version <UUID> --command-id <UUID> --reason "Adjustments only"
gl period close <period-id> --version <UUID> --command-id <UUID> --reason "Month reviewed"
gl period reopen <period-id> --version <UUID> --command-id <UUID> --reason "Late correction"
gl period permanently-close <period-id> --version <UUID> --command-id <UUID> --reason "Final lock"
```

Writes retain normal actor/connection requirements. Hold command ID, original expected version and reason stable on retry. Receipts retain actor, before/after, persisted resulting version and the evaluated decision definition. Replays reauthorize and reject actor/input/operation conflicts. New definitions for existing CreateYear/Close/Reopen are v2; original v1 graphs remain available. Newly introduced transitions start at v1, not fictitious historical versions.

Web: `/finance/periods` and `/finance/periods/{id}`. Detail shows available transitions, real unposted journals, receipts and versioned graph links; permanent state has no mutation form. Unknown identities are not-found.

HTTP under `/api/fms/gl`: GET `/periods?year=`, GET `/periods/{id}`, GET `/period-history?year=&limit=&offset=`, POST `/fiscal-years` (`commandId`, `year`), POST `/periods/{id}/{open|restrict|close|reopen|permanently-close}` (`commandId`, `expectedVersion`, `reason`). The same owner methods perform every transition; antiforgery remains required. These are resource paths/actions, not query-string subpage selectors. There is no public period CRUD or date/status patch.

## Integrity and deployment

Posting holds ordered account share locks before ledger-period `FOR SHARE`; transitions acquire `FOR UPDATE`. Both standalone and caller-owned/shared transactions retain these locks through commit/rollback. A close waiting behind posting cannot commit early; a posting waiting behind close must reject the new Closed state or retry its SERIALIZABLE snapshot. Never replace the locked database state with a tracked stale period.

PostgreSQL adds the five-state constraints, valid transition edges, immutable period identities, terminal permanent state, retained/truncate-protected history and adjustment-aware deferred posting checks. Application authorization remains in .NET; SQL access/DDL credentials are not a production permission system. The migration replaces versioned deployment functions without changing prior migrations. Populated downgrade is unsupported. No database is migrated automatically at runtime.

FDD `accounting-periods` v4 documents actual mandatory controls; it reviews existence/versions and notes only, never opens periods, grants adjustment rights or overrides the state machine. Earlier definitions remain unchanged. The v23 starter explicitly opens its owned newly created months, then closes empty elapsed opening months through owner CLI commands. Stable command IDs permit resuming interrupted setup; operator-created years and subsequent operator decisions remain untouched. Test fixtures likewise open months explicitly, not through a production default.

Dimensions and projection/reporting are implemented in Mature Ledger. Close certification and the Accounting Engine remain separate later phases.
