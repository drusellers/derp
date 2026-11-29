using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Sales
{
    /// <inheritdoc />
    public partial class SalesFulfillment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "line_schedules",
                schema: "sales",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sales_order_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    need_date = table.Column<DateOnly>(type: "date", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_line_schedules", x => x.id);
                    table.CheckConstraint("ck_sales_schedule_identity", "id = sales_order_line_id");
                    table.ForeignKey(
                        name: "FK_line_schedules_warehouses_warehouse_id",
                        column: x => x.warehouse_id,
                        principalSchema: "warehouse",
                        principalTable: "warehouses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_line_schedules_sales_order_lines_sales_order_line_id",
                        column: x => x.sales_order_line_id,
                        principalSchema: "sales",
                        principalTable: "sales_order_lines",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "shipments",
                schema: "sales",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sales_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shipment_date = table.Column<DateOnly>(type: "date", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_shipments", x => x.id);
                    table.ForeignKey(
                        name: "FK_shipments_sales_orders_sales_order_id",
                        column: x => x.sales_order_id,
                        principalSchema: "sales",
                        principalTable: "sales_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "shipment_lines",
                schema: "sales",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    shipment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sales_order_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    bin_id = table.Column<Guid>(type: "uuid", nullable: false),
                    stock_movement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    stocking_unit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_shipment_lines", x => x.id);
                    table.ForeignKey(
                        name: "FK_shipment_lines_bins_bin_id",
                        column: x => x.bin_id,
                        principalSchema: "warehouse",
                        principalTable: "bins",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.CheckConstraint("ck_shipment_quantity", "quantity > 0 AND quantity <> 'NaN'::numeric");
                    table.ForeignKey(
                        name: "FK_shipment_lines_items_item_id",
                        column: x => x.item_id,
                        principalSchema: "inventory",
                        principalTable: "items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_shipment_lines_warehouses_warehouse_id",
                        column: x => x.warehouse_id,
                        principalSchema: "warehouse",
                        principalTable: "warehouses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_shipment_lines_movements_stock_movement_id",
                        column: x => x.stock_movement_id,
                        principalSchema: "stock",
                        principalTable: "movements",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_shipment_lines_sales_order_lines_sales_order_line_id",
                        column: x => x.sales_order_line_id,
                        principalSchema: "sales",
                        principalTable: "sales_order_lines",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_shipment_lines_shipments_shipment_id",
                        column: x => x.shipment_id,
                        principalSchema: "sales",
                        principalTable: "shipments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_line_schedules_warehouse_id",
                schema: "sales",
                table: "line_schedules",
                column: "warehouse_id");

            migrationBuilder.CreateIndex(
                name: "IX_line_schedules_sales_order_line_id",
                schema: "sales",
                table: "line_schedules",
                column: "sales_order_line_id",
                unique: true);

            migrationBuilder.CreateIndex(name: "IX_shipment_lines_bin_id", schema: "sales", table: "shipment_lines", column: "bin_id");

            migrationBuilder.CreateIndex(
                name: "IX_shipment_lines_item_id",
                schema: "sales",
                table: "shipment_lines",
                column: "item_id");

            migrationBuilder.CreateIndex(
                name: "IX_shipment_lines_warehouse_id",
                schema: "sales",
                table: "shipment_lines",
                column: "warehouse_id");

            migrationBuilder.CreateIndex(
                name: "IX_shipment_lines_sales_order_line_id",
                schema: "sales",
                table: "shipment_lines",
                column: "sales_order_line_id");

            migrationBuilder.CreateIndex(
                name: "IX_shipment_lines_shipment_id_sales_order_line_id_bin_id",
                schema: "sales",
                table: "shipment_lines",
                columns: new[] { "shipment_id", "sales_order_line_id", "bin_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_shipment_lines_stock_movement_id",
                schema: "sales",
                table: "shipment_lines",
                column: "stock_movement_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_shipments_sales_order_id",
                schema: "sales",
                table: "shipments",
                column: "sales_order_id");

            migrationBuilder.Sql("""
                CREATE FUNCTION sales.retain_shipments() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN RAISE EXCEPTION 'Posted shipments are immutable'; END $$;
                CREATE TRIGGER retain_shipments BEFORE UPDATE OR DELETE OR TRUNCATE ON sales.shipments
                FOR EACH STATEMENT EXECUTE FUNCTION sales.retain_shipments();
                CREATE TRIGGER retain_shipment_lines BEFORE UPDATE OR DELETE OR TRUNCATE ON sales.shipment_lines
                FOR EACH STATEMENT EXECUTE FUNCTION sales.retain_shipments();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "line_schedules",
                schema: "sales");

            migrationBuilder.DropTable(
                name: "shipment_lines",
                schema: "sales");

            migrationBuilder.DropTable(
                name: "shipments",
                schema: "sales");
            migrationBuilder.Sql("DROP FUNCTION sales.retain_shipments();");
        }
    }
}
