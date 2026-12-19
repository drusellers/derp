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
provision_monitor() {
    local login_state
    [[ "$(psql_admin -d "$DB" -Atc "SELECT to_regclass('system.\"__EFMigrationsHistory\"') IS NOT NULL")" == t ]] ||
        fail "Run mise run db:migrate $DB before provisioning monitoring."
    printf 'Provision derp_monitor for local database %s.\n' "$DB" >&2
    psql_admin -d "$DB" -f - < "$ROOT/scripts/database-monitor-extension.sql"
    psql_admin -d "$DB" -f - <<'SQL'
-- Verify the extension works in its installed schema, including on reused volumes.
SELECT format('SELECT 1 FROM %I.pg_stat_statements_info', n.nspname)
FROM pg_extension e JOIN pg_namespace n ON n.oid = e.extnamespace
WHERE e.extname = 'pg_stat_statements'
\gexec
SQL
    psql_admin -f - <<'SQL'
DO $monitor$
BEGIN
    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'derp_monitor') THEN
        CREATE ROLE derp_monitor NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS;
        COMMENT ON ROLE derp_monitor IS 'DERP local monitor managed by mise db:monitor';
    ELSIF NOT EXISTS (
        SELECT FROM pg_roles r
        WHERE r.rolname = 'derp_monitor'
          AND shobj_description(r.oid, 'pg_authid') = 'DERP local monitor managed by mise db:monitor'
          AND NOT (r.rolsuper OR r.rolcreatedb OR r.rolcreaterole OR r.rolreplication OR r.rolbypassrls)
          AND NOT EXISTS (
            SELECT FROM pg_auth_members m JOIN pg_roles parent ON parent.oid = m.roleid
            WHERE m.member = r.oid AND (parent.rolname <> 'pg_read_all_stats' OR m.admin_option)
          )
    ) THEN
        RAISE EXCEPTION 'Existing derp_monitor role is not managed by this task or its privileges have changed. Review it and use the manual operator guide.';
    END IF;
END
$monitor$;
SQL
    login_state=$(psql_admin -Atc "SELECT rolcanlogin AND rolpassword IS NOT NULL FROM pg_authid WHERE rolname = 'derp_monitor'")
    if [[ "$login_state" != t ]]; then
        # Let psql read from its terminal and send a verifier, not a plaintext SQL password.
        compose exec postgres psql -X -U derp -d "$DB" -v ON_ERROR_STOP=1 \
            -c "SET password_encryption = 'scram-sha-256'" -c '\password derp_monitor'
        [[ "$(psql_admin -Atc "SELECT rolpassword IS NOT NULL FROM pg_authid WHERE rolname = 'derp_monitor'")" == t ]] ||
            fail 'A nonempty password is required; no login was enabled.'
    fi
    psql_admin -d "$DB" -v monitor_role=derp_monitor -f - < "$ROOT/scripts/database-monitor-grants.sql"
    if [[ "$login_state" != t ]]; then psql_admin -c 'ALTER ROLE derp_monitor LOGIN'; fi
    printf '\nMonitoring is ready. Set ConnectionStrings__DerpMonitoring in startup secrets to:\n'
    printf 'Host=localhost;Port=54329;Database=%s;Username=derp_monitor;Password=<the password you set>\n' "$DB"
    printf 'Then grant your DERP user database.read-health and restart the affected hosts.\n'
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
    local action=${1-} arg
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
            if [[ "$action" == cli ]]; then
                if [[ "${1-}" != dev ]]; then
                    for arg in "$@"; do
                        case "$arg" in --connection|--connection=*) fail 'Use DERP_DB for local CLI selection, or dotnet directly with --connection.' ;; esac
                    done
                fi
                if [[ "${1-}" == dev || -f "$ROOT/.derp-dev/postgres-mode" ]]; then
                    exec dotnet run --project "$ROOT/src/hosts/DERP.CLI" -- "$@"
                fi
            fi
            if [[ "$action" == web && -f "$ROOT/.derp-dev/postgres-mode" ]]; then
                [[ $# == 0 ]] || fail 'web takes no arguments; use dotnet directly for custom host options'
                exec dotnet run --project "$ROOT/src/hosts/DERP.Host" --launch-profile http
            fi
            select_database
            local_connection
            if [[ "$action" == web ]]; then
                [[ $# == 0 ]] || fail 'web takes no arguments; use dotnet directly for custom host options'
                if [[ "$(docker container ls --all --filter 'name=^/derp-dev-postgres$' --filter 'label=derp.managed=true' --filter 'label=derp.environment=development' --filter 'label=derp.instance=shared' --filter 'label=derp.role=postgres' --format '{{.Names}}')" == derp-dev-postgres ]]; then
                    dotnet run --project "$ROOT/src/hosts/DERP.CLI" -- dev start --shared >&2
                else
                    start
                fi
                exec dotnet run --project "$ROOT/src/hosts/DERP.Host" --launch-profile http
            fi
            exec dotnet run --project "$ROOT/src/hosts/DERP.CLI" -- "$@"
            ;;
        test) run_tests "$@"; return ;;
        create|connection|migrate|update|drop|reset|company|monitor) ;;
        *) fail "Unknown local database action: $action" ;;
    esac
    case "$action" in
        drop|reset)
            [[ "${1-}" == --yes ]] || fail "db:$action requires --yes"
            shift
            ;;
    esac
    [[ $# -le 1 ]] || fail 'Supply at most one database name'
    [[ ! -f "$ROOT/.derp-dev/postgres-mode" ]] || fail 'This task targets shared Compose PostgreSQL, but this worktree selects a dedicated database. Use derp dev init, or switch with derp dev start --shared.'
    select_database "$@"
    case "$action" in
        connection) connection "$DB"; return ;;
        migrate|update|reset|company) local_connection ;;
        monitor)
            [[ -t 0 && -t 1 ]] || fail 'Run mise run db:monitor from an interactive terminal.'
            local_connection
            ;;
    esac
    start
    case "$action" in
        company) initialize_company ;;
        monitor) provision_monitor ;;
        create) create_database ;;
        migrate|update) migrate_database ;;
        drop) drop_database ;;
        reset) drop_database; migrate_database ;;
    esac
}
if [[ "${BASH_SOURCE[0]}" == "$0" ]]; then main "$@"; fi
