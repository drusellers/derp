using Microsoft.EntityFrameworkCore.Migrations;

namespace DERP.Migrations;

internal static class TradeCreditRetention
{
    // Only compile-time schema/table names supplied by the migrations below.
    internal static void Install(MigrationBuilder migration, string schema, params string[] tables)
    {
        migration.Sql($"""
            CREATE FUNCTION {schema}.retain_credit_evidence() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'Payment terms and order funding evidence are immutable'; END $$;
            """);
        foreach (var table in tables)
            migration.Sql($"""
                CREATE TRIGGER retain_credit_evidence BEFORE UPDATE OR DELETE ON {schema}.{table}
                FOR EACH ROW EXECUTE FUNCTION {schema}.retain_credit_evidence();
                CREATE TRIGGER retain_credit_evidence_truncate BEFORE TRUNCATE ON {schema}.{table}
                FOR EACH STATEMENT EXECUTE FUNCTION {schema}.retain_credit_evidence();
                """);
    }
    internal static void DefaultSettings(MigrationBuilder migration, string schema, string masterSchema, string masterTable)
    {
        migration.Sql($"""
            CREATE FUNCTION {schema}.default_financial_settings() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                INSERT INTO {schema}.financial_settings (id, default_term_id, credit_limit, created_at, created_by, version)
                VALUES (NEW.id, '766d9017-5d47-4fa5-86df-52acf62b2c00', 0, CURRENT_TIMESTAMP, 'payment-terms-default', gen_random_uuid());
                RETURN NEW;
            END $$;
            CREATE TRIGGER default_{schema}_settings AFTER INSERT ON {masterSchema}.{masterTable}
                FOR EACH ROW EXECUTE FUNCTION {schema}.default_financial_settings();
            INSERT INTO {schema}.financial_settings (id, default_term_id, credit_limit, created_at, created_by, version)
                SELECT id, '766d9017-5d47-4fa5-86df-52acf62b2c00', 0, CURRENT_TIMESTAMP, 'payment-terms-bootstrap', gen_random_uuid()
                FROM {masterSchema}.{masterTable};
            """);
    }
    internal static void RemoveDefaults(MigrationBuilder migration, string schema, string masterSchema, string masterTable) =>
        migration.Sql($"""
            DROP TRIGGER default_{schema}_settings ON {masterSchema}.{masterTable};
            DROP FUNCTION {schema}.default_financial_settings();
            """);

    internal static void Remove(MigrationBuilder migration, string schema, params string[] tables)
    {
        foreach (var table in tables)
            migration.Sql($"""
                DROP TRIGGER retain_credit_evidence ON {schema}.{table};
                DROP TRIGGER retain_credit_evidence_truncate ON {schema}.{table};
                """);
        migration.Sql($"DROP FUNCTION {schema}.retain_credit_evidence();");
    }
}
