using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Stock
{
    /// <inheritdoc />
    public partial class AllocatedWithdrawals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_stock_definition",
                schema: "stock",
                table: "movements");

            migrationBuilder.AddCheckConstraint(
                name: "ck_stock_definition",
                schema: "stock",
                table: "movements",
                sql: "definition_version IN (1,2)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_stock_definition",
                schema: "stock",
                table: "movements");

            migrationBuilder.AddCheckConstraint(
                name: "ck_stock_definition",
                schema: "stock",
                table: "movements",
                sql: "definition_version = 1");
        }
    }
}
