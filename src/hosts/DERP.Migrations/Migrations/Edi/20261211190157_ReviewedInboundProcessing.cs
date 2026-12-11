using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Edi
{
    /// <inheritdoc />
    public partial class ReviewedInboundProcessing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE FUNCTION edi.retain_processed_result() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF OLD.processing_status = 'Processed' AND NEW IS DISTINCT FROM OLD THEN
                        RAISE EXCEPTION 'Processed EDI transaction evidence is immutable' USING ERRCODE = '23514';
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER retain_processed_result BEFORE UPDATE ON edi.transactions
                    FOR EACH ROW EXECUTE FUNCTION edi.retain_processed_result();
                """);
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "review_expires_at",
                schema: "edi",
                table: "transactions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "review_fingerprint",
                schema: "edi",
                table: "transactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "reviewed_by",
                schema: "edi",
                table: "transactions",
                type: "text",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_transactions_result_resource_type_result_resource_id",
                schema: "edi",
                table: "transactions",
                columns: new[] { "result_resource_type", "result_resource_id" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_edi_transaction_review",
                schema: "edi",
                table: "transactions",
                sql: "(review_fingerprint IS NULL AND review_expires_at IS NULL AND reviewed_by IS NULL) OR (review_fingerprint IS NOT NULL AND review_expires_at IS NOT NULL AND reviewed_by IS NOT NULL AND processing_status IN ('ReadyForReview', 'Processing'))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER retain_processed_result ON edi.transactions;
                DROP FUNCTION edi.retain_processed_result();
                """);
            migrationBuilder.DropIndex(
                name: "IX_transactions_result_resource_type_result_resource_id",
                schema: "edi",
                table: "transactions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_edi_transaction_review",
                schema: "edi",
                table: "transactions");

            migrationBuilder.DropColumn(
                name: "review_expires_at",
                schema: "edi",
                table: "transactions");

            migrationBuilder.DropColumn(
                name: "review_fingerprint",
                schema: "edi",
                table: "transactions");

            migrationBuilder.DropColumn(
                name: "reviewed_by",
                schema: "edi",
                table: "transactions");
        }
    }
}
