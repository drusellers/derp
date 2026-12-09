using Microsoft.EntityFrameworkCore.Migrations;

namespace DERP.Migrations;

internal static class FinancialOwnershipConstraints
{
    internal static void InstallBooks(MigrationBuilder migration)
    {
        migration.Sql("""
            ALTER TABLE gl.postings ADD CONSTRAINT fk_postings_owned_account
                FOREIGN KEY (account_id, chart_of_accounts_id) REFERENCES gl.accounts (id, chart_of_accounts_id);
            ALTER TABLE gl.postings ADD CONSTRAINT fk_postings_owned_journal
                FOREIGN KEY (journal_entry_id, chart_of_accounts_id) REFERENCES gl.journal_entries (id, chart_of_accounts_id);
            CREATE FUNCTION gl.retain_financial_definition() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'Financial definitions and setup receipts are retained and immutable'; END $$;
            """);
        foreach (var table in new[] { "legal_entities", "ledgers", "charts_of_accounts", "fiscal_calendars", "fiscal_years", "fiscal_periods", "financial_books_operations" })
            migration.Sql($"""
                CREATE TRIGGER retain_financial_definition BEFORE UPDATE OR DELETE ON gl.{table}
                    FOR EACH ROW EXECUTE FUNCTION gl.retain_financial_definition();
                CREATE TRIGGER retain_financial_definition_truncate BEFORE TRUNCATE ON gl.{table}
                    FOR EACH STATEMENT EXECUTE FUNCTION gl.retain_financial_definition();
                """);
        migration.Sql("""
            CREATE FUNCTION gl.retain_financial_ownership() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF TG_TABLE_NAME = 'accounts' THEN
                    IF NEW.chart_of_accounts_id IS DISTINCT FROM OLD.chart_of_accounts_id THEN
                        RAISE EXCEPTION 'Account chart ownership cannot change';
                    END IF;
                ELSE
                    IF NEW.ledger_id IS DISTINCT FROM OLD.ledger_id OR NEW.chart_of_accounts_id IS DISTINCT FROM OLD.chart_of_accounts_id THEN
                        RAISE EXCEPTION 'Journal financial ownership cannot change';
                    END IF;
                END IF;
                RETURN NEW;
            END $$;
            CREATE TRIGGER retain_financial_ownership BEFORE UPDATE ON gl.accounts
                FOR EACH ROW EXECUTE FUNCTION gl.retain_financial_ownership();
            CREATE TRIGGER retain_financial_ownership BEFORE UPDATE ON gl.journal_entries
                FOR EACH ROW EXECUTE FUNCTION gl.retain_financial_ownership();
            """);
    }

    internal static void RemoveBooks(MigrationBuilder migration)
    {
        migration.Sql("""
            DO $$ BEGIN
                IF EXISTS (SELECT 1 FROM gl.legal_entities) THEN
                    RAISE EXCEPTION 'Financial definitions are retained; populated downgrade is unsupported.';
                END IF;
            END $$;
            ALTER TABLE gl.postings DROP CONSTRAINT fk_postings_owned_account;
            ALTER TABLE gl.postings DROP CONSTRAINT fk_postings_owned_journal;
            DROP TRIGGER retain_financial_ownership ON gl.accounts;
            DROP TRIGGER retain_financial_ownership ON gl.journal_entries;
            DROP FUNCTION gl.retain_financial_ownership();
            """);
        foreach (var table in new[] { "legal_entities", "ledgers", "charts_of_accounts", "fiscal_calendars", "fiscal_years", "fiscal_periods", "financial_books_operations" })
            migration.Sql($"""
                DROP TRIGGER retain_financial_definition ON gl.{table};
                DROP TRIGGER retain_financial_definition_truncate ON gl.{table};
                """);
        migration.Sql("DROP FUNCTION gl.retain_financial_definition();");
    }

    internal static void RemoveSettings(MigrationBuilder migration, string schema)
    {
        migration.Sql($"""
            DROP TRIGGER retain_settings_ledger ON {schema}.financial_settings;
            DROP FUNCTION {schema}.retain_settings_ledger();
            CREATE OR REPLACE FUNCTION {schema}.default_financial_settings() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                INSERT INTO {schema}.financial_settings (id, default_term_id, credit_limit, created_at, created_by, version)
                VALUES (NEW.id, '766d9017-5d47-4fa5-86df-52acf62b2c00', 0, CURRENT_TIMESTAMP, 'payment-terms-default', gen_random_uuid());
                RETURN NEW;
            END $$;
            """);
    }

    internal static void InstallSettings(MigrationBuilder migration, string schema)
    {
        // Masters can exist before financial setup. No false financial default is created then.
        // Explicit financial setup/commands must supply the missing settings later.
        migration.Sql($"""
            CREATE OR REPLACE FUNCTION {schema}.default_financial_settings() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                INSERT INTO {schema}.financial_settings (id, ledger_id, default_term_id, credit_limit, created_at, created_by, version)
                SELECT NEW.id, id, '766d9017-5d47-4fa5-86df-52acf62b2c00', 0, CURRENT_TIMESTAMP, 'payment-terms-default', gen_random_uuid()
                    FROM gl.ledgers WHERE is_primary;
                RETURN NEW;
            END $$;
            CREATE FUNCTION {schema}.retain_settings_ledger() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF NEW.ledger_id IS DISTINCT FROM OLD.ledger_id THEN RAISE EXCEPTION 'Financial settings ledger ownership cannot change'; END IF;
                RETURN NEW;
            END $$;
            CREATE TRIGGER retain_settings_ledger BEFORE UPDATE ON {schema}.financial_settings
                FOR EACH ROW EXECUTE FUNCTION {schema}.retain_settings_ledger();
            """);
    }
}
