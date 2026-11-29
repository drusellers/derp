namespace DERP.Migrations;

internal static class AllocationConstraints
{
    internal const string WarehouseUp = """
        ALTER TABLE warehouse.allocation_grants ADD CONSTRAINT fk_allocation_grant_command
            FOREIGN KEY (command_id) REFERENCES warehouse.allocation_commands(id) DEFERRABLE INITIALLY DEFERRED;
        ALTER TABLE warehouse.allocation_events ADD CONSTRAINT fk_allocation_event_command
            FOREIGN KEY (command_id) REFERENCES warehouse.allocation_commands(id) DEFERRABLE INITIALLY DEFERRED;
        ALTER TABLE warehouse.allocation_grants ADD CONSTRAINT fk_allocation_item
            FOREIGN KEY (item_id) REFERENCES inventory.items(id);
        CREATE FUNCTION warehouse.retain_allocations() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN RAISE EXCEPTION 'Allocation history is immutable'; END $$;
        CREATE TRIGGER retain_grants BEFORE UPDATE OR DELETE OR TRUNCATE ON warehouse.allocation_grants
            FOR EACH STATEMENT EXECUTE FUNCTION warehouse.retain_allocations();
        CREATE TRIGGER retain_events BEFORE UPDATE OR DELETE OR TRUNCATE ON warehouse.allocation_events
            FOR EACH STATEMENT EXECUTE FUNCTION warehouse.retain_allocations();
        CREATE TRIGGER retain_commands BEFORE UPDATE OR DELETE OR TRUNCATE ON warehouse.allocation_commands
            FOR EACH STATEMENT EXECUTE FUNCTION warehouse.retain_allocations();
        CREATE FUNCTION warehouse.check_allocation_reduction() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE granted numeric; reduced numeric;
        BEGIN
            SELECT quantity INTO granted FROM warehouse.allocation_grants WHERE id=NEW.grant_id FOR UPDATE;
            SELECT COALESCE(sum(quantity),0) INTO reduced FROM warehouse.allocation_events WHERE grant_id=NEW.grant_id;
            IF granted IS NULL OR reduced + NEW.quantity > granted THEN
                RAISE EXCEPTION 'Allocation is already released or consumed';
            END IF;
            RETURN NEW;
        END $$;
        CREATE TRIGGER check_allocation_reduction BEFORE INSERT ON warehouse.allocation_events
            FOR EACH ROW EXECUTE FUNCTION warehouse.check_allocation_reduction();
        """;

    internal const string WarehouseDown = """
        DO $$ BEGIN
            IF EXISTS (SELECT 1 FROM warehouse.allocation_grants) THEN
                RAISE EXCEPTION 'Cannot discard retained allocation history';
            END IF;
        END $$;
        DROP FUNCTION warehouse.check_allocation_reduction() CASCADE;
        DROP FUNCTION warehouse.retain_allocations() CASCADE;
        """;

    // Installed with Sales, after Warehouse, Stock and Sales tables exist. No project dependency cycle.
    internal const string SalesUp = """
        ALTER TABLE sales.sales_order_lines ADD CONSTRAINT uq_allocation_order_line_item UNIQUE(sales_order_id,id,item_id);
        ALTER TABLE warehouse.allocation_grants ADD CONSTRAINT fk_allocation_order_line_item
            FOREIGN KEY (order_id,order_line_id,item_id) REFERENCES sales.sales_order_lines(sales_order_id,id,item_id);
        ALTER TABLE warehouse.allocation_commands ADD CONSTRAINT fk_allocation_command_order
            FOREIGN KEY (order_id) REFERENCES sales.sales_orders(id);
        ALTER TABLE warehouse.allocation_events ADD CONSTRAINT fk_allocation_event_shipment
            FOREIGN KEY (shipment_id) REFERENCES sales.shipments(id) DEFERRABLE INITIALLY DEFERRED;
        ALTER TABLE warehouse.allocation_events ADD CONSTRAINT fk_allocation_event_movement
            FOREIGN KEY (stock_movement_id) REFERENCES stock.movements(id) DEFERRABLE INITIALLY DEFERRED;
        """;

    internal const string SalesDown = """
        ALTER TABLE warehouse.allocation_events DROP CONSTRAINT fk_allocation_event_movement;
        ALTER TABLE warehouse.allocation_events DROP CONSTRAINT fk_allocation_event_shipment;
        ALTER TABLE warehouse.allocation_commands DROP CONSTRAINT fk_allocation_command_order;
        ALTER TABLE warehouse.allocation_grants DROP CONSTRAINT fk_allocation_order_line_item;
        ALTER TABLE sales.sales_order_lines DROP CONSTRAINT uq_allocation_order_line_item;
        """;
}
