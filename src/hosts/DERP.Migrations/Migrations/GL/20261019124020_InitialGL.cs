using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.GL
{
    /// <inheritdoc />
    public partial class InitialGL : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "gl");

            migrationBuilder.CreateTable(
                name: "accounts",
                schema: "gl",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_accounts", x => x.id);
                    table.CheckConstraint("ck_accounts_names", "btrim(number) <> '' AND btrim(name) <> ''");
                    table.CheckConstraint("ck_accounts_type", "type IN ('Asset', 'Liability', 'Equity', 'Revenue', 'Expense')");
                });

            migrationBuilder.CreateTable(
                name: "journal_entries",
                schema: "gl",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    accounting_date = table.Column<DateOnly>(type: "date", nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    source_module = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    source_document_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    posted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    posted_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_journal_entries", x => x.id);
                    table.CheckConstraint("ck_journal_entries_description", "btrim(description) <> ''");
                    table.CheckConstraint("ck_journal_entries_source", "(source_module IS NULL AND source_document_id IS NULL) OR (source_module IS NOT NULL AND source_document_id IS NOT NULL AND btrim(source_module) <> '' AND btrim(source_document_id) <> '')");
                    table.CheckConstraint("ck_journal_entries_status", "(status = 'Draft' AND posted_at IS NULL AND posted_by IS NULL) OR (status = 'Posted' AND posted_at IS NOT NULL AND btrim(posted_by) <> '' AND posted_by IS NOT NULL)");
                });

            migrationBuilder.CreateTable(
                name: "postings",
                schema: "gl",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    journal_entry_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_number = table.Column<int>(type: "integer", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    debit = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    credit = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_postings", x => x.id);
                    table.CheckConstraint("ck_postings_amount", "(debit > 0 AND credit = 0) OR (credit > 0 AND debit = 0)");
                    table.CheckConstraint("ck_postings_line_number", "line_number > 0");
                    table.ForeignKey(
                        name: "FK_postings_accounts_account_id",
                        column: x => x.account_id,
                        principalSchema: "gl",
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_postings_journal_entries_journal_entry_id",
                        column: x => x.journal_entry_id,
                        principalSchema: "gl",
                        principalTable: "journal_entries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_accounts_number",
                schema: "gl",
                table: "accounts",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_journal_entries_accounting_date",
                schema: "gl",
                table: "journal_entries",
                column: "accounting_date");

            migrationBuilder.CreateIndex(
                name: "IX_journal_entries_source_module_source_document_id",
                schema: "gl",
                table: "journal_entries",
                columns: new[] { "source_module", "source_document_id" },
                unique: true,
                filter: "source_module IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_postings_account_id",
                schema: "gl",
                table: "postings",
                column: "account_id");

            migrationBuilder.CreateIndex(
                name: "IX_postings_journal_entry_id_line_number",
                schema: "gl",
                table: "postings",
                columns: new[] { "journal_entry_id", "line_number" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "postings",
                schema: "gl");

            migrationBuilder.DropTable(
                name: "accounts",
                schema: "gl");

            migrationBuilder.DropTable(
                name: "journal_entries",
                schema: "gl");
        }
    }
}
