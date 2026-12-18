using DERP.Abstractions.Modules;
using DERP.DatabaseAdministration;

namespace DERP.ModuleDeclarations;

public sealed class DatabaseAdministrationModule : IModule
{
    public ModuleDefinition Definition { get; } = new("database-administration", "DERP.DatabaseAdministration", "Database Administration",
        "Read-only PostgreSQL health, activity and catalog diagnostics.", "platform")
    {
        Dependencies = ["DERP.Abstractions", "DERP.Data"],
        PublicSurfaceReviewed = true,
        CliRoots = ["database"],
        Permissions =
        [
            new(DatabasePermissions.Health, "Inspect basic database health and aggregate metrics."),
            new(DatabasePermissions.Activity, "Inspect session metadata and blocking, without live SQL."),
            new(DatabasePermissions.Queries, "Inspect execution statistics and statement identities."),
            new(DatabasePermissions.QueryText, "Inspect representative statement text when explicitly enabled."),
            new(DatabasePermissions.Catalog, "Inspect relation, migration and extension metadata.")
        ],
        Operations =
        [
            Query(nameof(IDatabaseDiagnostics.Status), "status", DatabasePermissions.Health),
            Query(nameof(IDatabaseDiagnostics.Activity), "activity", DatabasePermissions.Activity),
            Query(nameof(IDatabaseDiagnostics.Session), "session", DatabasePermissions.Activity),
            Query(nameof(IDatabaseDiagnostics.Statements), "statements", DatabasePermissions.Queries),
            Query(nameof(IDatabaseDiagnostics.Statement), "statement", DatabasePermissions.Queries),
            Query(nameof(IDatabaseDiagnostics.Locks), "locks", DatabasePermissions.Activity),
            Query(nameof(IDatabaseDiagnostics.Storage), "storage", DatabasePermissions.Catalog),
            Query(nameof(IDatabaseDiagnostics.Tables), "tables", DatabasePermissions.Catalog),
            Query(nameof(IDatabaseDiagnostics.Table), "table", DatabasePermissions.Catalog),
            Query(nameof(IDatabaseDiagnostics.Migrations), "migrations", DatabasePermissions.Catalog),
            Query(nameof(IDatabaseDiagnostics.Extensions), "extensions", DatabasePermissions.Catalog)
        ]
    };

    private static ModuleOperationDefinition Query(string method, string key, string permission)
    {
        var type = typeof(IDatabaseDiagnostics);
        return ModuleOperation.ForMethod(type, "database." + key, method, "Authorized read-only PostgreSQL diagnostics.",
            ModuleOperationKind.Query, method, type.GetMethod(method)!.GetParameters().Select(p => p.ParameterType).ToArray(), [permission]);
    }
}
