using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.FunctionalDesign
{
    /// <inheritdoc />
    public partial class FunctionalDesign : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "functional_design");

            migrationBuilder.CreateSequence(
                name: "operation_seq",
                schema: "functional_design");

            migrationBuilder.CreateTable(
                name: "sessions",
                schema: "functional_design",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    definition_id = table.Column<string>(type: "text", nullable: false),
                    definition_version = table.Column<int>(type: "integer", nullable: false),
                    definition_hash = table.Column<string>(type: "text", nullable: false),
                    definition_markdown = table.Column<string>(type: "text", nullable: false),
                    environment_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    answers_json = table.Column<string>(type: "jsonb", nullable: false),
                    last_applied_fingerprint = table.Column<string>(type: "text", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sessions", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "operations",
                schema: "functional_design",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('functional_design.operation_seq')"),
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    request = table.Column<string>(type: "text", nullable: false),
                    actor = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    result_json = table.Column<string>(type: "jsonb", nullable: false),
                    evidence_json = table.Column<string>(type: "jsonb", nullable: false),
                    evaluation_json = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_operations", x => x.id);
                    table.ForeignKey(
                        name: "FK_operations_sessions_session_id",
                        column: x => x.session_id,
                        principalSchema: "functional_design",
                        principalTable: "sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_operations_sequence",
                schema: "functional_design",
                table: "operations",
                column: "sequence",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_operations_session_id",
                schema: "functional_design",
                table: "operations",
                column: "session_id");

            migrationBuilder.CreateIndex(
                name: "IX_sessions_created_at_id",
                schema: "functional_design",
                table: "sessions",
                columns: new[] { "created_at", "id" });
            migrationBuilder.Sql("""
                CREATE FUNCTION functional_design.retain_history() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN RAISE EXCEPTION 'FDD interviews and operation evidence are retained'; END $$;
                CREATE TRIGGER retain_operations BEFORE UPDATE OR DELETE OR TRUNCATE ON functional_design.operations
                    FOR EACH STATEMENT EXECUTE FUNCTION functional_design.retain_history();
                CREATE TRIGGER retain_sessions BEFORE DELETE OR TRUNCATE ON functional_design.sessions
                    FOR EACH STATEMENT EXECUTE FUNCTION functional_design.retain_history();
                CREATE FUNCTION functional_design.protect_definition() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF (to_jsonb(NEW) - ARRAY['answers_json','status','last_applied_fingerprint','version','modified_at','modified_by'])
                        IS DISTINCT FROM
                        (to_jsonb(OLD) - ARRAY['answers_json','status','last_applied_fingerprint','version','modified_at','modified_by'])
                    THEN RAISE EXCEPTION 'FDD identity, scope and definition snapshot are immutable'; END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER protect_definition BEFORE UPDATE ON functional_design.sessions
                    FOR EACH ROW EXECUTE FUNCTION functional_design.protect_definition();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER protect_definition ON functional_design.sessions;
                DROP FUNCTION functional_design.protect_definition();
                DROP TRIGGER retain_sessions ON functional_design.sessions;
                DROP TRIGGER retain_operations ON functional_design.operations;
                DROP FUNCTION functional_design.retain_history();
                """);
            migrationBuilder.DropTable(
                name: "operations",
                schema: "functional_design");

            migrationBuilder.DropTable(
                name: "sessions",
                schema: "functional_design");

            migrationBuilder.DropSequence(
                name: "operation_seq",
                schema: "functional_design");
        }
    }
}
