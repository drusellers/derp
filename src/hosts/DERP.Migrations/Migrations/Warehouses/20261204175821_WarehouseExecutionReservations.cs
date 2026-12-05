using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Warehouses
{
    /// <inheritdoc />
    public partial class WarehouseExecutionReservations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "require_packing",
                schema: "warehouse",
                table: "warehouses",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "require_picking",
                schema: "warehouse",
                table: "warehouses",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "work_id",
                schema: "warehouse",
                table: "allocation_grants",
                type: "uuid",
                nullable: true);
            migrationBuilder.CreateIndex(name: "IX_allocation_grants_work_id", schema: "warehouse", table: "allocation_grants", column: "work_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM warehouse.allocation_grants WHERE work_id IS NOT NULL)
                        OR EXISTS (SELECT 1 FROM warehouse.warehouses WHERE require_picking OR require_packing) THEN
                        RAISE EXCEPTION 'Cannot discard warehouse execution ownership or policy';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropIndex(name: "IX_allocation_grants_work_id", schema: "warehouse", table: "allocation_grants");
            migrationBuilder.DropColumn(
                name: "require_packing",
                schema: "warehouse",
                table: "warehouses");

            migrationBuilder.DropColumn(
                name: "require_picking",
                schema: "warehouse",
                table: "warehouses");

            migrationBuilder.DropColumn(
                name: "work_id",
                schema: "warehouse",
                table: "allocation_grants");
        }
    }
}
