namespace DERP.Migrations;

// SQL retained with the InvoiceTaxAndShipping migration; not runtime schema setup.
internal static class InvoiceChargeConstraints
{
    internal const string Up = """
        CREATE FUNCTION receivables.retain_invoice_taxes() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN RAISE EXCEPTION 'Invoice tax allocations are immutable'; END $$;
        CREATE TRIGGER retain_invoice_taxes BEFORE UPDATE OR DELETE OR TRUNCATE ON receivables.invoice_taxes
            FOR EACH STATEMENT EXECUTE FUNCTION receivables.retain_invoice_taxes();
        CREATE FUNCTION receivables.check_invoice_charges() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE resource_id uuid; header receivables.invoices%ROWTYPE;
        BEGIN
            IF TG_TABLE_NAME = 'invoices' THEN resource_id := COALESCE(NEW.id, OLD.id);
            ELSE resource_id := COALESCE(NEW.invoice_id, OLD.invoice_id); END IF;
            SELECT * INTO header FROM receivables.invoices WHERE id = resource_id;
            IF NOT FOUND THEN RETURN NULL; END IF;
            IF header.subtotal <> (SELECT COALESCE(sum(amount), 0) FROM receivables.invoice_lines WHERE invoice_id = header.id)
                OR header.tax_amount <> (SELECT COALESCE(sum(amount), 0) FROM receivables.invoice_taxes WHERE invoice_id = header.id)
                OR EXISTS (SELECT 1 FROM receivables.invoice_taxes a JOIN sales.sales_orders_tax t ON t.id = a.sales_order_tax_id
                    WHERE a.invoice_id = header.id AND (t.sales_order_id <> header.sales_order_id OR t.calculation_id IS DISTINCT FROM header.tax_calculation_id))
                OR EXISTS (SELECT 1 FROM sales.sales_orders_tax t WHERE t.sales_order_id = header.sales_order_id
                    AND t.amount < (SELECT COALESCE(sum(a.amount), 0) FROM receivables.invoice_taxes a JOIN receivables.invoices i ON i.id = a.invoice_id
                        WHERE a.sales_order_tax_id = t.id AND i.status <> 2))
                OR (SELECT COALESCE(sum(shipping_amount), 0) FROM receivables.invoices WHERE sales_order_id = header.sales_order_id AND status <> 2)
                    > (SELECT shipping_amount FROM sales.sales_orders WHERE id = header.sales_order_id)
            THEN RAISE EXCEPTION 'Invoice charge totals, provenance or allocations do not reconcile' USING ERRCODE = '23514'; END IF;
            RETURN NULL;
        END $$;
        CREATE CONSTRAINT TRIGGER check_invoice_charge_header AFTER INSERT OR UPDATE ON receivables.invoices DEFERRABLE INITIALLY DEFERRED
            FOR EACH ROW EXECUTE FUNCTION receivables.check_invoice_charges();
        CREATE CONSTRAINT TRIGGER check_invoice_charge_lines AFTER INSERT OR UPDATE OR DELETE ON receivables.invoice_lines DEFERRABLE INITIALLY DEFERRED
            FOR EACH ROW EXECUTE FUNCTION receivables.check_invoice_charges();
        CREATE CONSTRAINT TRIGGER check_invoice_charge_taxes AFTER INSERT ON receivables.invoice_taxes DEFERRABLE INITIALLY DEFERRED
            FOR EACH ROW EXECUTE FUNCTION receivables.check_invoice_charges();
        """;
    internal const string Down = """
        DROP TRIGGER check_invoice_charge_header ON receivables.invoices;
        DROP TRIGGER check_invoice_charge_lines ON receivables.invoice_lines;
        DROP TRIGGER check_invoice_charge_taxes ON receivables.invoice_taxes;
        DROP FUNCTION receivables.check_invoice_charges();
        DROP TRIGGER retain_invoice_taxes ON receivables.invoice_taxes;
        DROP FUNCTION receivables.retain_invoice_taxes();
        """;
}
