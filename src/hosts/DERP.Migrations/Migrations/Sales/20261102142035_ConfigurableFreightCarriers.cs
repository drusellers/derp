using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Sales
{
    /// <inheritdoc />
    public partial class ConfigurableFreightCarriers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_freight_values",
                schema: "sales",
                table: "sales_order_freight_calculations");

            migrationBuilder.AlterColumn<DateOnly>(
                name: "estimated_delivery_date",
                schema: "sales",
                table: "sales_order_freight_calculations",
                type: "date",
                nullable: true,
                oldClrType: typeof(DateOnly),
                oldType: "date");

            migrationBuilder.AlterColumn<int>(
                name: "calendar_days",
                schema: "sales",
                table: "sales_order_freight_calculations",
                type: "integer",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AddColumn<string>(
                name: "carrier_id",
                schema: "sales",
                table: "sales_order_freight_calculations",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "carrier_name",
                schema: "sales",
                table: "sales_order_freight_calculations",
                type: "text",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_freight_values",
                schema: "sales",
                table: "sales_order_freight_calculations",
                sql: "amount >= 0 AND amount <> 'NaN'::numeric AND simulated AND currency = 'USD' AND ((calendar_days IS NULL AND estimated_delivery_date IS NULL) OR (calendar_days IS NOT NULL AND calendar_days BETWEEN 1 AND 365 AND estimated_delivery_date IS NOT NULL AND estimated_delivery_date = planned_ship_date + calendar_days)) AND ((carrier_id IS NULL AND carrier_name IS NULL) OR (carrier_id IS NOT NULL AND carrier_name IS NOT NULL))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Never invent arrival promises or discard retained carrier snapshots on downgrade.
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM sales.sales_order_freight_calculations
                        WHERE calendar_days IS NULL OR carrier_id IS NOT NULL)
                    THEN RAISE EXCEPTION 'Cannot downgrade retained carrier/no-promise freight evidence'; END IF;
                END $$;
                """);
            migrationBuilder.DropCheckConstraint(
                name: "ck_freight_values",
                schema: "sales",
                table: "sales_order_freight_calculations");

            migrationBuilder.DropColumn(
                name: "carrier_id",
                schema: "sales",
                table: "sales_order_freight_calculations");

            migrationBuilder.DropColumn(
                name: "carrier_name",
                schema: "sales",
                table: "sales_order_freight_calculations");

            migrationBuilder.AlterColumn<DateOnly>(
                name: "estimated_delivery_date",
                schema: "sales",
                table: "sales_order_freight_calculations",
                type: "date",
                nullable: false,
                oldClrType: typeof(DateOnly),
                oldType: "date",
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "calendar_days",
                schema: "sales",
                table: "sales_order_freight_calculations",
                type: "integer",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_freight_values",
                schema: "sales",
                table: "sales_order_freight_calculations",
                sql: "amount >= 0 AND amount <> 'NaN'::numeric AND calendar_days > 0 AND simulated AND currency = 'USD' AND estimated_delivery_date = planned_ship_date + calendar_days");
        }
    }
}
