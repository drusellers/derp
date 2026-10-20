using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.PaymentTerms
{
    /// <inheritdoc />
    public partial class SharedPaymentTerms : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "payment_terms");

            migrationBuilder.CreateTable(
                name: "terms",
                schema: "payment_terms",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    days = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_terms", x => x.id);
                    table.CheckConstraint("ck_payment_term_values", "kind IN (0,1) AND days BETWEEN 0 AND 3650 AND (kind <> 0 OR days = 0) AND btrim(code) <> '' AND btrim(description) <> ''");
                });

            migrationBuilder.InsertData(
                schema: "payment_terms",
                table: "terms",
                columns: new[] { "id", "code", "created_at", "created_by", "days", "description", "kind", "modified_at", "modified_by", "version" },
                values: new object[] { new Guid("766d9017-5d47-4fa5-86df-52acf62b2c00"), "PREPAY", new DateTimeOffset(new DateTime(2026, 10, 20, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "payment-terms-bootstrap", 0, "Payment before fulfillment", 0, null, null, new Guid("766d9017-5d47-4fa5-86df-52acf62b2c01") });

            migrationBuilder.CreateIndex(
                name: "IX_terms_code",
                schema: "payment_terms",
                table: "terms",
                column: "code",
                unique: true);
            TradeCreditRetention.Install(migrationBuilder, "payment_terms", "terms");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            TradeCreditRetention.Remove(migrationBuilder, "payment_terms", "terms");
            migrationBuilder.DropTable(
                name: "terms",
                schema: "payment_terms");
        }
    }
}
