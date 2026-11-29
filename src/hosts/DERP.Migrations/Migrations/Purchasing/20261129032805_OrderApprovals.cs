using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Purchasing
{
    /// <inheritdoc />
    public partial class OrderApprovals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_purchase_orders_status",
                schema: "purchasing",
                table: "purchase_orders");

            migrationBuilder.AddCheckConstraint(
                name: "ck_purchase_orders_status",
                schema: "purchasing",
                table: "purchase_orders",
                sql: "status IN (0,1,2,3,4,5)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM purchasing.purchase_orders WHERE status = 5) THEN
                        RAISE EXCEPTION 'Cannot remove order approvals while orders await review.';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropCheckConstraint(
                name: "ck_purchase_orders_status",
                schema: "purchasing",
                table: "purchase_orders");

            migrationBuilder.AddCheckConstraint(
                name: "ck_purchase_orders_status",
                schema: "purchasing",
                table: "purchase_orders",
                sql: "status IN (0,1,2,3,4)");
        }
    }
}
