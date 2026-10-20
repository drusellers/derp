using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Sales
{
    /// <inheritdoc />
    public partial class OrderLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateSequence(
                name: "order_operation_seq",
                schema: "sales");

            migrationBuilder.AddColumn<int>(
                name: "status",
                schema: "sales",
                table: "sales_orders",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "order_operations",
                schema: "sales",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('sales.order_operation_seq')"),
                    order_version = table.Column<Guid>(type: "uuid", nullable: false),
                    evidence_json = table.Column<string>(type: "jsonb", nullable: false),
                    sales_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    request = table.Column<string>(type: "text", nullable: false),
                    actor = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    before = table.Column<int>(type: "integer", nullable: false),
                    after = table.Column<int>(type: "integer", nullable: false),
                    definition_version = table.Column<int>(type: "integer", nullable: false),
                    outcome = table.Column<string>(type: "text", nullable: false),
                    trace_json = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_order_operations", x => x.id);
                    table.ForeignKey(
                        name: "FK_order_operations_sales_orders_sales_order_id",
                        column: x => x.sales_order_id,
                        principalSchema: "sales",
                        principalTable: "sales_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_sales_orders_status",
                schema: "sales",
                table: "sales_orders",
                sql: "status BETWEEN 0 AND 4");

            migrationBuilder.CreateIndex(
                name: "IX_order_operations_sales_order_id_at",
                schema: "sales",
                table: "order_operations",
                columns: new[] { "sales_order_id", "at" });

            migrationBuilder.CreateIndex(
                name: "IX_order_operations_sequence",
                schema: "sales",
                table: "order_operations",
                column: "sequence",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "order_operations",
                schema: "sales");

            migrationBuilder.DropCheckConstraint(
                name: "ck_sales_orders_status",
                schema: "sales",
                table: "sales_orders");

            migrationBuilder.DropColumn(
                name: "status",
                schema: "sales",
                table: "sales_orders");

            migrationBuilder.DropSequence(
                name: "order_operation_seq",
                schema: "sales");
        }
    }
}
