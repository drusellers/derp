using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.IAM
{
    /// <inheritdoc />
    public partial class LocalAuthentication : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_identities_id_user_id",
                schema: "IAM",
                table: "identities",
                columns: new[] { "id", "user_id" });

            migrationBuilder.CreateTable(
                name: "authentication_bootstrap",
                schema: "IAM",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    initialized_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_authentication_bootstrap", x => x.id);
                    table.CheckConstraint("ck_bootstrap_singleton", "id = 1");
                    table.ForeignKey(
                        name: "FK_authentication_bootstrap_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "IAM",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "authentication_sessions",
                schema: "IAM",
                columns: table => new
                {
                    reference_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    identity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_activity_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_authentication_sessions", x => x.reference_hash);
                    table.CheckConstraint("ck_session_dates", "last_activity_at >= created_at AND expires_at = created_at + interval '8 hours'");
                    table.CheckConstraint("ck_session_hash", "reference_hash ~ '^[0-9A-F]{64}$'");
                    table.ForeignKey(
                        name: "FK_authentication_sessions_identities_identity_id_user_id",
                        columns: x => new { x.identity_id, x.user_id },
                        principalSchema: "IAM",
                        principalTable: "identities",
                        principalColumns: new[] { "id", "user_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.Sql("""
                CREATE FUNCTION "IAM".guard_authentication_bootstrap() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN RAISE EXCEPTION 'Authentication bootstrap history is immutable'; END $$;
                CREATE TRIGGER immutable_authentication_bootstrap BEFORE UPDATE OR DELETE OR TRUNCATE
                ON "IAM".authentication_bootstrap FOR EACH STATEMENT EXECUTE FUNCTION "IAM".guard_authentication_bootstrap();
                """);

            migrationBuilder.CreateIndex(
                name: "IX_authentication_bootstrap_user_id",
                schema: "IAM",
                table: "authentication_bootstrap",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "IX_authentication_sessions_expires_at",
                schema: "IAM",
                table: "authentication_sessions",
                column: "expires_at");

            migrationBuilder.CreateIndex(
                name: "IX_authentication_sessions_identity_id_user_id",
                schema: "IAM",
                table: "authentication_sessions",
                columns: new[] { "identity_id", "user_id" });

            migrationBuilder.CreateIndex(
                name: "IX_authentication_sessions_user_id",
                schema: "IAM",
                table: "authentication_sessions",
                column: "user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS \"IAM\".guard_authentication_bootstrap() CASCADE;");
            migrationBuilder.DropTable(
                name: "authentication_bootstrap",
                schema: "IAM");

            migrationBuilder.DropTable(
                name: "authentication_sessions",
                schema: "IAM");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_identities_id_user_id",
                schema: "IAM",
                table: "identities");
        }
    }
}
