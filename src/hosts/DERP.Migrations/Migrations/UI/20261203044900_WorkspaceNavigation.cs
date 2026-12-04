using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.UI
{
    /// <inheritdoc />
    public partial class WorkspaceNavigation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "workspace_navigation",
                schema: "ui",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    format_version = table.Column<int>(type: "integer", nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", rowVersion: true, nullable: false, defaultValueSql: "gen_random_uuid()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_workspace_navigation", x => x.id);
                    table.CheckConstraint("ck_workspace_navigation_payload", "format_version = 1 AND jsonb_typeof(payload) = 'object' AND octet_length(payload::text) <= 262144");
                    table.CheckConstraint("ck_workspace_navigation_singleton", "id = 'aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa'::uuid");
                });
            migrationBuilder.Sql("""
                CREATE FUNCTION ui.revise_workspace_navigation() RETURNS trigger LANGUAGE plpgsql AS $ui$
                BEGIN
                    NEW.version := gen_random_uuid();
                    NEW.modified_at := CURRENT_TIMESTAMP;
                    NEW.modified_by := COALESCE(NULLIF(current_setting('derp.actor', true), ''), current_user);
                    RETURN NEW;
                END $ui$;
                CREATE TRIGGER revise_workspace_navigation BEFORE INSERT OR UPDATE ON ui.workspace_navigation
                    FOR EACH ROW EXECUTE FUNCTION ui.revise_workspace_navigation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $ui$ BEGIN
                    IF EXISTS (SELECT 1 FROM ui.workspace_navigation) THEN
                        RAISE EXCEPTION 'Export/remove workspace navigation explicitly before removing storage';
                    END IF;
                END $ui$;
                """);
            migrationBuilder.Sql("DROP FUNCTION ui.revise_workspace_navigation() CASCADE;");
            migrationBuilder.DropTable(
                name: "workspace_navigation",
                schema: "ui");
        }
    }
}
