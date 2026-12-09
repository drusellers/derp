using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.GL
{
    /// <inheritdoc />
    public partial class LedgerOwnership : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM gl.accounts) OR EXISTS (SELECT 1 FROM gl.journal_entries)
                        OR EXISTS (SELECT 1 FROM gl.accounting_periods) THEN
                        RAISE EXCEPTION 'Ledger ownership requires an empty financial baseline; use a new database or a separately reviewed migration. No automatic reset is supported.';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_postings_accounts_account_id",
                schema: "gl",
                table: "postings");

            migrationBuilder.DropForeignKey(
                name: "FK_postings_journal_entries_journal_entry_id",
                schema: "gl",
                table: "postings");

            migrationBuilder.DropIndex(
                name: "IX_postings_account_id",
                schema: "gl",
                table: "postings");

            migrationBuilder.DropIndex(
                name: "IX_journal_entries_source_module_source_document_id",
                schema: "gl",
                table: "journal_entries");

            migrationBuilder.DropIndex(
                name: "IX_accounts_number",
                schema: "gl",
                table: "accounts");

            migrationBuilder.DropIndex(
                name: "IX_accounting_periods_year_month",
                schema: "gl",
                table: "accounting_periods");

            migrationBuilder.AddColumn<Guid>(
                name: "chart_of_accounts_id",
                schema: "gl",
                table: "postings",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "chart_of_accounts_id",
                schema: "gl",
                table: "journal_entries",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "ledger_id",
                schema: "gl",
                table: "journal_entries",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "chart_of_accounts_id",
                schema: "gl",
                table: "accounts",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "fiscal_calendar_id",
                schema: "gl",
                table: "accounting_periods",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "fiscal_period_id",
                schema: "gl",
                table: "accounting_periods",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "ledger_id",
                schema: "gl",
                table: "accounting_periods",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddUniqueConstraint(
                name: "AK_ledgers_id_chart_of_accounts_id",
                schema: "gl",
                table: "ledgers",
                columns: new[] { "id", "chart_of_accounts_id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_ledgers_id_fiscal_calendar_id",
                schema: "gl",
                table: "ledgers",
                columns: new[] { "id", "fiscal_calendar_id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_journal_entries_id_chart_of_accounts_id",
                schema: "gl",
                table: "journal_entries",
                columns: new[] { "id", "chart_of_accounts_id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_accounts_id_chart_of_accounts_id",
                schema: "gl",
                table: "accounts",
                columns: new[] { "id", "chart_of_accounts_id" });

            migrationBuilder.CreateTable(
                name: "fiscal_years",
                schema: "gl",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    fiscal_calendar_id = table.Column<Guid>(type: "uuid", nullable: false),
                    year = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fiscal_years", x => x.id);
                    table.UniqueConstraint("AK_fiscal_years_id_fiscal_calendar_id_year", x => new { x.id, x.fiscal_calendar_id, x.year });
                    table.CheckConstraint("ck_fiscal_years_year", "year BETWEEN 1 AND 9999");
                    table.ForeignKey(
                        name: "FK_fiscal_years_fiscal_calendars_fiscal_calendar_id",
                        column: x => x.fiscal_calendar_id,
                        principalSchema: "gl",
                        principalTable: "fiscal_calendars",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fiscal_periods",
                schema: "gl",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    fiscal_year_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fiscal_calendar_id = table.Column<Guid>(type: "uuid", nullable: false),
                    year = table.Column<int>(type: "integer", nullable: false),
                    month = table.Column<int>(type: "integer", nullable: false),
                    start_date = table.Column<DateOnly>(type: "date", nullable: false),
                    end_date = table.Column<DateOnly>(type: "date", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fiscal_periods", x => x.id);
                    table.UniqueConstraint("AK_fiscal_periods_id_fiscal_calendar_id_year_month_start_date_~", x => new { x.id, x.fiscal_calendar_id, x.year, x.month, x.start_date, x.end_date });
                    table.CheckConstraint("ck_fiscal_periods_calendar", "year BETWEEN 1 AND 9999 AND month BETWEEN 1 AND 12 AND (start_date = make_date(year, month, 1) OR (year = 1 AND month = 1 AND start_date = '-infinity'::date)) AND (end_date = (make_date(year, month, 1) + interval '1 month - 1 day')::date OR (year = 9999 AND month = 12 AND end_date = 'infinity'::date))");
                    table.ForeignKey(
                        name: "FK_fiscal_periods_fiscal_years_fiscal_year_id_fiscal_calendar_~",
                        columns: x => new { x.fiscal_year_id, x.fiscal_calendar_id, x.year },
                        principalSchema: "gl",
                        principalTable: "fiscal_years",
                        principalColumns: new[] { "id", "fiscal_calendar_id", "year" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_postings_account_id_chart_of_accounts_id",
                schema: "gl",
                table: "postings",
                columns: new[] { "account_id", "chart_of_accounts_id" });

            migrationBuilder.CreateIndex(
                name: "IX_postings_journal_entry_id_chart_of_accounts_id",
                schema: "gl",
                table: "postings",
                columns: new[] { "journal_entry_id", "chart_of_accounts_id" });

            migrationBuilder.CreateIndex(
                name: "IX_journal_entries_ledger_id_chart_of_accounts_id",
                schema: "gl",
                table: "journal_entries",
                columns: new[] { "ledger_id", "chart_of_accounts_id" });

            migrationBuilder.CreateIndex(
                name: "IX_journal_entries_ledger_id_source_module_source_document_id",
                schema: "gl",
                table: "journal_entries",
                columns: new[] { "ledger_id", "source_module", "source_document_id" },
                unique: true,
                filter: "source_module IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_accounts_chart_of_accounts_id_number",
                schema: "gl",
                table: "accounts",
                columns: new[] { "chart_of_accounts_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_accounting_periods_fiscal_period_id_fiscal_calendar_id_year~",
                schema: "gl",
                table: "accounting_periods",
                columns: new[] { "fiscal_period_id", "fiscal_calendar_id", "year", "month", "start_date", "end_date" });

            migrationBuilder.CreateIndex(
                name: "IX_accounting_periods_ledger_id_fiscal_calendar_id",
                schema: "gl",
                table: "accounting_periods",
                columns: new[] { "ledger_id", "fiscal_calendar_id" });

            migrationBuilder.CreateIndex(
                name: "IX_accounting_periods_ledger_id_year_month",
                schema: "gl",
                table: "accounting_periods",
                columns: new[] { "ledger_id", "year", "month" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fiscal_periods_fiscal_year_id_fiscal_calendar_id_year",
                schema: "gl",
                table: "fiscal_periods",
                columns: new[] { "fiscal_year_id", "fiscal_calendar_id", "year" });

            migrationBuilder.CreateIndex(
                name: "IX_fiscal_periods_fiscal_year_id_month",
                schema: "gl",
                table: "fiscal_periods",
                columns: new[] { "fiscal_year_id", "month" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fiscal_years_fiscal_calendar_id_year",
                schema: "gl",
                table: "fiscal_years",
                columns: new[] { "fiscal_calendar_id", "year" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_accounting_periods_fiscal_periods_fiscal_period_id_fiscal_c~",
                schema: "gl",
                table: "accounting_periods",
                columns: new[] { "fiscal_period_id", "fiscal_calendar_id", "year", "month", "start_date", "end_date" },
                principalSchema: "gl",
                principalTable: "fiscal_periods",
                principalColumns: new[] { "id", "fiscal_calendar_id", "year", "month", "start_date", "end_date" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_accounting_periods_ledgers_ledger_id_fiscal_calendar_id",
                schema: "gl",
                table: "accounting_periods",
                columns: new[] { "ledger_id", "fiscal_calendar_id" },
                principalSchema: "gl",
                principalTable: "ledgers",
                principalColumns: new[] { "id", "fiscal_calendar_id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_accounts_charts_of_accounts_chart_of_accounts_id",
                schema: "gl",
                table: "accounts",
                column: "chart_of_accounts_id",
                principalSchema: "gl",
                principalTable: "charts_of_accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_journal_entries_ledgers_ledger_id_chart_of_accounts_id",
                schema: "gl",
                table: "journal_entries",
                columns: new[] { "ledger_id", "chart_of_accounts_id" },
                principalSchema: "gl",
                principalTable: "ledgers",
                principalColumns: new[] { "id", "chart_of_accounts_id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_postings_accounts_account_id_chart_of_accounts_id",
                schema: "gl",
                table: "postings",
                columns: new[] { "account_id", "chart_of_accounts_id" },
                principalSchema: "gl",
                principalTable: "accounts",
                principalColumns: new[] { "id", "chart_of_accounts_id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_postings_journal_entries_journal_entry_id_chart_of_accounts~",
                schema: "gl",
                table: "postings",
                columns: new[] { "journal_entry_id", "chart_of_accounts_id" },
                principalSchema: "gl",
                principalTable: "journal_entries",
                principalColumns: new[] { "id", "chart_of_accounts_id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_accounting_periods_fiscal_periods_fiscal_period_id_fiscal_c~",
                schema: "gl",
                table: "accounting_periods");

            migrationBuilder.DropForeignKey(
                name: "FK_accounting_periods_ledgers_ledger_id_fiscal_calendar_id",
                schema: "gl",
                table: "accounting_periods");

            migrationBuilder.DropForeignKey(
                name: "FK_accounts_charts_of_accounts_chart_of_accounts_id",
                schema: "gl",
                table: "accounts");

            migrationBuilder.DropForeignKey(
                name: "FK_journal_entries_ledgers_ledger_id_chart_of_accounts_id",
                schema: "gl",
                table: "journal_entries");

            migrationBuilder.DropForeignKey(
                name: "FK_postings_accounts_account_id_chart_of_accounts_id",
                schema: "gl",
                table: "postings");

            migrationBuilder.DropForeignKey(
                name: "FK_postings_journal_entries_journal_entry_id_chart_of_accounts~",
                schema: "gl",
                table: "postings");

            migrationBuilder.DropTable(
                name: "fiscal_periods",
                schema: "gl");

            migrationBuilder.DropTable(
                name: "fiscal_years",
                schema: "gl");

            migrationBuilder.DropIndex(
                name: "IX_postings_account_id_chart_of_accounts_id",
                schema: "gl",
                table: "postings");

            migrationBuilder.DropIndex(
                name: "IX_postings_journal_entry_id_chart_of_accounts_id",
                schema: "gl",
                table: "postings");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_ledgers_id_chart_of_accounts_id",
                schema: "gl",
                table: "ledgers");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_ledgers_id_fiscal_calendar_id",
                schema: "gl",
                table: "ledgers");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_journal_entries_id_chart_of_accounts_id",
                schema: "gl",
                table: "journal_entries");

            migrationBuilder.DropIndex(
                name: "IX_journal_entries_ledger_id_chart_of_accounts_id",
                schema: "gl",
                table: "journal_entries");

            migrationBuilder.DropIndex(
                name: "IX_journal_entries_ledger_id_source_module_source_document_id",
                schema: "gl",
                table: "journal_entries");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_accounts_id_chart_of_accounts_id",
                schema: "gl",
                table: "accounts");

            migrationBuilder.DropIndex(
                name: "IX_accounts_chart_of_accounts_id_number",
                schema: "gl",
                table: "accounts");

            migrationBuilder.DropIndex(
                name: "IX_accounting_periods_fiscal_period_id_fiscal_calendar_id_year~",
                schema: "gl",
                table: "accounting_periods");

            migrationBuilder.DropIndex(
                name: "IX_accounting_periods_ledger_id_fiscal_calendar_id",
                schema: "gl",
                table: "accounting_periods");

            migrationBuilder.DropIndex(
                name: "IX_accounting_periods_ledger_id_year_month",
                schema: "gl",
                table: "accounting_periods");

            migrationBuilder.DropColumn(
                name: "chart_of_accounts_id",
                schema: "gl",
                table: "postings");

            migrationBuilder.DropColumn(
                name: "chart_of_accounts_id",
                schema: "gl",
                table: "journal_entries");

            migrationBuilder.DropColumn(
                name: "ledger_id",
                schema: "gl",
                table: "journal_entries");

            migrationBuilder.DropColumn(
                name: "chart_of_accounts_id",
                schema: "gl",
                table: "accounts");

            migrationBuilder.DropColumn(
                name: "fiscal_calendar_id",
                schema: "gl",
                table: "accounting_periods");

            migrationBuilder.DropColumn(
                name: "fiscal_period_id",
                schema: "gl",
                table: "accounting_periods");

            migrationBuilder.DropColumn(
                name: "ledger_id",
                schema: "gl",
                table: "accounting_periods");

            migrationBuilder.CreateIndex(
                name: "IX_postings_account_id",
                schema: "gl",
                table: "postings",
                column: "account_id");

            migrationBuilder.CreateIndex(
                name: "IX_journal_entries_source_module_source_document_id",
                schema: "gl",
                table: "journal_entries",
                columns: new[] { "source_module", "source_document_id" },
                unique: true,
                filter: "source_module IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_accounts_number",
                schema: "gl",
                table: "accounts",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_accounting_periods_year_month",
                schema: "gl",
                table: "accounting_periods",
                columns: new[] { "year", "month" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_postings_accounts_account_id",
                schema: "gl",
                table: "postings",
                column: "account_id",
                principalSchema: "gl",
                principalTable: "accounts",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_postings_journal_entries_journal_entry_id",
                schema: "gl",
                table: "postings",
                column: "journal_entry_id",
                principalSchema: "gl",
                principalTable: "journal_entries",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
