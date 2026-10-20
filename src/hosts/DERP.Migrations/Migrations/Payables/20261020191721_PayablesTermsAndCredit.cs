using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Payables
{
    /// <inheritdoc />
    public partial class PayablesTermsAndCredit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "due_date_overridden",
                schema: "payables",
                table: "invoices",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "payment_terms_json",
                schema: "payables",
                table: "invoices",
                type: "jsonb",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "financial_settings",
                schema: "payables",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    default_term_id = table.Column<Guid>(type: "uuid", nullable: false),
                    credit_limit = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_financial_settings", x => x.id);
                    table.CheckConstraint("ck_credit_limit", "credit_limit >= 0 AND credit_limit <> 'NaN'::numeric");
                    table.ForeignKey(
                        name: "FK_financial_settings_terms_default_term_id",
                        column: x => x.default_term_id,
                        principalSchema: "payment_terms",
                        principalTable: "terms",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_financial_settings_vendors_id",
                        column: x => x.id,
                        principalSchema: "vendors",
                        principalTable: "vendors",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "order_funding",
                schema: "payables",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    payment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    method = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_order_funding", x => x.id);
                    table.CheckConstraint("ck_funding_method", "btrim(method) <> ''");
                    table.ForeignKey(
                        name: "FK_order_funding_payments_payment_id",
                        column: x => x.payment_id,
                        principalSchema: "payables",
                        principalTable: "payments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_order_funding_purchase_orders_order_id",
                        column: x => x.order_id,
                        principalSchema: "purchasing",
                        principalTable: "purchase_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "order_terms",
                schema: "payables",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    terms_json = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_order_terms", x => x.id);
                    table.ForeignKey(
                        name: "FK_order_terms_purchase_orders_id",
                        column: x => x.id,
                        principalSchema: "purchasing",
                        principalTable: "purchase_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_financial_settings_default_term_id",
                schema: "payables",
                table: "financial_settings",
                column: "default_term_id");

            migrationBuilder.CreateIndex(
                name: "IX_order_funding_order_id",
                schema: "payables",
                table: "order_funding",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "IX_order_funding_payment_id",
                schema: "payables",
                table: "order_funding",
                column: "payment_id",
                unique: true);
            TradeCreditRetention.Install(migrationBuilder, "payables", "order_funding", "order_terms");
            TradeCreditRetention.DefaultSettings(migrationBuilder, "payables", "vendors", "vendors");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            TradeCreditRetention.RemoveDefaults(migrationBuilder, "payables", "vendors", "vendors");
            TradeCreditRetention.Remove(migrationBuilder, "payables", "order_funding", "order_terms");
            migrationBuilder.DropTable(
                name: "financial_settings",
                schema: "payables");

            migrationBuilder.DropTable(
                name: "order_funding",
                schema: "payables");

            migrationBuilder.DropTable(
                name: "order_terms",
                schema: "payables");

            migrationBuilder.DropColumn(
                name: "due_date_overridden",
                schema: "payables",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "payment_terms_json",
                schema: "payables",
                table: "invoices");
        }
    }
}
