using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Planning
{
    /// <inheritdoc />
    public partial class StockActivityNotices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "last_observed_snapshot",
                schema: "planning",
                table: "proposal_scopes",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "last_refresh_id",
                schema: "planning",
                table: "proposal_scopes",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "stock_change_notices",
                schema: "planning",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    scope_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    subscription_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    movement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_type = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    recorded_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    observed_by_refresh_id = table.Column<Guid>(type: "uuid", nullable: true),
                    observed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_change_notices", x => x.id);
                    table.CheckConstraint("ck_stock_notice_observation", "(observed_by_refresh_id IS NULL) = (observed_at IS NULL)");
                    table.ForeignKey(
                        name: "FK_stock_change_notices_proposal_operations_observed_by_refres~",
                        column: x => x.observed_by_refresh_id,
                        principalSchema: "planning",
                        principalTable: "proposal_operations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_change_notices_proposal_scopes_scope_id",
                        column: x => x.scope_id,
                        principalSchema: "planning",
                        principalTable: "proposal_scopes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_proposal_scopes_last_refresh_id",
                schema: "planning",
                table: "proposal_scopes",
                column: "last_refresh_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_proposal_scope_observation",
                schema: "planning",
                table: "proposal_scopes",
                sql: "(last_refresh_id IS NULL) = (last_observed_snapshot IS NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_stock_change_notices_item_id_warehouse_id_recorded_at_id",
                schema: "planning",
                table: "stock_change_notices",
                columns: new[] { "item_id", "warehouse_id", "recorded_at", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_change_notices_observed_by_refresh_id",
                schema: "planning",
                table: "stock_change_notices",
                column: "observed_by_refresh_id");

            migrationBuilder.CreateIndex(
                name: "IX_stock_change_notices_scope_id_event_id_subscription_key",
                schema: "planning",
                table: "stock_change_notices",
                columns: new[] { "scope_id", "event_id", "subscription_key" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_proposal_scopes_proposal_operations_last_refresh_id",
                schema: "planning",
                table: "proposal_scopes",
                column: "last_refresh_id",
                principalSchema: "planning",
                principalTable: "proposal_operations",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql("""
                CREATE FUNCTION planning.protect_stock_notice() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF TG_OP IN ('DELETE','TRUNCATE') THEN
                    RAISE EXCEPTION 'Stock activity history is retained' USING ERRCODE = '23514';
                  END IF;
                  IF TG_OP = 'UPDATE' AND (OLD.observed_by_refresh_id IS NOT NULL OR NEW.observed_by_refresh_id IS NULL
                    OR (to_jsonb(NEW) - ARRAY['observed_by_refresh_id','observed_at']) IS DISTINCT FROM
                       (to_jsonb(OLD) - ARRAY['observed_by_refresh_id','observed_at'])) THEN
                    RAISE EXCEPTION 'Stock notice identity is immutable; observation is monotonic' USING ERRCODE = '23514';
                  END IF;
                  IF NOT EXISTS (SELECT 1 FROM planning.proposal_scopes s JOIN events.event e ON e.id = NEW.event_id
                    WHERE s.id = NEW.scope_id AND s.item_id = NEW.item_id AND s.warehouse_id = NEW.warehouse_id
                      AND e.scope_id = 'local' AND e.tenant_id IS NULL AND e.legal_entity_id IS NULL AND e.type = NEW.event_type
                      AND (e.envelope->'data'->>'movementId')::uuid = NEW.movement_id
                      AND (e.envelope->'data'->>'itemId')::uuid = NEW.item_id) THEN
                    RAISE EXCEPTION 'Notice must refer to the actual local Stock fact and scope' USING ERRCODE = '23514';
                  END IF;
                  IF NEW.observed_by_refresh_id IS NOT NULL AND NOT EXISTS (
                    SELECT 1 FROM planning.proposal_scopes s JOIN events.event e ON e.id = NEW.event_id
                    JOIN planning.proposal_operations o ON o.id = NEW.observed_by_refresh_id
                    WHERE s.id = NEW.scope_id AND s.last_refresh_id = o.id AND o.operation = 'RefreshPurchaseProposals'
                      AND o.item_id = NEW.item_id AND o.warehouse_id = NEW.warehouse_id AND s.last_observed_snapshot IS NOT NULL
                      AND pg_visible_in_snapshot(e.published_transaction, s.last_observed_snapshot::pg_snapshot)) THEN
                    RAISE EXCEPTION 'Refresh can observe only stock facts represented in its snapshot' USING ERRCODE = '23514';
                  END IF;
                  RETURN NEW;
                END $$;
                CREATE TRIGGER stock_notice_history BEFORE INSERT OR UPDATE OR DELETE ON planning.stock_change_notices FOR EACH ROW EXECUTE FUNCTION planning.protect_stock_notice();
                CREATE TRIGGER stock_notice_no_truncate BEFORE TRUNCATE ON planning.stock_change_notices FOR EACH STATEMENT EXECUTE FUNCTION planning.protect_stock_notice();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF EXISTS (SELECT 1 FROM planning.stock_change_notices) OR EXISTS (SELECT 1 FROM planning.proposal_scopes WHERE last_observed_snapshot IS NOT NULL)
                  THEN RAISE EXCEPTION 'Refusing to discard retained Stock notice/observation evidence' USING ERRCODE = '23514'; END IF;
                END $$;
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_proposal_scopes_proposal_operations_last_refresh_id",
                schema: "planning",
                table: "proposal_scopes");

            migrationBuilder.DropTable(
                name: "stock_change_notices",
                schema: "planning");
            migrationBuilder.Sql("DROP FUNCTION planning.protect_stock_notice();");

            migrationBuilder.DropIndex(
                name: "IX_proposal_scopes_last_refresh_id",
                schema: "planning",
                table: "proposal_scopes");

            migrationBuilder.DropCheckConstraint(
                name: "ck_proposal_scope_observation",
                schema: "planning",
                table: "proposal_scopes");

            migrationBuilder.DropColumn(
                name: "last_observed_snapshot",
                schema: "planning",
                table: "proposal_scopes");

            migrationBuilder.DropColumn(
                name: "last_refresh_id",
                schema: "planning",
                table: "proposal_scopes");
        }
    }
}
