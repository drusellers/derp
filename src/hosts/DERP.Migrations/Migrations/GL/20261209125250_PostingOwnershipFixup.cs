using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.GL
{
    /// <inheritdoc />
    public partial class PostingOwnershipFixup : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_postings_accounts_account_id_chart_of_accounts_id",
                schema: "gl",
                table: "postings");

            migrationBuilder.DropForeignKey(
                name: "FK_postings_journal_entries_journal_entry_id_chart_of_accounts~",
                schema: "gl",
                table: "postings");

            migrationBuilder.DropIndex(
                name: "IX_postings_account_id_chart_of_accounts_id",
                schema: "gl",
                table: "postings");

            migrationBuilder.DropIndex(
                name: "IX_postings_journal_entry_id_chart_of_accounts_id",
                schema: "gl",
                table: "postings");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_journal_entries_id_chart_of_accounts_id",
                schema: "gl",
                table: "journal_entries");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_accounts_id_chart_of_accounts_id",
                schema: "gl",
                table: "accounts");

            migrationBuilder.CreateIndex(
                name: "IX_postings_account_id",
                schema: "gl",
                table: "postings",
                column: "account_id");

            migrationBuilder.CreateIndex(
                name: "IX_journal_entries_id_chart_of_accounts_id",
                schema: "gl",
                table: "journal_entries",
                columns: new[] { "id", "chart_of_accounts_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_accounts_id_chart_of_accounts_id",
                schema: "gl",
                table: "accounts",
                columns: new[] { "id", "chart_of_accounts_id" },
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
            FinancialOwnershipConstraints.InstallBooks(migrationBuilder);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            FinancialOwnershipConstraints.RemoveBooks(migrationBuilder);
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
                name: "IX_journal_entries_id_chart_of_accounts_id",
                schema: "gl",
                table: "journal_entries");

            migrationBuilder.DropIndex(
                name: "IX_accounts_id_chart_of_accounts_id",
                schema: "gl",
                table: "accounts");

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
    }
}
