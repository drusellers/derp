using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Sales
{
    /// <inheritdoc />
    public partial class SalesOrderFreight : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "current_freight_calculation_id",
                schema: "sales",
                table: "sales_orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "sales_order_freight_calculations",
                schema: "sales",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sales_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    origin_warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    destination_id = table.Column<Guid>(type: "uuid", nullable: false),
                    provider = table.Column<string>(type: "text", nullable: false),
                    provider_version = table.Column<string>(type: "text", nullable: false),
                    simulated = table.Column<bool>(type: "boolean", nullable: false),
                    currency = table.Column<string>(type: "text", nullable: false),
                    service_id = table.Column<string>(type: "text", nullable: false),
                    service_name = table.Column<string>(type: "text", nullable: false),
                    calendar_days = table.Column<int>(type: "integer", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    planned_ship_date = table.Column<DateOnly>(type: "date", nullable: false),
                    estimated_delivery_date = table.Column<DateOnly>(type: "date", nullable: false),
                    origin_code = table.Column<string>(type: "text", nullable: false),
                    origin_name = table.Column<string>(type: "text", nullable: false),
                    origin_address_json = table.Column<string>(type: "jsonb", nullable: false),
                    destination_address_json = table.Column<string>(type: "jsonb", nullable: false),
                    request_json = table.Column<string>(type: "jsonb", nullable: false),
                    response_json = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sales_order_freight_calculations", x => x.id);
                    table.UniqueConstraint("AK_sales_order_freight_calculations_id_sales_order_id", x => new { x.id, x.sales_order_id });
                    table.CheckConstraint("ck_freight_values", "amount >= 0 AND amount <> 'NaN'::numeric AND calendar_days > 0 AND simulated AND currency = 'USD' AND estimated_delivery_date = planned_ship_date + calendar_days");
                    table.ForeignKey(
                        name: "FK_sales_order_freight_calculations_warehouses_origin_warehouse_~",
                        column: x => x.origin_warehouse_id,
                        principalSchema: "warehouse",
                        principalTable: "warehouses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_sales_order_freight_calculations_sales_orders_sales_order_id",
                        column: x => x.sales_order_id,
                        principalSchema: "sales",
                        principalTable: "sales_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_sales_orders_current_freight_calculation_id_id",
                schema: "sales",
                table: "sales_orders",
                columns: new[] { "current_freight_calculation_id", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_sales_order_freight_calculations_origin_warehouse_id",
                schema: "sales",
                table: "sales_order_freight_calculations",
                column: "origin_warehouse_id");

            migrationBuilder.CreateIndex(
                name: "IX_sales_order_freight_calculations_sales_order_id",
                schema: "sales",
                table: "sales_order_freight_calculations",
                column: "sales_order_id");

            migrationBuilder.AddForeignKey(
                name: "FK_sales_orders_sales_order_freight_calculations_current_freig~",
                schema: "sales",
                table: "sales_orders",
                columns: new[] { "current_freight_calculation_id", "id" },
                principalSchema: "sales",
                principalTable: "sales_order_freight_calculations",
                principalColumns: new[] { "id", "sales_order_id" },
                onDelete: ReferentialAction.Restrict);
            migrationBuilder.Sql("""
                CREATE FUNCTION sales.retain_freight_evidence() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN RAISE EXCEPTION 'Freight quote evidence is immutable'; END $$;
                CREATE TRIGGER retain_freight BEFORE UPDATE OR DELETE OR TRUNCATE ON sales.sales_order_freight_calculations
                    FOR EACH STATEMENT EXECUTE FUNCTION sales.retain_freight_evidence();
                CREATE FUNCTION sales.check_current_freight() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF NEW.current_freight_calculation_id IS NOT NULL AND NOT EXISTS
                        (SELECT 1 FROM sales.sales_order_freight_calculations f WHERE f.id = NEW.current_freight_calculation_id
                         AND f.sales_order_id = NEW.id AND f.amount = NEW.shipping_amount
                         AND f.destination_id = NEW.ship_to_id AND f.destination_address_json = NEW.ship_to_snapshot_json)
                    THEN RAISE EXCEPTION 'Current freight must match order delivery' USING ERRCODE = '23514'; END IF;
                    RETURN NULL;
                END $$;
                CREATE CONSTRAINT TRIGGER check_current_freight AFTER INSERT OR UPDATE ON sales.sales_orders
                    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION sales.check_current_freight();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER check_current_freight ON sales.sales_orders;
                DROP FUNCTION sales.check_current_freight();
                DROP TRIGGER retain_freight ON sales.sales_order_freight_calculations;
                DROP FUNCTION sales.retain_freight_evidence();
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_sales_orders_sales_order_freight_calculations_current_freig~",
                schema: "sales",
                table: "sales_orders");

            migrationBuilder.DropTable(
                name: "sales_order_freight_calculations",
                schema: "sales");

            migrationBuilder.DropIndex(
                name: "IX_sales_orders_current_freight_calculation_id_id",
                schema: "sales",
                table: "sales_orders");

            migrationBuilder.DropColumn(
                name: "current_freight_calculation_id",
                schema: "sales",
                table: "sales_orders");
        }
    }
}
