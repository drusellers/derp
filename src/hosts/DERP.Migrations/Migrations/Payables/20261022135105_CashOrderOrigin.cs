using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Payables
{
    /// <inheritdoc />
    public partial class CashOrderOrigin : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "source_order_id",
                schema: "payables",
                table: "payments",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_payments_source_order_id",
                schema: "payables",
                table: "payments",
                column: "source_order_id");

            migrationBuilder.AddForeignKey(
                name: "FK_payments_purchase_orders_source_order_id",
                schema: "payables",
                table: "payments",
                column: "source_order_id",
                principalSchema: "purchasing",
                principalTable: "purchase_orders",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql("""
                CREATE FUNCTION payables.retain_cash_origin() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF NEW.source_order_id IS DISTINCT FROM OLD.source_order_id THEN
                        RAISE EXCEPTION 'Cash document origin is immutable';
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER retain_cash_origin BEFORE UPDATE OF source_order_id ON payables.payments
                    FOR EACH ROW EXECUTE FUNCTION payables.retain_cash_origin();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER retain_cash_origin ON payables.payments;
                DROP FUNCTION payables.retain_cash_origin();
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_payments_purchase_orders_source_order_id",
                schema: "payables",
                table: "payments");

            migrationBuilder.DropIndex(
                name: "IX_payments_source_order_id",
                schema: "payables",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "source_order_id",
                schema: "payables",
                table: "payments");
        }
    }
}
