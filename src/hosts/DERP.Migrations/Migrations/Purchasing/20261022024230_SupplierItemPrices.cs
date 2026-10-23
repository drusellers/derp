using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Purchasing
{
    /// <inheritdoc />
    public partial class SupplierItemPrices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_supplier_items_item_id",
                schema: "purchasing",
                table: "supplier_items");

            migrationBuilder.AddColumn<bool>(
                name: "is_preferred",
                schema: "purchasing",
                table: "supplier_items",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "unit_price",
                schema: "purchasing",
                table: "supplier_items",
                type: "numeric(19,4)",
                precision: 19,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "vendor_item_number",
                schema: "purchasing",
                table: "supplier_items",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "vendor_item_number",
                schema: "purchasing",
                table: "purchase_order_lines",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            // Approved demo-only backfill; never change existing PO commercial snapshots.
            migrationBuilder.Sql("""
                UPDATE purchasing.supplier_items AS supplier
                SET unit_price = 1.0000, vendor_item_number = 'DEMO-' || item.item_number
                FROM inventory.items AS item WHERE item.id = supplier.item_id;
                ALTER TABLE purchasing.supplier_items ALTER COLUMN unit_price DROP DEFAULT;
                ALTER TABLE purchasing.supplier_items ALTER COLUMN vendor_item_number DROP DEFAULT;
                ALTER TABLE purchasing.supplier_items ALTER COLUMN is_preferred DROP DEFAULT;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_supplier_items_item_id",
                schema: "purchasing",
                table: "supplier_items",
                column: "item_id",
                unique: true,
                filter: "is_preferred");

            migrationBuilder.AddCheckConstraint(
                name: "ck_supplier_item_number",
                schema: "purchasing",
                table: "supplier_items",
                sql: "btrim(vendor_item_number) <> '' AND vendor_item_number = btrim(vendor_item_number)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_supplier_price",
                schema: "purchasing",
                table: "supplier_items",
                sql: "unit_price >= 0 AND unit_price <> 'NaN'::numeric");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_supplier_items_item_id",
                schema: "purchasing",
                table: "supplier_items");

            migrationBuilder.DropCheckConstraint(
                name: "ck_supplier_item_number",
                schema: "purchasing",
                table: "supplier_items");

            migrationBuilder.DropCheckConstraint(
                name: "ck_supplier_price",
                schema: "purchasing",
                table: "supplier_items");

            migrationBuilder.DropColumn(
                name: "is_preferred",
                schema: "purchasing",
                table: "supplier_items");

            migrationBuilder.DropColumn(
                name: "unit_price",
                schema: "purchasing",
                table: "supplier_items");

            migrationBuilder.DropColumn(
                name: "vendor_item_number",
                schema: "purchasing",
                table: "supplier_items");

            migrationBuilder.DropColumn(
                name: "vendor_item_number",
                schema: "purchasing",
                table: "purchase_order_lines");

            migrationBuilder.CreateIndex(
                name: "IX_supplier_items_item_id",
                schema: "purchasing",
                table: "supplier_items",
                column: "item_id");
        }
    }
}
