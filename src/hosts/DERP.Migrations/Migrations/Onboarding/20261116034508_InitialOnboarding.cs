using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Onboarding
{
    /// <inheritdoc />
    public partial class InitialOnboarding : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "onboarding");

            migrationBuilder.CreateSequence(
                name: "entry_sequence",
                schema: "onboarding");

            migrationBuilder.CreateTable(
                name: "local_company_binding",
                schema: "onboarding",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_local_company_binding", x => x.id);
                    table.CheckConstraint("binding_company", "company_id <> '00000000-0000-0000-0000-000000000000'");
                    table.CheckConstraint("binding_singleton", "id = 1");
                });

            migrationBuilder.CreateTable(
                name: "onboarding",
                schema: "onboarding",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    definition_snapshot = table.Column<string>(type: "jsonb", nullable: false),
                    definition_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_onboarding", x => x.id);
                    table.UniqueConstraint("AK_onboarding_company_id_id", x => new { x.company_id, x.id });
                    table.CheckConstraint("root_company", "company_id <> '00000000-0000-0000-0000-000000000000'");
                    table.CheckConstraint("root_completed", "(status = 2) = (completed_at IS NOT NULL)");
                    table.CheckConstraint("root_status", "status BETWEEN 0 AND 3");
                });

            migrationBuilder.CreateTable(
                name: "onboarding_operation",
                schema: "onboarding",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    onboarding_id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    request_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    actor_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    result = table.Column<string>(type: "jsonb", nullable: false),
                    evidence = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_onboarding_operation", x => x.id);
                    table.ForeignKey(
                        name: "FK_onboarding_operation_onboarding_company_id_onboarding_id",
                        columns: x => new { x.company_id, x.onboarding_id },
                        principalSchema: "onboarding",
                        principalTable: "onboarding",
                        principalColumns: new[] { "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "onboarding_attachment",
                schema: "onboarding",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    onboarding_id = table.Column<Guid>(type: "uuid", nullable: false),
                    entry_id = table.Column<Guid>(type: "uuid", nullable: false),
                    object_key = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                    filename = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    content_type = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    size = table.Column<long>(type: "bigint", nullable: true),
                    checksum = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_onboarding_attachment", x => x.id);
                    table.CheckConstraint("attachment_size", "size IS NULL OR size >= 0");
                });

            migrationBuilder.CreateTable(
                name: "onboarding_entry",
                schema: "onboarding",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    onboarding_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    module_id = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    source_module_id = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    entry_type = table.Column<int>(type: "integer", nullable: false),
                    stage = table.Column<int>(type: "integer", nullable: false),
                    content = table.Column<string>(type: "jsonb", nullable: false),
                    author_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    sequence = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('onboarding.entry_sequence')"),
                    supersedes_entry_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_onboarding_entry", x => x.id);
                    table.UniqueConstraint("AK_onboarding_entry_company_id_onboarding_id_id", x => new { x.company_id, x.onboarding_id, x.id });
                    table.CheckConstraint("entry_author", "length(btrim(author_id)) > 0");
                    table.CheckConstraint("entry_content", "octet_length(content::text) <= 65536 AND content <> 'null'::jsonb");
                    table.CheckConstraint("entry_not_self", "supersedes_entry_id IS NULL OR supersedes_entry_id <> id");
                    table.CheckConstraint("entry_stage", "stage BETWEEN 0 AND 4");
                    table.CheckConstraint("entry_type", "entry_type BETWEEN 0 AND 3");
                    table.ForeignKey(
                        name: "FK_onboarding_entry_onboarding_company_id_onboarding_id",
                        columns: x => new { x.company_id, x.onboarding_id },
                        principalSchema: "onboarding",
                        principalTable: "onboarding",
                        principalColumns: new[] { "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_onboarding_entry_onboarding_entry_company_id_onboarding_id_~",
                        columns: x => new { x.company_id, x.onboarding_id, x.supersedes_entry_id },
                        principalSchema: "onboarding",
                        principalTable: "onboarding_entry",
                        principalColumns: new[] { "company_id", "onboarding_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "onboarding_item",
                schema: "onboarding",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    onboarding_id = table.Column<Guid>(type: "uuid", nullable: false),
                    definition_id = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    definition_version = table.Column<int>(type: "integer", nullable: false),
                    module_id = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    section_id = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    description = table.Column<string>(type: "character varying(8000)", maxLength: 8000, nullable: true),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    required = table.Column<bool>(type: "boolean", nullable: false),
                    order = table.Column<int>(type: "integer", nullable: false),
                    definition_snapshot = table.Column<string>(type: "jsonb", nullable: false),
                    definition_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    assigned_to = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    configuration_reference = table.Column<string>(type: "jsonb", nullable: true),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    source_entry_id = table.Column<Guid>(type: "uuid", nullable: true),
                    stage = table.Column<int>(type: "integer", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_onboarding_item", x => x.id);
                    table.UniqueConstraint("AK_onboarding_item_company_id_onboarding_id_id", x => new { x.company_id, x.onboarding_id, x.id });
                    table.CheckConstraint("item_completed", "(status = 3) = (completed_at IS NOT NULL)");
                    table.CheckConstraint("item_kind", "kind BETWEEN 0 AND 2");
                    table.CheckConstraint("item_required", "NOT (required AND status = 4)");
                    table.CheckConstraint("item_stage", "stage IS NULL OR stage BETWEEN 0 AND 4");
                    table.CheckConstraint("item_status", "status BETWEEN 0 AND 4");
                    table.CheckConstraint("item_title", "length(btrim(title)) > 0");
                    table.CheckConstraint("item_version", "definition_version > 0");
                    table.ForeignKey(
                        name: "FK_onboarding_item_onboarding_company_id_onboarding_id",
                        columns: x => new { x.company_id, x.onboarding_id },
                        principalSchema: "onboarding",
                        principalTable: "onboarding",
                        principalColumns: new[] { "company_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_onboarding_item_onboarding_entry_company_id_onboarding_id_s~",
                        columns: x => new { x.company_id, x.onboarding_id, x.source_entry_id },
                        principalSchema: "onboarding",
                        principalTable: "onboarding_entry",
                        principalColumns: new[] { "company_id", "onboarding_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "onboarding_item_dependency",
                schema: "onboarding",
                columns: table => new
                {
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    onboarding_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    depends_on_item_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_onboarding_item_dependency", x => new { x.company_id, x.onboarding_id, x.item_id, x.depends_on_item_id });
                    table.CheckConstraint("dependency_not_self", "item_id <> depends_on_item_id");
                    table.ForeignKey(
                        name: "FK_onboarding_item_dependency_onboarding_item_company_id_onboa~",
                        columns: x => new { x.company_id, x.onboarding_id, x.depends_on_item_id },
                        principalSchema: "onboarding",
                        principalTable: "onboarding_item",
                        principalColumns: new[] { "company_id", "onboarding_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_onboarding_item_dependency_onboarding_item_company_id_onbo~1",
                        columns: x => new { x.company_id, x.onboarding_id, x.item_id },
                        principalSchema: "onboarding",
                        principalTable: "onboarding_item",
                        principalColumns: new[] { "company_id", "onboarding_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_onboarding_company_id",
                schema: "onboarding",
                table: "onboarding",
                column: "company_id",
                unique: true,
                filter: "status IN (0, 1)");

            migrationBuilder.CreateIndex(
                name: "IX_onboarding_company_id_status",
                schema: "onboarding",
                table: "onboarding",
                columns: new[] { "company_id", "status" });

            migrationBuilder.CreateIndex(
                name: "IX_onboarding_attachment_company_id_onboarding_id_entry_id",
                schema: "onboarding",
                table: "onboarding_attachment",
                columns: new[] { "company_id", "onboarding_id", "entry_id" });

            migrationBuilder.CreateIndex(
                name: "IX_onboarding_attachment_entry_id_object_key",
                schema: "onboarding",
                table: "onboarding_attachment",
                columns: new[] { "entry_id", "object_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_onboarding_entry_company_id_onboarding_id_item_id",
                schema: "onboarding",
                table: "onboarding_entry",
                columns: new[] { "company_id", "onboarding_id", "item_id" });

            migrationBuilder.CreateIndex(
                name: "IX_onboarding_entry_company_id_onboarding_id_supersedes_entry_~",
                schema: "onboarding",
                table: "onboarding_entry",
                columns: new[] { "company_id", "onboarding_id", "supersedes_entry_id" });

            migrationBuilder.CreateIndex(
                name: "IX_onboarding_entry_onboarding_id_item_id_sequence",
                schema: "onboarding",
                table: "onboarding_entry",
                columns: new[] { "onboarding_id", "item_id", "sequence" });

            migrationBuilder.CreateIndex(
                name: "IX_onboarding_entry_onboarding_id_module_id",
                schema: "onboarding",
                table: "onboarding_entry",
                columns: new[] { "onboarding_id", "module_id" });

            migrationBuilder.CreateIndex(
                name: "IX_onboarding_entry_sequence",
                schema: "onboarding",
                table: "onboarding_entry",
                column: "sequence",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_onboarding_item_company_id_onboarding_id_source_entry_id",
                schema: "onboarding",
                table: "onboarding_item",
                columns: new[] { "company_id", "onboarding_id", "source_entry_id" });

            migrationBuilder.CreateIndex(
                name: "IX_onboarding_item_onboarding_id_definition_id",
                schema: "onboarding",
                table: "onboarding_item",
                columns: new[] { "onboarding_id", "definition_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_onboarding_item_onboarding_id_module_id_status",
                schema: "onboarding",
                table: "onboarding_item",
                columns: new[] { "onboarding_id", "module_id", "status" });

            migrationBuilder.CreateIndex(
                name: "IX_onboarding_item_onboarding_id_source_entry_id",
                schema: "onboarding",
                table: "onboarding_item",
                columns: new[] { "onboarding_id", "source_entry_id" },
                unique: true,
                filter: "source_entry_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_onboarding_item_dependency_company_id_onboarding_id_depends~",
                schema: "onboarding",
                table: "onboarding_item_dependency",
                columns: new[] { "company_id", "onboarding_id", "depends_on_item_id" });

            migrationBuilder.CreateIndex(
                name: "IX_onboarding_operation_company_id_onboarding_id",
                schema: "onboarding",
                table: "onboarding_operation",
                columns: new[] { "company_id", "onboarding_id" });

            migrationBuilder.AddForeignKey(
                name: "FK_onboarding_attachment_onboarding_entry_company_id_onboardin~",
                schema: "onboarding",
                table: "onboarding_attachment",
                columns: new[] { "company_id", "onboarding_id", "entry_id" },
                principalSchema: "onboarding",
                principalTable: "onboarding_entry",
                principalColumns: new[] { "company_id", "onboarding_id", "id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_onboarding_entry_onboarding_item_company_id_onboarding_id_i~",
                schema: "onboarding",
                table: "onboarding_entry",
                columns: new[] { "company_id", "onboarding_id", "item_id" },
                principalSchema: "onboarding",
                principalTable: "onboarding_item",
                principalColumns: new[] { "company_id", "onboarding_id", "id" },
                onDelete: ReferentialAction.Restrict);
            global::DERP.Migrations.OnboardingRetention.Install(migrationBuilder);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN IF EXISTS (SELECT 1 FROM onboarding.onboarding) THEN
                  RAISE EXCEPTION 'Cannot discard retained onboarding history';
                END IF; END $$;
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_onboarding_item_onboarding_entry_company_id_onboarding_id_s~",
                schema: "onboarding",
                table: "onboarding_item");

            migrationBuilder.DropTable(
                name: "local_company_binding",
                schema: "onboarding");

            migrationBuilder.DropTable(
                name: "onboarding_attachment",
                schema: "onboarding");

            migrationBuilder.DropTable(
                name: "onboarding_item_dependency",
                schema: "onboarding");

            migrationBuilder.DropTable(
                name: "onboarding_operation",
                schema: "onboarding");

            migrationBuilder.DropTable(
                name: "onboarding_entry",
                schema: "onboarding");

            migrationBuilder.DropTable(
                name: "onboarding_item",
                schema: "onboarding");

            migrationBuilder.DropTable(
                name: "onboarding",
                schema: "onboarding");

            migrationBuilder.DropSequence(
                name: "entry_sequence",
                schema: "onboarding");
            migrationBuilder.Sql("""
                DROP FUNCTION onboarding.guard_supersession();
                DROP FUNCTION onboarding.guard_snapshot();
                DROP FUNCTION onboarding.reject_retained_change();
                """);
        }
    }
}
