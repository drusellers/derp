#!/usr/bin/env bash
# Local-only PostgreSQL workflows. No host PostgreSQL client required.
set -euo pipefail
export LC_ALL=C
ROOT=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd -P)

fail() { printf '%s\n' "$*" >&2; exit 1; }
compose() { docker compose --project-name derp --file "$ROOT/docker-compose.yml" "$@"; }
start() { compose up -d --wait postgres >&2; }
psql_admin() { compose exec -T postgres psql -X -U derp -d postgres -v ON_ERROR_STOP=1 "$@"; }
default_name() {
    local slug hash
    slug=$(printf '%s' "${ROOT##*/}" | tr '[:upper:]' '[:lower:]' | tr -c 'a-z0-9_' '_' | cut -c1-20)
    hash=$(printf '%s' "$ROOT" | git hash-object --stdin)
    printf 'derp_%s_%.10s\n' "$slug" "$hash"
}
validate_name() {
    [[ "$1" =~ ^derp_[a-z0-9_]+$ && ${#1} -le 63 ]] || fail "Invalid local database name: $1 (use derp_ and lowercase ASCII identifiers, max 63 bytes)."
    case "$1" in
        derp_test|derp_configuration_test|derp_iam_test|derp_gl_test|derp_customers_test|derp_vendors_test|derp_inventory_test|derp_locations_test|derp_cli_test|derp_stock_test|derp_web_test|derp_migrations_test)
            fail "Reserved legacy test database: $1" ;;
    esac
}
connection() { printf 'Host=localhost;Port=54329;Database=%s;Username=derp;Password=derp\n' "$1"; }
select_database() {
    DB=${1-${DERP_DB-$(default_name)}}
    validate_name "$DB"
}
local_connection() {
    local expected
    expected=$(connection "$DB")
    [[ -z "${ConnectionStrings__Derp-}" || "$ConnectionStrings__Derp" == "$expected" ]] || fail 'Conflicting ConnectionStrings__Derp. Unset it and select with DERP_DB, or use dotnet directly.'
    export ConnectionStrings__Derp="$expected"
}
create_database() {
    printf 'Create if missing: localhost:54329/%s\n' "$DB" >&2
    # A session advisory lock serializes concurrent creates. CREATE DATABASE cannot
    # run in a transaction; gexec executes it separately with safely quoted names.
    psql_admin -v "name=$DB" >/dev/null <<'SQL'
SELECT pg_advisory_lock(hashtext('derp-local-create'), hashtext(:'name'));
SELECT format('CREATE DATABASE %I', :'name')
WHERE NOT EXISTS (SELECT FROM pg_database WHERE datname = :'name')
\gexec
SQL
}
drop_database() {
    printf 'Drop: localhost:54329/%s\n' "$DB" >&2
    compose exec -T postgres dropdb -U derp --maintenance-db=postgres --if-exists --force -- "$DB"
}
migrate_database() {
    create_database
    compose exec -T postgres psql -X -U derp -d "$DB" -v ON_ERROR_STOP=1 < "$ROOT/scripts/database-monitor-extension.sql"
    dotnet run --project "$ROOT/src/hosts/DERP.Migrations" -- update
}
initialize_company() {
    # Explicit local bootstrap, not runtime seeding. Never replace a retained identity.
    compose exec -T postgres psql -X -U derp -d "$DB" -v ON_ERROR_STOP=1 < "$ROOT/scripts/initialize-company.sql"
}
run_tests() {
    # This action exits the wrapper; install traps in the wrapper process itself
    # so TERM/INT sent to its PID waits for dotnet before database cleanup.
    local prefix token module variable child='' status=0
    local databases=()
    token=$(printf '%s' "$$:$RANDOM:$RANDOM:$RANDOM:$(date +%s)" | git hash-object --stdin)
    prefix="$(default_name)_t${token:0:8}"
    unset ConnectionStrings__Derp
    for module in data configuration iam gl customers vendors inventory locations cli stock web migrations; do
        if [[ "$module" == data ]]; then
            variable=DERP_TEST_POSTGRES_CONNECTION_STRING
        else
            variable="DERP_$(printf '%s' "$module" | tr '[:lower:]' '[:upper:]')_TEST_POSTGRES_CONNECTION_STRING"
        fi
        export "$variable=$(connection "${prefix}_${module}");Application Name=derp/tests"
        case "$module" in
            stock|web|migrations) ;; # These fixtures generate and clean their own names.
            *) databases+=("${prefix}_${module}") ;;
        esac
    done
    cleanup_tests() {
        local result=$? database
        trap - EXIT
        for database in "${databases[@]}"; do
            compose exec -T postgres dropdb -U derp --maintenance-db=postgres --if-exists --force -- "$database" >&2 || printf 'Cleanup failed for %s\n' "$database" >&2
        done
        exit "$result"
    }
    interrupt_tests() {
        local result=$1
        trap '' INT TERM
        if [[ -n "$child" ]]; then kill -TERM "$child" 2>/dev/null || true; wait "$child" || true; fi
        exit "$result"
    }
    start
    trap cleanup_tests EXIT
    trap 'interrupt_tests 130' INT
    trap 'interrupt_tests 143' TERM
    printf 'Isolated test database prefix: %s\n' "$prefix" >&2
    dotnet test "$@" &
    child=$!
    wait "$child" || status=$?
    exit "$status"
}
main() {
    local action=${1-} confirmed=false name='' has_name=false arg
    [[ $# -gt 0 ]] && shift
    cd "$ROOT"
    case "$action" in
        postgres) [[ $# == 0 ]] || fail 'postgres takes no arguments'; start; return ;;
        list)
            [[ $# == 0 ]] || fail 'db:list takes no arguments'
            start
            psql_admin -Atc "SELECT datname FROM pg_database WHERE left(datname, 5) = 'derp_' ORDER BY datname"
            return ;;
        web|cli)
            select_database
            local_connection
            if [[ "$action" == web ]]; then
                [[ $# == 0 ]] || fail 'web takes no arguments; use dotnet directly for custom host options'
                start
                exec dotnet run --project "$ROOT/src/hosts/DERP.Host" --launch-profile http
            fi
            for arg in "$@"; do
                case "$arg" in --connection|--connection=*) fail 'Use DERP_DB for local CLI selection, or dotnet directly with --connection.' ;; esac
            done
            exec dotnet run --project "$ROOT/src/hosts/DERP.CLI" -- "$@"
            ;;
        test) run_tests "$@"; return ;;
        create|connection|migrate|update|drop|reset|company) ;;
        *) fail "Unknown local database action: $action" ;;
    esac
    for arg in "$@"; do
        case "$arg" in
            --yes) confirmed=true ;;
            --*) fail "Unknown option: $arg" ;;
            *) [[ "$has_name" == false ]] || fail 'Supply at most one database name'; name=$arg; has_name=true ;;
        esac
    done
    if [[ "$has_name" == true ]]; then select_database "$name"; else select_database; fi
    case "$action" in
        drop|reset) [[ "$confirmed" == true ]] || fail "db:$action requires --yes for $DB" ;;
        *) [[ "$confirmed" == false ]] || fail '--yes is only valid for drop/reset' ;;
    esac
    case "$action" in
        connection) connection "$DB"; return ;;
        migrate|update|reset|company) local_connection ;;
    esac
    start
    case "$action" in
        company) initialize_company ;;
        create) create_database ;;
        migrate|update) migrate_database ;;
        drop) drop_database ;;
        reset) drop_database; migrate_database ;;
    esac
}
if [[ "${BASH_SOURCE[0]}" == "$0" ]]; then main "$@"; fi
