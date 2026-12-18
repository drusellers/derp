using DERP.Abstractions.Modules;
using DERP.DatabaseAdministration;

namespace DERP.Web.Api;

public static class DatabaseAdministrationApiEndpoints
{
    public static void MapDatabaseAdministrationApi(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/database").WithTags("Database Administration");
        group.AddEndpointFilter(async (invocation, next) =>
        {
            invocation.HttpContext.Response.Headers.CacheControl = "no-store";
            try { return await next(invocation); }
            catch (DatabaseUnavailableException ex) { return Problem(503, ex.Code, "Database diagnostics are unavailable."); }
            catch (UnauthorizedAccessException) { return Problem(403, "database_access_denied", "Database diagnostics access denied."); }
            catch (KeyNotFoundException) { return Problem(404, "database_identity_not_found", "The database diagnostic identity was not found."); }
            catch (ArgumentException ex)
            {
                return Problem(400, "database_invalid_input", "Invalid diagnostic input.",
                    new Dictionary<string, object?> { ["errors"] = new[] { ex.Message } });
            }
            catch (DatabaseReadException) { return Problem(500, "database_read_failed", "The database read could not be completed."); }
        });

        Bind(group.MapGet("/status", async (IDatabaseDiagnostics read, CancellationToken ct) => Ok(await read.Status(ct))), "status");
        Bind(group.MapGet("/activity", async (IDatabaseDiagnostics read, CancellationToken ct, int limit = 50, int offset = 0) =>
            Ok(await read.Activity(limit, offset, ct))), "activity");
        Bind(group.MapGet("/activity/{sessionKey}", async (string sessionKey, IDatabaseDiagnostics read, CancellationToken ct) =>
            Ok(await read.Session(sessionKey, ct))), "session");
        Bind(group.MapGet("/queries", async (IDatabaseDiagnostics read, CancellationToken ct, string sort = "total-time", int limit = 50, int offset = 0) =>
            Ok(await read.Statements(sort, limit, offset, ct))), "statements");
        Bind(group.MapGet("/queries/{statementKey}", async (string statementKey, IDatabaseDiagnostics read, CancellationToken ct, bool includeText = false) =>
            Ok(await read.Statement(statementKey, includeText, ct))), "statement");
        Bind(group.MapGet("/locks", async (IDatabaseDiagnostics read, CancellationToken ct, int limit = 50, int offset = 0) =>
            Ok(await read.Locks(limit, offset, ct))), "locks");
        Bind(group.MapGet("/storage", async (IDatabaseDiagnostics read, CancellationToken ct, string? schema = null, int limit = 50, int offset = 0) =>
            Ok(await read.Storage(schema, limit, offset, ct))), "storage");
        Bind(group.MapGet("/storage/tables", async (IDatabaseDiagnostics read, CancellationToken ct, string? schema = null, int limit = 50, int offset = 0) =>
            Ok(await read.Tables(schema, limit, offset, ct))), "tables");
        Bind(group.MapGet("/storage/tables/{tableKey}", async (string tableKey, IDatabaseDiagnostics read, CancellationToken ct) =>
            Ok(await read.Table(tableKey, ct))), "table");
        Bind(group.MapGet("/migrations", async (IDatabaseDiagnostics read, CancellationToken ct) => Ok(await read.Migrations(ct))), "migrations");
        Bind(group.MapGet("/extensions", async (IDatabaseDiagnostics read, CancellationToken ct) => Ok(await read.Extensions(ct))), "extensions");
    }

    private static IResult Problem(int status, string code, string title, Dictionary<string, object?>? extensions = null)
    {
        extensions ??= [];
        extensions["code"] = code;
        return Results.Problem(statusCode: status, type: "urn:derp:problem:" + code, title: title, extensions: extensions);
    }

    private static IResult Ok<T>(T value) => Results.Ok(ApiDocument<T>.Create(value));

    private static void Bind(RouteHandlerBuilder endpoint, string operation)
    {
        var key = "database." + operation;
        endpoint.WithName(key).WithMetadata(new ModuleOperationAdapterMetadata("DERP.DatabaseAdministration", key))
            .AsPlatformEndpoint("Read-only PostgreSQL database administration.");
    }
}
