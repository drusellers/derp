namespace DERP.Migrations;

internal static class WarehouseBaselineGuard
{
    internal const string Sql = """
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM pg_namespace WHERE nspname = 'locations') THEN
                RAISE EXCEPTION 'This warehouse baseline requires a fresh database. The old locations schema is present. No automatic conversion or reset is supported.';
            END IF;
        END $$;
        """;
}
