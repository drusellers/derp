using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Events
{
    /// <inheritdoc />
    public partial class EventFoundation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "events");

            migrationBuilder.CreateTable(
                name: "event",
                schema: "events",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    cloud_event_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    source = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    type = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    subject = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "clock_timestamp()"),
                    published_transaction = table.Column<ulong>(type: "xid8", nullable: false, defaultValueSql: "pg_current_xact_id()"),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    causation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    scope_id = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    legal_entity_id = table.Column<Guid>(type: "uuid", nullable: true),
                    envelope = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_event", x => x.id);
                    table.CheckConstraint("ck_event_envelope", "(jsonb_typeof(envelope) = 'object' AND envelope->>'specversion' = '1.0' AND envelope->>'id' = cloud_event_id AND envelope->>'source' = source AND envelope->>'type' = type AND cloud_event_id = id::text AND (envelope->>'time')::timestamptz = occurred_at AND envelope->>'scopeid' = scope_id AND (envelope->>'correlationid')::uuid = correlation_id AND ((envelope->>'causationid')::uuid IS NOT DISTINCT FROM causation_id) AND (envelope->>'subject' IS NOT DISTINCT FROM subject) AND length(envelope->>'actor') BETWEEN 1 AND 200 AND envelope->>'datacontenttype' = 'application/json' AND envelope->'data' <> 'null'::jsonb AND octet_length(envelope::text) <= 524288) IS TRUE");
                    table.CheckConstraint("ck_event_scope", "length(scope_id) BETWEEN 1 AND 120");
                });

            migrationBuilder.CreateTable(
                name: "operation",
                schema: "events",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    scope_id = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    operation = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    actor = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    request_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    result_json = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "clock_timestamp()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_operation", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "registry_state",
                schema: "events",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    manifest_version = table.Column<int>(type: "integer", nullable: false),
                    fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "clock_timestamp()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_registry_state", x => x.id);
                    table.CheckConstraint("ck_registry_singleton", "id = 1 AND manifest_version > 0");
                });

            migrationBuilder.CreateTable(
                name: "subscription",
                schema: "events",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    subscription_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    event_type = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    consumer_module = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    registered = table.Column<bool>(type: "boolean", nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    max_attempts = table.Column<int>(type: "integer", nullable: false),
                    lease_seconds = table.Column<int>(type: "integer", nullable: false),
                    revision = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "clock_timestamp()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "clock_timestamp()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_subscription", x => x.id);
                    table.CheckConstraint("ck_subscription_policy", "max_attempts BETWEEN 1 AND 100 AND lease_seconds BETWEEN 1 AND 3600");
                });

            migrationBuilder.CreateTable(
                name: "entity_reference",
                schema: "events",
                columns: table => new
                {
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    entity_type = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    entity_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_entity_reference", x => new { x.event_id, x.entity_type, x.entity_id });
                    table.ForeignKey(
                        name: "FK_entity_reference_event_event_id",
                        column: x => x.event_id,
                        principalSchema: "events",
                        principalTable: "event",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "delivery",
                schema: "events",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    subscription_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false, defaultValue: "pending"),
                    available_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "clock_timestamp()"),
                    attempt_count = table.Column<int>(type: "integer", nullable: false),
                    attempt_limit = table.Column<int>(type: "integer", nullable: false),
                    lease_owner = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    lease_token = table.Column<Guid>(type: "uuid", nullable: true),
                    lease_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    revision = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "clock_timestamp()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_delivery", x => x.id);
                    table.CheckConstraint("ck_delivery_attempts", "attempt_count >= 0 AND attempt_limit > 0 AND attempt_count <= attempt_limit AND (status NOT IN ('pending','retrying') OR attempt_count < attempt_limit)");
                    table.CheckConstraint("ck_delivery_completion", "(status = 'completed') = (completed_at IS NOT NULL)");
                    table.CheckConstraint("ck_delivery_lease", "(status = 'processing' AND lease_owner IS NOT NULL AND lease_token IS NOT NULL AND lease_expires_at IS NOT NULL) OR (status <> 'processing' AND lease_owner IS NULL AND lease_token IS NULL AND lease_expires_at IS NULL)");
                    table.CheckConstraint("ck_delivery_status", "status IN ('pending','retrying','processing','completed','dead-letter')");
                    table.ForeignKey(
                        name: "FK_delivery_event_event_id",
                        column: x => x.event_id,
                        principalSchema: "events",
                        principalTable: "event",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_delivery_subscription_subscription_id",
                        column: x => x.subscription_id,
                        principalSchema: "events",
                        principalTable: "subscription",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "delivery_attempt",
                schema: "events",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    delivery_id = table.Column<Guid>(type: "uuid", nullable: false),
                    attempt_number = table.Column<int>(type: "integer", nullable: false),
                    worker_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    lease_token = table.Column<Guid>(type: "uuid", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "clock_timestamp()"),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    outcome = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false, defaultValue: "processing"),
                    error_type = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    error_message = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_delivery_attempt", x => x.id);
                    table.CheckConstraint("ck_attempt_number", "attempt_number > 0");
                    table.CheckConstraint("ck_attempt_outcome", "outcome IN ('processing','completed','failed','abandoned','cancelled') AND ((outcome = 'processing') = (completed_at IS NULL))");
                    table.ForeignKey(
                        name: "FK_delivery_attempt_delivery_delivery_id",
                        column: x => x.delivery_id,
                        principalSchema: "events",
                        principalTable: "delivery",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_delivery_available_at_id",
                schema: "events",
                table: "delivery",
                columns: new[] { "available_at", "id" },
                filter: "status IN ('pending','retrying')");

            migrationBuilder.CreateIndex(
                name: "IX_delivery_event_id_subscription_id",
                schema: "events",
                table: "delivery",
                columns: new[] { "event_id", "subscription_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_delivery_lease_expires_at",
                schema: "events",
                table: "delivery",
                column: "lease_expires_at",
                filter: "status = 'processing'");

            migrationBuilder.CreateIndex(
                name: "IX_delivery_subscription_id_status_created_at",
                schema: "events",
                table: "delivery",
                columns: new[] { "subscription_id", "status", "created_at" });

            migrationBuilder.CreateIndex(
                name: "IX_delivery_attempt_delivery_id_attempt_number",
                schema: "events",
                table: "delivery_attempt",
                columns: new[] { "delivery_id", "attempt_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_entity_reference_entity_type_entity_id_event_id",
                schema: "events",
                table: "entity_reference",
                columns: new[] { "entity_type", "entity_id", "event_id" });

            migrationBuilder.CreateIndex(
                name: "IX_event_scope_id_causation_id",
                schema: "events",
                table: "event",
                columns: new[] { "scope_id", "causation_id" });

            migrationBuilder.CreateIndex(
                name: "IX_event_scope_id_correlation_id",
                schema: "events",
                table: "event",
                columns: new[] { "scope_id", "correlation_id" });

            migrationBuilder.CreateIndex(
                name: "IX_event_scope_id_published_at_id",
                schema: "events",
                table: "event",
                columns: new[] { "scope_id", "published_at", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_event_scope_id_type_published_at_id",
                schema: "events",
                table: "event",
                columns: new[] { "scope_id", "type", "published_at", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_event_source_cloud_event_id",
                schema: "events",
                table: "event",
                columns: new[] { "source", "cloud_event_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_subscription_event_type_registered",
                schema: "events",
                table: "subscription",
                columns: new[] { "event_type", "registered" });

            migrationBuilder.CreateIndex(
                name: "IX_subscription_subscription_key",
                schema: "events",
                table: "subscription",
                column: "subscription_key",
                unique: true);

            migrationBuilder.Sql(global::DERP.EventManagement.EventPersistenceGuards.Sql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(global::DERP.EventManagement.EventPersistenceGuards.DownGuard);
            migrationBuilder.DropTable(
                name: "delivery_attempt",
                schema: "events");

            migrationBuilder.DropTable(
                name: "entity_reference",
                schema: "events");

            migrationBuilder.DropTable(
                name: "operation",
                schema: "events");

            migrationBuilder.DropTable(
                name: "registry_state",
                schema: "events");

            migrationBuilder.DropTable(
                name: "delivery",
                schema: "events");

            migrationBuilder.DropTable(
                name: "event",
                schema: "events");

            migrationBuilder.DropTable(
                name: "subscription",
                schema: "events");
            migrationBuilder.Sql("DROP FUNCTION events.close_attempt_once(); DROP FUNCTION events.protect_delivery_history(); DROP FUNCTION events.protect_subscription_identity(); DROP FUNCTION events.protect_registry_generation(); DROP FUNCTION events.reject_history_change();");
        }
    }
}
