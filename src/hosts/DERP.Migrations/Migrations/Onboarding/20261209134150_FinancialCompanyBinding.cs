using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DERP.Migrations.Migrations.Onboarding;

/// <summary>Local host association, not a GL-to-Onboarding implementation dependency or tenancy boundary.</summary>
public partial class FinancialCompanyBinding : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE FUNCTION onboarding.check_financial_company() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                PERFORM pg_advisory_xact_lock(739124610);
                IF to_regclass('gl.financial_identity_fence') IS NOT NULL THEN
                    -- A lock alone cannot refresh a SERIALIZABLE snapshot. Updating this shared
                    -- technical row forces stale transactions to retry before checking ownership.
                    UPDATE gl.financial_identity_fence SET revision = revision + 1 WHERE singleton;
                END IF;
                IF TG_TABLE_SCHEMA = 'onboarding' THEN
                    IF to_regclass('gl.legal_entities') IS NOT NULL THEN
                        IF EXISTS (SELECT 1 FROM gl.legal_entities WHERE is_active AND id <> NEW.company_id) THEN
                            RAISE EXCEPTION USING ERRCODE = '55000', MESSAGE = 'Database company conflicts with retained financial books; rebinding is not supported.';
                        END IF;
                    END IF;
                ELSE
                    IF NEW.is_active AND EXISTS (SELECT 1 FROM onboarding.local_company_binding WHERE company_id <> NEW.id) THEN
                        RAISE EXCEPTION USING ERRCODE = '55000', MESSAGE = 'Financial legal entity conflicts with the persisted database company; rebinding is not supported.';
                    END IF;
                END IF;
                RETURN NEW;
            END $$;
            CREATE TRIGGER financial_company_binding BEFORE INSERT OR UPDATE ON onboarding.local_company_binding
                FOR EACH ROW EXECUTE FUNCTION onboarding.check_financial_company();
            DO $$ BEGIN
                IF to_regclass('gl.legal_entities') IS NOT NULL THEN
                    IF EXISTS (SELECT 1 FROM gl.legal_entities e CROSS JOIN onboarding.local_company_binding b WHERE e.is_active AND e.id <> b.company_id) THEN
                        RAISE EXCEPTION 'Existing financial and onboarding company identities conflict. No automatic rebinding is supported.';
                    END IF;
                    CREATE TRIGGER financial_company_binding BEFORE INSERT ON gl.legal_entities
                        FOR EACH ROW EXECUTE FUNCTION onboarding.check_financial_company();
                END IF;
            END $$;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP TRIGGER financial_company_binding ON onboarding.local_company_binding;
            DO $$ BEGIN
                IF to_regclass('gl.legal_entities') IS NOT NULL THEN
                    DROP TRIGGER IF EXISTS financial_company_binding ON gl.legal_entities;
                END IF;
            END $$;
            DROP FUNCTION onboarding.check_financial_company();
            """);
    }
}
