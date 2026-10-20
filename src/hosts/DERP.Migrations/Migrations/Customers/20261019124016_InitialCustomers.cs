using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Customers
{
    /// <inheritdoc />
    public partial class InitialCustomers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "customers");

            migrationBuilder.CreateSequence(
                name: "customer_number_seq",
                schema: "customers");

            migrationBuilder.CreateTable(
                name: "customers",
                schema: "customers",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_number = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false, defaultValueSql: "replace(format('%6s', nextval('customers.customer_number_seq')), ' ', '0')"),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    contact_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    email = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: true),
                    phone = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_customers", x => x.id);
                    table.CheckConstraint("ck_customers_contact_name", "contact_name IS NULL OR btrim(contact_name) <> ''");
                    table.CheckConstraint("ck_customers_email", "email IS NULL OR btrim(email) <> ''");
                    table.CheckConstraint("ck_customers_name", "btrim(name) <> ''");
                    table.CheckConstraint("ck_customers_number", "customer_number ~ '^[A-Z0-9][A-Z0-9._-]{0,49}$'");
                    table.CheckConstraint("ck_customers_phone", "phone IS NULL OR btrim(phone) <> ''");
                });

            migrationBuilder.CreateIndex(
                name: "ux_customers_number",
                schema: "customers",
                table: "customers",
                column: "customer_number",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "customers",
                schema: "customers");

            migrationBuilder.DropSequence(
                name: "customer_number_seq",
                schema: "customers");
        }
    }
}
