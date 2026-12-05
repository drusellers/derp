using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.WarehouseManagement
{
    /// <inheritdoc />
    public partial class OutboundWarehouseExecution : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "wms");

            migrationBuilder.CreateSequence(
                name: "outbound_number_seq",
                schema: "wms");

            migrationBuilder.CreateSequence(
                name: "pick_number_seq",
                schema: "wms");

            migrationBuilder.CreateTable(
                name: "commands",
                schema: "wms",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    resource_id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    request = table.Column<string>(type: "text", nullable: false),
                    actor = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    result_json = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_commands", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "outbound_shipments",
                schema: "wms",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, defaultValueSql: "'OUT' || nextval('wms.outbound_number_seq')::text"),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    staging_bin_id = table.Column<Guid>(type: "uuid", nullable: true),
                    picking_required = table.Column<bool>(type: "boolean", nullable: false),
                    packing_required = table.Column<bool>(type: "boolean", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    dispatch_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_outbound_shipments", x => x.id);
                    table.CheckConstraint("ck_outbound_status", "status BETWEEN 0 AND 5 AND (status <> 4 OR dispatch_id IS NOT NULL)");
                });

            migrationBuilder.CreateTable(
                name: "cartons",
                schema: "wms",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    shipment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    label = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    is_closed = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cartons", x => x.id);
                    table.ForeignKey(
                        name: "FK_cartons_outbound_shipments_shipment_id",
                        column: x => x.shipment_id,
                        principalSchema: "wms",
                        principalTable: "outbound_shipments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "outbound_lines",
                schema: "wms",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    shipment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_bin_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_number = table.Column<string>(type: "text", nullable: false),
                    description = table.Column<string>(type: "text", nullable: false),
                    stocking_unit = table.Column<string>(type: "text", nullable: false),
                    planned = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    picked = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    shorted = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_outbound_lines", x => x.id);
                    table.CheckConstraint("ck_outbound_quantities", "planned > 0 AND planned <> 'NaN'::numeric AND picked >= 0 AND shorted >= 0 AND picked + shorted <= planned");
                    table.ForeignKey(
                        name: "FK_outbound_lines_outbound_shipments_shipment_id",
                        column: x => x.shipment_id,
                        principalSchema: "wms",
                        principalTable: "outbound_shipments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "pick_tickets",
                schema: "wms",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, defaultValueSql: "'PICK' || nextval('wms.pick_number_seq')::text"),
                    shipment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    assigned_to = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    status = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pick_tickets", x => x.id);
                    table.CheckConstraint("ck_pick_status", "status BETWEEN 0 AND 4");
                    table.ForeignKey(
                        name: "FK_pick_tickets_outbound_shipments_shipment_id",
                        column: x => x.shipment_id,
                        principalSchema: "wms",
                        principalTable: "outbound_shipments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "carton_contents",
                schema: "wms",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    carton_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_carton_contents", x => x.id);
                    table.CheckConstraint("ck_carton_quantity", "quantity > 0 AND quantity <> 'NaN'::numeric");
                    table.ForeignKey(
                        name: "FK_carton_contents_cartons_carton_id",
                        column: x => x.carton_id,
                        principalSchema: "wms",
                        principalTable: "cartons",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_carton_contents_outbound_lines_line_id",
                        column: x => x.line_id,
                        principalSchema: "wms",
                        principalTable: "outbound_lines",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "pick_confirmations",
                schema: "wms",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    ticket_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    movement_id = table.Column<Guid>(type: "uuid", nullable: true),
                    result_grant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pick_confirmations", x => x.id);
                    table.CheckConstraint("ck_pick_confirmation", "quantity > 0 AND quantity <> 'NaN'::numeric AND kind BETWEEN 0 AND 2 AND ((kind=2 AND movement_id IS NULL AND result_grant_id IS NULL) OR (kind<>2 AND movement_id IS NOT NULL AND result_grant_id IS NOT NULL))");
                    table.ForeignKey(
                        name: "FK_pick_confirmations_outbound_lines_line_id",
                        column: x => x.line_id,
                        principalSchema: "wms",
                        principalTable: "outbound_lines",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pick_confirmations_pick_tickets_ticket_id",
                        column: x => x.ticket_id,
                        principalSchema: "wms",
                        principalTable: "pick_tickets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_carton_contents_carton_id_line_id",
                schema: "wms",
                table: "carton_contents",
                columns: new[] { "carton_id", "line_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_carton_contents_line_id",
                schema: "wms",
                table: "carton_contents",
                column: "line_id");

            migrationBuilder.CreateIndex(
                name: "IX_cartons_shipment_id_label",
                schema: "wms",
                table: "cartons",
                columns: new[] { "shipment_id", "label" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_commands_resource_id",
                schema: "wms",
                table: "commands",
                column: "resource_id");

            migrationBuilder.CreateIndex(
                name: "IX_outbound_lines_shipment_id_order_line_id_source_bin_id",
                schema: "wms",
                table: "outbound_lines",
                columns: new[] { "shipment_id", "order_line_id", "source_bin_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_outbound_shipments_number",
                schema: "wms",
                table: "outbound_shipments",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_outbound_shipments_warehouse_id_status",
                schema: "wms",
                table: "outbound_shipments",
                columns: new[] { "warehouse_id", "status" });

            migrationBuilder.CreateIndex(
                name: "IX_pick_confirmations_line_id",
                schema: "wms",
                table: "pick_confirmations",
                column: "line_id");

            migrationBuilder.CreateIndex(
                name: "IX_pick_confirmations_ticket_id",
                schema: "wms",
                table: "pick_confirmations",
                column: "ticket_id");

            migrationBuilder.CreateIndex(
                name: "IX_pick_tickets_number",
                schema: "wms",
                table: "pick_tickets",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_pick_tickets_shipment_id",
                schema: "wms",
                table: "pick_tickets",
                column: "shipment_id",
                unique: true);
            migrationBuilder.Sql(WarehouseExecutionConstraints.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(WarehouseExecutionConstraints.Down);
            migrationBuilder.DropTable(
                name: "carton_contents",
                schema: "wms");

            migrationBuilder.DropTable(
                name: "pick_confirmations",
                schema: "wms");

            migrationBuilder.DropTable(
                name: "commands",
                schema: "wms");

            migrationBuilder.DropTable(
                name: "cartons",
                schema: "wms");

            migrationBuilder.DropTable(
                name: "outbound_lines",
                schema: "wms");

            migrationBuilder.DropTable(
                name: "pick_tickets",
                schema: "wms");

            migrationBuilder.DropTable(
                name: "outbound_shipments",
                schema: "wms");

            migrationBuilder.DropSequence(
                name: "outbound_number_seq",
                schema: "wms");

            migrationBuilder.DropSequence(
                name: "pick_number_seq",
                schema: "wms");
        }
    }
}
