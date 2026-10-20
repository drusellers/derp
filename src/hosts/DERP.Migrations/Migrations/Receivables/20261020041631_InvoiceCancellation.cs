using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Receivables
{
    /// <inheritdoc />
    public partial class InvoiceCancellation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint("ck_invoices_total", "invoices", "receivables");
            migrationBuilder.AddCheckConstraint("ck_invoices_total", "invoices",
                "total >= 0 AND total <> 'NaN'::numeric AND (status <> 1 OR total > 0)", "receivables");
            migrationBuilder.DropCheckConstraint(
                name: "ck_invoices_posting",
                schema: "receivables",
                table: "invoices");

            migrationBuilder.AddColumn<string>(
                name: "cancellation_reason",
                schema: "receivables",
                table: "invoices",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "cancelled_at",
                schema: "receivables",
                table: "invoices",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "cancelled_by",
                schema: "receivables",
                table: "invoices",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_invoices_cancellation",
                schema: "receivables",
                table: "invoices",
                sql: "(status = 2 AND cancelled_at IS NOT NULL AND cancelled_by IS NOT NULL AND btrim(cancelled_by) <> '' AND cancellation_reason IS NOT NULL AND btrim(cancellation_reason) <> '')\nOR (status <> 2 AND cancelled_at IS NULL AND cancelled_by IS NULL AND cancellation_reason IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_invoices_posting",
                schema: "receivables",
                table: "invoices",
                sql: "(status IN (0, 2) AND journal_entry_id IS NULL AND accounting_date IS NULL AND posted_at IS NULL AND posted_by IS NULL)\nOR (status = 1 AND journal_entry_id IS NOT NULL AND accounting_date IS NOT NULL AND posted_at IS NOT NULL AND btrim(posted_by) <> '' AND posted_by IS NOT NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint("ck_invoices_total", "invoices", "receivables");
            migrationBuilder.AddCheckConstraint("ck_invoices_total", "invoices",
                "total >= 0 AND total <> 'NaN'::numeric AND (status = 0 OR total > 0)", "receivables");
            migrationBuilder.DropCheckConstraint(
                name: "ck_invoices_cancellation",
                schema: "receivables",
                table: "invoices");

            migrationBuilder.DropCheckConstraint(
                name: "ck_invoices_posting",
                schema: "receivables",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "cancellation_reason",
                schema: "receivables",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "cancelled_at",
                schema: "receivables",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "cancelled_by",
                schema: "receivables",
                table: "invoices");

            migrationBuilder.AddCheckConstraint(
                name: "ck_invoices_posting",
                schema: "receivables",
                table: "invoices",
                sql: "(status = 0 AND journal_entry_id IS NULL AND accounting_date IS NULL AND posted_at IS NULL AND posted_by IS NULL)\nOR (status = 1 AND journal_entry_id IS NOT NULL AND accounting_date IS NOT NULL AND posted_at IS NOT NULL AND btrim(posted_by) <> '' AND posted_by IS NOT NULL)");
        }
    }
}
