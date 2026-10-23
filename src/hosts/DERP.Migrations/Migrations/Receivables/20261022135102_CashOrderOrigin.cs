using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Receivables
{
    /// <inheritdoc />
    public partial class CashOrderOrigin : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "source_order_id",
                schema: "receivables",
                table: "receipts",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_receipts_source_order_id",
                schema: "receivables",
                table: "receipts",
                column: "source_order_id");

            migrationBuilder.AddForeignKey(
                name: "FK_receipts_sales_orders_source_order_id",
                schema: "receivables",
                table: "receipts",
                column: "source_order_id",
                principalSchema: "sales",
                principalTable: "sales_orders",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql("""
                CREATE FUNCTION receivables.retain_cash_origin() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF NEW.source_order_id IS DISTINCT FROM OLD.source_order_id THEN
                        RAISE EXCEPTION 'Cash document origin is immutable';
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER retain_cash_origin BEFORE UPDATE OF source_order_id ON receivables.receipts
                    FOR EACH ROW EXECUTE FUNCTION receivables.retain_cash_origin();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER retain_cash_origin ON receivables.receipts;
                DROP FUNCTION receivables.retain_cash_origin();
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_receipts_sales_orders_source_order_id",
                schema: "receivables",
                table: "receipts");

            migrationBuilder.DropIndex(
                name: "IX_receipts_source_order_id",
                schema: "receivables",
                table: "receipts");

            migrationBuilder.DropColumn(
                name: "source_order_id",
                schema: "receivables",
                table: "receipts");
        }
    }
}
