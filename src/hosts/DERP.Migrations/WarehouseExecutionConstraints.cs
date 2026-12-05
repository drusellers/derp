namespace DERP.Migrations;

internal static class WarehouseExecutionConstraints
{
    internal const string Up = """
        ALTER TABLE wms.outbound_shipments ADD CONSTRAINT fk_outbound_order FOREIGN KEY (order_id) REFERENCES sales.sales_orders(id);
        ALTER TABLE wms.outbound_shipments ADD CONSTRAINT fk_outbound_warehouse FOREIGN KEY (warehouse_id) REFERENCES warehouse.warehouses(id);
        ALTER TABLE wms.outbound_shipments ADD CONSTRAINT fk_outbound_staging FOREIGN KEY (warehouse_id,staging_bin_id) REFERENCES warehouse.bins(warehouse_id,id);
        ALTER TABLE wms.outbound_shipments ADD CONSTRAINT fk_outbound_dispatch FOREIGN KEY (dispatch_id) REFERENCES sales.shipments(id);
        ALTER TABLE wms.outbound_lines ADD CONSTRAINT fk_outbound_item FOREIGN KEY (item_id) REFERENCES inventory.items(id);
        ALTER TABLE wms.outbound_lines ADD CONSTRAINT fk_outbound_source FOREIGN KEY (source_bin_id) REFERENCES warehouse.bins(id);
        ALTER TABLE wms.outbound_lines ADD CONSTRAINT fk_outbound_order_line FOREIGN KEY (order_line_id) REFERENCES sales.sales_order_lines(id);
        ALTER TABLE warehouse.allocation_grants ADD CONSTRAINT fk_allocation_work FOREIGN KEY (work_id) REFERENCES wms.outbound_shipments(id) DEFERRABLE INITIALLY DEFERRED;
        ALTER TABLE wms.pick_confirmations ADD CONSTRAINT fk_confirmation_movement FOREIGN KEY (movement_id) REFERENCES stock.movements(id);
        ALTER TABLE wms.pick_confirmations ADD CONSTRAINT fk_confirmation_grant FOREIGN KEY (result_grant_id) REFERENCES warehouse.allocation_grants(id);
        ALTER TABLE wms.pick_confirmations ADD CONSTRAINT fk_confirmation_command FOREIGN KEY (id) REFERENCES wms.commands(id) DEFERRABLE INITIALLY DEFERRED;

        CREATE FUNCTION wms.retain_history() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN RAISE EXCEPTION 'Warehouse command and confirmation history is immutable'; END $$;
        CREATE TRIGGER retain_commands BEFORE UPDATE OR DELETE OR TRUNCATE ON wms.commands FOR EACH STATEMENT EXECUTE FUNCTION wms.retain_history();
        CREATE TRIGGER retain_confirmations BEFORE UPDATE OR DELETE OR TRUNCATE ON wms.pick_confirmations FOR EACH STATEMENT EXECUTE FUNCTION wms.retain_history();

        CREATE FUNCTION wms.retain_dispatched_shipment() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF TG_OP='DELETE' OR OLD.status=4 THEN RAISE EXCEPTION 'Retain warehouse documents; dispatched history is immutable'; END IF;
            RETURN NEW;
        END $$;
        CREATE TRIGGER retain_shipments BEFORE UPDATE OR DELETE ON wms.outbound_shipments FOR EACH ROW EXECUTE FUNCTION wms.retain_dispatched_shipment();
        CREATE FUNCTION wms.protect_dispatch_contents() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE parent_id uuid; parent_status integer;
        BEGIN
            IF TG_OP='DELETE' THEN parent_id=OLD.shipment_id; ELSE parent_id=NEW.shipment_id; END IF;
            SELECT status INTO parent_status FROM wms.outbound_shipments WHERE id=parent_id FOR UPDATE;
            IF parent_status=4 THEN RAISE EXCEPTION 'Dispatched contents are immutable'; END IF;
            IF TG_OP='DELETE' THEN RETURN OLD; ELSE RETURN NEW; END IF;
        END $$;
        CREATE TRIGGER protect_lines BEFORE INSERT OR UPDATE OR DELETE ON wms.outbound_lines FOR EACH ROW EXECUTE FUNCTION wms.protect_dispatch_contents();
        CREATE TRIGGER protect_cartons BEFORE INSERT OR UPDATE OR DELETE ON wms.cartons FOR EACH ROW EXECUTE FUNCTION wms.protect_dispatch_contents();
        CREATE TRIGGER protect_tickets BEFORE INSERT OR UPDATE OR DELETE ON wms.pick_tickets FOR EACH ROW EXECUTE FUNCTION wms.protect_dispatch_contents();
        CREATE FUNCTION wms.protect_carton_contents() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE carton_id uuid; line_id uuid; carton_shipment uuid; line_shipment uuid; parent_status integer;
        BEGIN
            IF TG_OP='DELETE' THEN carton_id=OLD.carton_id; line_id=OLD.line_id; ELSE carton_id=NEW.carton_id; line_id=NEW.line_id; END IF;
            SELECT shipment_id INTO carton_shipment FROM wms.cartons WHERE id=carton_id;
            SELECT shipment_id INTO line_shipment FROM wms.outbound_lines WHERE id=line_id;
            IF carton_shipment IS DISTINCT FROM line_shipment THEN RAISE EXCEPTION 'Carton contents must belong to the same shipment'; END IF;
            SELECT status INTO parent_status FROM wms.outbound_shipments WHERE id=carton_shipment FOR UPDATE;
            IF parent_status=4 THEN RAISE EXCEPTION 'Dispatched contents are immutable'; END IF;
            IF TG_OP='DELETE' THEN RETURN OLD; ELSE RETURN NEW; END IF;
        END $$;
        CREATE TRIGGER protect_contents BEFORE INSERT OR UPDATE OR DELETE ON wms.carton_contents FOR EACH ROW EXECUTE FUNCTION wms.protect_carton_contents();
        CREATE TRIGGER retain_shipments_truncate BEFORE TRUNCATE ON wms.outbound_shipments FOR EACH STATEMENT EXECUTE FUNCTION wms.retain_history();
        CREATE TRIGGER retain_lines_truncate BEFORE TRUNCATE ON wms.outbound_lines FOR EACH STATEMENT EXECUTE FUNCTION wms.retain_history();
        CREATE TRIGGER retain_cartons_truncate BEFORE TRUNCATE ON wms.cartons FOR EACH STATEMENT EXECUTE FUNCTION wms.retain_history();
        CREATE TRIGGER retain_contents_truncate BEFORE TRUNCATE ON wms.carton_contents FOR EACH STATEMENT EXECUTE FUNCTION wms.retain_history();
        CREATE TRIGGER retain_tickets_truncate BEFORE TRUNCATE ON wms.pick_tickets FOR EACH STATEMENT EXECUTE FUNCTION wms.retain_history();
        """;
    internal const string Down = """
        DO $$ BEGIN IF EXISTS (SELECT 1 FROM wms.commands) THEN RAISE EXCEPTION 'Cannot discard warehouse execution history'; END IF; END $$;
        ALTER TABLE warehouse.allocation_grants DROP CONSTRAINT fk_allocation_work;
        DROP FUNCTION wms.protect_carton_contents() CASCADE;
        DROP FUNCTION wms.protect_dispatch_contents() CASCADE;
        DROP FUNCTION wms.retain_dispatched_shipment() CASCADE;
        DROP FUNCTION wms.retain_history() CASCADE;
        """;
}
