using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.GL
{
    /// <inheritdoc />
    public partial class LedgerBalanceProjection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ledger_account_balances",
                schema: "gl",
                columns: table => new
                {
                    ledger_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fiscal_period_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dimension_set_id = table.Column<Guid>(type: "uuid", nullable: false),
                    debit = table.Column<decimal>(type: "numeric(28,2)", precision: 28, scale: 2, nullable: false),
                    credit = table.Column<decimal>(type: "numeric(28,2)", precision: 28, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ledger_account_balances", x => new { x.ledger_id, x.fiscal_period_id, x.account_id, x.dimension_set_id });
                    table.ForeignKey(
                        name: "FK_ledger_account_balances_accounts_account_id",
                        column: x => x.account_id,
                        principalSchema: "gl",
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ledger_account_balances_dimension_sets_dimension_set_id",
                        column: x => x.dimension_set_id,
                        principalSchema: "gl",
                        principalTable: "dimension_sets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ledger_account_balances_fiscal_periods_fiscal_period_id",
                        column: x => x.fiscal_period_id,
                        principalSchema: "gl",
                        principalTable: "fiscal_periods",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ledger_account_balances_ledgers_ledger_id",
                        column: x => x.ledger_id,
                        principalSchema: "gl",
                        principalTable: "ledgers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ledger_account_balances_account_id",
                schema: "gl",
                table: "ledger_account_balances",
                column: "account_id");

            migrationBuilder.CreateIndex(
                name: "IX_ledger_account_balances_dimension_set_id",
                schema: "gl",
                table: "ledger_account_balances",
                column: "dimension_set_id");

            migrationBuilder.CreateIndex(
                name: "IX_ledger_account_balances_fiscal_period_id",
                schema: "gl",
                table: "ledger_account_balances",
                column: "fiscal_period_id");
            BalanceProjectionConstraints.Install(migrationBuilder);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DO $$ BEGIN RAISE EXCEPTION 'Projection downgrade requires separately reviewed deployment'; END $$;");
            migrationBuilder.DropTable(
                name: "ledger_account_balances",
                schema: "gl");
        }
    }
}
