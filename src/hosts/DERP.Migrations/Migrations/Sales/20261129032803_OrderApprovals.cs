using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Sales
{
    /// <inheritdoc />
    public partial class OrderApprovals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_sales_orders_status",
                schema: "sales",
                table: "sales_orders");

            migrationBuilder.AddCheckConstraint(
                name: "ck_sales_orders_status",
                schema: "sales",
                table: "sales_orders",
                sql: "status BETWEEN 0 AND 5");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM sales.sales_orders WHERE status = 5) THEN
                        RAISE EXCEPTION 'Cannot remove order approvals while orders await review.';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropCheckConstraint(
                name: "ck_sales_orders_status",
                schema: "sales",
                table: "sales_orders");

            migrationBuilder.AddCheckConstraint(
                name: "ck_sales_orders_status",
                schema: "sales",
                table: "sales_orders",
                sql: "status BETWEEN 0 AND 4");
        }
    }
}
