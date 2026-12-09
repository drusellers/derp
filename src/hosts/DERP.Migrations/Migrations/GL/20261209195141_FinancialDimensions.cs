using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.GL
{
    /// <inheritdoc />
    public partial class FinancialDimensions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "dimension_set_id",
                schema: "gl",
                table: "postings",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "dimension_sets",
                schema: "gl",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    ledger_id = table.Column<Guid>(type: "uuid", nullable: false),
                    canonical_key = table.Column<string>(type: "character varying(2400)", maxLength: 2400, nullable: false),
                    creation_transaction = table.Column<ulong>(type: "xid8", nullable: false, defaultValueSql: "pg_current_xact_id()"),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dimension_sets", x => x.id);
                    table.ForeignKey(
                        name: "FK_dimension_sets_ledgers_ledger_id",
                        column: x => x.ledger_id,
                        principalSchema: "gl",
                        principalTable: "ledgers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "financial_dimensions",
                schema: "gl",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    legal_entity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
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
                    table.PrimaryKey("PK_financial_dimensions", x => x.id);
                    table.ForeignKey(
                        name: "FK_financial_dimensions_legal_entities_legal_entity_id",
                        column: x => x.legal_entity_id,
                        principalSchema: "gl",
                        principalTable: "legal_entities",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "financial_dimension_values",
                schema: "gl",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    dimension_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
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
                    table.PrimaryKey("PK_financial_dimension_values", x => x.id);
                    table.UniqueConstraint("AK_financial_dimension_values_id_dimension_id", x => new { x.id, x.dimension_id });
                    table.ForeignKey(
                        name: "FK_financial_dimension_values_financial_dimensions_dimension_id",
                        column: x => x.dimension_id,
                        principalSchema: "gl",
                        principalTable: "financial_dimensions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "dimension_set_members",
                schema: "gl",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    dimension_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dimension_id = table.Column<Guid>(type: "uuid", nullable: false),
                    value_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dimension_set_members", x => x.id);
                    table.ForeignKey(
                        name: "FK_dimension_set_members_dimension_sets_dimension_set_id",
                        column: x => x.dimension_set_id,
                        principalSchema: "gl",
                        principalTable: "dimension_sets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_dimension_set_members_financial_dimension_values_value_id_d~",
                        columns: x => new { x.value_id, x.dimension_id },
                        principalSchema: "gl",
                        principalTable: "financial_dimension_values",
                        principalColumns: new[] { "id", "dimension_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_postings_dimension_set_id",
                schema: "gl",
                table: "postings",
                column: "dimension_set_id");

            migrationBuilder.CreateIndex(
                name: "IX_dimension_set_members_dimension_set_id_dimension_id",
                schema: "gl",
                table: "dimension_set_members",
                columns: new[] { "dimension_set_id", "dimension_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_dimension_set_members_value_id_dimension_id",
                schema: "gl",
                table: "dimension_set_members",
                columns: new[] { "value_id", "dimension_id" });

            migrationBuilder.CreateIndex(
                name: "IX_dimension_sets_ledger_id_canonical_key",
                schema: "gl",
                table: "dimension_sets",
                columns: new[] { "ledger_id", "canonical_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_financial_dimension_values_dimension_id_code",
                schema: "gl",
                table: "financial_dimension_values",
                columns: new[] { "dimension_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_financial_dimensions_legal_entity_id_code",
                schema: "gl",
                table: "financial_dimensions",
                columns: new[] { "legal_entity_id", "code" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_postings_dimension_sets_dimension_set_id",
                schema: "gl",
                table: "postings",
                column: "dimension_set_id",
                principalSchema: "gl",
                principalTable: "dimension_sets",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
            DimensionConstraints.Install(migrationBuilder);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DO $$ BEGIN RAISE EXCEPTION 'Dimension history is retained; downgrade requires separately reviewed deployment'; END $$;");
            migrationBuilder.DropForeignKey(
                name: "FK_postings_dimension_sets_dimension_set_id",
                schema: "gl",
                table: "postings");

            migrationBuilder.DropTable(
                name: "dimension_set_members",
                schema: "gl");

            migrationBuilder.DropTable(
                name: "dimension_sets",
                schema: "gl");

            migrationBuilder.DropTable(
                name: "financial_dimension_values",
                schema: "gl");

            migrationBuilder.DropTable(
                name: "financial_dimensions",
                schema: "gl");

            migrationBuilder.DropIndex(
                name: "IX_postings_dimension_set_id",
                schema: "gl",
                table: "postings");

            migrationBuilder.DropColumn(
                name: "dimension_set_id",
                schema: "gl",
                table: "postings");
        }
    }
}
