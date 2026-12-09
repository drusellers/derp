using Microsoft.EntityFrameworkCore.Migrations;
namespace DERP.Migrations;
internal static class BalanceProjectionConstraints
{
    internal static void Install(MigrationBuilder m)
    {
        m.Sql("""
            CREATE TABLE gl.journal_balance_effects (journal_id uuid PRIMARY KEY REFERENCES gl.journal_entries(id));
            CREATE TABLE gl.balance_rebuild_receipts (command_id uuid PRIMARY KEY, ledger_id uuid NOT NULL REFERENCES gl.ledgers(id),
                actor text NOT NULL, reason text NOT NULL, occurred_at timestamptz NOT NULL);
            CREATE TRIGGER retain_balance_receipt BEFORE UPDATE OR DELETE ON gl.balance_rebuild_receipts FOR EACH ROW EXECUTE FUNCTION gl.retain_period_evidence();
            CREATE TRIGGER retain_balance_receipt_truncate BEFORE TRUNCATE ON gl.balance_rebuild_receipts FOR EACH STATEMENT EXECUTE FUNCTION gl.retain_period_evidence();
            CREATE FUNCTION gl.balance_posting_barrier() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF NEW.status = 'Posted' THEN PERFORM pg_advisory_xact_lock_shared(hashtextextended(NEW.ledger_id::text,7355)); END IF;
                RETURN NEW;
            END $$;
            CREATE TRIGGER aa_balance_posting_barrier BEFORE INSERT OR UPDATE ON gl.journal_entries FOR EACH ROW EXECUTE FUNCTION gl.balance_posting_barrier();
            CREATE FUNCTION gl.project_posted_journal() RETURNS trigger LANGUAGE plpgsql AS $$
            DECLARE jid uuid; header record; period_id uuid; movement record;
            BEGIN
                IF TG_TABLE_NAME = 'journal_entries' THEN jid := NEW.id; ELSE jid := NEW.journal_entry_id; END IF;
                SELECT * INTO header FROM gl.journal_entries WHERE id=jid;
                IF header.status <> 'Posted' THEN RETURN NULL; END IF;
                INSERT INTO gl.journal_balance_effects VALUES(jid) ON CONFLICT DO NOTHING;
                IF NOT FOUND THEN RETURN NULL; END IF;
                SELECT fiscal_period_id INTO STRICT period_id FROM gl.accounting_periods
                    WHERE ledger_id=header.ledger_id AND year=extract(year FROM header.accounting_date) AND month=extract(month FROM header.accounting_date);
                FOR movement IN SELECT account_id, dimension_set_id, sum(debit) debit, sum(credit) credit FROM gl.postings
                    WHERE journal_entry_id=jid GROUP BY account_id,dimension_set_id ORDER BY account_id,dimension_set_id
                LOOP
                    INSERT INTO gl.ledger_account_balances (ledger_id,fiscal_period_id,account_id,dimension_set_id,debit,credit)
                        VALUES(header.ledger_id,period_id,movement.account_id,movement.dimension_set_id,movement.debit,movement.credit)
                        ON CONFLICT (ledger_id,fiscal_period_id,account_id,dimension_set_id) DO UPDATE
                        SET debit=gl.ledger_account_balances.debit+excluded.debit,credit=gl.ledger_account_balances.credit+excluded.credit;
                END LOOP;
                RETURN NULL;
            END $$;
            CREATE CONSTRAINT TRIGGER zz_project_posted_header AFTER INSERT OR UPDATE ON gl.journal_entries DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION gl.project_posted_journal();
            CREATE CONSTRAINT TRIGGER zz_project_posted_line AFTER INSERT ON gl.postings DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION gl.project_posted_journal();
            INSERT INTO gl.ledger_account_balances (ledger_id,fiscal_period_id,account_id,dimension_set_id,debit,credit)
                SELECT j.ledger_id,period.fiscal_period_id,p.account_id,p.dimension_set_id,sum(p.debit),sum(p.credit)
                FROM gl.postings p JOIN gl.journal_entries j ON j.id=p.journal_entry_id
                JOIN gl.accounting_periods period ON period.ledger_id=j.ledger_id AND period.year=extract(year FROM j.accounting_date) AND period.month=extract(month FROM j.accounting_date)
                WHERE j.status='Posted' GROUP BY j.ledger_id,period.fiscal_period_id,p.account_id,p.dimension_set_id;
            INSERT INTO gl.journal_balance_effects SELECT id FROM gl.journal_entries WHERE status='Posted';
            """);
    }
}
