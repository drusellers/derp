using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Sales
{
    /// <inheritdoc />
    public partial class SalesOrderCustomerPurchaseOrderNumber : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "customer_purchase_order_number",
                schema: "sales",
                table: "sales_orders",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "customer_purchase_order_number",
                schema: "sales",
                table: "sales_orders");
        }
    }
}
