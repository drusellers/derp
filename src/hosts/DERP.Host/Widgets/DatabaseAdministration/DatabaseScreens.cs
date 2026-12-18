using System.Text.Json;
using DERP.Abstractions;
using DERP.DatabaseAdministration;
using DERP.UserInterfaceManagement;
using DERP.Web.UserInterfaceManagement;

namespace DERP.Web.Widgets.DatabaseAdministration;

public sealed record DatabasePageDefinition(string Key, string Page, string Title, string Permission,
    string? RouteIdentity = null, string? Parent = null, bool Paged = false);

public static class DatabaseScreens
{
    public const string Owner = "DERP.DatabaseAdministration";
    public const string Overview = "database.overview";
    public const string Activity = "database.activity";
    public const string Queries = "database.query-performance";
    public const string Locks = "database.locks";
    public const string Storage = "database.storage";
    public const string Migrations = "database.migrations";
    public const string Extensions = "database.extensions";
    public const string Session = "database.session-detail";
    public const string Statement = "database.query-detail";
    public const string Table = "database.table-detail";

    private static DatabasePageDefinition Page(string key, string page, string title, string permission,
        string? routeIdentity = null, string? parent = null, bool paged = false) =>
        new(key, "/Administration/Database/" + page, title, permission, routeIdentity, parent, paged);

    public static IReadOnlyList<DatabasePageDefinition> All { get; } = Array.AsReadOnly(new[]
    {
        Page(Overview, "Index", "Database Overview", DatabasePermissions.Health),
        Page(Activity, "Activity", "Activity", DatabasePermissions.Activity, paged: true),
        Page(Queries, "Queries", "Query Performance", DatabasePermissions.Queries, paged: true),
        Page(Locks, "Locks", "Locks & Blocking", DatabasePermissions.Activity, paged: true),
        Page(Storage, "Storage", "Storage", DatabasePermissions.Catalog, paged: true),
        Page(Migrations, "Migrations", "Migrations", DatabasePermissions.Catalog),
        Page(Extensions, "Extensions", "Extensions", DatabasePermissions.Catalog),
        Page(Session, "Session", "Session Detail", DatabasePermissions.Activity, "sessionKey", Activity),
        Page(Statement, "Statement", "Query Detail", DatabasePermissions.Queries, "statementKey", Queries),
        Page(Table, "Table", "Table Statistics", DatabasePermissions.Catalog, "tableKey", Storage)
    });

    public static DatabasePageDefinition For(string key) => All.Single(p => p.Key == key);
}

public sealed record DatabasePanelArguments(string? Identity = null, string? Sort = null, string? Schema = null, int Limit = 50,
    int Offset = 0, bool IncludeText = false);

public interface IDatabasePanel<T>
{
    DatabasePanelArguments PanelArguments { get; }
}

public sealed class DatabaseWorkspaceServices(ScreenComposer composer, IOperationAuthorizer authorizer, DatabaseMonitoringOptions options,
    IDatabaseDiagnostics diagnostics, RequestDataLoader cache)
{
    public ScreenComposer Composer => composer;
    public IOperationAuthorizer Authorizer => authorizer;
    public bool QueryTextEnabled => options.EnableQueryText;

    public async Task<T> Load<T>(DatabasePanelDefinition<T> panel, DatabasePanelArguments arguments, CancellationToken ct) where T : class
    {
        if (arguments.IncludeText && (!QueryTextEnabled || !await authorizer.IsAllowed(DatabasePermissions.QueryText, Guid.Empty, ct)))
            throw new UnauthorizedAccessException();
        return await cache.GetAsync(panel.Page.Key, arguments, panel.Page.Permission, Guid.Empty, token => panel.Read(diagnostics, arguments, token), ct);
    }
}

public sealed record DatabasePanelDefinition<T>(DatabasePageDefinition Page, Func<IDatabaseDiagnostics, DatabasePanelArguments, CancellationToken, Task<T>> Read,
    Func<T, DatabaseSample> Sample, Func<T, bool>? HasMore = null) where T : class;

public sealed class DatabaseWidgetLoader<T>(DatabaseWorkspaceServices services, DatabasePanelDefinition<T> definition)
    : IWidgetLoader<IDatabasePanel<T>, T> where T : class
{
    public Task<T> LoadAsync(IDatabasePanel<T> context, CancellationToken ct) => services.Load(definition, context.PanelArguments, ct);
}

public sealed class DatabaseScreenContextAdapter<T>(DatabasePanelDefinition<T> definition) : IScreenContextAdapter where T : class
{
    private sealed record Context(DatabasePanelArguments PanelArguments) : IDatabasePanel<T>;

    public string Key => definition.Page.Key;
    public Task<ResolvedScreenContext> ResolveAsync(JsonElement arguments, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var identity = definition.Page.RouteIdentity is null ? null : arguments.GetProperty("identity").GetString();
        // Resolution only computes a route. It neither checks current PostgreSQL identity existence nor loads SQL.
        return Task.FromResult(new ResolvedScreenContext(new Context(new(Identity: identity)), Guid.Empty));
    }
}

public sealed class DatabaseOverviewContextArguments;
public sealed record DatabaseDetailContextArguments(string Identity);
