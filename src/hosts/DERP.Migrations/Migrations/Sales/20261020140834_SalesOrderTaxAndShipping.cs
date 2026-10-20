using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Sales
{
    /// <inheritdoc />
    public partial class SalesOrderTaxAndShipping : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "bill_to_id",
                schema: "sales",
                table: "sales_orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "bill_to_snapshot_json",
                schema: "sales",
                table: "sales_orders",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "current_tax_calculation_id",
                schema: "sales",
                table: "sales_orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ship_to_id",
                schema: "sales",
                table: "sales_orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ship_to_snapshot_json",
                schema: "sales",
                table: "sales_orders",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "shipping_amount",
                schema: "sales",
                table: "sales_orders",
                type: "numeric(19,2)",
                precision: 19,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "subtotal",
                schema: "sales",
                table: "sales_orders",
                type: "numeric(19,2)",
                precision: 19,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "tax_amount",
                schema: "sales",
                table: "sales_orders",
                type: "numeric(19,2)",
                precision: 19,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<bool>(
                name: "tax_required",
                schema: "sales",
                table: "sales_orders",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "total",
                schema: "sales",
                table: "sales_orders",
                type: "numeric(19,2)",
                precision: 19,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_sales_order_lines_id_sales_order_id",
                schema: "sales",
                table: "sales_order_lines",
                columns: new[] { "id", "sales_order_id" });

            migrationBuilder.CreateTable(
                name: "sales_order_tax_calculations",
                schema: "sales",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sales_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    provider = table.Column<string>(type: "text", nullable: false),
                    provider_version = table.Column<string>(type: "text", nullable: false),
                    provider_calculation_id = table.Column<string>(type: "text", nullable: false),
                    simulated = table.Column<bool>(type: "boolean", nullable: false),
                    request_json = table.Column<string>(type: "jsonb", nullable: false),
                    response_json = table.Column<string>(type: "jsonb", nullable: false),
                    input_fingerprint = table.Column<string>(type: "text", nullable: false),
                    total = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sales_order_tax_calculations", x => x.id);
                    table.UniqueConstraint("AK_sales_order_tax_calculations_id_sales_order_id", x => new { x.id, x.sales_order_id });
                    table.CheckConstraint("ck_tax_calculation_total", "total >= 0 AND total <> 'NaN'::numeric");
                    table.ForeignKey(
                        name: "FK_sales_order_tax_calculations_sales_orders_sales_order_id",
                        column: x => x.sales_order_id,
                        principalSchema: "sales",
                        principalTable: "sales_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sales_orders_tax",
                schema: "sales",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sales_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    calculation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sales_order_line_id = table.Column<Guid>(type: "uuid", nullable: true),
                    jurisdiction = table.Column<string>(type: "text", nullable: false),
                    tax_type = table.Column<string>(type: "text", nullable: false),
                    taxable_amount = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    rate = table.Column<decimal>(type: "numeric(12,8)", precision: 12, scale: 8, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sales_orders_tax", x => x.id);
                    table.CheckConstraint("ck_order_tax_values", "amount >= 0 AND amount <> 'NaN'::numeric AND taxable_amount >= 0 AND taxable_amount <> 'NaN'::numeric AND rate BETWEEN 0 AND 1");
                    table.ForeignKey(
                        name: "FK_sales_orders_tax_sales_order_lines_sales_order_line_id_sale~",
                        columns: x => new { x.sales_order_line_id, x.sales_order_id },
                        principalSchema: "sales",
                        principalTable: "sales_order_lines",
                        principalColumns: new[] { "id", "sales_order_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_sales_orders_tax_sales_order_tax_calculations_calculation_i~",
                        columns: x => new { x.calculation_id, x.sales_order_id },
                        principalSchema: "sales",
                        principalTable: "sales_order_tax_calculations",
                        principalColumns: new[] { "id", "sales_order_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_sales_orders_bill_to_id_customer_id",
                schema: "sales",
                table: "sales_orders",
                columns: new[] { "bill_to_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "IX_sales_orders_current_tax_calculation_id_id",
                schema: "sales",
                table: "sales_orders",
                columns: new[] { "current_tax_calculation_id", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_sales_orders_ship_to_id_customer_id",
                schema: "sales",
                table: "sales_orders",
                columns: new[] { "ship_to_id", "customer_id" });

            migrationBuilder.Sql("""
                UPDATE sales.sales_orders o SET subtotal = COALESCE((SELECT sum(round(l.quantity * l.unit_price, 2)) FROM sales.sales_order_lines l WHERE l.sales_order_id = o.id), 0);
                UPDATE sales.sales_orders SET total = subtotal;
                """);
            migrationBuilder.AddCheckConstraint(
                name: "ck_order_financial_totals",
                schema: "sales",
                table: "sales_orders",
                sql: "subtotal >= 0 AND shipping_amount >= 0 AND tax_amount >= 0 AND total = subtotal + shipping_amount + tax_amount AND total <> 'NaN'::numeric AND (current_tax_calculation_id IS NOT NULL OR tax_amount = 0)");

            migrationBuilder.CreateIndex(
                name: "IX_sales_order_tax_calculations_sales_order_id",
                schema: "sales",
                table: "sales_order_tax_calculations",
                column: "sales_order_id");

            migrationBuilder.CreateIndex(
                name: "IX_sales_orders_tax_calculation_id_sales_order_id",
                schema: "sales",
                table: "sales_orders_tax",
                columns: new[] { "calculation_id", "sales_order_id" });

            migrationBuilder.CreateIndex(
                name: "IX_sales_orders_tax_sales_order_line_id_sales_order_id",
                schema: "sales",
                table: "sales_orders_tax",
                columns: new[] { "sales_order_line_id", "sales_order_id" });

            migrationBuilder.AddForeignKey(
                name: "FK_sales_orders_bill_tos_bill_to_id_customer_id",
                schema: "sales",
                table: "sales_orders",
                columns: new[] { "bill_to_id", "customer_id" },
                principalSchema: "customers",
                principalTable: "bill_tos",
                principalColumns: new[] { "id", "customer_id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_sales_orders_sales_order_tax_calculations_current_tax_calcu~",
                schema: "sales",
                table: "sales_orders",
                columns: new[] { "current_tax_calculation_id", "id" },
                principalSchema: "sales",
                principalTable: "sales_order_tax_calculations",
                principalColumns: new[] { "id", "sales_order_id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_sales_orders_ship_tos_ship_to_id_customer_id",
                schema: "sales",
                table: "sales_orders",
                columns: new[] { "ship_to_id", "customer_id" },
                principalSchema: "customers",
                principalTable: "ship_tos",
                principalColumns: new[] { "id", "customer_id" },
                onDelete: ReferentialAction.Restrict);
            migrationBuilder.Sql(SalesTaxConstraints.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(SalesTaxConstraints.Down);
            migrationBuilder.DropForeignKey(
                name: "FK_sales_orders_bill_tos_bill_to_id_customer_id",
                schema: "sales",
                table: "sales_orders");

            migrationBuilder.DropForeignKey(
                name: "FK_sales_orders_sales_order_tax_calculations_current_tax_calcu~",
                schema: "sales",
                table: "sales_orders");

            migrationBuilder.DropForeignKey(
                name: "FK_sales_orders_ship_tos_ship_to_id_customer_id",
                schema: "sales",
                table: "sales_orders");

            migrationBuilder.DropTable(
                name: "sales_orders_tax",
                schema: "sales");

            migrationBuilder.DropTable(
                name: "sales_order_tax_calculations",
                schema: "sales");

            migrationBuilder.DropIndex(
                name: "IX_sales_orders_bill_to_id_customer_id",
                schema: "sales",
                table: "sales_orders");

            migrationBuilder.DropIndex(
                name: "IX_sales_orders_current_tax_calculation_id_id",
                schema: "sales",
                table: "sales_orders");

            migrationBuilder.DropIndex(
                name: "IX_sales_orders_ship_to_id_customer_id",
                schema: "sales",
                table: "sales_orders");

            migrationBuilder.DropCheckConstraint(
                name: "ck_order_financial_totals",
                schema: "sales",
                table: "sales_orders");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_sales_order_lines_id_sales_order_id",
                schema: "sales",
                table: "sales_order_lines");

            migrationBuilder.DropColumn(
                name: "bill_to_id",
                schema: "sales",
                table: "sales_orders");

            migrationBuilder.DropColumn(
                name: "bill_to_snapshot_json",
                schema: "sales",
                table: "sales_orders");

            migrationBuilder.DropColumn(
                name: "current_tax_calculation_id",
                schema: "sales",
                table: "sales_orders");

            migrationBuilder.DropColumn(
                name: "ship_to_id",
                schema: "sales",
                table: "sales_orders");

            migrationBuilder.DropColumn(
                name: "ship_to_snapshot_json",
                schema: "sales",
                table: "sales_orders");

            migrationBuilder.DropColumn(
                name: "shipping_amount",
                schema: "sales",
                table: "sales_orders");

            migrationBuilder.DropColumn(
                name: "subtotal",
                schema: "sales",
                table: "sales_orders");

            migrationBuilder.DropColumn(
                name: "tax_amount",
                schema: "sales",
                table: "sales_orders");

            migrationBuilder.DropColumn(
                name: "tax_required",
                schema: "sales",
                table: "sales_orders");

            migrationBuilder.DropColumn(
                name: "total",
                schema: "sales",
                table: "sales_orders");
        }
    }
}
