using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace DERP.Migrations.Migrations.GL
{
    /// <inheritdoc />
    public partial class AccountingPeriods : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "accounting_periods",
                schema: "gl",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    year = table.Column<int>(type: "integer", nullable: false),
                    month = table.Column<int>(type: "integer", nullable: false),
                    start_date = table.Column<DateOnly>(type: "date", nullable: false),
                    end_date = table.Column<DateOnly>(type: "date", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_accounting_periods", x => x.id);
                    table.CheckConstraint("ck_accounting_periods_calendar", "year BETWEEN 1 AND 9999 AND month BETWEEN 1 AND 12 AND (start_date = make_date(year, month, 1) OR (year = 1 AND month = 1 AND start_date = '-infinity'::date)) AND (end_date = (make_date(year, month, 1) + interval '1 month - 1 day')::date OR (year = 9999 AND month = 12 AND end_date = 'infinity'::date))");
                    table.CheckConstraint("ck_accounting_periods_status", "status IN ('Open', 'Closed')");
                });

            migrationBuilder.CreateTable(
                name: "period_operations",
                schema: "gl",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    year = table.Column<int>(type: "integer", nullable: false),
                    period_id = table.Column<Guid>(type: "uuid", nullable: true),
                    operation = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    request = table.Column<string>(type: "jsonb", nullable: false),
                    actor = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    before = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    after = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    resulting_version = table.Column<Guid>(type: "uuid", nullable: true),
                    evaluation = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_period_operations", x => x.id);
                    table.CheckConstraint("ck_period_operations_transition", "(operation = 'CreateYear' AND period_id IS NULL AND before IS NULL AND after = 'Open' AND resulting_version IS NULL) OR (operation = 'ClosePeriod' AND period_id IS NOT NULL AND before IS NOT NULL AND before = 'Open' AND after = 'Closed' AND resulting_version IS NOT NULL) OR (operation = 'ReopenPeriod' AND period_id IS NOT NULL AND before IS NOT NULL AND before = 'Closed' AND after = 'Open' AND resulting_version IS NOT NULL)");
                    table.CheckConstraint("ck_period_operations_values", "year BETWEEN 1 AND 9999 AND btrim(actor) <> '' AND btrim(reason) <> ''");
                    table.ForeignKey(
                        name: "FK_period_operations_accounting_periods_period_id",
                        column: x => x.period_id,
                        principalSchema: "gl",
                        principalTable: "accounting_periods",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_accounting_periods_year_month",
                schema: "gl",
                table: "accounting_periods",
                columns: new[] { "year", "month" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_period_operations_period_id",
                schema: "gl",
                table: "period_operations",
                column: "period_id");

            migrationBuilder.CreateIndex(
                name: "IX_period_operations_sequence",
                schema: "gl",
                table: "period_operations",
                column: "sequence",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_period_operations_year_sequence",
                schema: "gl",
                table: "period_operations",
                columns: new[] { "year", "sequence" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "period_operations",
                schema: "gl");

            migrationBuilder.DropTable(
                name: "accounting_periods",
                schema: "gl");
        }
    }
}
