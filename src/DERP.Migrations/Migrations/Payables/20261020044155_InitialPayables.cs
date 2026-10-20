using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Payables
{
    /// <inheritdoc />
    public partial class InitialPayables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "payables");

            migrationBuilder.CreateSequence(
                name: "invoice_number_seq",
                schema: "payables");

            migrationBuilder.CreateSequence(
                name: "operation_seq",
                schema: "payables");

            migrationBuilder.CreateSequence(
                name: "payment_number_seq",
                schema: "payables");

            migrationBuilder.CreateTable(
                name: "invoices",
                schema: "payables",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, defaultValueSql: "replace(format('%6s', nextval('payables.invoice_number_seq')), ' ', '0')"),
                    vendor_invoice_number = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    vendor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    vendor_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    purchase_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_date = table.Column<DateOnly>(type: "date", nullable: false),
                    due_date = table.Column<DateOnly>(type: "date", nullable: false),
                    total = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    accounting_date = table.Column<DateOnly>(type: "date", nullable: true),
                    journal_entry_id = table.Column<Guid>(type: "uuid", nullable: true),
                    posted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    posted_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    cancelled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancelled_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    cancellation_reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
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
                    table.CheckConstraint("ck_invoices_cancellation", "(status = 2 AND cancelled_at IS NOT NULL AND cancelled_by IS NOT NULL AND btrim(cancelled_by) <> '' AND cancellation_reason IS NOT NULL AND btrim(cancellation_reason) <> '')\nOR (status <> 2 AND cancelled_at IS NULL AND cancelled_by IS NULL AND cancellation_reason IS NULL)");
                    table.CheckConstraint("ck_invoices_dates", "due_date >= invoice_date");
                    table.CheckConstraint("ck_invoices_external_number", "btrim(vendor_invoice_number) <> ''");
                    table.CheckConstraint("ck_invoices_name", "btrim(vendor_name) <> ''");
                    table.CheckConstraint("ck_invoices_posting", "(status IN (0, 2) AND journal_entry_id IS NULL AND accounting_date IS NULL AND posted_at IS NULL AND posted_by IS NULL)\nOR (status = 1 AND journal_entry_id IS NOT NULL AND accounting_date IS NOT NULL AND posted_at IS NOT NULL AND btrim(posted_by) <> '' AND posted_by IS NOT NULL)");
                    table.CheckConstraint("ck_invoices_total", "total >= 0 AND total <> 'NaN'::numeric AND (status <> 1 OR total > 0)");
                    table.ForeignKey(
                        name: "FK_invoices_journal_entries_journal_entry_id",
                        column: x => x.journal_entry_id,
                        principalSchema: "gl",
                        principalTable: "journal_entries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_invoices_purchase_orders_purchase_order_id",
                        column: x => x.purchase_order_id,
                        principalSchema: "purchasing",
                        principalTable: "purchase_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_invoices_vendors_vendor_id",
                        column: x => x.vendor_id,
                        principalSchema: "vendors",
                        principalTable: "vendors",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "operations",
                schema: "payables",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('payables.operation_seq')"),
                    resource_id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation = table.Column<string>(type: "text", nullable: false),
                    request = table.Column<string>(type: "text", nullable: false),
                    actor = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    definition_version = table.Column<int>(type: "integer", nullable: false),
                    trace_json = table.Column<string>(type: "jsonb", nullable: false),
                    evidence_json = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_operations", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "payments",
                schema: "payables",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, defaultValueSql: "replace(format('%6s', nextval('payables.payment_number_seq')), ' ', '0')"),
                    vendor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    payment_date = table.Column<DateOnly>(type: "date", nullable: false),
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
                    table.PrimaryKey("PK_payments", x => x.id);
                    table.CheckConstraint("ck_payment_number_seq_number", "btrim(number) <> ''");
                    table.CheckConstraint("ck_payments_amount", "amount > 0 AND amount <> 'NaN'::numeric");
                    table.CheckConstraint("ck_payments_posting", "(status = 0 AND journal_entry_id IS NULL AND accounting_date IS NULL AND posted_at IS NULL AND posted_by IS NULL)\nOR (status = 1 AND journal_entry_id IS NOT NULL AND accounting_date IS NOT NULL AND posted_at IS NOT NULL AND btrim(posted_by) <> '' AND posted_by IS NOT NULL)");
                    table.CheckConstraint("ck_payments_reference", "btrim(reference) <> ''");
                    table.ForeignKey(
                        name: "FK_payments_journal_entries_journal_entry_id",
                        column: x => x.journal_entry_id,
                        principalSchema: "gl",
                        principalTable: "journal_entries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_payments_vendors_vendor_id",
                        column: x => x.vendor_id,
                        principalSchema: "vendors",
                        principalTable: "vendors",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "invoice_lines",
                schema: "payables",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_number = table.Column<int>(type: "integer", nullable: false),
                    purchase_receipt_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_order_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    unit_cost = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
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
                    table.CheckConstraint("ck_invoice_lines_values", "line_number > 0 AND quantity > 0 AND quantity <> 'NaN'::numeric AND unit_cost >= 0 AND unit_cost <> 'NaN'::numeric AND amount >= 0 AND amount <> 'NaN'::numeric");
                    table.ForeignKey(
                        name: "FK_invoice_lines_invoices_invoice_id",
                        column: x => x.invoice_id,
                        principalSchema: "payables",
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
                        name: "FK_invoice_lines_purchase_order_lines_purchase_order_line_id",
                        column: x => x.purchase_order_line_id,
                        principalSchema: "purchasing",
                        principalTable: "purchase_order_lines",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_invoice_lines_purchase_receipt_lines_purchase_receipt_line_~",
                        column: x => x.purchase_receipt_line_id,
                        principalSchema: "purchasing",
                        principalTable: "purchase_receipt_lines",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "payment_applications",
                schema: "payables",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    payment_id = table.Column<Guid>(type: "uuid", nullable: false),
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
                    table.PrimaryKey("PK_payment_applications", x => x.id);
                    table.CheckConstraint("ck_applications_amount", "amount > 0 AND amount <> 'NaN'::numeric");
                    table.ForeignKey(
                        name: "FK_payment_applications_invoices_invoice_id",
                        column: x => x.invoice_id,
                        principalSchema: "payables",
                        principalTable: "invoices",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_payment_applications_payments_payment_id",
                        column: x => x.payment_id,
                        principalSchema: "payables",
                        principalTable: "payments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_invoice_lines_invoice_id_line_number",
                schema: "payables",
                table: "invoice_lines",
                columns: new[] { "invoice_id", "line_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_invoice_lines_invoice_id_purchase_receipt_line_id",
                schema: "payables",
                table: "invoice_lines",
                columns: new[] { "invoice_id", "purchase_receipt_line_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_invoice_lines_item_id",
                schema: "payables",
                table: "invoice_lines",
                column: "item_id");

            migrationBuilder.CreateIndex(
                name: "IX_invoice_lines_purchase_order_line_id",
                schema: "payables",
                table: "invoice_lines",
                column: "purchase_order_line_id");

            migrationBuilder.CreateIndex(
                name: "IX_invoice_lines_purchase_receipt_line_id",
                schema: "payables",
                table: "invoice_lines",
                column: "purchase_receipt_line_id");

            migrationBuilder.CreateIndex(
                name: "IX_invoices_journal_entry_id",
                schema: "payables",
                table: "invoices",
                column: "journal_entry_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_invoices_number",
                schema: "payables",
                table: "invoices",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_invoices_purchase_order_id",
                schema: "payables",
                table: "invoices",
                column: "purchase_order_id");

            migrationBuilder.CreateIndex(
                name: "IX_invoices_vendor_id_vendor_invoice_number",
                schema: "payables",
                table: "invoices",
                columns: new[] { "vendor_id", "vendor_invoice_number" },
                unique: true,
                filter: "status <> 2");

            migrationBuilder.CreateIndex(
                name: "IX_operations_sequence",
                schema: "payables",
                table: "operations",
                column: "sequence",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_payment_applications_invoice_id",
                schema: "payables",
                table: "payment_applications",
                column: "invoice_id");

            migrationBuilder.CreateIndex(
                name: "IX_payment_applications_payment_id",
                schema: "payables",
                table: "payment_applications",
                column: "payment_id");

            migrationBuilder.CreateIndex(
                name: "IX_payments_journal_entry_id",
                schema: "payables",
                table: "payments",
                column: "journal_entry_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_payments_number",
                schema: "payables",
                table: "payments",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_payments_vendor_id",
                schema: "payables",
                table: "payments",
                column: "vendor_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "invoice_lines",
                schema: "payables");

            migrationBuilder.DropTable(
                name: "operations",
                schema: "payables");

            migrationBuilder.DropTable(
                name: "payment_applications",
                schema: "payables");

            migrationBuilder.DropTable(
                name: "invoices",
                schema: "payables");

            migrationBuilder.DropTable(
                name: "payments",
                schema: "payables");

            migrationBuilder.DropSequence(
                name: "invoice_number_seq",
                schema: "payables");

            migrationBuilder.DropSequence(
                name: "operation_seq",
                schema: "payables");

            migrationBuilder.DropSequence(
                name: "payment_number_seq",
                schema: "payables");
        }
    }
}
