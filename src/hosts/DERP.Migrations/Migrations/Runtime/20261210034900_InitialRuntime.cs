using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Runtime
{
    /// <inheritdoc />
    public partial class InitialRuntime : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "runtime");

            migrationBuilder.CreateTable(
                name: "instances",
                schema: "runtime",
                columns: table => new
                {
                    instance_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    host_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    application_version = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    active_roles = table.Column<string[]>(type: "text[]", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_heartbeat_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_instances", x => x.instance_id);
                    table.CheckConstraint("ck_instance_heartbeat", "last_heartbeat_at >= started_at");
                    table.CheckConstraint("ck_instance_identity", "length(instance_id) BETWEEN 1 AND 200 AND length(host_name) BETWEEN 1 AND 200 AND length(application_version) BETWEEN 1 AND 200");
                    table.CheckConstraint("ck_instance_roles", "cardinality(active_roles) BETWEEN 1 AND 4 AND array_position(active_roles, NULL) IS NULL AND active_roles <@ ARRAY['ui','api','scheduler','events']::text[]");
                });

            migrationBuilder.CreateIndex(
                name: "IX_instances_last_heartbeat_at",
                schema: "runtime",
                table: "instances",
                column: "last_heartbeat_at");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "instances",
                schema: "runtime");
        }
    }
}
