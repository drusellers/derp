using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Edi
{
    /// <inheritdoc />
    public partial class EdiVendorPartners : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "edi");

            migrationBuilder.CreateTable(
                name: "partners",
                schema: "edi",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    vendor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    Agreement_LocalQualifier = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    Agreement_LocalInterchangeId = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    Agreement_LocalApplicationId = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    Agreement_RemoteQualifier = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    Agreement_RemoteInterchangeId = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    Agreement_RemoteApplicationId = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    Agreement_InterchangeVersion = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false),
                    Agreement_GroupVersion = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Agreement_UsageIndicator = table.Column<string>(type: "character varying(1)", maxLength: 1, nullable: false),
                    Agreement_TransactionSets = table.Column<string[]>(type: "text[]", nullable: false),
                    legacy_fingerprint = table.Column<string>(type: "text", nullable: true),
                    legacy_updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    legacy_updated_by = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_partners", x => x.id);
                    table.CheckConstraint("ck_edi_partner_code", "code = upper(btrim(code)) AND code <> ''");
                    table.CheckConstraint("ck_edi_partner_name", "btrim(name) <> ''");
                    table.CheckConstraint("ck_edi_partner_role", "(role = 'Vendor' AND vendor_id IS NOT NULL) OR (role = 'Unlinked' AND vendor_id IS NULL)");
                    table.ForeignKey(
                        name: "FK_partners_vendors_vendor_id",
                        column: x => x.vendor_id,
                        principalSchema: "vendors",
                        principalTable: "vendors",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_partners_code",
                schema: "edi",
                table: "partners",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_partners_vendor_id",
                schema: "edi",
                table: "partners",
                column: "vendor_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "partners",
                schema: "edi");
        }
    }
}
