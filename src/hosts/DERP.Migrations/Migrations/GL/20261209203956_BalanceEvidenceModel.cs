using Microsoft.EntityFrameworkCore.Migrations;
#nullable disable
namespace DERP.Migrations.Migrations.GL;
public partial class BalanceEvidenceModel : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // These trigger-owned tables were created by LedgerBalanceProjection. Adopt their existing
        // storage in the EF read/discovery model, without recreating or rewriting evidence.
        migrationBuilder.Sql("""
            DO $$ BEGIN
                IF to_regclass('gl.journal_balance_effects') IS NULL OR to_regclass('gl.balance_rebuild_receipts') IS NULL THEN
                    RAISE EXCEPTION 'Apply the ledger balance projection deployment before its evidence model';
                END IF;
            END $$;
            CREATE INDEX ix_balance_rebuild_receipts_ledger_id ON gl.balance_rebuild_receipts (ledger_id);
            """);
    }
    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("DO $$ BEGIN RAISE EXCEPTION 'Retained balance evidence downgrade requires separate review'; END $$;");
}
