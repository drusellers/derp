namespace DERP.Migrations;

/// <summary>Explicit, version-matched deployment DDL. Never run by runtime startup.</summary>
internal static class QuartzSchema
{
    public const string PackageVersion = "3.22.13";
    public static string InitialSql
    {
        get
        {
            using var resource = typeof(QuartzSchema).Assembly.GetManifestResourceStream("DERP.Migrations.Sql.quartz-3.22.13-postgres.sql")
                ?? throw new InvalidOperationException("The pinned Quartz DDL resource is missing.");
            using var reader = new StreamReader(resource);
            return reader.ReadToEnd();
        }
    }
    public const string DropSql = """
        DROP TABLE quartz.qrtz_fired_triggers;
        DROP TABLE quartz.qrtz_paused_trigger_grps;
        DROP TABLE quartz.qrtz_scheduler_state;
        DROP TABLE quartz.qrtz_locks;
        DROP TABLE quartz.qrtz_simprop_triggers;
        DROP TABLE quartz.qrtz_simple_triggers;
        DROP TABLE quartz.qrtz_cron_triggers;
        DROP TABLE quartz.qrtz_blob_triggers;
        DROP TABLE quartz.qrtz_triggers;
        DROP TABLE quartz.qrtz_job_details;
        DROP TABLE quartz.qrtz_calendars;
        DROP SCHEMA quartz;
        """;
}
