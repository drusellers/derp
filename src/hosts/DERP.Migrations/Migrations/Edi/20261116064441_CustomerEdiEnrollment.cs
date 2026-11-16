using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Edi
{
    /// <inheritdoc />
    public partial class CustomerEdiEnrollment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_edi_partner_role",
                schema: "edi",
                table: "partners");

            migrationBuilder.AddColumn<Guid>(
                name: "customer_id",
                schema: "edi",
                table: "partners",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_partners_customer_id",
                schema: "edi",
                table: "partners",
                column: "customer_id",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_edi_partner_role",
                schema: "edi",
                table: "partners",
                sql: "(role = 'Vendor' AND vendor_id IS NOT NULL AND customer_id IS NULL) OR (role = 'Customer' AND customer_id IS NOT NULL AND vendor_id IS NULL) OR (role = 'Unlinked' AND vendor_id IS NULL AND customer_id IS NULL)");

            migrationBuilder.AddForeignKey(
                name: "FK_partners_customers_customer_id",
                schema: "edi",
                table: "partners",
                column: "customer_id",
                principalSchema: "customers",
                principalTable: "customers",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM edi.partners WHERE customer_id IS NOT NULL) THEN
                        RAISE EXCEPTION 'Customer EDI enrollments must be retained; downgrade refused.';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_partners_customers_customer_id",
                schema: "edi",
                table: "partners");

            migrationBuilder.DropIndex(
                name: "IX_partners_customer_id",
                schema: "edi",
                table: "partners");

            migrationBuilder.DropCheckConstraint(
                name: "ck_edi_partner_role",
                schema: "edi",
                table: "partners");

            migrationBuilder.DropColumn(
                name: "customer_id",
                schema: "edi",
                table: "partners");

            migrationBuilder.AddCheckConstraint(
                name: "ck_edi_partner_role",
                schema: "edi",
                table: "partners",
                sql: "(role = 'Vendor' AND vendor_id IS NOT NULL) OR (role = 'Unlinked' AND vendor_id IS NULL)");
        }
    }
}
