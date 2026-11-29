namespace DERP.Migrations;

/// <summary>Fresh-baseline protections; the deferred default FK permits atomic facility/bin creation.</summary>
internal static class WarehouseConstraints
{
    internal const string Up = """
        ALTER TABLE warehouse.warehouses ADD CONSTRAINT fk_warehouse_default_bin
            FOREIGN KEY (id,default_bin_id) REFERENCES warehouse.bins (warehouse_id,id)
            DEFERRABLE INITIALLY DEFERRED;
        CREATE FUNCTION warehouse.check_default_bin() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF EXISTS (
                SELECT 1 FROM warehouse.warehouses w
                LEFT JOIN warehouse.bins b ON b.id=w.default_bin_id AND b.warehouse_id=w.id
                WHERE b.id IS NULL OR NOT b.is_active
            ) THEN RAISE EXCEPTION 'Choose an active default bin belonging to the warehouse'; END IF;
            RETURN NULL;
        END $$;
        CREATE CONSTRAINT TRIGGER check_default_bin AFTER INSERT OR UPDATE ON warehouse.warehouses
            DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION warehouse.check_default_bin();
        CREATE CONSTRAINT TRIGGER check_default_bin AFTER INSERT OR UPDATE ON warehouse.bins
            DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION warehouse.check_default_bin();
        CREATE FUNCTION warehouse.retain_bin_membership() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF NEW.warehouse_id IS DISTINCT FROM OLD.warehouse_id THEN
                RAISE EXCEPTION 'Bin warehouse membership is immutable';
            END IF;
            RETURN NEW;
        END $$;
        CREATE TRIGGER retain_bin_membership BEFORE UPDATE ON warehouse.bins
            FOR EACH ROW EXECUTE FUNCTION warehouse.retain_bin_membership();
        """;

    internal const string Down = """
        ALTER TABLE warehouse.warehouses DROP CONSTRAINT fk_warehouse_default_bin;
        DROP TRIGGER check_default_bin ON warehouse.warehouses;
        DROP TRIGGER check_default_bin ON warehouse.bins;
        DROP TRIGGER retain_bin_membership ON warehouse.bins;
        DROP FUNCTION warehouse.check_default_bin();
        DROP FUNCTION warehouse.retain_bin_membership();
        """;
}
