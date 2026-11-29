using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Planning
{
    /// <inheritdoc />
    public partial class PurchaseProposals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "planning");

            migrationBuilder.CreateSequence(
                name: "operation_seq",
                schema: "planning");

            migrationBuilder.CreateTable(
                name: "proposal_operations",
                schema: "planning",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('planning.operation_seq')"),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    actor = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    request = table.Column<string>(type: "text", nullable: false),
                    evidence_json = table.Column<string>(type: "jsonb", nullable: false),
                    result_json = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_proposal_operations", x => x.id);
                    table.ForeignKey(
                        name: "FK_proposal_operations_items_item_id",
                        column: x => x.item_id,
                        principalSchema: "inventory",
                        principalTable: "items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_proposal_operations_warehouses_warehouse_id",
                        column: x => x.warehouse_id,
                        principalSchema: "warehouse",
                        principalTable: "warehouses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "proposal_scopes",
                schema: "planning",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_proposal_scopes", x => x.id);
                    table.ForeignKey(
                        name: "FK_proposal_scopes_items_item_id",
                        column: x => x.item_id,
                        principalSchema: "inventory",
                        principalTable: "items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_proposal_scopes_warehouses_warehouse_id",
                        column: x => x.warehouse_id,
                        principalSchema: "warehouse",
                        principalTable: "warehouses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "purchase_proposals",
                schema: "planning",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    need_date = table.Column<DateOnly>(type: "date", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    converted_quantity = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    superseded = table.Column<bool>(type: "boolean", nullable: false),
                    refresh_id = table.Column<Guid>(type: "uuid", nullable: false),
                    superseded_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    coverage_json = table.Column<string>(type: "jsonb", nullable: false),
                    evidence_json = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchase_proposals", x => x.id);
                    table.CheckConstraint("ck_proposal_quantity", "quantity > 0 AND quantity <> 'NaN'::numeric AND converted_quantity >= 0 AND converted_quantity <= quantity");
                    table.ForeignKey(
                        name: "FK_purchase_proposals_items_item_id",
                        column: x => x.item_id,
                        principalSchema: "inventory",
                        principalTable: "items",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_purchase_proposals_warehouses_warehouse_id",
                        column: x => x.warehouse_id,
                        principalSchema: "warehouse",
                        principalTable: "warehouses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_purchase_proposals_proposal_operations_refresh_id",
                        column: x => x.refresh_id,
                        principalSchema: "planning",
                        principalTable: "proposal_operations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_purchase_proposals_proposal_operations_superseded_by_id",
                        column: x => x.superseded_by_id,
                        principalSchema: "planning",
                        principalTable: "proposal_operations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "proposal_allocations",
                schema: "planning",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    proposal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    command_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_order_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    coverage_json = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    modified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    modified_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_proposal_allocations", x => x.id);
                    table.CheckConstraint("ck_allocation_quantity", "quantity > 0 AND quantity <> 'NaN'::numeric");
                    table.ForeignKey(
                        name: "FK_proposal_allocations_proposal_operations_command_id",
                        column: x => x.command_id,
                        principalSchema: "planning",
                        principalTable: "proposal_operations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_proposal_allocations_purchase_order_lines_purchase_order_li~",
                        column: x => x.purchase_order_line_id,
                        principalSchema: "purchasing",
                        principalTable: "purchase_order_lines",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_proposal_allocations_purchase_orders_purchase_order_id",
                        column: x => x.purchase_order_id,
                        principalSchema: "purchasing",
                        principalTable: "purchase_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_proposal_allocations_purchase_proposals_proposal_id",
                        column: x => x.proposal_id,
                        principalSchema: "planning",
                        principalTable: "purchase_proposals",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_proposal_allocations_command_id",
                schema: "planning",
                table: "proposal_allocations",
                column: "command_id");

            migrationBuilder.CreateIndex(
                name: "IX_proposal_allocations_proposal_id_command_id",
                schema: "planning",
                table: "proposal_allocations",
                columns: new[] { "proposal_id", "command_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_proposal_allocations_purchase_order_id",
                schema: "planning",
                table: "proposal_allocations",
                column: "purchase_order_id");

            migrationBuilder.CreateIndex(
                name: "IX_proposal_allocations_purchase_order_line_id",
                schema: "planning",
                table: "proposal_allocations",
                column: "purchase_order_line_id");

            migrationBuilder.CreateIndex(
                name: "IX_proposal_operations_item_id_warehouse_id_sequence",
                schema: "planning",
                table: "proposal_operations",
                columns: new[] { "item_id", "warehouse_id", "sequence" });

            migrationBuilder.CreateIndex(
                name: "IX_proposal_operations_warehouse_id",
                schema: "planning",
                table: "proposal_operations",
                column: "warehouse_id");

            migrationBuilder.CreateIndex(
                name: "IX_proposal_operations_sequence",
                schema: "planning",
                table: "proposal_operations",
                column: "sequence",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_proposal_scopes_item_id_warehouse_id",
                schema: "planning",
                table: "proposal_scopes",
                columns: new[] { "item_id", "warehouse_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_proposal_scopes_warehouse_id",
                schema: "planning",
                table: "proposal_scopes",
                column: "warehouse_id");

            migrationBuilder.CreateIndex(
                name: "IX_purchase_proposals_item_id_warehouse_id_superseded",
                schema: "planning",
                table: "purchase_proposals",
                columns: new[] { "item_id", "warehouse_id", "superseded" });

            migrationBuilder.CreateIndex(
                name: "IX_purchase_proposals_warehouse_id",
                schema: "planning",
                table: "purchase_proposals",
                column: "warehouse_id");

            migrationBuilder.CreateIndex(
                name: "IX_purchase_proposals_refresh_id",
                schema: "planning",
                table: "purchase_proposals",
                column: "refresh_id");

            migrationBuilder.CreateIndex(
                name: "IX_purchase_proposals_superseded_by_id",
                schema: "planning",
                table: "purchase_proposals",
                column: "superseded_by_id");

            migrationBuilder.Sql("""
                CREATE FUNCTION planning.retain_proposal_history() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'Proposal history and allocation links are immutable';
                END $$;
                CREATE TRIGGER retain_operations BEFORE UPDATE OR DELETE OR TRUNCATE ON planning.proposal_operations
                    FOR EACH STATEMENT EXECUTE FUNCTION planning.retain_proposal_history();
                CREATE TRIGGER retain_allocations BEFORE UPDATE OR DELETE OR TRUNCATE ON planning.proposal_allocations
                    FOR EACH STATEMENT EXECUTE FUNCTION planning.retain_proposal_history();
                CREATE TRIGGER retain_proposals BEFORE DELETE OR TRUNCATE ON planning.purchase_proposals
                    FOR EACH STATEMENT EXECUTE FUNCTION planning.retain_proposal_history();
                CREATE FUNCTION planning.protect_proposal_evidence() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF (to_jsonb(NEW) - ARRAY['version','modified_at','modified_by','superseded','superseded_by_id','converted_quantity'])
                        IS DISTINCT FROM
                        (to_jsonb(OLD) - ARRAY['version','modified_at','modified_by','superseded','superseded_by_id','converted_quantity'])
                        OR NEW.converted_quantity < OLD.converted_quantity
                        OR (OLD.superseded AND (NOT NEW.superseded OR NEW.superseded_by_id IS DISTINCT FROM OLD.superseded_by_id))
                        OR NEW.superseded <> (NEW.superseded_by_id IS NOT NULL)
                    THEN RAISE EXCEPTION 'Original proposal evidence and committed quantities are retained'; END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER protect_proposal_evidence BEFORE UPDATE ON planning.purchase_proposals
                    FOR EACH ROW EXECUTE FUNCTION planning.protect_proposal_evidence();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER protect_proposal_evidence ON planning.purchase_proposals;
                DROP FUNCTION planning.protect_proposal_evidence();
                DROP TRIGGER retain_proposals ON planning.purchase_proposals;
                DROP TRIGGER retain_allocations ON planning.proposal_allocations;
                DROP TRIGGER retain_operations ON planning.proposal_operations;
                DROP FUNCTION planning.retain_proposal_history();
                """);
            migrationBuilder.DropTable(
                name: "proposal_allocations",
                schema: "planning");

            migrationBuilder.DropTable(
                name: "proposal_scopes",
                schema: "planning");

            migrationBuilder.DropTable(
                name: "purchase_proposals",
                schema: "planning");

            migrationBuilder.DropTable(
                name: "proposal_operations",
                schema: "planning");

            migrationBuilder.DropSequence(
                name: "operation_seq",
                schema: "planning");
        }
    }
}
