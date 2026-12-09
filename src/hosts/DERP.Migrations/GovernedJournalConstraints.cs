using Microsoft.EntityFrameworkCore.Migrations;

namespace DERP.Migrations;

internal static class GovernedJournalConstraints
{
    internal static void Install(MigrationBuilder migration)
    {
        migration.Sql("""
            DO $$ BEGIN
                IF EXISTS (SELECT j.id FROM gl.journal_entries j LEFT JOIN gl.postings p ON p.journal_entry_id = j.id
                    WHERE j.status = 'Posted' GROUP BY j.id HAVING count(p.id) < 2 OR sum(p.debit - p.credit) IS DISTINCT FROM 0::numeric) THEN
                    RAISE EXCEPTION 'Existing posted journals are not balanced. Review financial integrity before installing journal guards; no automatic correction is supported.';
                END IF;
            END $$;
            ALTER TABLE gl.postings ADD CONSTRAINT ck_postings_finite CHECK
                (debit <> 'NaN'::numeric AND credit <> 'NaN'::numeric AND debit <= 99999999999999999.99 AND credit <= 99999999999999999.99);
            ALTER TABLE gl.journal_entries ADD CONSTRAINT ck_journal_reversal_effect CHECK
                ((reverses_journal_id IS NULL AND source_effect NOT LIKE 'reversal:%') OR (reverses_journal_id IS NOT NULL AND source_effect = 'reversal:' || reverses_journal_id::text AND reverses_journal_id <> id));
            ALTER TABLE gl.journal_entries ADD CONSTRAINT fk_journal_reversal_ledger
                FOREIGN KEY (reverses_journal_id, ledger_id) REFERENCES gl.journal_entries (id, ledger_id);

            CREATE FUNCTION gl.retain_journal_header() RETURNS trigger LANGUAGE plpgsql AS $$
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
            CREATE TRIGGER retain_journal_header BEFORE INSERT OR UPDATE OR DELETE ON gl.journal_entries
                FOR EACH ROW EXECUTE FUNCTION gl.retain_journal_header();

            CREATE FUNCTION gl.retain_journal_posting() RETURNS trigger LANGUAGE plpgsql AS $$
            DECLARE parent record;
            BEGIN
                IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'Journal postings are append-only'; END IF;
                SELECT status, posted_transaction INTO parent FROM gl.journal_entries WHERE id = NEW.journal_entry_id FOR UPDATE;
                IF NOT FOUND THEN RAISE EXCEPTION 'Posting parent does not exist'; END IF;
                IF parent.status = 'Cancelled' OR (parent.status = 'Posted' AND parent.posted_transaction IS DISTINCT FROM pg_current_xact_id()) THEN
                    RAISE EXCEPTION 'Committed posted or cancelled journals cannot accept new postings';
                END IF;
                IF parent.status = 'Validated' THEN
                    UPDATE gl.journal_entries SET status = 'Draft', validated_at = NULL, validated_by = NULL WHERE id = NEW.journal_entry_id;
                END IF;
                RETURN NEW;
            END $$;
            CREATE TRIGGER retain_journal_posting BEFORE INSERT OR UPDATE OR DELETE ON gl.postings
                FOR EACH ROW EXECUTE FUNCTION gl.retain_journal_posting();

            CREATE FUNCTION gl.validate_posted_journal() RETURNS trigger LANGUAGE plpgsql AS $$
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
            CREATE CONSTRAINT TRIGGER validate_posted_header AFTER INSERT OR UPDATE ON gl.journal_entries
                DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION gl.validate_posted_journal();
            CREATE CONSTRAINT TRIGGER validate_posted_line AFTER INSERT ON gl.postings
                DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION gl.validate_posted_journal();

            CREATE FUNCTION gl.retain_journal_evidence() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'Journal history cannot be changed, removed or truncated'; END $$;
            CREATE TRIGGER retain_journal_evidence BEFORE UPDATE OR DELETE ON gl.journal_operations
                FOR EACH ROW EXECUTE FUNCTION gl.retain_journal_evidence();
            CREATE TRIGGER retain_journal_history_truncate BEFORE TRUNCATE ON gl.journal_operations
                FOR EACH STATEMENT EXECUTE FUNCTION gl.retain_journal_evidence();
            CREATE TRIGGER retain_journals_truncate BEFORE TRUNCATE ON gl.journal_entries
                FOR EACH STATEMENT EXECUTE FUNCTION gl.retain_journal_evidence();
            CREATE TRIGGER retain_postings_truncate BEFORE TRUNCATE ON gl.postings
                FOR EACH STATEMENT EXECUTE FUNCTION gl.retain_journal_evidence();
            """);
    }

    internal static void Remove(MigrationBuilder migration)
    {
        migration.Sql("""
            DO $$ BEGIN
                IF EXISTS (SELECT 1 FROM gl.journal_entries) OR EXISTS (SELECT 1 FROM gl.journal_operations) THEN
                    RAISE EXCEPTION 'Governed journals and history are retained; populated downgrade is unsupported';
                END IF;
            END $$;
            DROP TRIGGER retain_journal_header ON gl.journal_entries;
            DROP TRIGGER retain_journal_posting ON gl.postings;
            DROP TRIGGER validate_posted_header ON gl.journal_entries;
            DROP TRIGGER validate_posted_line ON gl.postings;
            DROP TRIGGER retain_journal_evidence ON gl.journal_operations;
            DROP TRIGGER retain_journal_history_truncate ON gl.journal_operations;
            DROP TRIGGER retain_journals_truncate ON gl.journal_entries;
            DROP TRIGGER retain_postings_truncate ON gl.postings;
            DROP FUNCTION gl.retain_journal_header(); DROP FUNCTION gl.retain_journal_posting();
            DROP FUNCTION gl.validate_posted_journal(); DROP FUNCTION gl.retain_journal_evidence();
            ALTER TABLE gl.journal_entries DROP CONSTRAINT fk_journal_reversal_ledger;
            ALTER TABLE gl.journal_entries DROP CONSTRAINT ck_journal_reversal_effect;
            ALTER TABLE gl.postings DROP CONSTRAINT ck_postings_finite;
            """);
    }
}
