# Make mise tasks self-documenting

## Context

`mise.toml` already exposes the developer command surface, but most database and host commands funnel through `scripts/local-db.sh` (210 lines). Descriptions currently double as informal argument docs. Move task-owned argument parsing and help into mise where it buys clarity, without turning runtime safeguards into TOML or moving Bash around for its own sake.

## Approach

Keep `mise.toml` as the developer command index. Use native `usage` declarations for optional `[name]` on `init`, `starter:company`, `db:create`, `db:connection`, `db:migrate` (including `db:update`), `db:monitor`, `db:drop`, and `db:reset`. Declare task-level `--yes` for drop/reset only. Let mise validate syntax and generate help/completions; keep database validation and the final destructive guard in the shell helper. `mise run --help` is runner help; `mise run db:drop --help` is task help.

Keep `cli` and `test` as argv passthroughs, with no local copy of CLI or dotnet flags. Keep no-argument tasks simple. Use native sequential task references in `starter:v23` instead of nested `mise run` processes; leave the v23 Node step in place. Don't infer dependencies between independently runnable tasks or cache side-effecting operations.

Confirmed with installed mise `2026.12.13`: all 20 current tasks validate, the alias resolves, `--` forwards downstream help/filters, and generated task docs currently omit the DB arguments. [Mise Usage docs](https://mise.jdx.dev/tasks/task-arguments.html) describe native parsing, `usage_*` bindings and generated Markdown. Verify the new declarations against the CLI in implementation; no separate Usage CLI or generated file in source control is needed.

## Files to modify

- `mise.toml` — Usage specs, thin argument adapters and ordered starter steps.
- `scripts/local-db.sh` — replace the general DB argument-scanning loop with a small, fixed internal argv contract; retain operation dispatch and safety.
- `tests/scripts/local-db-tests.sh` — keep helper-level coverage; add public task tests with mocked Docker and dotnet.
- `README.md` — point to discovery, generated help/docs and passthrough help; clarify destructive opt-in and database selection.

## Reuse

- Keep `select_database`, `validate_name`, `local_connection`, the Compose/PostgreSQL helpers, and `run_tests` in `scripts/local-db.sh`. Keep `scripts/stop-web.sh` unchanged: it checks process ownership before signaling.
- All five Node starter entry points call `bash scripts/local-db.sh cli` directly; keep that argv interface. `src/hosts/DERP.Host/README.md` also documents a direct `connection` call. Existing `tests/scripts/local-db-tests.sh` mocks Docker and dotnet and is a useful base for task-boundary checks.
- First pass confirmed: native help and less shell glue, not a language migration.

## Steps

- [x] For each structured task, pass the parsed name as one quoted argv element when present. Preserve omission vs. an explicit empty string: only omission falls back to `DERP_DB`, then the physical-worktree default; an empty value is invalid. Leave selection rules (including reserved names) in one place.
- [x] For drop/reset, require the task-level `--yes` in Usage and only pass an explicit leading `--yes` to the helper after confirmation. The helper rejects absent confirmation, invalid names and surplus argv before starting Docker. Keep existing public flag orderings and the documented `mise run db:reset -- --yes` spelling; do not allow runner `--yes` or inherited `usage_*` values to stand in for opt-in. Test this early: upstream mise can bypass Usage for `-- --help`, and the public safety contract cannot depend on `required` metadata alone. Reject unparsed argv on structured adapters rather than letting help or malformed input fall through to a default database. If native Usage cannot preserve the old forms safely, keep the shell guard/parser for destructive tasks rather than weakening the contract.
- [x] Keep direct `connection [name]` and `cli …` callers intact; a leading confirmation is an internal convention only. Preserve raw terminal handling for `db:monitor`/`cli`, exit and signal handling, local-only connection guards, and `web:stop` ownership checks.
- [x] Replace only the nested `mise run` strings in `starter:v23` with ordered native task references. Preserve exact ordering and stop on the first failed step. No automatic seeding from `init` or `web`.
- [x] Update the README to advertise `mise tasks`, `mise run db:drop --help`, and `mise generate task-docs` (on demand). Keep safety examples, and explain `mise run cli -- … --help` and `mise run test -- --help` for downstream help.

## Verification

- Run `mise tasks validate`, inspect `mise tasks info db:update`, and check generated help/docs show `[name]` and `--yes` only where appropriate. Help and bare connection-string lookup must not invoke Docker or dotnet.
- Run `bash tests/scripts/local-db-tests.sh`. Use isolated fixture configs and mocked tools to exercise public mise commands without auto-installing tools or touching the shared cluster. Cover omitted/explicit/empty name, `DERP_DB` precedence, invalid/reserved names, unknown flags and extra names, missing confirmation (including runner `--yes` and inherited `usage_yes=true`), both flag orders, and `-- --yes`; positive drop/reset must only reach the mock for the selected database. Cover passthrough help, quoted filters, CLI connection-override rejection, and the existing test cleanup/exit behavior.
- Exercise `starter:v23` against stub steps to confirm the original order and fail-fast behavior. Check monitoring help without a TTY; noninteractive execution must still refuse. If Docker is available, smoke-test non-destructive `db:list` and `db:connection`; no live drop/reset or seed required.
