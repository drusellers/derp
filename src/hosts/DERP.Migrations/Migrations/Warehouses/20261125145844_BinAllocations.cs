using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Warehouses
{
    /// <inheritdoc />
    public partial class BinAllocations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "allocation_commands",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    request = table.Column<string>(type: "text", nullable: false),
                    actor = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    graph_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    graph_version = table.Column<int>(type: "integer", nullable: false),
                    evaluation = table.Column<string>(type: "jsonb", nullable: false),
                    evidence = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_allocation_commands", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "allocation_grants",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    command_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    bin_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    evidence = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_allocation_grants", x => x.id);
                    table.CheckConstraint("ck_allocation_grant_quantity", "quantity > 0 AND quantity <> 'NaN'::numeric");
                    table.ForeignKey(
                        name: "FK_allocation_grants_bins_warehouse_id_bin_id",
                        columns: x => new { x.warehouse_id, x.bin_id },
                        principalSchema: "warehouse",
                        principalTable: "bins",
                        principalColumns: new[] { "warehouse_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "allocation_events",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    command_id = table.Column<Guid>(type: "uuid", nullable: false),
                    grant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    shipment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    stock_movement_id = table.Column<Guid>(type: "uuid", nullable: true),
                    evidence = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_allocation_events", x => x.id);
                    table.CheckConstraint("ck_allocation_event_quantity", "quantity > 0 AND quantity <> 'NaN'::numeric");
                    table.CheckConstraint("ck_allocation_event_shape", "(kind=0 AND shipment_id IS NULL AND stock_movement_id IS NULL) OR (kind=1 AND shipment_id IS NOT NULL AND stock_movement_id IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_allocation_events_allocation_grants_grant_id",
                        column: x => x.grant_id,
                        principalSchema: "warehouse",
                        principalTable: "allocation_grants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_allocation_commands_order_id",
                schema: "warehouse",
                table: "allocation_commands",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "IX_allocation_events_command_id_grant_id",
                schema: "warehouse",
                table: "allocation_events",
                columns: new[] { "command_id", "grant_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_allocation_events_grant_id",
                schema: "warehouse",
                table: "allocation_events",
                column: "grant_id");

            migrationBuilder.CreateIndex(
                name: "IX_allocation_grants_command_id_order_line_id_bin_id",
                schema: "warehouse",
                table: "allocation_grants",
                columns: new[] { "command_id", "order_line_id", "bin_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_allocation_grants_item_id_bin_id",
                schema: "warehouse",
                table: "allocation_grants",
                columns: new[] { "item_id", "bin_id" });

            migrationBuilder.CreateIndex(
                name: "IX_allocation_grants_order_id_order_line_id",
                schema: "warehouse",
                table: "allocation_grants",
                columns: new[] { "order_id", "order_line_id" });

            migrationBuilder.CreateIndex(
                name: "IX_allocation_grants_warehouse_id_bin_id",
                schema: "warehouse",
                table: "allocation_grants",
                columns: new[] { "warehouse_id", "bin_id" });
            migrationBuilder.Sql(AllocationConstraints.WarehouseUp);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(AllocationConstraints.WarehouseDown);
            migrationBuilder.DropTable(name: "allocation_events", schema: "warehouse");
            migrationBuilder.DropTable(name: "allocation_grants", schema: "warehouse");
            migrationBuilder.DropTable(name: "allocation_commands", schema: "warehouse");
        }
    }
}
