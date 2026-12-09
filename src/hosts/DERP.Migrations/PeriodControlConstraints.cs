using Microsoft.EntityFrameworkCore.Migrations;

namespace DERP.Migrations;

/// <summary>Versioned period-control deployment guards; prior journal migration SQL remains unchanged.</summary>
internal static class PeriodControlConstraints
{
    internal static void Install(MigrationBuilder migration)
    {
        migration.Sql("""
            CREATE OR REPLACE FUNCTION gl.retain_journal_header() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF TG_OP = 'INSERT' THEN
                    NEW.posted_transaction := CASE WHEN NEW.status = 'Posted' THEN pg_current_xact_id() ELSE NULL END;
                    RETURN NEW;
                END IF;
                IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'Journal entries are retained'; END IF;
                IF OLD.status IN ('Posted', 'Cancelled') THEN RAISE EXCEPTION 'Posted and cancelled journal headers are immutable'; END IF;
                IF NEW.posting_intent IS DISTINCT FROM OLD.posting_intent OR NEW.ledger_id IS DISTINCT FROM OLD.ledger_id OR NEW.chart_of_accounts_id IS DISTINCT FROM OLD.chart_of_accounts_id
                    OR NEW.source_module IS DISTINCT FROM OLD.source_module OR NEW.source_document_id IS DISTINCT FROM OLD.source_document_id
                    OR NEW.source_effect IS DISTINCT FROM OLD.source_effect OR NEW.reverses_journal_id IS DISTINCT FROM OLD.reverses_journal_id
                    OR NEW.occurrence_date IS DISTINCT FROM OLD.occurrence_date OR NEW.created_at IS DISTINCT FROM OLD.created_at THEN
                    RAISE EXCEPTION 'Journal ownership, provenance and recording timestamp are immutable';
                END IF;
                NEW.posted_transaction := CASE WHEN NEW.status = 'Posted' THEN pg_current_xact_id() ELSE NULL END;
                RETURN NEW;
            END $$;
            CREATE OR REPLACE FUNCTION gl.validate_posted_journal() RETURNS trigger LANGUAGE plpgsql AS $$
            DECLARE journal_id uuid; header record; original record; period_state text; account_row record;
                line_count bigint; difference numeric;
            BEGIN
                IF TG_TABLE_NAME = 'journal_entries' THEN journal_id := NEW.id; ELSE journal_id := NEW.journal_entry_id; END IF;
                SELECT * INTO header FROM gl.journal_entries WHERE id = journal_id;
                IF header.status <> 'Posted' THEN RETURN NULL; END IF;
                SELECT count(*), sum(debit - credit) INTO line_count, difference FROM gl.postings WHERE journal_entry_id = journal_id;
                IF line_count < 2 OR difference IS DISTINCT FROM 0::numeric THEN RAISE EXCEPTION 'A posted journal requires at least two balanced postings'; END IF;
                IF header.reverses_journal_id IS NOT NULL THEN
                    SELECT * INTO original FROM gl.journal_entries WHERE id = header.reverses_journal_id;
                    IF original.status <> 'Posted' OR original.reverses_journal_id IS NOT NULL
                        OR original.ledger_id <> header.ledger_id OR original.source_module IS DISTINCT FROM header.source_module
                        OR original.source_document_id IS DISTINCT FROM header.source_document_id THEN
                        RAISE EXCEPTION 'A reversal must compensate an original posted journal in its own ledger';
                    END IF;
                    IF EXISTS (
                        (SELECT line_number, account_id, debit, credit FROM gl.postings WHERE journal_entry_id = journal_id
                         EXCEPT ALL SELECT line_number, account_id, credit, debit FROM gl.postings WHERE journal_entry_id = original.id)
                        UNION ALL
                        (SELECT line_number, account_id, credit, debit FROM gl.postings WHERE journal_entry_id = original.id
                         EXCEPT ALL SELECT line_number, account_id, debit, credit FROM gl.postings WHERE journal_entry_id = journal_id)
                    ) THEN RAISE EXCEPTION 'A reversal must exactly compensate every original posting'; END IF;
                END IF;
                -- Account-before-period order matches the application posting boundary.
                FOR account_row IN SELECT a.id, a.is_active FROM gl.accounts a
                    WHERE a.id IN (SELECT account_id FROM gl.postings WHERE journal_entry_id = journal_id) ORDER BY a.id FOR SHARE
                LOOP
                    IF NOT account_row.is_active AND header.reverses_journal_id IS NULL THEN RAISE EXCEPTION 'Posting account is inactive'; END IF;
                END LOOP;
                SELECT status INTO period_state FROM gl.accounting_periods
                    WHERE ledger_id = header.ledger_id AND start_date <= header.accounting_date AND end_date >= header.accounting_date FOR SHARE;
                IF period_state IS DISTINCT FROM 'Open' AND (period_state IS DISTINCT FROM 'Restricted' OR header.posting_intent <> 'Adjustment') THEN
                    RAISE EXCEPTION 'Posting requires an open period or an adjustment in a restricted period';
                END IF;
                RETURN NULL;
            END $$;

            CREATE FUNCTION gl.retain_ledger_period() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'Ledger periods are retained'; END IF;
                IF TG_OP = 'INSERT' THEN
                    IF NEW.status <> 'Future' THEN RAISE EXCEPTION 'New ledger periods must start Future'; END IF;
                    RETURN NEW;
                END IF;
                IF (to_jsonb(NEW) - ARRAY['status', 'modified_at', 'modified_by', 'version'])
                    IS DISTINCT FROM (to_jsonb(OLD) - ARRAY['status', 'modified_at', 'modified_by', 'version']) THEN
                    RAISE EXCEPTION 'Ledger period ownership and fiscal identity are immutable';
                END IF;
                IF NEW.version = OLD.version OR NOT (
                    (OLD.status = 'Future' AND NEW.status = 'Open')
                    OR (OLD.status = 'Open' AND NEW.status IN ('Restricted', 'Closed'))
                    OR (OLD.status = 'Restricted' AND NEW.status IN ('Open', 'Closed'))
                    OR (OLD.status = 'Closed' AND NEW.status IN ('Open', 'PermanentlyClosed'))) THEN
                    RAISE EXCEPTION 'Invalid ledger period transition; permanent close has no outgoing transition';
                END IF;
                RETURN NEW;
            END $$;
            CREATE TRIGGER retain_ledger_period BEFORE INSERT OR UPDATE OR DELETE ON gl.accounting_periods
                FOR EACH ROW EXECUTE FUNCTION gl.retain_ledger_period();
            CREATE FUNCTION gl.retain_period_evidence() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'Fiscal periods and period history cannot be removed, changed or truncated'; END $$;
            CREATE TRIGGER retain_period_evidence BEFORE UPDATE OR DELETE ON gl.period_operations
                FOR EACH ROW EXECUTE FUNCTION gl.retain_period_evidence();
            CREATE TRIGGER retain_period_history_truncate BEFORE TRUNCATE ON gl.period_operations
                FOR EACH STATEMENT EXECUTE FUNCTION gl.retain_period_evidence();
            CREATE TRIGGER retain_ledger_period_truncate BEFORE TRUNCATE ON gl.accounting_periods
                FOR EACH STATEMENT EXECUTE FUNCTION gl.retain_period_evidence();
            """);
    }

    internal static void Remove(MigrationBuilder migration)
    {
        migration.Sql("""
            DO $$ BEGIN
                IF EXISTS (SELECT 1 FROM gl.accounting_periods) OR EXISTS (SELECT 1 FROM gl.journal_entries)
                    OR EXISTS (SELECT 1 FROM gl.period_operations) THEN
                    RAISE EXCEPTION 'Period controls and financial history are retained; populated downgrade is unsupported';
                END IF;
            END $$;
            DROP TRIGGER retain_ledger_period ON gl.accounting_periods;
            DROP TRIGGER retain_period_evidence ON gl.period_operations;
            DROP TRIGGER retain_period_history_truncate ON gl.period_operations;
            DROP TRIGGER retain_ledger_period_truncate ON gl.accounting_periods;
            DROP FUNCTION gl.retain_ledger_period(); DROP FUNCTION gl.retain_period_evidence();
            """);
        // Restore prior functions while the new column still exists, before the empty-schema downgrade.
        migration.Sql("""
            CREATE OR REPLACE FUNCTION gl.retain_journal_header() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF TG_OP = 'INSERT' THEN
                    NEW.posted_transaction := CASE WHEN NEW.status = 'Posted' THEN pg_current_xact_id() ELSE NULL END;
                    RETURN NEW;
                END IF;
                IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'Journal entries are retained'; END IF;
                IF OLD.status IN ('Posted', 'Cancelled') THEN RAISE EXCEPTION 'Posted and cancelled journal headers are immutable'; END IF;
                IF NEW.ledger_id IS DISTINCT FROM OLD.ledger_id OR NEW.chart_of_accounts_id IS DISTINCT FROM OLD.chart_of_accounts_id
                    OR NEW.source_module IS DISTINCT FROM OLD.source_module OR NEW.source_document_id IS DISTINCT FROM OLD.source_document_id
                    OR NEW.source_effect IS DISTINCT FROM OLD.source_effect OR NEW.reverses_journal_id IS DISTINCT FROM OLD.reverses_journal_id
                    OR NEW.occurrence_date IS DISTINCT FROM OLD.occurrence_date OR NEW.created_at IS DISTINCT FROM OLD.created_at THEN
                    RAISE EXCEPTION 'Journal ownership, provenance and recording timestamp are immutable';
                END IF;
                NEW.posted_transaction := CASE WHEN NEW.status = 'Posted' THEN pg_current_xact_id() ELSE NULL END;
                RETURN NEW;
            END $$;
            CREATE OR REPLACE FUNCTION gl.validate_posted_journal() RETURNS trigger LANGUAGE plpgsql AS $$
            DECLARE journal_id uuid; header record; original record; period_state text; account_row record;
                line_count bigint; difference numeric;
            BEGIN
                IF TG_TABLE_NAME = 'journal_entries' THEN journal_id := NEW.id; ELSE journal_id := NEW.journal_entry_id; END IF;
                SELECT * INTO header FROM gl.journal_entries WHERE id = journal_id;
                IF header.status <> 'Posted' THEN RETURN NULL; END IF;
                SELECT count(*), sum(debit - credit) INTO line_count, difference FROM gl.postings WHERE journal_entry_id = journal_id;
                IF line_count < 2 OR difference IS DISTINCT FROM 0::numeric THEN RAISE EXCEPTION 'A posted journal requires at least two balanced postings'; END IF;
                IF header.reverses_journal_id IS NOT NULL THEN
                    SELECT * INTO original FROM gl.journal_entries WHERE id = header.reverses_journal_id;
                    IF original.status <> 'Posted' OR original.reverses_journal_id IS NOT NULL
                        OR original.ledger_id <> header.ledger_id OR original.source_module IS DISTINCT FROM header.source_module
                        OR original.source_document_id IS DISTINCT FROM header.source_document_id THEN
                        RAISE EXCEPTION 'A reversal must compensate an original posted journal in its own ledger';
                    END IF;
                    IF EXISTS (
                        (SELECT line_number, account_id, debit, credit FROM gl.postings WHERE journal_entry_id = journal_id
                         EXCEPT ALL SELECT line_number, account_id, credit, debit FROM gl.postings WHERE journal_entry_id = original.id)
                        UNION ALL
                        (SELECT line_number, account_id, credit, debit FROM gl.postings WHERE journal_entry_id = original.id
                         EXCEPT ALL SELECT line_number, account_id, debit, credit FROM gl.postings WHERE journal_entry_id = journal_id)
                    ) THEN RAISE EXCEPTION 'A reversal must exactly compensate every original posting'; END IF;
                END IF;
                -- Account-before-period order matches the application posting boundary.
                FOR account_row IN SELECT a.id, a.is_active FROM gl.accounts a
                    WHERE a.id IN (SELECT account_id FROM gl.postings WHERE journal_entry_id = journal_id) ORDER BY a.id FOR SHARE
                LOOP
                    IF NOT account_row.is_active AND header.reverses_journal_id IS NULL THEN RAISE EXCEPTION 'Posting account is inactive'; END IF;
                END LOOP;
                SELECT status INTO period_state FROM gl.accounting_periods
                    WHERE ledger_id = header.ledger_id AND start_date <= header.accounting_date AND end_date >= header.accounting_date FOR SHARE;
                IF period_state IS DISTINCT FROM 'Open' THEN RAISE EXCEPTION 'Posting requires an open ledger period'; END IF;
                RETURN NULL;
            END $$;

            """);
    }
}
