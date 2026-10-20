using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Receivables
{
    /// <inheritdoc />
    public partial class InvoiceTaxAndShipping : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "bill_to_snapshot_json",
                schema: "receivables",
                table: "invoices",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ship_to_snapshot_json",
                schema: "receivables",
                table: "invoices",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "shipping_amount",
                schema: "receivables",
                table: "invoices",
                type: "numeric(19,2)",
                precision: 19,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "subtotal",
                schema: "receivables",
                table: "invoices",
                type: "numeric(19,2)",
                precision: 19,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "tax_amount",
                schema: "receivables",
                table: "invoices",
                type: "numeric(19,2)",
                precision: 19,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<Guid>(
                name: "tax_calculation_id",
                schema: "receivables",
                table: "invoices",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "invoice_taxes",
                schema: "receivables",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sales_order_tax_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_invoice_taxes", x => x.id);
                    table.CheckConstraint("ck_invoice_tax_amount", "amount >= 0 AND amount <> 'NaN'::numeric");
                    table.ForeignKey(
                        name: "FK_invoice_taxes_invoices_invoice_id",
                        column: x => x.invoice_id,
                        principalSchema: "receivables",
                        principalTable: "invoices",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_invoice_taxes_sales_orders_tax_sales_order_tax_id",
                        column: x => x.sales_order_tax_id,
                        principalSchema: "sales",
                        principalTable: "sales_orders_tax",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_invoices_tax_calculation_id",
                schema: "receivables",
                table: "invoices",
                column: "tax_calculation_id");

            migrationBuilder.Sql("UPDATE receivables.invoices SET subtotal = total;");
            migrationBuilder.AddCheckConstraint(
                name: "ck_invoice_charge_totals",
                schema: "receivables",
                table: "invoices",
                sql: "subtotal >= 0 AND shipping_amount >= 0 AND tax_amount >= 0 AND total = subtotal + shipping_amount + tax_amount");

            migrationBuilder.CreateIndex(
                name: "IX_invoice_taxes_invoice_id_sales_order_tax_id",
                schema: "receivables",
                table: "invoice_taxes",
                columns: new[] { "invoice_id", "sales_order_tax_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_invoice_taxes_sales_order_tax_id",
                schema: "receivables",
                table: "invoice_taxes",
                column: "sales_order_tax_id");

            migrationBuilder.AddForeignKey(
                name: "FK_invoices_sales_order_tax_calculations_tax_calculation_id",
                schema: "receivables",
                table: "invoices",
                column: "tax_calculation_id",
                principalSchema: "sales",
                principalTable: "sales_order_tax_calculations",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
            migrationBuilder.Sql(InvoiceChargeConstraints.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(InvoiceChargeConstraints.Down);
            migrationBuilder.DropForeignKey(
                name: "FK_invoices_sales_order_tax_calculations_tax_calculation_id",
                schema: "receivables",
                table: "invoices");

            migrationBuilder.DropTable(
                name: "invoice_taxes",
                schema: "receivables");

            migrationBuilder.DropIndex(
                name: "IX_invoices_tax_calculation_id",
                schema: "receivables",
                table: "invoices");

            migrationBuilder.DropCheckConstraint(
                name: "ck_invoice_charge_totals",
                schema: "receivables",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "bill_to_snapshot_json",
                schema: "receivables",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "ship_to_snapshot_json",
                schema: "receivables",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "shipping_amount",
                schema: "receivables",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "subtotal",
                schema: "receivables",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "tax_amount",
                schema: "receivables",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "tax_calculation_id",
                schema: "receivables",
                table: "invoices");
        }
    }
}
