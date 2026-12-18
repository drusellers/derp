-- psql -v monitor_role=<precreated login> -f scripts/database-monitor-grants.sql
-- Run after migrations in the target DB. This does not create users or set passwords.
BEGIN;
SELECT format('GRANT CONNECT ON DATABASE %I TO %I', current_database(), :'monitor_role') \gexec
SELECT format('GRANT pg_read_all_stats TO %I', :'monitor_role') \gexec
SELECT format('GRANT USAGE ON SCHEMA %1$I TO %2$I; GRANT SELECT ON TABLE %1$I.%3$I TO %2$I',
    n.nspname, :'monitor_role', c.relname)
FROM pg_catalog.pg_class c JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
WHERE c.relkind = 'r' AND c.relname = '__EFMigrationsHistory'
  AND n.nspname NOT LIKE 'pg\_%' AND n.nspname <> 'information_schema'
\gexec
-- Required when pg_stat_statements is installed in a schema without public USAGE.
SELECT format('GRANT USAGE ON SCHEMA %I TO %I', n.nspname, :'monitor_role')
FROM pg_catalog.pg_extension e JOIN pg_catalog.pg_namespace n ON n.oid = e.extnamespace
WHERE e.extname = 'pg_stat_statements'
\gexec
COMMIT;
