using Npgsql;

namespace DERP.Data;

public static class PostgresApplicationName
{
    private static readonly string[] Roles = ["api", "events", "scheduler", "ui"];
    private static readonly HashSet<string> Known = Enumerable.Range(1, (1 << Roles.Length) - 1)
        .Select(mask => ForRoles(Roles.Where((_, i) => (mask & (1 << i)) != 0)))
        .Concat(["derp/cli", "derp/migrations", "derp/tests", "derp/monitor", "derp/bootstrap"])
        .ToHashSet(StringComparer.Ordinal);

    public static string ForRoles(IEnumerable<string> roles) => "derp/" + string.Join("+", roles.Order(StringComparer.Ordinal));

    public static string Bucket(string? name) => name is not null && Known.Contains(name) ? name : "other / unknown";

    public static string Apply(string? connection, string applicationName, bool preserveTestLabel = false)
    {
        if (string.IsNullOrWhiteSpace(connection)) return string.Empty;
        var settings = new NpgsqlConnectionStringBuilder(connection);
        // The in-process CLI test harness shares the test database's connection pool with its fixture.
        if (preserveTestLabel && settings.ApplicationName == "derp/tests") return connection;
        settings.ApplicationName = applicationName;
        return settings.ConnectionString;
    }
}
