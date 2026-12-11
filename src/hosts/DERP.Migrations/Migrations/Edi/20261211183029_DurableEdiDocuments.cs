using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Edi
{
    /// <inheritdoc />
    public partial class DurableEdiDocuments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "documents",
                schema: "edi",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    direction = table.Column<string>(type: "text", nullable: false),
                    partner_id = table.Column<Guid>(type: "uuid", nullable: true),
                    raw_payload = table.Column<byte[]>(type: "bytea", nullable: false),
                    content_hash = table.Column<string>(type: "text", nullable: false),
                    source = table.Column<string>(type: "text", nullable: false),
                    original_filename = table.Column<string>(type: "text", nullable: true),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    received_by = table.Column<string>(type: "text", nullable: false),
                    sender_qualifier = table.Column<string>(type: "text", nullable: true),
                    sender_id = table.Column<string>(type: "text", nullable: true),
                    receiver_qualifier = table.Column<string>(type: "text", nullable: true),
                    receiver_id = table.Column<string>(type: "text", nullable: true),
                    interchange_control_number = table.Column<string>(type: "text", nullable: true),
                    envelope_status = table.Column<string>(type: "text", nullable: false),
                    diagnostics = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_documents", x => x.id);
                    table.CheckConstraint("ck_edi_document_direction", "direction IN ('Inbound', 'Outbound')");
                    table.CheckConstraint("ck_edi_document_envelope", "envelope_status IN ('Received', 'Valid', 'Invalid')");
                    table.CheckConstraint("ck_edi_document_hash", "length(content_hash) = 64");
                    table.ForeignKey(
                        name: "FK_documents_partners_partner_id",
                        column: x => x.partner_id,
                        principalSchema: "edi",
                        principalTable: "partners",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "transactions",
                schema: "edi",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    document_id = table.Column<Guid>(type: "uuid", nullable: false),
                    partner_id = table.Column<Guid>(type: "uuid", nullable: true),
                    transaction_set_code = table.Column<string>(type: "text", nullable: false),
                    transaction_version = table.Column<string>(type: "text", nullable: false),
                    group_control_number = table.Column<string>(type: "text", nullable: false),
                    transaction_control_number = table.Column<string>(type: "text", nullable: false),
                    transaction_ordinal = table.Column<int>(type: "integer", nullable: false),
                    business_reference = table.Column<string>(type: "text", nullable: true),
                    business_fingerprint = table.Column<string>(type: "text", nullable: true),
                    processing_status = table.Column<string>(type: "text", nullable: false),
                    result_resource_type = table.Column<string>(type: "text", nullable: true),
                    result_resource_id = table.Column<Guid>(type: "uuid", nullable: true),
                    processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_transactions", x => x.id);
                    table.CheckConstraint("ck_edi_transaction_ordinal", "transaction_ordinal > 0");
                    table.CheckConstraint("ck_edi_transaction_result", "(processing_status = 'Processed' AND result_resource_type IS NOT NULL AND result_resource_id IS NOT NULL AND processed_at IS NOT NULL) OR (processing_status <> 'Processed' AND result_resource_type IS NULL AND result_resource_id IS NULL AND processed_at IS NULL)");
                    table.CheckConstraint("ck_edi_transaction_status", "processing_status IN ('Received', 'Validated', 'ReadyForReview', 'NeedsAttention', 'Processing', 'Processed', 'Failed', 'Invalid', 'Unsupported')");
                    table.ForeignKey(
                        name: "FK_transactions_documents_document_id",
                        column: x => x.document_id,
                        principalSchema: "edi",
                        principalTable: "documents",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_transactions_partners_partner_id",
                        column: x => x.partner_id,
                        principalSchema: "edi",
                        principalTable: "partners",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "processing_attempts",
                schema: "edi",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    transaction_id = table.Column<Guid>(type: "uuid", nullable: false),
                    attempt_number = table.Column<int>(type: "integer", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    actor = table.Column<string>(type: "text", nullable: false),
                    processor_key = table.Column<string>(type: "text", nullable: false),
                    processor_version = table.Column<string>(type: "text", nullable: false),
                    outcome = table.Column<string>(type: "text", nullable: false),
                    diagnostics = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_processing_attempts", x => x.id);
                    table.CheckConstraint("ck_edi_attempt_completion", "(completed_at IS NULL AND outcome = 'Started') OR (completed_at IS NOT NULL AND completed_at >= started_at AND outcome <> 'Started')");
                    table.CheckConstraint("ck_edi_attempt_number", "attempt_number > 0");
                    table.ForeignKey(
                        name: "FK_processing_attempts_transactions_transaction_id",
                        column: x => x.transaction_id,
                        principalSchema: "edi",
                        principalTable: "transactions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_documents_content_hash",
                schema: "edi",
                table: "documents",
                column: "content_hash");

            migrationBuilder.CreateIndex(
                name: "IX_documents_direction_received_at",
                schema: "edi",
                table: "documents",
                columns: new[] { "direction", "received_at" });

            migrationBuilder.CreateIndex(
                name: "IX_documents_partner_id_direction_interchange_control_number",
                schema: "edi",
                table: "documents",
                columns: new[] { "partner_id", "direction", "interchange_control_number" });

            migrationBuilder.CreateIndex(
                name: "IX_processing_attempts_started_at",
                schema: "edi",
                table: "processing_attempts",
                column: "started_at");

            migrationBuilder.CreateIndex(
                name: "IX_processing_attempts_transaction_id",
                schema: "edi",
                table: "processing_attempts",
                column: "transaction_id",
                unique: true,
                filter: "completed_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_processing_attempts_transaction_id_attempt_number",
                schema: "edi",
                table: "processing_attempts",
                columns: new[] { "transaction_id", "attempt_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_transactions_document_id_transaction_ordinal",
                schema: "edi",
                table: "transactions",
                columns: new[] { "document_id", "transaction_ordinal" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_transactions_partner_id_business_reference",
                schema: "edi",
                table: "transactions",
                columns: new[] { "partner_id", "business_reference" });

            migrationBuilder.CreateIndex(
                name: "IX_transactions_partner_id_group_control_number_transaction_co~",
                schema: "edi",
                table: "transactions",
                columns: new[] { "partner_id", "group_control_number", "transaction_control_number" });

            migrationBuilder.CreateIndex(
                name: "IX_transactions_processing_status_id",
                schema: "edi",
                table: "transactions",
                columns: new[] { "processing_status", "id" });

            migrationBuilder.Sql("""
                CREATE FUNCTION edi.retain_evidence() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'DELETE' THEN
                        RAISE EXCEPTION 'Retain EDI evidence' USING ERRCODE = '23514';
                    END IF;
                    IF TG_TABLE_NAME = 'documents' THEN
                        IF ROW(NEW.id, NEW.raw_payload, NEW.content_hash, NEW.direction, NEW.source,
                               NEW.original_filename, NEW.received_at, NEW.received_by)
                           IS DISTINCT FROM
                           ROW(OLD.id, OLD.raw_payload, OLD.content_hash, OLD.direction, OLD.source,
                               OLD.original_filename, OLD.received_at, OLD.received_by) THEN
                            RAISE EXCEPTION 'Original EDI receipt evidence is immutable' USING ERRCODE = '23514';
                        END IF;
                    ELSIF TG_TABLE_NAME = 'processing_attempts' THEN
                        IF OLD.completed_at IS NOT NULL THEN
                            RAISE EXCEPTION 'Completed EDI attempts are immutable' USING ERRCODE = '23514';
                        END IF;
                        IF ROW(NEW.id, NEW.transaction_id, NEW.attempt_number, NEW.started_at, NEW.actor,
                               NEW.processor_key, NEW.processor_version)
                           IS DISTINCT FROM
                           ROW(OLD.id, OLD.transaction_id, OLD.attempt_number, OLD.started_at, OLD.actor,
                               OLD.processor_key, OLD.processor_version) THEN
                            RAISE EXCEPTION 'EDI attempt identity is immutable' USING ERRCODE = '23514';
                        END IF;
                    ELSE
                        IF ROW(NEW.id, NEW.document_id, NEW.transaction_set_code, NEW.transaction_version,
                               NEW.group_control_number, NEW.transaction_control_number, NEW.transaction_ordinal)
                           IS DISTINCT FROM
                           ROW(OLD.id, OLD.document_id, OLD.transaction_set_code, OLD.transaction_version,
                               OLD.group_control_number, OLD.transaction_control_number, OLD.transaction_ordinal) THEN
                            RAISE EXCEPTION 'EDI transaction source identity is immutable' USING ERRCODE = '23514';
                        END IF;
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER retain_document BEFORE UPDATE OR DELETE ON edi.documents
                    FOR EACH ROW EXECUTE FUNCTION edi.retain_evidence();
                CREATE TRIGGER retain_transaction BEFORE UPDATE OR DELETE ON edi.transactions
                    FOR EACH ROW EXECUTE FUNCTION edi.retain_evidence();
                CREATE TRIGGER retain_attempt BEFORE UPDATE OR DELETE ON edi.processing_attempts
                    FOR EACH ROW EXECUTE FUNCTION edi.retain_evidence();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM edi.documents) THEN
                        RAISE EXCEPTION 'Cannot discard retained EDI evidence';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropTable(
                name: "processing_attempts",
                schema: "edi");

            migrationBuilder.DropTable(
                name: "transactions",
                schema: "edi");

            migrationBuilder.DropTable(
                name: "documents",
                schema: "edi");
            migrationBuilder.Sql("DROP FUNCTION edi.retain_evidence();");
        }
    }
}
