using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Payables
{
    /// <inheritdoc />
    public partial class VendorInvoiceCharges : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "freight_amount",
                schema: "payables",
                table: "invoices",
                type: "numeric(19,2)",
                precision: 19,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "tax_amount",
                schema: "payables",
                table: "invoices",
                type: "numeric(19,2)",
                precision: 19,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddCheckConstraint(
                name: "ck_invoices_charges",
                schema: "payables",
                table: "invoices",
                sql: "freight_amount >= 0 AND freight_amount <> 'NaN'::numeric AND tax_amount >= 0 AND tax_amount <> 'NaN'::numeric AND total >= freight_amount + tax_amount");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM payables.invoices WHERE freight_amount <> 0 OR tax_amount <> 0) THEN
                        RAISE EXCEPTION 'Cannot remove retained vendor invoice charges; restore a compatible backup or use an accounting migration plan.';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropCheckConstraint(
                name: "ck_invoices_charges",
                schema: "payables",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "freight_amount",
                schema: "payables",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "tax_amount",
                schema: "payables",
                table: "invoices");
        }
    }
}
