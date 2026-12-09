using Microsoft.EntityFrameworkCore.Migrations;
namespace DERP.Migrations;
internal static class DimensionConstraints
{
    internal static void Install(MigrationBuilder m)
    {
        m.Sql("""
            ALTER TABLE gl.financial_dimensions ADD CONSTRAINT ck_dimension_identity CHECK (code ~ '^[A-Z0-9_-]{1,50}$' AND btrim(name) <> '');
            ALTER TABLE gl.financial_dimension_values ADD CONSTRAINT ck_dimension_value_identity CHECK (code ~ '^[A-Z0-9_-]{1,50}$' AND btrim(name) <> '');
            DROP TRIGGER retain_journal_posting ON gl.postings;
            INSERT INTO gl.dimension_sets (id, ledger_id, canonical_key, created_at, created_by, version)
                SELECT gen_random_uuid(), id, '_', created_at, created_by, gen_random_uuid() FROM gl.ledgers;
            UPDATE gl.postings p SET dimension_set_id = s.id FROM gl.journal_entries j, gl.dimension_sets s
                WHERE j.id = p.journal_entry_id AND s.ledger_id = j.ledger_id AND s.canonical_key = '_';
            CREATE OR REPLACE FUNCTION gl.retain_journal_posting() RETURNS trigger LANGUAGE plpgsql AS $$
            DECLARE parent record;
            BEGIN
                IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'Journal postings are append-only'; END IF;
                SELECT status, posted_transaction, ledger_id INTO parent FROM gl.journal_entries WHERE id = NEW.journal_entry_id FOR UPDATE;
                IF NOT FOUND THEN RAISE EXCEPTION 'Posting parent does not exist'; END IF;
                IF parent.status = 'Cancelled' OR (parent.status = 'Posted' AND parent.posted_transaction IS DISTINCT FROM pg_current_xact_id()) THEN
                    RAISE EXCEPTION 'Committed posted or cancelled journals cannot accept new postings';
                END IF;
                IF parent.status = 'Validated' THEN
                    UPDATE gl.journal_entries SET status = 'Draft', validated_at = NULL, validated_by = NULL WHERE id = NEW.journal_entry_id;
                END IF;
                IF NEW.dimension_set_id IS NULL THEN
                    SELECT id INTO NEW.dimension_set_id FROM gl.dimension_sets WHERE ledger_id=parent.ledger_id AND canonical_key='_';
                END IF;
                RETURN NEW;
            END $$;
            CREATE TRIGGER retain_journal_posting BEFORE INSERT OR UPDATE OR DELETE ON gl.postings
                FOR EACH ROW EXECUTE FUNCTION gl.retain_journal_posting();
            CREATE FUNCTION gl.retain_classification() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'Classifications are retained'; END IF;
                IF (to_jsonb(NEW) - ARRAY['is_active','version','modified_at','modified_by'])
                    IS DISTINCT FROM (to_jsonb(OLD) - ARRAY['is_active','version','modified_at','modified_by']) THEN
                    RAISE EXCEPTION 'Classification identity and labels are immutable';
                END IF;
                RETURN NEW;
            END $$;
            CREATE TRIGGER retain_dimension BEFORE UPDATE OR DELETE ON gl.financial_dimensions FOR EACH ROW EXECUTE FUNCTION gl.retain_classification();
            CREATE TRIGGER retain_dimension_value BEFORE UPDATE OR DELETE ON gl.financial_dimension_values FOR EACH ROW EXECUTE FUNCTION gl.retain_classification();
            CREATE TRIGGER retain_dimension_set BEFORE UPDATE OR DELETE ON gl.dimension_sets FOR EACH ROW EXECUTE FUNCTION gl.retain_period_evidence();
            CREATE FUNCTION gl.retain_dimension_member() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF TG_OP <> 'INSERT' OR NOT EXISTS (SELECT 1 FROM gl.dimension_sets WHERE id = NEW.dimension_set_id AND creation_transaction = pg_current_xact_id()) THEN
                    RAISE EXCEPTION 'Canonical dimension members are immutable after creation';
                END IF;
                RETURN NEW;
            END $$;
            CREATE TRIGGER retain_dimension_member BEFORE INSERT OR UPDATE OR DELETE ON gl.dimension_set_members FOR EACH ROW EXECUTE FUNCTION gl.retain_dimension_member();
            CREATE FUNCTION gl.validate_dimension_set() RETURNS trigger LANGUAGE plpgsql AS $$
            DECLARE sid uuid; canonical text; expected text;
            BEGIN
                IF TG_TABLE_NAME = 'dimension_sets' THEN sid := NEW.id; ELSE sid := NEW.dimension_set_id; END IF;
                SELECT canonical_key INTO canonical FROM gl.dimension_sets WHERE id = sid;
                SELECT coalesce(string_agg(value_id::text, ',' ORDER BY value_id::text), '_') INTO expected FROM gl.dimension_set_members WHERE dimension_set_id = sid;
                IF canonical IS DISTINCT FROM expected THEN RAISE EXCEPTION 'Dimension set identity must be canonical'; END IF;
                IF EXISTS (SELECT 1 FROM gl.dimension_set_members m JOIN gl.financial_dimensions d ON d.id = m.dimension_id
                    JOIN gl.dimension_sets s ON s.id = m.dimension_set_id JOIN gl.ledgers l ON l.id = s.ledger_id
                    WHERE s.id = sid AND d.legal_entity_id <> l.legal_entity_id) THEN RAISE EXCEPTION 'Cross-owner dimension set'; END IF;
                RETURN NULL;
            END $$;
            CREATE CONSTRAINT TRIGGER canonical_dimension_set AFTER INSERT ON gl.dimension_sets DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION gl.validate_dimension_set();
            CREATE CONSTRAINT TRIGGER canonical_dimension_member AFTER INSERT ON gl.dimension_set_members DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION gl.validate_dimension_set();
            CREATE TRIGGER retain_dimensions_truncate BEFORE TRUNCATE ON gl.financial_dimensions FOR EACH STATEMENT EXECUTE FUNCTION gl.retain_period_evidence();
            CREATE TRIGGER retain_values_truncate BEFORE TRUNCATE ON gl.financial_dimension_values FOR EACH STATEMENT EXECUTE FUNCTION gl.retain_period_evidence();
            CREATE TRIGGER retain_sets_truncate BEFORE TRUNCATE ON gl.dimension_sets FOR EACH STATEMENT EXECUTE FUNCTION gl.retain_period_evidence();
            CREATE TRIGGER retain_members_truncate BEFORE TRUNCATE ON gl.dimension_set_members FOR EACH STATEMENT EXECUTE FUNCTION gl.retain_period_evidence();
            """);
        InstallPostingGuard(m);
    }
    private static void InstallPostingGuard(MigrationBuilder m)
    {
        m.Sql("""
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
                        (SELECT line_number, account_id, dimension_set_id, debit, credit FROM gl.postings WHERE journal_entry_id = journal_id
                         EXCEPT ALL SELECT line_number, account_id, dimension_set_id, credit, debit FROM gl.postings WHERE journal_entry_id = original.id)
                        UNION ALL
                        (SELECT line_number, account_id, dimension_set_id, credit, debit FROM gl.postings WHERE journal_entry_id = original.id
                         EXCEPT ALL SELECT line_number, account_id, dimension_set_id, debit, credit FROM gl.postings WHERE journal_entry_id = journal_id)
                    ) THEN RAISE EXCEPTION 'A reversal must exactly compensate every original posting'; END IF;
                END IF;
                -- Account-before-period order matches the application posting boundary.
                FOR account_row IN SELECT a.id, a.is_active FROM gl.accounts a
                    WHERE a.id IN (SELECT account_id FROM gl.postings WHERE journal_entry_id = journal_id) ORDER BY a.id FOR SHARE
                LOOP
                    IF NOT account_row.is_active AND header.reverses_journal_id IS NULL THEN RAISE EXCEPTION 'Posting account is inactive'; END IF;
                END LOOP;
                IF EXISTS (SELECT 1 FROM gl.postings p LEFT JOIN gl.dimension_sets s ON s.id = p.dimension_set_id
                    WHERE p.journal_entry_id = journal_id AND (s.id IS NULL OR s.ledger_id <> header.ledger_id)) THEN
                    RAISE EXCEPTION 'Posting dimensions must belong to the journal ledger';
                END IF;
                PERFORM d.id FROM gl.financial_dimensions d JOIN gl.dimension_set_members m ON m.dimension_id = d.id
                    JOIN gl.postings p ON p.dimension_set_id = m.dimension_set_id WHERE p.journal_entry_id = journal_id ORDER BY d.id FOR SHARE OF d;
                PERFORM v.id FROM gl.financial_dimension_values v JOIN gl.dimension_set_members m ON m.value_id = v.id
                    JOIN gl.postings p ON p.dimension_set_id = m.dimension_set_id WHERE p.journal_entry_id = journal_id ORDER BY v.id FOR SHARE OF v;
                IF header.reverses_journal_id IS NULL AND EXISTS (SELECT 1 FROM gl.postings p
                    JOIN gl.dimension_set_members m ON m.dimension_set_id = p.dimension_set_id
                    JOIN gl.financial_dimension_values v ON v.id = m.value_id JOIN gl.financial_dimensions d ON d.id = m.dimension_id
                    WHERE p.journal_entry_id = journal_id AND (NOT v.is_active OR NOT d.is_active)) THEN
                    RAISE EXCEPTION 'Posting requires active dimensions and values';
                END IF;
                SELECT status INTO period_state FROM gl.accounting_periods
                    WHERE ledger_id = header.ledger_id AND start_date <= header.accounting_date AND end_date >= header.accounting_date FOR SHARE;
                IF period_state IS DISTINCT FROM 'Open' AND (period_state IS DISTINCT FROM 'Restricted' OR header.posting_intent <> 'Adjustment') THEN
                    RAISE EXCEPTION 'Posting requires an open period or an adjustment in a restricted period';
                END IF;
                RETURN NULL;
            END $$;
            """);
    }
}
