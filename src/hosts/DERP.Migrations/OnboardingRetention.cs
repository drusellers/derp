using Microsoft.EntityFrameworkCore.Migrations;

namespace DERP.Migrations;

internal static class OnboardingRetention
{
    internal static void Install(MigrationBuilder migration)
    {
        migration.Sql("""
            CREATE FUNCTION onboarding.reject_retained_change() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'Onboarding history and identities are retained' USING ERRCODE = '23514'; END $$;
            CREATE FUNCTION onboarding.guard_snapshot() RETURNS trigger LANGUAGE plpgsql AS $$
            DECLARE allowed text[];
            BEGIN
              allowed := CASE TG_TABLE_NAME WHEN 'onboarding' THEN
                ARRAY['status','started_at','completed_at','version','modified_at','modified_by']
                ELSE ARRAY['status','assigned_to','configuration_reference','completed_at','stage','version','modified_at','modified_by'] END;
              IF (to_jsonb(NEW) - allowed) IS DISTINCT FROM (to_jsonb(OLD) - allowed) THEN
                RAISE EXCEPTION 'Onboarding scope and snapshots are immutable' USING ERRCODE = '23514';
              END IF;
              RETURN NEW;
            END $$;
            CREATE FUNCTION onboarding.guard_supersession() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
              IF NEW.supersedes_entry_id IS NOT NULL AND NOT EXISTS (
                SELECT 1 FROM onboarding.onboarding_entry e WHERE e.id = NEW.supersedes_entry_id
                AND e.company_id = NEW.company_id AND e.onboarding_id = NEW.onboarding_id
                AND e.item_id IS NOT DISTINCT FROM NEW.item_id AND e.module_id = NEW.module_id
                AND e.entry_type = NEW.entry_type AND e.entry_type IN (1,2)) THEN
                RAISE EXCEPTION 'Superseded entry must have the same scope, item and answer/decision type' USING ERRCODE = '23514';
              END IF;
              RETURN NEW;
            END $$;
            CREATE TRIGGER entry_supersession BEFORE INSERT ON onboarding.onboarding_entry
              FOR EACH ROW EXECUTE FUNCTION onboarding.guard_supersession();
            """);
        foreach (var table in new[] { "onboarding_entry", "onboarding_attachment", "onboarding_operation", "onboarding_item_dependency", "local_company_binding" })
            migration.Sql($"""
                CREATE TRIGGER retained_rows BEFORE UPDATE OR DELETE ON onboarding.{table}
                FOR EACH ROW EXECUTE FUNCTION onboarding.reject_retained_change();
                CREATE TRIGGER retained_truncate BEFORE TRUNCATE ON onboarding.{table}
                FOR EACH STATEMENT EXECUTE FUNCTION onboarding.reject_retained_change();
                """);
        foreach (var table in new[] { "onboarding", "onboarding_item" })
            migration.Sql($"""
                CREATE TRIGGER immutable_snapshot BEFORE UPDATE ON onboarding.{table}
                FOR EACH ROW EXECUTE FUNCTION onboarding.guard_snapshot();
                CREATE TRIGGER retained_rows BEFORE DELETE ON onboarding.{table}
                FOR EACH ROW EXECUTE FUNCTION onboarding.reject_retained_change();
                CREATE TRIGGER retained_truncate BEFORE TRUNCATE ON onboarding.{table}
                FOR EACH STATEMENT EXECUTE FUNCTION onboarding.reject_retained_change();
                """);
    }
}
