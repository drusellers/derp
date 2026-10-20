using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Customers
{
    /// <inheritdoc />
    public partial class CustomerSearch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_customers_search",
                schema: "customers",
                table: "customers",
                column: "id")
                .Annotation("ParadeDB:IndexFields", new[] { "id", "(customer_number::pdb.simple)", "(name::pdb.simple)", "(contact_name::pdb.simple)", "(email::pdb.simple)", "(phone::pdb.simple)", "is_active" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_customers_search",
                schema: "customers",
                table: "customers");

        }
    }
}
