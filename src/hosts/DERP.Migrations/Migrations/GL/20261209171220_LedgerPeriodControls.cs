using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.GL
{
    /// <inheritdoc />
    public partial class LedgerPeriodControls : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_period_operations_transition",
                schema: "gl",
                table: "period_operations");

            migrationBuilder.DropCheckConstraint(
                name: "ck_accounting_periods_status",
                schema: "gl",
                table: "accounting_periods");

            migrationBuilder.AddColumn<string>(
                name: "posting_intent",
                schema: "gl",
                table: "journal_entries",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Standard");

            migrationBuilder.AddCheckConstraint(
                name: "ck_period_operations_transition",
                schema: "gl",
                table: "period_operations",
                sql: "(operation = 'CreateYear' AND period_id IS NULL AND before IS NULL AND after IN ('Open', 'Future') AND resulting_version IS NULL) OR (period_id IS NOT NULL AND resulting_version IS NOT NULL AND before IS NOT NULL AND ((operation = 'OpenPeriod' AND before IN ('Future', 'Restricted') AND after = 'Open') OR (operation = 'RestrictPeriod' AND before = 'Open' AND after = 'Restricted') OR (operation = 'ClosePeriod' AND before IN ('Open', 'Restricted') AND after = 'Closed') OR (operation = 'ReopenPeriod' AND before = 'Closed' AND after = 'Open') OR (operation = 'PermanentlyClosePeriod' AND before = 'Closed' AND after = 'PermanentlyClosed')))");

            migrationBuilder.AddCheckConstraint(
                name: "ck_journal_posting_intent",
                schema: "gl",
                table: "journal_entries",
                sql: "posting_intent IN ('Standard', 'Adjustment')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_accounting_periods_status",
                schema: "gl",
                table: "accounting_periods",
                sql: "status IN ('Future', 'Open', 'Restricted', 'Closed', 'PermanentlyClosed')");

            migrationBuilder.DropCheckConstraint("ck_journal_operations_verb", "journal_operations", "gl");
            migrationBuilder.AddCheckConstraint("ck_journal_operations_verb", "journal_operations", "operation IN ('Create','CreateAdjustment','Append','Validate','Post','Cancel','Reverse')", "gl");
            PeriodControlConstraints.Install(migrationBuilder);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            PeriodControlConstraints.Remove(migrationBuilder);
            migrationBuilder.DropCheckConstraint("ck_journal_operations_verb", "journal_operations", "gl");
            migrationBuilder.AddCheckConstraint("ck_journal_operations_verb", "journal_operations", "operation IN ('Create','Append','Validate','Post','Cancel','Reverse')", "gl");
            migrationBuilder.DropCheckConstraint(
                name: "ck_period_operations_transition",
                schema: "gl",
                table: "period_operations");

            migrationBuilder.DropCheckConstraint(
                name: "ck_journal_posting_intent",
                schema: "gl",
                table: "journal_entries");

            migrationBuilder.DropCheckConstraint(
                name: "ck_accounting_periods_status",
                schema: "gl",
                table: "accounting_periods");

            migrationBuilder.DropColumn(
                name: "posting_intent",
                schema: "gl",
                table: "journal_entries");

            migrationBuilder.AddCheckConstraint(
                name: "ck_period_operations_transition",
                schema: "gl",
                table: "period_operations",
                sql: "(operation = 'CreateYear' AND period_id IS NULL AND before IS NULL AND after = 'Open' AND resulting_version IS NULL) OR (operation = 'ClosePeriod' AND period_id IS NOT NULL AND before IS NOT NULL AND before = 'Open' AND after = 'Closed' AND resulting_version IS NOT NULL) OR (operation = 'ReopenPeriod' AND period_id IS NOT NULL AND before IS NOT NULL AND before = 'Closed' AND after = 'Open' AND resulting_version IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_accounting_periods_status",
                schema: "gl",
                table: "accounting_periods",
                sql: "status IN ('Open', 'Closed')");
        }
    }
}
