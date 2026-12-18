using DERP.DatabaseAdministration;
using DERP.UserInterfaceManagement;

namespace DERP.Web.Widgets.DatabaseAdministration;

public static class DatabaseUiRegistration
{
    public static void AddDatabaseWorkspace(this IServiceCollection services)
    {
        services.AddScoped<DatabaseWorkspaceServices>();
        Panel<DatabaseStatus>(DatabaseScreens.Overview, (q, _, ct) => q.Status(ct), d => d.Sample, null,
            ("connection-status", "Connection and server", "_Connection"),
            ("connection-utilization", "Connection utilization", "_Connections"),
            ("storage-summary", "Database size", "_DatabaseSize"),
            ("cache-hit-ratio", "Buffer hit ratio", "_Cache"),
            ("transaction-counters", "Transaction counters", "_Transactions"),
            ("blocking-summary", "Activity and blocking", "_ActivitySummary"));
        services.AddSingleton(new CollectionScreenDefinition(DatabaseScreens.Overview, "Database Overview", DatabaseScreens.Owner,
            typeof(IDatabasePanel<DatabaseStatus>), DatabasePermissions.Health, DatabaseScreens.For(DatabaseScreens.Overview).Page));

        Panel<ActivitySnapshot>(DatabaseScreens.Activity, (q, a, ct) => q.Activity(a.Limit, a.Offset, ct),
            d => d.Sessions.Sample, d => d.Sessions.HasMore, ("sessions", "Sessions and host roles", "_Sessions"));
        Panel<StatementSnapshot>(DatabaseScreens.Queries, (q, a, ct) => q.Statements(a.Sort ?? "total-time", a.Limit, a.Offset, ct),
            d => d.Statements.Sample, d => d.Statements.HasMore, ("statements", "Ranked query statistics", "_Statements"));
        Panel<LockSnapshot>(DatabaseScreens.Locks, (q, a, ct) => q.Locks(a.Limit, a.Offset, ct),
            d => d.Waiting.Sample, d => d.Waiting.HasMore, ("blocking", "Lock waits and blockers", "_Locks"));
        Panel<StorageSnapshot>(DatabaseScreens.Storage, (q, a, ct) => q.Storage(a.Schema, a.Limit, a.Offset, ct),
            d => d.Tables.Sample, d => d.Tables.HasMore, ("tables", "Schema storage and physical tables", "_Storage"));
        Panel<MigrationSnapshot>(DatabaseScreens.Migrations, (q, _, ct) => q.Migrations(ct),
            d => d.Sample, null, ("migration-status", "Migration status", "_Migrations"));
        Panel<ExtensionSnapshot>(DatabaseScreens.Extensions, (q, _, ct) => q.Extensions(ct),
            d => d.Sample, null, ("capabilities", "Database capabilities", "_Extensions"));

        Panel<SessionDetails>(DatabaseScreens.Session, (q, a, ct) => q.Session(a.Identity!, ct),
            d => d.Sample, null, ("session", "Session detail", "_Session"));
        Panel<StatementDetails>(DatabaseScreens.Statement, (q, a, ct) => q.Statement(a.Identity!, a.IncludeText, ct),
            d => d.Sample, null, ("statement", "Statement detail", "_Statement"));
        Panel<TableDetails>(DatabaseScreens.Table, (q, a, ct) => q.Table(a.Identity!, ct),
            d => d.Sample, null, ("table", "Table statistics", "_Table"));

        void Panel<T>(string key, Func<IDatabaseDiagnostics, DatabasePanelArguments, CancellationToken, Task<T>> read,
            Func<T, DatabaseSample> sample, Func<T, bool>? hasMore,
            params (string Key, string Label, string Partial)[] widgets) where T : class
        {
            var page = DatabaseScreens.For(key);
            var identity = page.RouteIdentity;
            var regions = key == DatabaseScreens.Overview ? new[] { "summary", "main", "aside" } : ["main"];
            services.AddSingleton(new DatabasePanelDefinition<T>(page, read, sample, hasMore));
            services.AddSingleton(new ScreenDefinition(key, regions));
            services.AddSingleton(new ScreenAddressDefinition(key, "page:/Pages" + page.Page + ".cshtml", page.Title,
                DatabaseScreens.Owner, "Authorized read-only PostgreSQL database diagnostics.", new PageTarget(page.Page), key,
                identity is null ? [] : [new("identity", identity, "opaque-key")], page.Permission));
            services.AddSingleton(new ScreenContextDefinition(key,
                identity is null ? typeof(DatabaseOverviewContextArguments) : typeof(DatabaseDetailContextArguments),
                [new(key, typeof(IDatabasePanel<T>))]));
            services.AddScoped<IScreenContextAdapter, DatabaseScreenContextAdapter<T>>();
            services.AddScoped<DatabaseWidgetLoader<T>>();
            foreach (var (widget, i) in widgets.Select((value, i) => (value, i)))
            {
                var widgetKey = "database." + widget.Key;
                services.AddSingleton(WidgetDefinition.Create<IDatabasePanel<T>, T, DatabaseWidgetLoader<T>>(widgetKey,
                    widget.Label, DatabaseScreens.Owner, "/Views/DatabaseAdministration/" + widget.Partial + ".cshtml",
                    page.Permission, regions, _ => Guid.Empty));
                services.AddSingleton(new DefaultWidgetPlacement(key, key == DatabaseScreens.Overview && i < 2 ? "summary" : "main", widgetKey, i));
            }
        }
    }
}
