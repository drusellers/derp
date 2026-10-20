namespace DERP.Migrations;

// Retained with SalesOrderTaxAndShipping; never used for runtime schema setup.
internal static class SalesTaxConstraints
{
    internal const string Up = """
                CREATE FUNCTION sales.retain_tax_evidence() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN RAISE EXCEPTION 'Tax calculation evidence is immutable'; END $$;
                CREATE TRIGGER retain_tax_calculations BEFORE UPDATE OR DELETE OR TRUNCATE ON sales.sales_order_tax_calculations
                    FOR EACH STATEMENT EXECUTE FUNCTION sales.retain_tax_evidence();
                CREATE TRIGGER retain_order_tax BEFORE UPDATE OR DELETE OR TRUNCATE ON sales.sales_orders_tax
                    FOR EACH STATEMENT EXECUTE FUNCTION sales.retain_tax_evidence();
                CREATE FUNCTION sales.check_order_tax_totals() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE order_id uuid; header sales.sales_orders%ROWTYPE; detail numeric;
                BEGIN
                    IF TG_TABLE_NAME = 'sales_orders' THEN order_id := COALESCE(NEW.id, OLD.id);
                    ELSE order_id := COALESCE(NEW.sales_order_id, OLD.sales_order_id); END IF;
                    SELECT * INTO header FROM sales.sales_orders WHERE id = order_id;
                    IF NOT FOUND THEN RETURN NULL; END IF;
                    SELECT COALESCE(sum(round(quantity * unit_price, 2)), 0) INTO detail FROM sales.sales_order_lines WHERE sales_order_id = order_id;
                    IF header.subtotal <> detail THEN RAISE EXCEPTION 'Order subtotal must match lines' USING ERRCODE = '23514'; END IF;
                    SELECT COALESCE(sum(amount), 0) INTO detail FROM sales.sales_orders_tax WHERE calculation_id = header.current_tax_calculation_id;
                    IF header.tax_amount <> detail OR (header.tax_required AND header.status = 1 AND header.current_tax_calculation_id IS NULL)
                        OR EXISTS (SELECT 1 FROM sales.sales_order_tax_calculations c WHERE c.sales_order_id = order_id
                            AND c.total <> (SELECT COALESCE(sum(t.amount), 0) FROM sales.sales_orders_tax t WHERE t.calculation_id = c.id))
                    THEN RAISE EXCEPTION 'Order current tax and calculation totals must match retained detail' USING ERRCODE = '23514'; END IF;
                    RETURN NULL;
                END $$;
                CREATE CONSTRAINT TRIGGER check_header_tax AFTER INSERT OR UPDATE ON sales.sales_orders DEFERRABLE INITIALLY DEFERRED
                    FOR EACH ROW EXECUTE FUNCTION sales.check_order_tax_totals();
                CREATE CONSTRAINT TRIGGER check_line_totals AFTER INSERT OR UPDATE OR DELETE ON sales.sales_order_lines DEFERRABLE INITIALLY DEFERRED
                    FOR EACH ROW EXECUTE FUNCTION sales.check_order_tax_totals();
                CREATE CONSTRAINT TRIGGER check_tax_detail AFTER INSERT ON sales.sales_orders_tax DEFERRABLE INITIALLY DEFERRED
                    FOR EACH ROW EXECUTE FUNCTION sales.check_order_tax_totals();
                CREATE CONSTRAINT TRIGGER check_tax_calculation AFTER INSERT ON sales.sales_order_tax_calculations DEFERRABLE INITIALLY DEFERRED
                    FOR EACH ROW EXECUTE FUNCTION sales.check_order_tax_totals();
                """;
    internal const string Down = """
                DROP TRIGGER check_header_tax ON sales.sales_orders;
                DROP TRIGGER check_line_totals ON sales.sales_order_lines;
                DROP TRIGGER check_tax_detail ON sales.sales_orders_tax;
                DROP TRIGGER check_tax_calculation ON sales.sales_order_tax_calculations;
                DROP FUNCTION sales.check_order_tax_totals();
                DROP TRIGGER retain_order_tax ON sales.sales_orders_tax;
                DROP TRIGGER retain_tax_calculations ON sales.sales_order_tax_calculations;
                DROP FUNCTION sales.retain_tax_evidence();
                """;
}
