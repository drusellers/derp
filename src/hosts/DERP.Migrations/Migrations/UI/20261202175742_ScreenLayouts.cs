using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.UI
{
    /// <inheritdoc />
    public partial class ScreenLayouts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "ui");

            migrationBuilder.CreateTable(
                name: "screen_layouts",
                schema: "ui",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    screen_key = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    scope = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    is_default = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", rowVersion: true, nullable: false, defaultValueSql: "gen_random_uuid()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_screen_layouts", x => x.id);
                    table.CheckConstraint("ck_screen_layout", "scope = 'global' AND btrim(name) <> '' AND screen_key ~ '^[A-Za-z0-9][A-Za-z0-9._-]{0,119}$'");
                });

            migrationBuilder.CreateTable(
                name: "widget_placements",
                schema: "ui",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    layout_id = table.Column<Guid>(type: "uuid", nullable: false),
                    widget_key = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    region_key = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    column_start = table.Column<int>(type: "integer", nullable: true),
                    column_span = table.Column<int>(type: "integer", nullable: false),
                    row_start = table.Column<int>(type: "integer", nullable: true),
                    row_span = table.Column<int>(type: "integer", nullable: false),
                    configuration = table.Column<string>(type: "jsonb", nullable: false),
                    configuration_version = table.Column<int>(type: "integer", nullable: false),
                    is_visible = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_widget_placements", x => x.id);
                    table.CheckConstraint("ck_widget_configuration", "configuration_version > 0 AND jsonb_typeof(configuration) = 'object' AND octet_length(configuration::text) <= 16384");
                    table.CheckConstraint("ck_widget_geometry", "column_span BETWEEN 1 AND 12 AND (column_start IS NULL OR (column_start >= 1 AND column_start::bigint + column_span <= 13)) AND row_span BETWEEN 1 AND 1000 AND (row_start IS NULL OR (row_start >= 1 AND row_start::bigint + row_span <= 1001))");
                    table.ForeignKey(
                        name: "FK_widget_placements_screen_layouts_layout_id",
                        column: x => x.layout_id,
                        principalSchema: "ui",
                        principalTable: "screen_layouts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_screen_layouts_screen_key",
                schema: "ui",
                table: "screen_layouts",
                column: "screen_key",
                unique: true,
                filter: "is_default");

            migrationBuilder.CreateIndex(
                name: "IX_screen_layouts_screen_key_name",
                schema: "ui",
                table: "screen_layouts",
                columns: new[] { "screen_key", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_widget_placements_layout_id_region_key_sort_order",
                schema: "ui",
                table: "widget_placements",
                columns: new[] { "layout_id", "region_key", "sort_order" });

            // Revisions also change for direct SQL edits: other host caches cannot keep stale payloads.
            migrationBuilder.Sql("""
                CREATE FUNCTION ui.revise_screen_layout() RETURNS trigger LANGUAGE plpgsql AS $ui$
                BEGIN
                    IF TG_OP = 'UPDATE' AND (NEW.screen_key <> OLD.screen_key OR NEW.scope <> OLD.scope) THEN
                        RAISE EXCEPTION 'Layout screen and scope are immutable';
                    END IF;
                    NEW.version := gen_random_uuid();
                    NEW.modified_at := CURRENT_TIMESTAMP;
                    NEW.modified_by := COALESCE(NULLIF(current_setting('derp.actor', true), ''), current_user);
                    RETURN NEW;
                END $ui$;
                CREATE TRIGGER revise_screen_layout BEFORE INSERT OR UPDATE ON ui.screen_layouts
                    FOR EACH ROW EXECUTE FUNCTION ui.revise_screen_layout();
                CREATE FUNCTION ui.revise_placement_layout() RETURNS trigger LANGUAGE plpgsql AS $ui$
                BEGIN
                    IF TG_OP = 'DELETE' THEN
                        UPDATE ui.screen_layouts SET version = gen_random_uuid() WHERE id = OLD.layout_id;
                    ELSE
                        IF TG_OP = 'UPDATE' AND OLD.layout_id <> NEW.layout_id THEN
                            UPDATE ui.screen_layouts SET version = gen_random_uuid() WHERE id = OLD.layout_id;
                        END IF;
                        UPDATE ui.screen_layouts SET version = gen_random_uuid() WHERE id = NEW.layout_id;
                    END IF;
                    RETURN NULL;
                END $ui$;
                CREATE TRIGGER revise_placement_layout AFTER INSERT OR UPDATE OR DELETE ON ui.widget_placements
                    FOR EACH ROW EXECUTE FUNCTION ui.revise_placement_layout();
                CREATE FUNCTION ui.revise_truncated_layouts() RETURNS trigger LANGUAGE plpgsql AS $ui$
                BEGIN
                    UPDATE ui.screen_layouts SET version = gen_random_uuid();
                    RETURN NULL;
                END $ui$;
                CREATE TRIGGER revise_truncated_layouts AFTER TRUNCATE ON ui.widget_placements
                    FOR EACH STATEMENT EXECUTE FUNCTION ui.revise_truncated_layouts();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $ui$ BEGIN
                    IF EXISTS (SELECT 1 FROM ui.screen_layouts) THEN
                        RAISE EXCEPTION 'Export/remove saved layouts explicitly before removing UI storage';
                    END IF;
                END $ui$;
                """);
            migrationBuilder.DropTable(
                name: "widget_placements",
                schema: "ui");

            migrationBuilder.DropTable(
                name: "screen_layouts",
                schema: "ui");
            migrationBuilder.Sql("DROP FUNCTION ui.revise_truncated_layouts(); DROP FUNCTION ui.revise_placement_layout(); DROP FUNCTION ui.revise_screen_layout();");
        }
    }
}
