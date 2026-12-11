using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Edi
{
    /// <inheritdoc />
    public partial class PartnerCrossReferences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "partner_item_references",
                schema: "edi",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    partner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    qualifier = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    external_identifier = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_partner_item_references", x => x.id);
                    table.CheckConstraint("ck_edi_item_external", "external_identifier !~ '^ *$' AND external_identifier ~ '^[ -~]+$'");
                    table.CheckConstraint("ck_edi_item_qualifier", "qualifier IN ('VP', 'BP', 'UP', 'VN')");
                    table.ForeignKey(
                        name: "FK_partner_item_references_items_item_id",
                        column: x => x.item_id,
                        principalSchema: "inventory",
                        principalTable: "items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_partner_item_references_partners_partner_id",
                        column: x => x.partner_id,
                        principalSchema: "edi",
                        principalTable: "partners",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "partner_location_references",
                schema: "edi",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    partner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    location_role = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    qualifier = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    external_identifier = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    ship_to_id = table.Column<Guid>(type: "uuid", nullable: true),
                    bill_to_id = table.Column<Guid>(type: "uuid", nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_partner_location_references", x => x.id);
                    table.CheckConstraint("ck_edi_location_external", "external_identifier !~ '^ *$' AND external_identifier ~ '^[ -~]+$'");
                    table.CheckConstraint("ck_edi_location_qualifier", "qualifier ~ '^[A-Z0-9]{1,2}$'");
                    table.CheckConstraint("ck_edi_location_role", "(location_role = 'ST' AND ship_to_id IS NOT NULL AND bill_to_id IS NULL) OR (location_role = 'BT' AND bill_to_id IS NOT NULL AND ship_to_id IS NULL)");
                    table.ForeignKey(
                        name: "FK_partner_location_references_bill_tos_bill_to_id_customer_id",
                        columns: x => new { x.bill_to_id, x.customer_id },
                        principalSchema: "customers",
                        principalTable: "bill_tos",
                        principalColumns: new[] { "id", "customer_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_partner_location_references_partners_partner_id",
                        column: x => x.partner_id,
                        principalSchema: "edi",
                        principalTable: "partners",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_partner_location_references_ship_tos_ship_to_id_customer_id",
                        columns: x => new { x.ship_to_id, x.customer_id },
                        principalSchema: "customers",
                        principalTable: "ship_tos",
                        principalColumns: new[] { "id", "customer_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_partner_item_references_item_id",
                schema: "edi",
                table: "partner_item_references",
                column: "item_id");

            migrationBuilder.CreateIndex(
                name: "IX_partner_item_references_partner_id_qualifier_external_ident~",
                schema: "edi",
                table: "partner_item_references",
                columns: new[] { "partner_id", "qualifier", "external_identifier" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_partner_location_references_bill_to_id_customer_id",
                schema: "edi",
                table: "partner_location_references",
                columns: new[] { "bill_to_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "IX_partner_location_references_partner_id_location_role_qualif~",
                schema: "edi",
                table: "partner_location_references",
                columns: new[] { "partner_id", "location_role", "qualifier", "external_identifier" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_partner_location_references_ship_to_id_customer_id",
                schema: "edi",
                table: "partner_location_references",
                columns: new[] { "ship_to_id", "customer_id" });

            migrationBuilder.Sql("""
                CREATE FUNCTION edi.guard_partner_reference() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE owner_customer uuid;
                BEGIN
                    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'Retain EDI references; deactivate instead' USING ERRCODE = '23514'; END IF;
                    IF TG_OP = 'UPDATE' AND ROW(NEW.id, NEW.partner_id, NEW.qualifier, NEW.external_identifier)
                        IS DISTINCT FROM ROW(OLD.id, OLD.partner_id, OLD.qualifier, OLD.external_identifier) THEN
                        RAISE EXCEPTION 'EDI reference identity is immutable' USING ERRCODE = '23514';
                    END IF;
                    SELECT customer_id INTO owner_customer FROM edi.partners WHERE id = NEW.partner_id FOR UPDATE;
                    IF TG_TABLE_NAME = 'partner_location_references' THEN
                        IF owner_customer IS NULL OR owner_customer IS DISTINCT FROM NEW.customer_id THEN
                            RAISE EXCEPTION 'Location must belong to the enrolled customer' USING ERRCODE = '23514';
                        END IF;
                        IF TG_OP = 'UPDATE' AND ROW(NEW.location_role, NEW.customer_id) IS DISTINCT FROM ROW(OLD.location_role, OLD.customer_id) THEN
                            RAISE EXCEPTION 'EDI location identity is immutable' USING ERRCODE = '23514';
                        END IF;
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER guard_item_reference BEFORE INSERT OR UPDATE OR DELETE ON edi.partner_item_references
                    FOR EACH ROW EXECUTE FUNCTION edi.guard_partner_reference();
                CREATE TRIGGER guard_location_reference BEFORE INSERT OR UPDATE OR DELETE ON edi.partner_location_references
                    FOR EACH ROW EXECUTE FUNCTION edi.guard_partner_reference();
                CREATE FUNCTION edi.retain_customer_link() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF OLD.customer_id IS NOT NULL AND NEW.customer_id IS DISTINCT FROM OLD.customer_id THEN
                        RAISE EXCEPTION 'Enrolled customer relationship is immutable' USING ERRCODE = '23514';
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER retain_customer_link BEFORE UPDATE ON edi.partners FOR EACH ROW EXECUTE FUNCTION edi.retain_customer_link();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM edi.partner_item_references) OR EXISTS (SELECT 1 FROM edi.partner_location_references) THEN
                        RAISE EXCEPTION 'Cannot discard retained EDI mapping configuration';
                    END IF;
                END $$;
                DROP TRIGGER retain_customer_link ON edi.partners;
                DROP FUNCTION edi.retain_customer_link();
                """);
            migrationBuilder.DropTable(
                name: "partner_item_references",
                schema: "edi");

            migrationBuilder.DropTable(
                name: "partner_location_references",
                schema: "edi");
            migrationBuilder.Sql("DROP FUNCTION edi.guard_partner_reference();");
        }
    }
}
