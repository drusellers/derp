using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Payables
{
    /// <inheritdoc />
    public partial class StandaloneExpenseBills : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "purchase_order_id",
                schema: "payables",
                table: "invoices",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<int>(
                name: "kind",
                schema: "payables",
                table: "invoices",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "expense_invoice_lines",
                schema: "payables",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_number = table.Column<int>(type: "integer", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_expense_invoice_lines", x => x.id);
                    table.CheckConstraint("ck_expense_invoice_lines_description", "btrim(description) <> ''");
                    table.CheckConstraint("ck_expense_invoice_lines_values", "line_number > 0 AND line_number <= 100 AND amount > 0 AND amount <> 'NaN'::numeric");
                    table.ForeignKey(
                        name: "FK_expense_invoice_lines_accounts_account_id",
                        column: x => x.account_id,
                        principalSchema: "gl",
                        principalTable: "accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_expense_invoice_lines_invoices_invoice_id",
                        column: x => x.invoice_id,
                        principalSchema: "payables",
                        principalTable: "invoices",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_invoices_kind",
                schema: "payables",
                table: "invoices",
                sql: "(kind = 0 AND purchase_order_id IS NOT NULL) OR (kind = 1 AND purchase_order_id IS NULL AND freight_amount = 0 AND tax_amount = 0)");

            migrationBuilder.CreateIndex(
                name: "IX_expense_invoice_lines_account_id",
                schema: "payables",
                table: "expense_invoice_lines",
                column: "account_id");

            migrationBuilder.CreateIndex(
                name: "IX_expense_invoice_lines_invoice_id_line_number",
                schema: "payables",
                table: "expense_invoice_lines",
                columns: new[] { "invoice_id", "line_number" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM payables.invoices WHERE kind = 1)
                        OR EXISTS (SELECT 1 FROM payables.expense_invoice_lines) THEN
                        RAISE EXCEPTION 'Cannot downgrade: standalone expense bills must be retained.';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropTable(
                name: "expense_invoice_lines",
                schema: "payables");

            migrationBuilder.DropCheckConstraint(
                name: "ck_invoices_kind",
                schema: "payables",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "kind",
                schema: "payables",
                table: "invoices");

            migrationBuilder.AlterColumn<Guid>(
                name: "purchase_order_id",
                schema: "payables",
                table: "invoices",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
