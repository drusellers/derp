namespace DERP.Migrations;

/// <summary>Deployment preflight, before any module can change a legacy financial database.</summary>
public static class FinancialBaselineGuard
{
    public const string MigrationId = "20261209124232_LedgerFoundation";

    // Catalog checks and dynamic SQL allow this to run before any schemas exist.
    // The migration itself repeats the guard for callers applying GL in isolation.
    public const string Sql = """
        DO $financial_baseline$
        DECLARE
            relation_name text;
            has_rows boolean;
            upgraded boolean := false;
        BEGIN
            IF to_regclass('gl."__EFMigrationsHistory"') IS NOT NULL THEN
                EXECUTE 'SELECT EXISTS (SELECT 1 FROM gl."__EFMigrationsHistory" WHERE "MigrationId" = ''20261209124232_LedgerFoundation'')'
                    INTO upgraded;
            END IF;
            IF NOT upgraded THEN
                FOREACH relation_name IN ARRAY ARRAY[
                    'gl.accounts', 'gl.journal_entries', 'gl.postings',
                    'gl.accounting_periods', 'gl.period_operations',
                    'receivables.invoices', 'receivables.receipts', 'receivables.receipt_applications',
                    'receivables.financial_settings',
                    'payables.invoices', 'payables.payments', 'payables.payment_applications',
                    'payables.financial_settings', 'purchasing.purchase_receipts',
                    'receivables.order_terms', 'receivables.order_funding',
                    'payables.order_terms', 'payables.order_funding', 'payables.operations']
                LOOP
                    IF to_regclass(relation_name) IS NOT NULL THEN
                        EXECUTE format('SELECT EXISTS (SELECT 1 FROM %s)', to_regclass(relation_name)) INTO has_rows;
                        IF has_rows THEN
                            RAISE EXCEPTION USING
                                ERRCODE = '55000',
                                MESSAGE = 'Mature Ledger requires a fresh financial baseline. Existing rows found in ' || relation_name || '.',
                                HINT = 'Use an explicitly selected new database, or supply a separately reviewed data migration. No automatic conversion or reset is supported.';
                        END IF;
                    END IF;
                END LOOP;
            END IF;
        END $financial_baseline$;
        """;
}
