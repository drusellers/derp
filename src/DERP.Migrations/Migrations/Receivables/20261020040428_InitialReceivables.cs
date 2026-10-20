using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Receivables
{
    /// <inheritdoc />
    public partial class InitialReceivables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "receivables");

            migrationBuilder.CreateSequence(
                name: "invoice_number_seq",
                schema: "receivables");

            migrationBuilder.CreateSequence(
                name: "receipt_number_seq",
                schema: "receivables");

            migrationBuilder.CreateTable(
                name: "invoices",
                schema: "receivables",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, defaultValueSql: "replace(format('%6s', nextval('receivables.invoice_number_seq')), ' ', '0')"),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    sales_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_date = table.Column<DateOnly>(type: "date", nullable: false),
                    due_date = table.Column<DateOnly>(type: "date", nullable: false),
                    total = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    accounting_date = table.Column<DateOnly>(type: "date", nullable: true),
                    journal_entry_id = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.PrimaryKey("PK_invoices", x => x.id);
                    table.CheckConstraint("ck_invoice_number_seq_number", "btrim(number) <> ''");
                    table.CheckConstraint("ck_invoices_dates", "due_date >= invoice_date");
                    table.CheckConstraint("ck_invoices_name", "btrim(customer_name) <> ''");
                    table.CheckConstraint("ck_invoices_posting", "(status = 0 AND journal_entry_id IS NULL AND accounting_date IS NULL AND posted_at IS NULL AND posted_by IS NULL)\nOR (status = 1 AND journal_entry_id IS NOT NULL AND accounting_date IS NOT NULL AND posted_at IS NOT NULL AND btrim(posted_by) <> '' AND posted_by IS NOT NULL)");
                    table.CheckConstraint("ck_invoices_total", "total >= 0 AND total <> 'NaN'::numeric AND (status = 0 OR total > 0)");
                    table.ForeignKey(
                        name: "FK_invoices_customers_customer_id",
                        column: x => x.customer_id,
                        principalSchema: "customers",
                        principalTable: "customers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_invoices_journal_entries_journal_entry_id",
                        column: x => x.journal_entry_id,
                        principalSchema: "gl",
                        principalTable: "journal_entries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_invoices_sales_orders_sales_order_id",
                        column: x => x.sales_order_id,
                        principalSchema: "sales",
                        principalTable: "sales_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "receipts",
                schema: "receivables",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, defaultValueSql: "replace(format('%6s', nextval('receivables.receipt_number_seq')), ' ', '0')"),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    receipt_date = table.Column<DateOnly>(type: "date", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    reference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    accounting_date = table.Column<DateOnly>(type: "date", nullable: true),
                    journal_entry_id = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.PrimaryKey("PK_receipts", x => x.id);
                    table.CheckConstraint("ck_receipt_number_seq_number", "btrim(number) <> ''");
                    table.CheckConstraint("ck_receipts_amount", "amount > 0 AND amount <> 'NaN'::numeric");
                    table.CheckConstraint("ck_receipts_posting", "(status = 0 AND journal_entry_id IS NULL AND accounting_date IS NULL AND posted_at IS NULL AND posted_by IS NULL)\nOR (status = 1 AND journal_entry_id IS NOT NULL AND accounting_date IS NOT NULL AND posted_at IS NOT NULL AND btrim(posted_by) <> '' AND posted_by IS NOT NULL)");
                    table.CheckConstraint("ck_receipts_reference", "btrim(reference) <> ''");
                    table.ForeignKey(
                        name: "FK_receipts_customers_customer_id",
                        column: x => x.customer_id,
                        principalSchema: "customers",
                        principalTable: "customers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_receipts_journal_entries_journal_entry_id",
                        column: x => x.journal_entry_id,
                        principalSchema: "gl",
                        principalTable: "journal_entries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "invoice_lines",
                schema: "receivables",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_number = table.Column<int>(type: "integer", nullable: false),
                    sales_order_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_invoice_lines", x => x.id);
                    table.CheckConstraint("ck_invoice_lines_description", "btrim(description) <> ''");
                    table.CheckConstraint("ck_invoice_lines_values", "line_number > 0 AND quantity > 0 AND quantity <> 'NaN'::numeric AND unit_price >= 0 AND unit_price <> 'NaN'::numeric AND amount >= 0 AND amount <> 'NaN'::numeric AND amount = round(quantity * unit_price, 2)");
                    table.ForeignKey(
                        name: "FK_invoice_lines_invoices_invoice_id",
                        column: x => x.invoice_id,
                        principalSchema: "receivables",
                        principalTable: "invoices",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_invoice_lines_items_item_id",
                        column: x => x.item_id,
                        principalSchema: "inventory",
                        principalTable: "items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_invoice_lines_sales_order_lines_sales_order_line_id",
                        column: x => x.sales_order_line_id,
                        principalSchema: "sales",
                        principalTable: "sales_order_lines",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "receipt_applications",
                schema: "receivables",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    receipt_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    application_date = table.Column<DateOnly>(type: "date", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_receipt_applications", x => x.id);
                    table.CheckConstraint("ck_applications_amount", "amount > 0 AND amount <> 'NaN'::numeric");
                    table.ForeignKey(
                        name: "FK_receipt_applications_invoices_invoice_id",
                        column: x => x.invoice_id,
                        principalSchema: "receivables",
                        principalTable: "invoices",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_receipt_applications_receipts_receipt_id",
                        column: x => x.receipt_id,
                        principalSchema: "receivables",
                        principalTable: "receipts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_invoice_lines_invoice_id_line_number",
                schema: "receivables",
                table: "invoice_lines",
                columns: new[] { "invoice_id", "line_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_invoice_lines_invoice_id_sales_order_line_id",
                schema: "receivables",
                table: "invoice_lines",
                columns: new[] { "invoice_id", "sales_order_line_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_invoice_lines_item_id",
                schema: "receivables",
                table: "invoice_lines",
                column: "item_id");

            migrationBuilder.CreateIndex(
                name: "IX_invoice_lines_sales_order_line_id",
                schema: "receivables",
                table: "invoice_lines",
                column: "sales_order_line_id");

            migrationBuilder.CreateIndex(
                name: "IX_invoices_customer_id",
                schema: "receivables",
                table: "invoices",
                column: "customer_id");

            migrationBuilder.CreateIndex(
                name: "IX_invoices_journal_entry_id",
                schema: "receivables",
                table: "invoices",
                column: "journal_entry_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_invoices_number",
                schema: "receivables",
                table: "invoices",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_invoices_sales_order_id",
                schema: "receivables",
                table: "invoices",
                column: "sales_order_id");

            migrationBuilder.CreateIndex(
                name: "IX_receipt_applications_invoice_id",
                schema: "receivables",
                table: "receipt_applications",
                column: "invoice_id");

            migrationBuilder.CreateIndex(
                name: "IX_receipt_applications_receipt_id",
                schema: "receivables",
                table: "receipt_applications",
                column: "receipt_id");

            migrationBuilder.CreateIndex(
                name: "IX_receipts_customer_id",
                schema: "receivables",
                table: "receipts",
                column: "customer_id");

            migrationBuilder.CreateIndex(
                name: "IX_receipts_journal_entry_id",
                schema: "receivables",
                table: "receipts",
                column: "journal_entry_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_receipts_number",
                schema: "receivables",
                table: "receipts",
                column: "number",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "invoice_lines",
                schema: "receivables");

            migrationBuilder.DropTable(
                name: "receipt_applications",
                schema: "receivables");

            migrationBuilder.DropTable(
                name: "invoices",
                schema: "receivables");

            migrationBuilder.DropTable(
                name: "receipts",
                schema: "receivables");

            migrationBuilder.DropSequence(
                name: "invoice_number_seq",
                schema: "receivables");

            migrationBuilder.DropSequence(
                name: "receipt_number_seq",
                schema: "receivables");
        }
    }
}
