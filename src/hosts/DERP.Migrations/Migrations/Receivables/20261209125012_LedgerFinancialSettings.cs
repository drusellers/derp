using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Receivables
{
    /// <inheritdoc />
    public partial class LedgerFinancialSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ledger_id",
                schema: "receivables",
                table: "financial_settings",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            // Only an already configured, unambiguous primary ledger can own settings.
            // The deployment preflight still refuses populated pre-foundation databases.
            migrationBuilder.Sql("UPDATE receivables.financial_settings SET ledger_id = (SELECT id FROM gl.ledgers WHERE is_primary);");
            migrationBuilder.CreateIndex(
                name: "IX_financial_settings_ledger_id",
                schema: "receivables",
                table: "financial_settings",
                column: "ledger_id");

            migrationBuilder.AddForeignKey(
                name: "FK_financial_settings_ledgers_ledger_id",
                schema: "receivables",
                table: "financial_settings",
                column: "ledger_id",
                principalSchema: "gl",
                principalTable: "ledgers",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
            FinancialOwnershipConstraints.InstallSettings(migrationBuilder, "receivables");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            FinancialOwnershipConstraints.RemoveSettings(migrationBuilder, "receivables");
            migrationBuilder.DropForeignKey(
                name: "FK_financial_settings_ledgers_ledger_id",
                schema: "receivables",
                table: "financial_settings");

            migrationBuilder.DropIndex(
                name: "IX_financial_settings_ledger_id",
                schema: "receivables",
                table: "financial_settings");

            migrationBuilder.DropColumn(
                name: "ledger_id",
                schema: "receivables",
                table: "financial_settings");
        }
    }
}
