using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Inventory
{
    /// <inheritdoc />
    public partial class StockingUnit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "stocking_unit",
                schema: "inventory",
                table: "items",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "EA");

            migrationBuilder.AddCheckConstraint(
                name: "ck_items_stocking_unit",
                schema: "inventory",
                table: "items",
                sql: "stocking_unit ~ '^[A-Z0-9][A-Z0-9._-]{0,9}$'");

            migrationBuilder.Sql("""
                CREATE FUNCTION inventory.retain_stocking_unit() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF NEW.stocking_unit IS DISTINCT FROM OLD.stocking_unit THEN
                        RAISE EXCEPTION 'A persisted stocking unit cannot be changed' USING ERRCODE = '23514';
                    END IF;
                    RETURN NEW;
                END;
                $$;
                CREATE TRIGGER retain_stocking_unit BEFORE UPDATE ON inventory.items
                    FOR EACH ROW EXECUTE FUNCTION inventory.retain_stocking_unit();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER retain_stocking_unit ON inventory.items;
                DROP FUNCTION inventory.retain_stocking_unit();
                """);
            migrationBuilder.DropCheckConstraint(
                name: "ck_items_stocking_unit",
                schema: "inventory",
                table: "items");

            migrationBuilder.DropColumn(
                name: "stocking_unit",
                schema: "inventory",
                table: "items");
        }
    }
}
