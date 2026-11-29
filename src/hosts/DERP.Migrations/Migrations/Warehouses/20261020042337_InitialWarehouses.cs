using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Warehouses
{
    /// <inheritdoc />
    public partial class InitialWarehouses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "warehouse");

            migrationBuilder.CreateSequence(
                name: "warehouse_code_seq",
                schema: "warehouse");

            migrationBuilder.CreateTable(
                name: "warehouses",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    default_bin_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, defaultValueSql: "replace(format('%6s', nextval('warehouse.warehouse_code_seq')), ' ', '0')"),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_warehouses", x => x.id);
                    table.CheckConstraint("ck_warehouses_code", "warehouse_code ~ '^[A-Z0-9][A-Z0-9._-]{0,49}$'");
                    table.CheckConstraint("ck_warehouses_name", "btrim(name) <> ''");
                });

            migrationBuilder.CreateIndex(
                name: "ux_warehouses_code",
                schema: "warehouse",
                table: "warehouses",
                column: "warehouse_code",
                unique: true);

            migrationBuilder.CreateTable(
                name: "bins",
                schema: "warehouse",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    bin_code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bins", x => x.id);
                    table.UniqueConstraint("AK_bins_warehouse_id_id", x => new { x.warehouse_id, x.id });
                    table.CheckConstraint("ck_bins_code", "bin_code ~ '^[A-Z0-9][A-Z0-9._-]{0,49}$'");
                    table.CheckConstraint("ck_bins_name", "btrim(name) <> ''");
                    table.ForeignKey(
                        name: "FK_bins_warehouses_warehouse_id",
                        column: x => x.warehouse_id,
                        principalSchema: "warehouse",
                        principalTable: "warehouses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_bins_warehouse_code",
                schema: "warehouse",
                table: "bins",
                columns: new[] { "warehouse_id", "bin_code" },
                unique: true);
            migrationBuilder.Sql(WarehouseConstraints.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(WarehouseConstraints.Down);
            migrationBuilder.DropTable(name: "bins", schema: "warehouse");
            migrationBuilder.DropTable(
                name: "warehouses",
                schema: "warehouse");

            migrationBuilder.DropSequence(
                name: "warehouse_code_seq",
                schema: "warehouse");
        }
    }
}
