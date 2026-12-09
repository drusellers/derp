using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.GL
{
    /// <inheritdoc />
    public partial class FinancialIdentityFence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "financial_identity_fence",
                schema: "gl",
                columns: table => new
                {
                    singleton = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    revision = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_financial_identity_fence", x => x.singleton);
                    table.CheckConstraint("ck_financial_identity_revision", "revision >= 0");
                    table.CheckConstraint("ck_financial_identity_singleton", "singleton");
                });
            // Technical concurrency state only: never creates a legal entity or financial balance.
            migrationBuilder.Sql("INSERT INTO gl.financial_identity_fence DEFAULT VALUES;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "financial_identity_fence",
                schema: "gl");
        }
    }
}
