using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.UI
{
    /// <inheritdoc />
    public partial class RoleLayoutOverrides : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_screen_layouts_id_screen_key",
                schema: "ui",
                table: "screen_layouts",
                columns: new[] { "id", "screen_key" });

            migrationBuilder.CreateTable(
                name: "role_layout_overrides",
                schema: "ui",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    screen_key = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    role_key = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    layout_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", rowVersion: true, nullable: false, defaultValueSql: "gen_random_uuid()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_role_layout_overrides", x => x.id);
                    table.CheckConstraint("ck_role_layout_override", "role_key ~ '^[a-z][a-z0-9-]{0,39}$' AND screen_key ~ '^[A-Za-z0-9][A-Za-z0-9._-]{0,119}$'");
                    table.ForeignKey(
                        name: "FK_role_layout_overrides_screen_layouts_layout_id_screen_key",
                        columns: x => new { x.layout_id, x.screen_key },
                        principalSchema: "ui",
                        principalTable: "screen_layouts",
                        principalColumns: new[] { "id", "screen_key" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_role_layout_overrides_layout_id_screen_key",
                schema: "ui",
                table: "role_layout_overrides",
                columns: new[] { "layout_id", "screen_key" });

            migrationBuilder.CreateIndex(
                name: "IX_role_layout_overrides_screen_key_role_key",
                schema: "ui",
                table: "role_layout_overrides",
                columns: new[] { "screen_key", "role_key" },
                unique: true);

            migrationBuilder.Sql("""
                CREATE FUNCTION ui.revise_role_layout_override() RETURNS trigger LANGUAGE plpgsql AS $ui$
                BEGIN
                    IF TG_OP = 'UPDATE' AND (NEW.screen_key <> OLD.screen_key OR NEW.role_key <> OLD.role_key) THEN
                        RAISE EXCEPTION 'Override screen and role are immutable';
                    END IF;
                    NEW.version := gen_random_uuid();
                    NEW.modified_at := CURRENT_TIMESTAMP;
                    NEW.modified_by := COALESCE(NULLIF(current_setting('derp.actor', true), ''), current_user);
                    RETURN NEW;
                END $ui$;
                CREATE TRIGGER revise_role_layout_override BEFORE INSERT OR UPDATE ON ui.role_layout_overrides
                    FOR EACH ROW EXECUTE FUNCTION ui.revise_role_layout_override();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $ui$ BEGIN
                    IF EXISTS (SELECT 1 FROM ui.role_layout_overrides) THEN
                        RAISE EXCEPTION 'Export/remove role overrides explicitly before removing their storage';
                    END IF;
                END $ui$;
                """);
            migrationBuilder.DropTable(
                name: "role_layout_overrides",
                schema: "ui");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_screen_layouts_id_screen_key",
                schema: "ui",
                table: "screen_layouts");
            migrationBuilder.Sql("DROP FUNCTION ui.revise_role_layout_override();");
        }
    }
}
