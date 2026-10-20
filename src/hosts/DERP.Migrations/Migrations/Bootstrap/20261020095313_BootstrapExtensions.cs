using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Bootstrap
{
    /// <inheritdoc />
    public partial class BootstrapExtensions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // pg_search requires vector types; preserve this order explicitly.
            migrationBuilder.Sql("CREATE EXTENSION IF NOT EXISTS vector;");
            migrationBuilder.Sql("CREATE EXTENSION IF NOT EXISTS pg_search;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Extensions are database-wide and may be shared by other modules.
            // Bootstrap rollback deliberately retains them (no CASCADE/data loss).
        }
    }
}
