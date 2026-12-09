using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.GL
{
    /// <inheritdoc />
    public partial class LedgerFoundation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(FinancialBaselineGuard.Sql);
            migrationBuilder.CreateTable(
                name: "legal_entities",
                schema: "gl",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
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
                    table.PrimaryKey("PK_legal_entities", x => x.id);
                    table.CheckConstraint("ck_legal_entities_name", "btrim(name) <> ''");
                });

            migrationBuilder.CreateTable(
                name: "charts_of_accounts",
                schema: "gl",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    legal_entity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_charts_of_accounts", x => x.id);
                    table.UniqueConstraint("AK_charts_of_accounts_id_legal_entity_id", x => new { x.id, x.legal_entity_id });
                    table.CheckConstraint("ck_charts_name", "btrim(name) <> ''");
                    table.ForeignKey(
                        name: "FK_charts_of_accounts_legal_entities_legal_entity_id",
                        column: x => x.legal_entity_id,
                        principalSchema: "gl",
                        principalTable: "legal_entities",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "fiscal_calendars",
                schema: "gl",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    legal_entity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fiscal_calendars", x => x.id);
                    table.UniqueConstraint("AK_fiscal_calendars_id_legal_entity_id", x => new { x.id, x.legal_entity_id });
                    table.CheckConstraint("ck_fiscal_calendars_kind", "kind = 'CalendarMonths'");
                    table.CheckConstraint("ck_fiscal_calendars_name", "btrim(name) <> ''");
                    table.ForeignKey(
                        name: "FK_fiscal_calendars_legal_entities_legal_entity_id",
                        column: x => x.legal_entity_id,
                        principalSchema: "gl",
                        principalTable: "legal_entities",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ledgers",
                schema: "gl",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    legal_entity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    chart_of_accounts_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fiscal_calendar_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    functional_currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    accounting_basis = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    accounting_policy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    is_primary = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ledgers", x => x.id);
                    table.CheckConstraint("ck_ledgers_currency_basis", "functional_currency = 'USD' AND accounting_basis = 'Accrual'");
                    table.CheckConstraint("ck_ledgers_name", "btrim(name) <> '' AND btrim(accounting_policy) <> ''");
                    table.ForeignKey(
                        name: "FK_ledgers_charts_of_accounts_chart_of_accounts_id_legal_entit~",
                        columns: x => new { x.chart_of_accounts_id, x.legal_entity_id },
                        principalSchema: "gl",
                        principalTable: "charts_of_accounts",
                        principalColumns: new[] { "id", "legal_entity_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ledgers_fiscal_calendars_fiscal_calendar_id_legal_entity_id",
                        columns: x => new { x.fiscal_calendar_id, x.legal_entity_id },
                        principalSchema: "gl",
                        principalTable: "fiscal_calendars",
                        principalColumns: new[] { "id", "legal_entity_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ledgers_legal_entities_legal_entity_id",
                        column: x => x.legal_entity_id,
                        principalSchema: "gl",
                        principalTable: "legal_entities",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "financial_books_operations",
                schema: "gl",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    ledger_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request = table.Column<string>(type: "jsonb", nullable: false),
                    actor = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_financial_books_operations", x => x.id);
                    table.CheckConstraint("ck_financial_books_actor", "btrim(actor) <> ''");
                    table.ForeignKey(
                        name: "FK_financial_books_operations_ledgers_ledger_id",
                        column: x => x.ledger_id,
                        principalSchema: "gl",
                        principalTable: "ledgers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_charts_of_accounts_legal_entity_id",
                schema: "gl",
                table: "charts_of_accounts",
                column: "legal_entity_id");

            migrationBuilder.CreateIndex(
                name: "IX_financial_books_operations_ledger_id",
                schema: "gl",
                table: "financial_books_operations",
                column: "ledger_id");

            migrationBuilder.CreateIndex(
                name: "IX_fiscal_calendars_legal_entity_id",
                schema: "gl",
                table: "fiscal_calendars",
                column: "legal_entity_id");

            migrationBuilder.CreateIndex(
                name: "IX_ledgers_chart_of_accounts_id_legal_entity_id",
                schema: "gl",
                table: "ledgers",
                columns: new[] { "chart_of_accounts_id", "legal_entity_id" });

            migrationBuilder.CreateIndex(
                name: "IX_ledgers_fiscal_calendar_id_legal_entity_id",
                schema: "gl",
                table: "ledgers",
                columns: new[] { "fiscal_calendar_id", "legal_entity_id" });

            migrationBuilder.CreateIndex(
                name: "IX_ledgers_legal_entity_id",
                schema: "gl",
                table: "ledgers",
                column: "legal_entity_id",
                unique: true,
                filter: "is_primary");

            migrationBuilder.CreateIndex(
                name: "IX_legal_entities_is_active",
                schema: "gl",
                table: "legal_entities",
                column: "is_active",
                unique: true,
                filter: "is_active");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM gl.legal_entities) THEN
                        RAISE EXCEPTION 'Financial book definitions are retained; populated downgrade is unsupported.';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropTable(
                name: "financial_books_operations",
                schema: "gl");

            migrationBuilder.DropTable(
                name: "ledgers",
                schema: "gl");

            migrationBuilder.DropTable(
                name: "charts_of_accounts",
                schema: "gl");

            migrationBuilder.DropTable(
                name: "fiscal_calendars",
                schema: "gl");

            migrationBuilder.DropTable(
                name: "legal_entities",
                schema: "gl");
        }
    }
}
