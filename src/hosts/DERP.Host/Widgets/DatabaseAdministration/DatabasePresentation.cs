using DERP.DatabaseAdministration;

namespace DERP.Web.Widgets.DatabaseAdministration;

public sealed record DatabaseMetricCard(string Label, string Value, string Detail, string? Note = null);

public static class DatabasePresentation
{
    public static string Uptime(TimeSpan elapsed) => elapsed switch
    {
        { Days: > 0 } => $"{elapsed.Days:N0}d {elapsed.Hours}h",
        { Hours: > 0 } => $"{elapsed.Hours}h {elapsed.Minutes}m",
        { Minutes: > 0 } => $"{elapsed.Minutes}m",
        _ => "< 1m"
    };

    public static string Time(DateTimeOffset? value) => value?.ToString("u") ?? "Not recorded";
    public static string Ms(double value) => $"{value:N2} ms";
    public static string Wait(SessionSummary row) => row.WaitType is null ? "None observed" : $"{row.WaitType}: {row.WaitEvent}";
    public static string Age(DatabaseSample sample, DateTimeOffset? started)
    {
        if (started is null) return "—";
        var elapsed = sample.CollectedAt - started.Value;
        return elapsed < TimeSpan.Zero ? "Started during sample" : $"{elapsed.TotalSeconds:N2} s";
    }

    public static string Bytes(long bytes)
    {
        var units = new[] { "B", "KiB", "MiB", "GiB", "TiB", "PiB" };
        var value = (double)bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1) { value /= 1024; unit++; }
        return unit == 0 ? $"{bytes:N0} {units[unit]}" : $"{value:N2} {units[unit]}";
    }

    public static string Unavailable(string? code) => code switch
    {
        "database_monitor_unconfigured" => "No dedicated monitor connection is configured.",
        "database_monitor_configuration_invalid" => "The monitor connection configuration is invalid.",
        "database_monitor_unreachable" => "The dedicated database monitor could not connect.",
        "database_monitor_timeout" => "The database monitor did not respond within its time budget.",
        "database_monitor_insufficient_privilege" => "The monitor role cannot see the statistics or metadata required for this read.",
        "database_query_extension_missing" => "pg_stat_statements is not installed in this database.",
        "database_query_extension_unavailable" => "pg_stat_statements is installed but its statistics are unavailable.",
        _ => "Database diagnostics are unavailable."
    };
}
