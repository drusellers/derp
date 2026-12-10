using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Scheduling
{
    /// <inheritdoc />
    public partial class InitialScheduling : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "scheduling");

            migrationBuilder.CreateTable(
                name: "job_schedules",
                schema: "scheduling",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    job_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    cron_expression = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    time_zone_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    is_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: true),
                    parameters = table.Column<string>(type: "jsonb", nullable: false),
                    misfire_policy = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "clock_timestamp()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "clock_timestamp()"),
                    revision = table.Column<Guid>(type: "uuid", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    updated_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_job_schedules", x => x.id);
                    table.CheckConstraint("ck_schedule_audit", "length(created_by) BETWEEN 1 AND 200 AND length(updated_by) BETWEEN 1 AND 200 AND updated_at >= created_at");
                    table.CheckConstraint("ck_schedule_identity", "id <> '00000000-0000-0000-0000-000000000000'::uuid AND revision <> '00000000-0000-0000-0000-000000000000'::uuid AND length(job_key) BETWEEN 1 AND 200 AND length(name) BETWEEN 1 AND 200 AND length(cron_expression) BETWEEN 1 AND 200 AND length(time_zone_id) BETWEEN 1 AND 200");
                    table.CheckConstraint("ck_schedule_parameters", "jsonb_typeof(parameters) = 'object' AND octet_length(parameters::text) <= 16384");
                    table.CheckConstraint("ck_schedule_policy", "misfire_policy IN ('Skip', 'FireOnce') AND (company_id IS NULL OR company_id <> '00000000-0000-0000-0000-000000000000'::uuid)");
                });

            migrationBuilder.CreateTable(
                name: "job_executions",
                schema: "scheduling",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    schedule_id = table.Column<Guid>(type: "uuid", nullable: false),
                    job_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    runtime_instance_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    trigger_type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    requested_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    scheduled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    parameters = table.Column<string>(type: "jsonb", nullable: false),
                    error_message = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    trace_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    company_id = table.Column<Guid>(type: "uuid", nullable: true),
                    time_zone_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    schedule_revision = table.Column<Guid>(type: "uuid", nullable: false),
                    request_id = table.Column<Guid>(type: "uuid", nullable: true),
                    request_fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    execution_token = table.Column<Guid>(type: "uuid", nullable: true),
                    quartz_fire_instance_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    result = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_job_executions", x => x.id);
                    table.CheckConstraint("ck_execution_company", "company_id IS NULL OR company_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.CheckConstraint("ck_execution_completion", "(status IN ('Pending','Running')) = (completed_at IS NULL) AND (completed_at IS NULL OR completed_at >= COALESCE(started_at, scheduled_at))");
                    table.CheckConstraint("ck_execution_identity", "id <> '00000000-0000-0000-0000-000000000000'::uuid AND schedule_revision <> '00000000-0000-0000-0000-000000000000'::uuid AND length(job_key) BETWEEN 1 AND 200 AND length(requested_by) BETWEEN 1 AND 200");
                    table.CheckConstraint("ck_execution_parameters", "jsonb_typeof(parameters) = 'object' AND octet_length(parameters::text) <= 16384");
                    table.CheckConstraint("ck_execution_request", "((trigger_type = 'Manual' AND request_id IS NOT NULL AND request_id <> '00000000-0000-0000-0000-000000000000'::uuid AND length(request_fingerprint) = 64) OR (trigger_type = 'Cron' AND request_id IS NULL AND request_fingerprint IS NULL)) IS TRUE");
                    table.CheckConstraint("ck_execution_result", "result IS NULL OR (jsonb_typeof(result) = 'object' AND octet_length(result::text) <= 4096)");
                    table.CheckConstraint("ck_execution_running", "status <> 'Running' OR (started_at IS NOT NULL AND runtime_instance_id IS NOT NULL AND execution_token IS NOT NULL AND quartz_fire_instance_id IS NOT NULL)");
                    table.CheckConstraint("ck_execution_status", "status IN ('Pending','Running','Succeeded','Failed','Cancelled','Interrupted')");
                    table.ForeignKey(
                        name: "FK_job_executions_job_schedules_schedule_id",
                        column: x => x.schedule_id,
                        principalSchema: "scheduling",
                        principalTable: "job_schedules",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_job_executions_request_id",
                schema: "scheduling",
                table: "job_executions",
                column: "request_id",
                unique: true,
                filter: "request_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_job_executions_schedule_id",
                schema: "scheduling",
                table: "job_executions",
                column: "schedule_id",
                unique: true,
                filter: "status = 'Running'");

            migrationBuilder.CreateIndex(
                name: "IX_job_executions_schedule_id_scheduled_at",
                schema: "scheduling",
                table: "job_executions",
                columns: new[] { "schedule_id", "scheduled_at" },
                unique: true,
                filter: "trigger_type = 'Cron'");

            migrationBuilder.CreateIndex(
                name: "IX_job_executions_schedule_id_scheduled_at_id",
                schema: "scheduling",
                table: "job_executions",
                columns: new[] { "schedule_id", "scheduled_at", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_job_executions_scheduled_at_id",
                schema: "scheduling",
                table: "job_executions",
                columns: new[] { "scheduled_at", "id" },
                filter: "status = 'Pending'");

            migrationBuilder.CreateIndex(
                name: "IX_job_executions_status_scheduled_at_id",
                schema: "scheduling",
                table: "job_executions",
                columns: new[] { "status", "scheduled_at", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_job_schedules_company_id_id",
                schema: "scheduling",
                table: "job_schedules",
                columns: new[] { "company_id", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_job_schedules_job_key_id",
                schema: "scheduling",
                table: "job_schedules",
                columns: new[] { "job_key", "id" });

            migrationBuilder.Sql(SchedulingConstraints.Sql);
            migrationBuilder.Sql(QuartzSchema.InitialSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(QuartzSchema.DropSql);
            migrationBuilder.Sql(SchedulingConstraints.DropSql);
            migrationBuilder.DropTable(
                name: "job_executions",
                schema: "scheduling");

            migrationBuilder.DropTable(
                name: "job_schedules",
                schema: "scheduling");
        }
    }
}
