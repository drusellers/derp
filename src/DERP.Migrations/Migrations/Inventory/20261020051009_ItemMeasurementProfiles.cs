using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Inventory
{
    /// <inheritdoc />
    public partial class ItemMeasurementProfiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "item_measurement_profiles",
                schema: "inventory",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    presentation = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    height = table.Column<decimal>(type: "numeric(10,4)", precision: 10, scale: 4, nullable: false),
                    width = table.Column<decimal>(type: "numeric(10,4)", precision: 10, scale: 4, nullable: false),
                    length = table.Column<decimal>(type: "numeric(10,4)", precision: 10, scale: 4, nullable: false),
                    dimension_unit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    weight = table.Column<decimal>(type: "numeric(10,4)", precision: 10, scale: 4, nullable: false),
                    weight_unit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_item_measurement_profiles", x => x.id);
                    table.CheckConstraint("ck_item_measurements_dimension_unit", "dimension_unit IN ('Millimeter', 'Centimeter', 'Meter', 'Inch', 'Foot')");
                    table.CheckConstraint("ck_item_measurements_height", "height > 0 AND height <> 'NaN'::numeric");
                    table.CheckConstraint("ck_item_measurements_length", "length > 0 AND length <> 'NaN'::numeric");
                    table.CheckConstraint("ck_item_measurements_presentation", "presentation = 'Packaged'");
                    table.CheckConstraint("ck_item_measurements_quantity", "quantity > 0 AND quantity <> 'NaN'::numeric");
                    table.CheckConstraint("ck_item_measurements_weight", "weight > 0 AND weight <> 'NaN'::numeric");
                    table.CheckConstraint("ck_item_measurements_weight_unit", "weight_unit IN ('Gram', 'Kilogram', 'Ounce', 'Pound')");
                    table.CheckConstraint("ck_item_measurements_width", "width > 0 AND width <> 'NaN'::numeric");
                    table.ForeignKey(
                        name: "FK_item_measurement_profiles_items_item_id",
                        column: x => x.item_id,
                        principalSchema: "inventory",
                        principalTable: "items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ux_item_measurements_scope",
                schema: "inventory",
                table: "item_measurement_profiles",
                columns: new[] { "item_id", "presentation", "quantity" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "item_measurement_profiles",
                schema: "inventory");
        }
    }
}
