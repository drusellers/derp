#!/usr/bin/env bash
set -euo pipefail
ROOT=$(cd "$(dirname "$0")/../.." && pwd -P)
TMP=$(mktemp -d)
trap 'rm -rf "$TMP"' EXIT
mkdir -p "$TMP/bin" "$TMP/a/same/scripts" "$TMP/b/same/scripts"
cp "$ROOT/scripts/local-db.sh" "$TMP/a/same/scripts/"
cp "$ROOT/scripts/local-db.sh" "$TMP/b/same/scripts/"
cp "$ROOT/scripts/"*.sql "$TMP/a/same/scripts/"
# Test the public tasks without loading project tool requests (which could
# override the mock commands on PATH) or trusting configuration outside the fixture.
awk '/^\[tasks\./ { tasks=1 } tasks' "$ROOT/mise.toml" > "$TMP/a/same/mise.toml"
export MISE_TRUSTED_CONFIG_PATHS="$TMP/a/same"
export LOG="$TMP/commands" PATH="$TMP/bin:$PATH"
unset DERP_DB ConnectionStrings__Derp
printf '%s\n' '#!/usr/bin/env bash' \
    'printf "docker" >> "$LOG"; printf " <%s>" "$@" >> "$LOG"; printf "\n" >> "$LOG"' \
    'if [[ "${MOCK_MANAGED_SHARED:-}" == true && "${1-} ${2-}" == "container ls" ]]; then echo derp-dev-postgres; fi' \
    'exit "${DOCKER_STATUS:-0}"' > "$TMP/bin/docker"
printf '%s\n' '#!/usr/bin/env bash' \
    'printf "dotnet" >> "$LOG"; printf " <%s>" "$@" >> "$LOG"; printf "\n" >> "$LOG"' \
    'printf "connection=%s\n" "${ConnectionStrings__Derp-}" >> "$LOG"' \
    'env | grep -E "^DERP_.*POSTGRES_CONNECTION_STRING=" | sort >> "$LOG" || true' \
    'if [[ "${MOCK_WAIT:-}" == true ]]; then trap "exit 143" TERM; touch "$LOG.ready"; while :; do sleep 0.1; done; fi' \
    'exit "${DOTNET_STATUS:-0}"' > "$TMP/bin/dotnet"
printf '%s\n' '#!/usr/bin/env bash' \
    'printf "node <%s>\n" "$@" >> "$LOG"' \
    '[[ "$1" != "${FAIL_NODE_STEP:-}" ]]' > "$TMP/bin/node"
chmod +x "$TMP/bin/docker" "$TMP/bin/dotnet" "$TMP/bin/node"
SCRIPT="$TMP/a/same/scripts/local-db.sh"
run() { bash "$SCRIPT" "$@"; }
task() { mise -C "$TMP/a/same" run --skip-tools --quiet "$@"; }
fail() { printf 'FAIL: %s\n' "$*" >&2; exit 1; }
contains() { grep -Fq -- "$1" "$LOG" || fail "Missing command: $1"; }
reject() {
    : > "$LOG"
    if run "$@" >"$TMP/out" 2>"$TMP/err"; then fail "Unexpected success: $*"; fi
    [[ ! -s "$LOG" ]] || fail "Rejected action invoked an external command: $*"
}

first=$(run connection)
[[ "$first" == "$(run connection)" ]] || fail 'Unstable default'
second=$(bash "$TMP/b/same/scripts/local-db.sh" connection)
[[ "$first" != "$second" ]] || fail 'Same-basename paths collide'
[[ "$first" =~ Database=derp_same_[a-f0-9]{10}\; ]] || fail 'Unexpected default format'
long_root="$TMP/THIS-CHECKOUT-NAME-IS-LONGER-THAN-TWENTY-CHARACTERS"
mkdir -p "$long_root/scripts"
cp "$ROOT/scripts/local-db.sh" "$long_root/scripts/"
long_default=$(bash "$long_root/scripts/local-db.sh" connection)
[[ "$long_default" =~ Database=derp_this_checkout_name_i_[a-f0-9]{10}\; ]] || fail 'Slug not normalized/bounded'
# No branch lookup: the helper works even in a directory outside a Git checkout.
expected='Host=localhost;Port=54329;Database=derp_example;Username=derp;Password=derp'
: > "$LOG"
[[ "$(DERP_DB=derp_example run connection)" == "$expected" ]] || fail 'DERP_DB ignored'
[[ "$(DERP_DB=derp_other run connection derp_example)" == "$expected" ]] || fail 'Positional override ignored'
[[ ! -s "$LOG" ]] || fail 'Connection output requires Docker'
for name in '' postgres template0 template1 derp_test derp_configuration_test derp_cli_test 'derp_bad;sql' derp_UPPER derp_-bad "derp_$(printf '%060d' 1)"; do
    reject create "$name"
done
reject drop derp_example
reject reset derp_example
reject drop --yes derp_example derp_other
reject reset --yes derp_test
reject create derp_example --yes
reject migrate derp_example --bad
ConnectionStrings__Derp=remote reject migrate derp_example
ConnectionStrings__Derp=remote reject reset --yes derp_example
ConnectionStrings__Derp=remote reject web
ConnectionStrings__Derp=remote reject company derp_example
reject cli --connection remote
reject cli --connection=remote

: > "$LOG"
COMPOSE_PROJECT_NAME=other run create derp_example
contains '<compose> <--project-name> <derp> <--file>'
contains '<up> <-d> <--wait> <postgres>'
contains '<psql> <-X> <-U> <derp> <-d> <postgres> <-v> <ON_ERROR_STOP=1> <-v> <name=derp_example>'
: > "$LOG"
run company derp_example
contains '<psql> <-X> <-U> <derp> <-d> <derp_example> <-v> <ON_ERROR_STOP=1>'
if grep -q '^dotnet' "$LOG"; then fail 'Company starter ran a runtime host or migrations'; fi
: > "$LOG"
run drop --yes derp_example
contains '<dropdb> <-U> <derp> <--maintenance-db=postgres> <--if-exists> <--force> <--> <derp_example>'
: > "$LOG"
run reset --yes derp_example
contains 'connection=Host=localhost;Port=54329;Database=derp_example;Username=derp;Password=derp'
contains '/src/hosts/DERP.Migrations> <--> <update>'
: > "$LOG"
ConnectionStrings__Derp="$expected" run migrate derp_example
contains '/src/hosts/DERP.Migrations> <--> <update>'
: > "$LOG"
DERP_DB=derp_example run cli customer search 'two words' --json
contains '<customer> <search> <two words> <--json>'
if grep -q '^docker' "$LOG"; then fail 'CLI acquired Docker dependency'; fi
contains "connection=$expected"
: > "$LOG"
DERP_DB=derp_example run web
contains '/src/hosts/DERP.Host> <--launch-profile> <http>'
contains "connection=$expected"

: > "$LOG"
status=0
DERP_TEST_POSTGRES_CONNECTION_STRING=remote DOTNET_STATUS=7 run test tests/DERP.Data.Tests --filter 'Name=two words' || status=$?
[[ "$status" == 7 ]] || fail 'Test exit code lost'
contains '<test> <tests/DERP.Data.Tests> <--filter> <Name=two words>'
[[ "$(grep -c '^DERP_.*POSTGRES_CONNECTION_STRING=' "$LOG")" == 12 ]] || fail 'Missing test overrides'
[[ "$(grep -c '<dropdb>' "$LOG")" == 9 ]] || fail 'Cleanup must target exactly nine fixed databases'
if grep '^DERP_.*POSTGRES_CONNECTION_STRING=' "$LOG" | grep -vq 'Host=localhost;Port=54329;Database=derp_same_'; then fail 'Non-local test connection'; fi
if grep '^DERP_.*POSTGRES_CONNECTION_STRING=' "$LOG" | grep -q 'Database=[^;]\{64\}'; then fail 'Test name too long'; fi
before=$(grep '^DERP_TEST_POSTGRES_CONNECTION_STRING=' "$LOG")
: > "$LOG"
run test --no-restore
[[ "$before" != "$(grep '^DERP_TEST_POSTGRES_CONNECTION_STRING=' "$LOG")" ]] || fail 'Test run namespaces reused'
: > "$LOG"
status=0
DOTNET_STATUS=9 run cli --help || status=$?
[[ "$status" == 9 ]] || fail 'CLI exit code lost'
: > "$LOG"
status=0
DOCKER_STATUS=6 run migrate derp_example || status=$?
[[ "$status" == 6 ]] || fail 'Docker failure lost'
if grep -q '^dotnet' "$LOG"; then fail 'Migration ran after Docker failure'; fi
: > "$LOG"
MOCK_WAIT=true bash "$SCRIPT" test > "$TMP/signal.out" 2> "$TMP/signal.err" & pid=$!
ready=false
for i in $(seq 1 100); do
    if [[ -f "$LOG.ready" ]]; then ready=true; break; fi
    sleep 0.1
done
if [[ "$ready" != true ]]; then kill -TERM "$pid" || true; fail "Mock child never started"; fi
kill -TERM "$pid"
status=0
wait "$pid" || status=$?
[[ "$status" == 143 ]] || fail "TERM exit code lost"
[[ "$(grep -c '<dropdb>' "$LOG")" == 9 ]] || fail "TERM did not clean exact test databases"
reject_task() {
    : > "$LOG"
    if task "$@" >"$TMP/out" 2>"$TMP/err"; then fail "Unexpected task success: $*"; fi
    [[ ! -s "$LOG" ]] || fail "Rejected task invoked an external command: $*"
}

: > "$LOG"
[[ "$(task db:connection)" == "$first" ]] || fail 'Task lost worktree default'
[[ "$(DERP_DB=derp_example task db:connection)" == "$expected" ]] || fail 'Task ignored DERP_DB'
[[ "$(DERP_DB=derp_other task db:connection derp_example)" == "$expected" ]] || fail 'Task lost positional override'
[[ "$(usage_name=derp_other task db:connection)" == "$first" ]] || fail 'Task used an inherited parsed name'
monitor_help=$(task db:monitor --help </dev/null)
[[ "$monitor_help" == *'[name]'* && "$monitor_help" != *'--yes'* ]] || fail 'Unexpected monitor help'
[[ "$(task db:drop --help)" == *'--yes'* ]] || fail 'Drop help does not show confirmation'
[[ ! -s "$LOG" ]] || fail 'Task help or connection output invoked Docker/dotnet'
reject_task db:monitor derp_example </dev/null
reject_task db:connection ''
reject_task db:connection -- --help
reject_task db:create --unknown
reject_task db:migrate derp_example derp_other
reject_task db:drop derp_example
reject_task --yes db:drop derp_example
usage_yes=true reject_task db:reset derp_example
usage_yes=true reject_task db:reset --yes -- --help
reject_task db:reset --yes=false
reject_task db:drop --yes=invalid
reject_task db:drop derp_test --yes
reject_task db:drop derp_example --yes --unknown
reject_task db:drop derp_example --yes derp_other

: > "$LOG"
usage_name=derp_other task db:drop derp_example --yes
contains '<dropdb> <-U> <derp> <--maintenance-db=postgres> <--if-exists> <--force> <--> <derp_example>'
: > "$LOG"
task db:drop --yes derp_example
contains '<dropdb> <-U> <derp> <--maintenance-db=postgres> <--if-exists> <--force> <--> <derp_example>'
: > "$LOG"
DERP_DB=derp_example usage_name=derp_other task db:reset -- --yes
contains '<dropdb> <-U> <derp> <--maintenance-db=postgres> <--if-exists> <--force> <--> <derp_example>'
contains "connection=$expected"

: > "$LOG"
task db:update derp_example
contains '/src/hosts/DERP.Migrations> <--> <update>'
contains "connection=$expected"
: > "$LOG"
DERP_DB=derp_example task cli -- customer --help
contains '<customer> <--help>'
contains "connection=$expected"
if grep -q '^docker' "$LOG"; then fail 'CLI task acquired Docker dependency'; fi
reject_task cli -- --connection=remote
: > "$LOG"
task test -- tests/DERP.Data.Tests --filter 'Name=two words'
contains '<test> <tests/DERP.Data.Tests> <--filter> <Name=two words>'
[[ "$(grep -c '<dropdb>' "$LOG")" == 9 ]] || fail 'Test task lost database cleanup'
: > "$LOG"
task test -- --help
contains '<test> <--help>'

starter_steps() {
    awk '/^docker.*<psql>/ { print "company" } /^node / { print }' "$LOG"
}
expected_starter_steps='company
node <test-data/payment-terms/starter.mjs>
node <test-data/test-companies/v23/starter.mjs>
node <test-data/carriers/starter.mjs>
node <test-data/ship-via/starter.mjs>
node <test-data/tax/us/starter.mjs>'
: > "$LOG"
DERP_DB=derp_example task starter:v23
[[ "$(starter_steps)" == "$expected_starter_steps" ]] || fail 'Starter task changed step order'
: > "$LOG"
if DERP_DB=derp_example FAIL_NODE_STEP=test-data/test-companies/v23/starter.mjs task starter:v23 >"$TMP/out" 2>"$TMP/err"; then
    fail 'Starter task swallowed a failing step'
fi
[[ "$(starter_steps)" == "$(printf '%s\n' "$expected_starter_steps" | head -n 3)" ]] ||
    fail 'Starter task continued after a failing step'

: > "$LOG"
MOCK_MANAGED_SHARED=true run web
contains '<dev> <start> <--shared>'
if grep -q '<compose>' "$LOG"; then fail 'Managed shared web startup invoked Compose'; fi
: > "$LOG"
mkdir "$TMP/a/same/.derp-dev"
touch "$TMP/a/same/.derp-dev/postgres-mode"
run cli dev init --dedicated
contains '<dev> <init> <--dedicated>'
run web
contains '/src/hosts/DERP.Host> <--launch-profile> <http>'
if grep -Eq '^docker|^connection=.+' "$LOG"; then fail 'Dedicated web startup selected the Compose connection'; fi
reject connection
reject migrate derp_example

printf 'Local database regression checks passed.\n'
