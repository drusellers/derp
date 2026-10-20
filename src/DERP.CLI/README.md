# DERP.CLI

.NET 10 CLI using **System.CommandLine** for parsing/help and **Spectre.Console** for human-readable tables. Master data lives under `customer`, `vendor`, `item` and `location`; database configuration under `config`; General Ledger commands under `gl`; file-based X12 commands under `edi`.

## Mise shortcut

From the repository root, forward CLI arguments with:

```sh
mise run cli -- --help
mise run cli -- config --help
mise run cli -- customer list --json
```

The task preserves stdin/stdout for piping. Database commands still require `ConnectionStrings__Derp` (or `--connection`), and writes require `DERP_ACTOR` (or `--actor`). It does not start PostgreSQL, migrate or seed automatically.

## EDI files

```sh
dotnet run --project src/DERP.CLI -- edi --help
dotnet run --project src/DERP.CLI -- edi read order.x12 --output order.json
dotnet run --project src/DERP.CLI -- edi write order.json --output regenerated.x12
dotnet run --project src/DERP.CLI -- edi validate regenerated.x12
dotnet run --project src/DERP.CLI -- edi partner-validate acme.partner.json
```

EDI commands need no database connection or actor. Input `-` reads stdin; conversion
output defaults to stdout. Output files must not already exist. Optional `--partner`
checks a profile; `--direction inbound|outbound` defaults to inbound for read/validate
and outbound for write. EDI formats are fixed by the command, independent of the
global `--json` flag; errors are plain text on stderr.

Validation checks envelope structure, counts and control numbers, **not** a complete
transaction schema or partner implementation guide. There are no ERP writes or
VAN/FTP connections. See [DERP.EDI](../DERP.EDI/README.md) for examples, configuration,
limitations and the future X12 transaction checklist.

## Run and connect (database commands)

```sh
dotnet run --project src/DERP.CLI -- --help
dotnet run --project src/DERP.CLI -- gl --help

# Select the database explicitly. No default connection, auto-create, migrations or seeding.
export ConnectionStrings__Derp='Host=localhost;Port=54329;Database=derp_review;Username=derp;Password=derp'
export DERP_ACTOR='dru'
dotnet run --project src/DERP.CLI -- gl account list
```

Prepare the database separately with [DERP.Migrations](../DERP.Migrations/README.md). Do not point migrations at old EnsureCreated test tables.

Global options work before or after subcommands:

- `--connection <connection-string>` overrides `ConnectionStrings__Derp`. Prefer environment configuration to avoid shell-history/process-list exposure of credentials.
- `--actor <label>` overrides `DERP_ACTOR`; required for every mutation, maximum 200 characters.
- `--json` emits camelCase JSON with string enum values and exact decimal numbers. Human output uses Spectre tables and treats user-supplied text as text, not markup.

**Security boundary:** this is a trusted local/direct-database administration host, not a remote authenticated API client. Database credentials grant access. The actor is an operator-supplied audit label, not an authenticated identity or authorization mechanism. Do not expose the executable to untrusted users with privileged credentials. No IAM login, environment-profile store or authorization policy is provided yet.

## Master data

```text
customer list [--inactive] [--limit 100] [--offset 0]
customer show <number>
customer create --name <name> [--number <number>]
                [--contact-name <name>] [--email <email>] [--phone <phone>]
customer update <number> [--number <new-number>] [--name <name>]
                [--contact-name <name>] [--email <email>] [--phone <phone>]
customer activate <number>
customer deactivate <number>

vendor list/show/create/update/activate/deactivate   # same options as customer

item list [--limit 100] [--offset 0]
item show <number>
item create --name <name> [--number <number>] [--description <text>]
            [--standard-price <amount>] [--stocking-unit <code>]
item update <number> [--number <new-number>] [--name <name>]
            [--description <text>] [--standard-price <amount>]

location list [--inactive] [--limit 100] [--offset 0]
location show <code>
location create --name <name> [--code <code>]
location update <code> [--code <new-code>] [--name <name>]
location activate <code>
location deactivate <code>
```

- Omit `--number`/`--code` on creation for a zero-padded sequence-generated key. Explicit keys and lookup arguments are trimmed and uppercased using each module's domain rules. UUIDs remain stable through renumbering; the old key is released without alias history.
- Updates change **only supplied fields** and require at least one field. Pass `--email ''`, `--phone ''`, `--contact-name ''` or `--description ''` to clear optional text. Required names and keys cannot be cleared. A failed update saves none of its changes.
- Lists sort by public key then UUID, with limit 1–1000 and nonnegative offset. Customer/vendor/location lists show active records by default; `--inactive` includes both statuses. Show can always inspect inactive records. Items have no active status or activation commands.
- Item price defaults to zero, accepts up to four decimal places without rounding, and is a selling-price default, **not inventory cost**. Stocking unit defaults to `EA` and is selectable only at creation. These commands do not change quantities, post GL, manage packaged measurements or delete records. Item show includes existing measurement profiles.
- Show and mutation results include UUID, current public key, audit fields and concurrency version. Shared module registration provides audit/concurrency guards. Reads need no actor; all writes require one. Duplicate keys/constraint failures follow existing exit code 5. There are no automatic write retries; inspect stored records after an ambiguous failure before repeating a create.

Example setup (after configuring the connection and actor above):

```sh
dotnet run --project src/DERP.CLI -- customer create --number ACME --name 'Acme Corporation'
dotnet run --project src/DERP.CLI -- vendor create --number SUPPLY --name 'Widget Supply'
dotnet run --project src/DERP.CLI -- item create --number WIDGET --name Widget --standard-price 12.3456 --stocking-unit EA
dotnet run --project src/DERP.CLI -- location create --code MAIN --name 'Main stockroom'
dotnet run --project src/DERP.CLI -- customer update acme --email billing@example.com
dotnet run --project src/DERP.CLI -- item show widget --json
```

## Database configuration

```text
config list [--environment <name>] [--limit 100] [--offset 0]
config get <key> [--environment <name>] [--effective]
config set <key> (--value <text> | --stdin) [--environment <name>]
           [--content-type <type>] [--description <text>]
config unset <key> [--environment <name>]
```

These commands manage `DERP.Configuration` through its existing store, using the same connection, actor, JSON and exit-code conventions as other database commands. They never edit YAML, process environment variables or host command-line arguments.

- **Scope:** omitted/blank `--environment` means global. Environment names are trimmed but case-sensitive, and are never inferred from `ASPNETCORE_ENVIRONMENT` or `DOTNET_ENVIRONMENT`. Keys are trimmed and case-insensitive. List/get/unset target exactly one scope by default.
- **Inquiry:** list omits values and includes inactive (but not soft-deleted) entries, ordered by normalized key/UUID with limit 1–1000 and nonnegative offset. Exact get exposes the stored value, metadata and auditing even if inactive. Missing get exits 3.
- **Resolution:** `get --effective` selects the active environment override, falling back to the active global value. The result's `environmentName` identifies the source. This is **database-only resolution**, not the application's final effective configuration: YAML is below it; host environment variables and command-line arguments can override it. A blank value is a real override, not a request for fallback.
- **Set:** creates or replaces one scoped entry, reactivating/restoring it through the module store. Omitted content type resets to `text/plain`; omitted description clears it. Content type is metadata only, not JSON/type/schema validation. `--value ''` stores an empty string; `--stdin` preserves all input including trailing newlines. Supply exactly one value source.
- **Unset:** soft-deletes one exact scoped entry; a missing key is a successful no-op. Removing an environment override can expose its global fallback. It does not write an empty value or permanently delete history. A later set restores the same entry identity.
- **Safety:** values are plaintext database configuration, not an encrypted secret store. List/set/unset omit values; get deliberately reveals them. Avoid sensitive values in shell history/process arguments by using `--stdin`, and protect get output. Both mutations require an actor. No automatic write retries are performed.
- **Reload:** running hosts observe changes through their normal polling provider (30 seconds by default). Commands do not force a host reload, restart hosts or apply migrations.

```sh
dotnet run --project src/DERP.CLI -- config set FeatureFlags:NewPosting --value false
dotnet run --project src/DERP.CLI -- config set FeatureFlags:NewPosting --value true --environment Development
dotnet run --project src/DERP.CLI -- config get FeatureFlags:NewPosting --environment Development --effective --json
dotnet run --project src/DERP.CLI -- config list --environment Development
dotnet run --project src/DERP.CLI -- config unset FeatureFlags:NewPosting --environment Development
printf '%s' 'multiline or sensitive text' | dotnet run --project src/DERP.CLI -- config set App:Text --stdin
```

## General Ledger commands

```text
gl account list [--type Asset|Liability|Equity|Revenue|Expense] [--inactive]
gl account show <number>
gl account create <number> --name <name> --type <type>
gl account update <number> --name <name>
gl account deactivate <number>
gl account activate <number>
gl account balance <number> --as-of yyyy-MM-dd
gl account ledger <number> --from yyyy-MM-dd --to yyyy-MM-dd

gl journal list [--status Draft|Posted] [--from yyyy-MM-dd] [--to yyyy-MM-dd]
                [--limit 100] [--offset 0]
gl journal show <uuid>
gl journal create --date yyyy-MM-dd --description <description>
                  [--source-module <module> --source-document-id <document>]
gl journal create --file <path|->
gl journal add-line <uuid> --account <number> [--debit <amount> | --credit <amount>]
gl journal validate <uuid>
gl journal post <uuid>

gl trial-balance --as-of yyyy-MM-dd
```

Account numbers are exact, case-sensitive public keys; UUIDs are the stable internal references. Account `update` currently renames only; it does not change the number or type. `--inactive` includes inactive accounts, rather than selecting only inactive ones. Journal IDs are UUIDs; journal numbering is not implemented. Journal list pages use stable accounting-date/UUID ordering; limit must be 1–1000, offset nonnegative. List includes both drafts and posted entries unless filtered.

### Record and verify an entry

```sh
dotnet run --project src/DERP.CLI -- gl account create 1000 --name Cash --type Asset
dotnet run --project src/DERP.CLI -- gl account create 3000 --name 'Owner Equity' --type Equity

dotnet run --project src/DERP.CLI -- gl journal create --date 2026-08-01 --description 'Owner investment'
# Copy the returned ID into JOURNAL_ID.
dotnet run --project src/DERP.CLI -- gl journal add-line "$JOURNAL_ID" --account 1000 --debit 1000.00
dotnet run --project src/DERP.CLI -- gl journal add-line "$JOURNAL_ID" --account 3000 --credit 1000.00
dotnet run --project src/DERP.CLI -- gl journal validate "$JOURNAL_ID"
dotnet run --project src/DERP.CLI -- gl journal post "$JOURNAL_ID"
dotnet run --project src/DERP.CLI -- gl trial-balance --as-of 2026-08-31 --json
```

### Atomic JSON draft creation

```json
{
  "date": "2026-08-01",
  "description": "Owner investment",
  "lines": [
    { "account": "1000", "debit": 1000.00 },
    { "account": "3000", "credit": 1000.00 }
  ]
}
```

```sh
dotnet run --project src/DERP.CLI -- gl journal create --file entry.json --json
# Or pipe JSON into:
dotnet run --project src/DERP.CLI -- gl journal create --file - --json
```

JSON also accepts `sourceModule` and `sourceDocumentId` together. `lines` defaults to an empty array; empty or unbalanced drafts are allowed. Unknown properties, invalid accounts and invalid amounts fail the entire creation before saving. File input cannot be combined with header flags. Creating a draft never posts it. One file means one journal, not a bulk import. Amounts must fit numeric(19,2); no implicit rounding. CLI amount flags use a decimal point regardless of shell locale.

## Accounting and operational semantics

- Inquiry includes **posted entries only**, using inclusive **accounting dates**, not posting timestamps. Inactive accounts remain visible in reports.
- Signed opening/running/closing balances are debit minus credit. Balance/trial-balance output also exposes explicit debit and credit balances, so credit-normal accounts are not mislabeled. Trial totals are sums of net account debit/credit balances, not gross turnover.
- Ledger/report reads use a repeatable-read snapshot for consistent opening/closing totals. Within a date, movements sort by journal UUID then line number; this is deterministic, not posting-time order.
- `validate` is read-only and advisory; it reports balance/state/account blockers without changing the journal version. Posting rechecks rules through the domain and guarded `GlDbContext.SaveChanges`.
- Writes use shared audit/concurrency interceptors. Draft lines are append-only. Posted journals cannot be modified or deleted. Correct drafts by creating replacements.
- No automatic write retries: create/add-line are not idempotent. If a connection fails ambiguously, inspect stored documents before retrying. A repeated `post` fails rather than silently succeeding.
- Domain limits still apply, including application-level posted immutability and the existing race against concurrent account deactivation; see [DERP.GL](../DERP.GL/README.md).
- Linked reversal, cancellation, draft line editing/removal, fiscal periods/closing, financial statements, CSV imports, batches, approvals and multiple companies/currencies remain deferred. There is intentionally no `unpost`, direct status update or delete command.

## Exit codes and streams

| Code | Meaning |
| --- | --- |
| 0 | Success |
| 1 | Command-line parsing/usage error |
| 2 | Invalid input/business-rule failure, or blocked validation preview |
| 3 | Requested record not found |
| 4 | Concurrency conflict; reload before retrying |
| 5 | Database connection/write failure |
| 130 | Operation cancelled |

Results go to stdout; errors go to stderr. With `--json`, handled errors use `{ "code": ..., "error": ... }` on stderr. Parser errors/help retain System.CommandLine's standard text format. A blocked `validate` emits its structured preview on stdout with code 2, not an exception/error envelope.

## Tests

```sh
docker compose up -d postgres
dotnet test tests/DERP.CLI.Tests
dotnet test tests/DERP.GL.Tests
```

CLI integration tests **recreate** `derp_cli_test` on localhost:54329, user/password `derp`. Override `DERP_CLI_TEST_POSTGRES_CONNECTION_STRING` only with a disposable database; never use an application or shared test database.
