using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Stock
{
    /// <inheritdoc />
    public partial class InitialStock : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "stock");

            migrationBuilder.CreateTable(
                name: "movements",
                schema: "stock",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_location_id = table.Column<Guid>(type: "uuid", nullable: true),
                    destination_location_id = table.Column<Guid>(type: "uuid", nullable: true),
                    quantity = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    movement_date = table.Column<DateOnly>(type: "date", nullable: false),
                    reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    stocking_unit = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    definition_version = table.Column<int>(type: "integer", nullable: false),
                    evidence = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_movements", x => x.id);
                    table.CheckConstraint("ck_stock_definition", "definition_version = 1");
                    table.CheckConstraint("ck_stock_quantity", "quantity <> 0 AND quantity <> 'NaN'::numeric AND (kind = 2 OR quantity > 0)");
                    table.CheckConstraint("ck_stock_reason", "btrim(reason) <> ''");
                    table.CheckConstraint("ck_stock_shape", "(kind IN (0, 2) AND source_location_id IS NULL AND destination_location_id IS NOT NULL)\nOR (kind = 1 AND source_location_id IS NOT NULL AND destination_location_id IS NULL)\nOR (kind = 3 AND source_location_id IS NOT NULL AND destination_location_id IS NOT NULL AND source_location_id <> destination_location_id)");
                    table.CheckConstraint("ck_stock_unit", "stocking_unit ~ '^[A-Z0-9][A-Z0-9._-]{0,9}$'");
                    table.ForeignKey(
                        name: "FK_movements_items_item_id",
                        column: x => x.item_id,
                        principalSchema: "inventory",
                        principalTable: "items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_movements_locations_destination_location_id",
                        column: x => x.destination_location_id,
                        principalSchema: "locations",
                        principalTable: "locations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_movements_locations_source_location_id",
                        column: x => x.source_location_id,
                        principalSchema: "locations",
                        principalTable: "locations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_movements_destination_location_id",
                schema: "stock",
                table: "movements",
                column: "destination_location_id");

            migrationBuilder.CreateIndex(
                name: "IX_movements_item_id_destination_location_id",
                schema: "stock",
                table: "movements",
                columns: new[] { "item_id", "destination_location_id" });

            migrationBuilder.CreateIndex(
                name: "IX_movements_item_id_source_location_id",
                schema: "stock",
                table: "movements",
                columns: new[] { "item_id", "source_location_id" });

            migrationBuilder.CreateIndex(
                name: "IX_movements_source_location_id",
                schema: "stock",
                table: "movements",
                column: "source_location_id");

            migrationBuilder.Sql("""
                CREATE FUNCTION stock.retain_movements() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'Posted stock movements are immutable' USING ERRCODE = '23514';
                END;
                $$;
                CREATE TRIGGER retain_movements BEFORE UPDATE OR DELETE OR TRUNCATE ON stock.movements
                    FOR EACH STATEMENT EXECUTE FUNCTION stock.retain_movements();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "movements",
                schema: "stock");
            migrationBuilder.Sql("DROP FUNCTION stock.retain_movements();");
        }
    }
}
