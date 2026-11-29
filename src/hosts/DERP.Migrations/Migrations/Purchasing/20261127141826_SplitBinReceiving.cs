using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Purchasing
{
    /// <inheritdoc />
    public partial class SplitBinReceiving : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(ReceivingBinConstraints.FreshOnly);
            migrationBuilder.DropForeignKey(
                name: "FK_purchase_receipt_lines_bins_bin_id",
                schema: "purchasing",
                table: "purchase_receipt_lines");

            migrationBuilder.DropForeignKey(
                name: "FK_purchase_receipt_lines_movements_stock_movement_id",
                schema: "purchasing",
                table: "purchase_receipt_lines");

            migrationBuilder.DropIndex(
                name: "IX_purchase_receipt_lines_bin_id",
                schema: "purchasing",
                table: "purchase_receipt_lines");

            migrationBuilder.DropIndex(
                name: "IX_purchase_receipt_lines_purchase_receipt_id_purchase_order_l~",
                schema: "purchasing",
                table: "purchase_receipt_lines");

            migrationBuilder.DropIndex(
                name: "IX_purchase_receipt_lines_stock_movement_id",
                schema: "purchasing",
                table: "purchase_receipt_lines");

            migrationBuilder.DropColumn(
                name: "bin_id",
                schema: "purchasing",
                table: "purchase_receipt_lines");

            migrationBuilder.DropColumn(
                name: "stock_movement_id",
                schema: "purchasing",
                table: "purchase_receipt_lines");

            migrationBuilder.AddUniqueConstraint(
                name: "AK_purchase_receipt_lines_id_warehouse_id",
                schema: "purchasing",
                table: "purchase_receipt_lines",
                columns: new[] { "id", "warehouse_id" });

            migrationBuilder.CreateTable(
                name: "purchase_receipt_bins",
                schema: "purchasing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_receipt_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    bin_id = table.Column<Guid>(type: "uuid", nullable: false),
                    stock_movement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    warehouse_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    bin_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    bin_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchase_receipt_bins", x => x.id);
                    table.CheckConstraint("ck_receipt_bin_quantity", "quantity > 0 AND quantity <> 'NaN'::numeric");
                    table.ForeignKey(
                        name: "FK_purchase_receipt_bins_bins_warehouse_id_bin_id",
                        columns: x => new { x.warehouse_id, x.bin_id },
                        principalSchema: "warehouse",
                        principalTable: "bins",
                        principalColumns: new[] { "warehouse_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_purchase_receipt_bins_movements_stock_movement_id",
                        column: x => x.stock_movement_id,
                        principalSchema: "stock",
                        principalTable: "movements",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_purchase_receipt_bins_purchase_receipt_lines_purchase_recei~",
                        columns: x => new { x.purchase_receipt_line_id, x.warehouse_id },
                        principalSchema: "purchasing",
                        principalTable: "purchase_receipt_lines",
                        principalColumns: new[] { "id", "warehouse_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_purchase_receipt_lines_purchase_receipt_id_purchase_order_l~",
                schema: "purchasing",
                table: "purchase_receipt_lines",
                columns: new[] { "purchase_receipt_id", "purchase_order_line_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchase_receipt_bins_purchase_receipt_line_id_bin_id",
                schema: "purchasing",
                table: "purchase_receipt_bins",
                columns: new[] { "purchase_receipt_line_id", "bin_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchase_receipt_bins_purchase_receipt_line_id_warehouse_id",
                schema: "purchasing",
                table: "purchase_receipt_bins",
                columns: new[] { "purchase_receipt_line_id", "warehouse_id" });

            migrationBuilder.CreateIndex(
                name: "IX_purchase_receipt_bins_stock_movement_id",
                schema: "purchasing",
                table: "purchase_receipt_bins",
                column: "stock_movement_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchase_receipt_bins_warehouse_id_bin_id",
                schema: "purchasing",
                table: "purchase_receipt_bins",
                columns: new[] { "warehouse_id", "bin_id" });
            migrationBuilder.Sql(ReceivingBinConstraints.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(ReceivingBinConstraints.Down);
            migrationBuilder.DropTable(
                name: "purchase_receipt_bins",
                schema: "purchasing");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_purchase_receipt_lines_id_warehouse_id",
                schema: "purchasing",
                table: "purchase_receipt_lines");

            migrationBuilder.DropIndex(
                name: "IX_purchase_receipt_lines_purchase_receipt_id_purchase_order_l~",
                schema: "purchasing",
                table: "purchase_receipt_lines");

            migrationBuilder.AddColumn<Guid>(
                name: "bin_id",
                schema: "purchasing",
                table: "purchase_receipt_lines",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "stock_movement_id",
                schema: "purchasing",
                table: "purchase_receipt_lines",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.CreateIndex(
                name: "IX_purchase_receipt_lines_bin_id",
                schema: "purchasing",
                table: "purchase_receipt_lines",
                column: "bin_id");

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

            migrationBuilder.AddForeignKey(
                name: "FK_purchase_receipt_lines_bins_bin_id",
                schema: "purchasing",
                table: "purchase_receipt_lines",
                column: "bin_id",
                principalSchema: "warehouse",
                principalTable: "bins",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_purchase_receipt_lines_movements_stock_movement_id",
                schema: "purchasing",
                table: "purchase_receipt_lines",
                column: "stock_movement_id",
                principalSchema: "stock",
                principalTable: "movements",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
