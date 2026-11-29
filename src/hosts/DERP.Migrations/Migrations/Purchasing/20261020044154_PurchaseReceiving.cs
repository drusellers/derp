using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Purchasing
{
    /// <inheritdoc />
    public partial class PurchaseReceiving : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateSequence(
                name: "purchase_operation_seq",
                schema: "purchasing");

            migrationBuilder.CreateSequence(
                name: "purchase_receipt_number_seq",
                schema: "purchasing");

            migrationBuilder.AddColumn<int>(
                name: "status",
                schema: "purchasing",
                table: "purchase_orders",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "purchase_operations",
                schema: "purchasing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('purchasing.purchase_operation_seq')"),
                    order_version = table.Column<Guid>(type: "uuid", nullable: false),
                    evidence_json = table.Column<string>(type: "jsonb", nullable: false),
                    purchase_order_id = table.Column<Guid>(type: "uuid", nullable: false),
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
                    table.PrimaryKey("PK_purchase_operations", x => x.id);
                    table.ForeignKey(
                        name: "FK_purchase_operations_purchase_orders_purchase_order_id",
                        column: x => x.purchase_order_id,
                        principalSchema: "purchasing",
                        principalTable: "purchase_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "purchase_receipts",
                schema: "purchasing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, defaultValueSql: "replace(format('%6s', nextval('purchasing.purchase_receipt_number_seq')), ' ', '0')"),
                    purchase_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    accounting_date = table.Column<DateOnly>(type: "date", nullable: false),
                    journal_entry_id = table.Column<Guid>(type: "uuid", nullable: false),
                    total = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchase_receipts", x => x.id);
                    table.CheckConstraint("ck_purchase_receipts_total", "total > 0 AND total <> 'NaN'::numeric");
                    table.ForeignKey(
                        name: "FK_purchase_receipts_journal_entries_journal_entry_id",
                        column: x => x.journal_entry_id,
                        principalSchema: "gl",
                        principalTable: "journal_entries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_purchase_receipts_purchase_orders_purchase_order_id",
                        column: x => x.purchase_order_id,
                        principalSchema: "purchasing",
                        principalTable: "purchase_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "purchase_receipt_lines",
                schema: "purchasing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_receipt_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_order_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    bin_id = table.Column<Guid>(type: "uuid", nullable: false),
                    stock_movement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    stocking_unit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    unit_cost = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchase_receipt_lines", x => x.id);
                    table.ForeignKey(
                        name: "FK_purchase_receipt_lines_bins_bin_id",
                        column: x => x.bin_id,
                        principalSchema: "warehouse",
                        principalTable: "bins",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.CheckConstraint("ck_purchase_receipt_lines_values", "quantity > 0 AND quantity <> 'NaN'::numeric AND unit_cost >= 0 AND unit_cost <> 'NaN'::numeric AND amount = round(quantity * unit_cost,2) AND amount >= 0 AND amount <> 'NaN'::numeric");
                    table.ForeignKey(
                        name: "FK_purchase_receipt_lines_items_item_id",
                        column: x => x.item_id,
                        principalSchema: "inventory",
                        principalTable: "items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_purchase_receipt_lines_warehouses_warehouse_id",
                        column: x => x.warehouse_id,
                        principalSchema: "warehouse",
                        principalTable: "warehouses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_purchase_receipt_lines_movements_stock_movement_id",
                        column: x => x.stock_movement_id,
                        principalSchema: "stock",
                        principalTable: "movements",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_purchase_receipt_lines_purchase_order_lines_purchase_order_~",
                        column: x => x.purchase_order_line_id,
                        principalSchema: "purchasing",
                        principalTable: "purchase_order_lines",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_purchase_receipt_lines_purchase_receipts_purchase_receipt_id",
                        column: x => x.purchase_receipt_id,
                        principalSchema: "purchasing",
                        principalTable: "purchase_receipts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_purchase_orders_status",
                schema: "purchasing",
                table: "purchase_orders",
                sql: "status IN (0,1,2,3,4)");

            migrationBuilder.CreateIndex(
                name: "IX_purchase_operations_purchase_order_id",
                schema: "purchasing",
                table: "purchase_operations",
                column: "purchase_order_id");

            migrationBuilder.CreateIndex(
                name: "IX_purchase_operations_sequence",
                schema: "purchasing",
                table: "purchase_operations",
                column: "sequence",
                unique: true);

            migrationBuilder.CreateIndex(name: "IX_purchase_receipt_lines_bin_id", schema: "purchasing", table: "purchase_receipt_lines", column: "bin_id");

            migrationBuilder.CreateIndex(
                name: "IX_purchase_receipt_lines_item_id",
                schema: "purchasing",
                table: "purchase_receipt_lines",
                column: "item_id");

            migrationBuilder.CreateIndex(
                name: "IX_purchase_receipt_lines_warehouse_id",
                schema: "purchasing",
                table: "purchase_receipt_lines",
                column: "warehouse_id");

            migrationBuilder.CreateIndex(
                name: "IX_purchase_receipt_lines_purchase_order_line_id",
                schema: "purchasing",
                table: "purchase_receipt_lines",
                column: "purchase_order_line_id");

            migrationBuilder.CreateIndex(
                name: "IX_purchase_receipt_lines_purchase_receipt_id_purchase_order_l~",
                schema: "purchasing",
                table: "purchase_receipt_lines",
                columns: new[] { "purchase_receipt_id", "purchase_order_line_id", "bin_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchase_receipt_lines_stock_movement_id",
                schema: "purchasing",
                table: "purchase_receipt_lines",
                column: "stock_movement_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchase_receipts_journal_entry_id",
                schema: "purchasing",
                table: "purchase_receipts",
                column: "journal_entry_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchase_receipts_number",
                schema: "purchasing",
                table: "purchase_receipts",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchase_receipts_purchase_order_id",
                schema: "purchasing",
                table: "purchase_receipts",
                column: "purchase_order_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "purchase_operations",
                schema: "purchasing");

            migrationBuilder.DropTable(
                name: "purchase_receipt_lines",
                schema: "purchasing");

            migrationBuilder.DropTable(
                name: "purchase_receipts",
                schema: "purchasing");

            migrationBuilder.DropCheckConstraint(
                name: "ck_purchase_orders_status",
                schema: "purchasing",
                table: "purchase_orders");

            migrationBuilder.DropColumn(
                name: "status",
                schema: "purchasing",
                table: "purchase_orders");

            migrationBuilder.DropSequence(
                name: "purchase_operation_seq",
                schema: "purchasing");

            migrationBuilder.DropSequence(
                name: "purchase_receipt_number_seq",
                schema: "purchasing");
        }
    }
}
