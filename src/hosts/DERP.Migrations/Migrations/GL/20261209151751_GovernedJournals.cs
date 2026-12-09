using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.GL
{
    /// <inheritdoc />
    public partial class GovernedJournals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_journal_entries_ledger_id_source_module_source_document_id",
                schema: "gl",
                table: "journal_entries");

            migrationBuilder.DropCheckConstraint(
                name: "ck_journal_entries_description",
                schema: "gl",
                table: "journal_entries");

            migrationBuilder.DropCheckConstraint(
                name: "ck_journal_entries_status",
                schema: "gl",
                table: "journal_entries");

            migrationBuilder.AddColumn<DateOnly>(
                name: "occurrence_date",
                schema: "gl",
                table: "journal_entries",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));

            migrationBuilder.AddColumn<ulong>(
                name: "posted_transaction",
                schema: "gl",
                table: "journal_entries",
                type: "xid8",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "reverses_journal_id",
                schema: "gl",
                table: "journal_entries",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "source_effect",
                schema: "gl",
                table: "journal_entries",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "original");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "validated_at",
                schema: "gl",
                table: "journal_entries",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "validated_by",
                schema: "gl",
                table: "journal_entries",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "journal_operations",
                schema: "gl",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    journal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    result_journal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    request = table.Column<string>(type: "jsonb", nullable: false),
                    actor = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    resulting_version = table.Column<Guid>(type: "uuid", nullable: false),
                    result_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_journal_operations", x => x.id);
                    table.CheckConstraint("ck_journal_operations_actor", "btrim(actor) <> '' AND btrim(reason) <> ''");
                    table.CheckConstraint("ck_journal_operations_verb", "operation IN ('Create','Append','Validate','Post','Cancel','Reverse')");
                    table.ForeignKey(
                        name: "FK_journal_operations_journal_entries_journal_id",
                        column: x => x.journal_id,
                        principalSchema: "gl",
                        principalTable: "journal_entries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_journal_operations_journal_entries_result_journal_id",
                        column: x => x.result_journal_id,
                        principalSchema: "gl",
                        principalTable: "journal_entries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_journal_entries_id_ledger_id",
                schema: "gl",
                table: "journal_entries",
                columns: new[] { "id", "ledger_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_journal_entries_ledger_id_source_module_source_document_id_~",
                schema: "gl",
                table: "journal_entries",
                columns: new[] { "ledger_id", "source_module", "source_document_id", "source_effect" },
                unique: true,
                filter: "source_module IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_journal_entries_reverses_journal_id",
                schema: "gl",
                table: "journal_entries",
                column: "reverses_journal_id",
                unique: true);

            // Legacy occurrence date falls back to the retained accounting date. Existing posting validation
            // occurred at PostedAt; no historical command receipt or lifecycle event is fabricated.
            migrationBuilder.Sql("UPDATE gl.journal_entries SET occurrence_date = accounting_date, validated_at = posted_at, validated_by = posted_by;");
            migrationBuilder.AddCheckConstraint(
                name: "ck_journal_entries_description",
                schema: "gl",
                table: "journal_entries",
                sql: "btrim(description) <> '' AND btrim(source_effect) <> ''");

            migrationBuilder.AddCheckConstraint(
                name: "ck_journal_entries_status",
                schema: "gl",
                table: "journal_entries",
                sql: "(status IN ('Draft', 'Validated', 'Cancelled') AND posted_at IS NULL AND posted_by IS NULL) OR (status = 'Posted' AND posted_at IS NOT NULL AND btrim(posted_by) <> '' AND posted_by IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_journal_entries_validation",
                schema: "gl",
                table: "journal_entries",
                sql: "(validated_at IS NULL AND validated_by IS NULL AND status IN ('Draft', 'Cancelled')) OR (validated_at IS NOT NULL AND validated_by IS NOT NULL AND btrim(validated_by) <> '' AND status IN ('Validated', 'Posted', 'Cancelled'))");

            migrationBuilder.CreateIndex(
                name: "IX_journal_operations_journal_id_occurred_at",
                schema: "gl",
                table: "journal_operations",
                columns: new[] { "journal_id", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "IX_journal_operations_result_journal_id",
                schema: "gl",
                table: "journal_operations",
                column: "result_journal_id");

            migrationBuilder.AddForeignKey(
                name: "FK_journal_entries_journal_entries_reverses_journal_id",
                schema: "gl",
                table: "journal_entries",
                column: "reverses_journal_id",
                principalSchema: "gl",
                principalTable: "journal_entries",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
            GovernedJournalConstraints.Install(migrationBuilder);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            GovernedJournalConstraints.Remove(migrationBuilder);
            migrationBuilder.DropForeignKey(
                name: "FK_journal_entries_journal_entries_reverses_journal_id",
                schema: "gl",
                table: "journal_entries");

            migrationBuilder.DropTable(
                name: "journal_operations",
                schema: "gl");

            migrationBuilder.DropIndex(
                name: "IX_journal_entries_id_ledger_id",
                schema: "gl",
                table: "journal_entries");

            migrationBuilder.DropIndex(
                name: "IX_journal_entries_ledger_id_source_module_source_document_id_~",
                schema: "gl",
                table: "journal_entries");

            migrationBuilder.DropIndex(
                name: "IX_journal_entries_reverses_journal_id",
                schema: "gl",
                table: "journal_entries");

            migrationBuilder.DropCheckConstraint(
                name: "ck_journal_entries_description",
                schema: "gl",
                table: "journal_entries");

            migrationBuilder.DropCheckConstraint(
                name: "ck_journal_entries_status",
                schema: "gl",
                table: "journal_entries");

            migrationBuilder.DropCheckConstraint(
                name: "ck_journal_entries_validation",
                schema: "gl",
                table: "journal_entries");

            migrationBuilder.DropColumn(
                name: "occurrence_date",
                schema: "gl",
                table: "journal_entries");

            migrationBuilder.DropColumn(
                name: "posted_transaction",
                schema: "gl",
                table: "journal_entries");

            migrationBuilder.DropColumn(
                name: "reverses_journal_id",
                schema: "gl",
                table: "journal_entries");

            migrationBuilder.DropColumn(
                name: "source_effect",
                schema: "gl",
                table: "journal_entries");

            migrationBuilder.DropColumn(
                name: "validated_at",
                schema: "gl",
                table: "journal_entries");

            migrationBuilder.DropColumn(
                name: "validated_by",
                schema: "gl",
                table: "journal_entries");

            migrationBuilder.CreateIndex(
                name: "IX_journal_entries_ledger_id_source_module_source_document_id",
                schema: "gl",
                table: "journal_entries",
                columns: new[] { "ledger_id", "source_module", "source_document_id" },
                unique: true,
                filter: "source_module IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_journal_entries_description",
                schema: "gl",
                table: "journal_entries",
                sql: "btrim(description) <> ''");

            migrationBuilder.AddCheckConstraint(
                name: "ck_journal_entries_status",
                schema: "gl",
                table: "journal_entries",
                sql: "(status = 'Draft' AND posted_at IS NULL AND posted_by IS NULL) OR (status = 'Posted' AND posted_at IS NOT NULL AND btrim(posted_by) <> '' AND posted_by IS NOT NULL)");
        }
    }
}
