namespace DERP.Migrations;

internal static class ReceivingBinConstraints
{
    internal const string FreshOnly = """
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM purchasing.purchase_receipt_lines) THEN
                RAISE EXCEPTION 'Split-bin receiving requires the fresh pre-production baseline; no legacy receipt conversion is supported';
            END IF;
        END $$;
        """;

    internal const string Up = """
        CREATE FUNCTION purchasing.retain_receipt_history() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN RAISE EXCEPTION 'Posted purchase receipts are immutable'; END $$;
        CREATE TRIGGER retain_receipt_history BEFORE UPDATE OR DELETE OR TRUNCATE ON purchasing.purchase_receipts
            FOR EACH STATEMENT EXECUTE FUNCTION purchasing.retain_receipt_history();
        CREATE TRIGGER retain_receipt_history BEFORE UPDATE OR DELETE OR TRUNCATE ON purchasing.purchase_receipt_lines
            FOR EACH STATEMENT EXECUTE FUNCTION purchasing.retain_receipt_history();
        CREATE TRIGGER retain_receipt_history BEFORE UPDATE OR DELETE OR TRUNCATE ON purchasing.purchase_receipt_bins
            FOR EACH STATEMENT EXECUTE FUNCTION purchasing.retain_receipt_history();
        CREATE FUNCTION purchasing.check_receipt_bins() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF EXISTS (
                SELECT 1 FROM purchasing.purchase_receipt_lines l
                WHERE l.quantity <> COALESCE((SELECT sum(b.quantity) FROM purchasing.purchase_receipt_bins b WHERE b.purchase_receipt_line_id=l.id),0)
            ) OR EXISTS (
                SELECT 1 FROM purchasing.purchase_receipt_bins b
                JOIN purchasing.purchase_receipt_lines l ON l.id=b.purchase_receipt_line_id
                JOIN stock.movements m ON m.id=b.stock_movement_id
                WHERE m.kind<>0 OR m.item_id<>l.item_id OR m.destination_bin_id IS DISTINCT FROM b.bin_id OR m.quantity<>b.quantity
            ) OR EXISTS (
                SELECT 1 FROM purchasing.purchase_receipts r
                WHERE r.total<>COALESCE((SELECT sum(l.amount) FROM purchasing.purchase_receipt_lines l WHERE l.purchase_receipt_id=r.id),0)
            ) THEN RAISE EXCEPTION 'Receipt bin movements, commercial quantities and accrual totals must reconcile'; END IF;
            RETURN NULL;
        END $$;
        CREATE CONSTRAINT TRIGGER check_receipt_bins AFTER INSERT ON purchasing.purchase_receipt_bins
            DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION purchasing.check_receipt_bins();
        CREATE CONSTRAINT TRIGGER check_receipt_bins AFTER INSERT ON purchasing.purchase_receipt_lines
            DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION purchasing.check_receipt_bins();
        CREATE CONSTRAINT TRIGGER check_receipt_bins AFTER INSERT ON purchasing.purchase_receipts
            DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION purchasing.check_receipt_bins();
        """;

    internal const string Down = """
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM purchasing.purchase_receipt_bins) THEN
                RAISE EXCEPTION 'Cannot discard retained bin receipt history';
            END IF;
        END $$;
        DROP FUNCTION purchasing.check_receipt_bins() CASCADE;
        DROP FUNCTION purchasing.retain_receipt_history() CASCADE;
        """;
}
