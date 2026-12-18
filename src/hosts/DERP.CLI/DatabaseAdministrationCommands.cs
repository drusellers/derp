using System.CommandLine;
using System.CommandLine.Parsing;
using System.Text.Json;
using DERP.Abstractions;
using DERP.DatabaseAdministration;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private Command Database()
    {
        var root = new Command("database", "Read-only PostgreSQL diagnostics using ConnectionStrings__DerpMonitoring.");
        Add("status", "Inspect database health.", async (read, _, ct) => await read.Status(ct));

        var sessionKey = new Argument<string?>("session-key") { Arity = ArgumentArity.ZeroOrOne };
        var activityPage = new DatabasePageOptions();
        var activity = Add("activity", "List current sessions or inspect a session identity.", async (read, parse, ct) =>
            parse.GetValue(sessionKey) is { } key ? (object)await read.Session(key, ct) :
                await read.Activity(parse.GetValue(activityPage.Limit), parse.GetValue(activityPage.Offset), ct));
        activity.Arguments.Add(sessionKey);
        activityPage.AddTo(activity);

        var statementKey = new Argument<string?>("statement-key") { Arity = ArgumentArity.ZeroOrOne };
        var sort = new Option<string>("--sort") { DefaultValueFactory = _ => "total-time" };
        var text = new Option<bool>("--include-text") { Description = "Request protected representative text for one statement." };
        var queryPage = new DatabasePageOptions();
        var queries = Add("queries", "Rank statements or inspect one statement identity.", async (read, parse, ct) =>
        {
            if (parse.GetValue(statementKey) is { } key) return await read.Statement(key, parse.GetValue(text), ct);
            if (parse.GetValue(text)) throw new ArgumentException("Statement text requires a statement key.");
            return await read.Statements(parse.GetValue(sort)!, parse.GetValue(queryPage.Limit), parse.GetValue(queryPage.Offset), ct);
        });
        queries.Arguments.Add(statementKey);
        queries.Options.Add(sort);
        queries.Options.Add(text);
        queryPage.AddTo(queries);

        var lockPage = new DatabasePageOptions();
        lockPage.AddTo(Add("locks", "Inspect blocking and lock statistics.", async (read, p, ct) =>
            await read.Locks(p.GetValue(lockPage.Limit), p.GetValue(lockPage.Offset), ct)));
        AddStorage("storage", "Inspect database size and relation storage.", true);
        AddStorage("tables", "List physical table statistics.", false);
        var tableKey = new Argument<string>("table-key");
        Add("table", "Inspect one current relation identity.", async (read, p, ct) => await read.Table(p.GetValue(tableKey)!, ct))
            .Arguments.Add(tableKey);
        Add("migrations", "Compare applied and expected schema migrations.", async (read, _, ct) => await read.Migrations(ct));
        Add("extensions", "Inspect PostgreSQL extensions and capabilities.", async (read, _, ct) => await read.Extensions(ct));
        return root;

        void AddStorage(string name, string description, bool aggregate)
        {
            var page = new DatabasePageOptions();
            var schema = new Option<string?>("--schema");
            var command = Add(name, description, async (read, p, ct) => aggregate
                ? (object)await read.Storage(p.GetValue(schema), p.GetValue(page.Limit), p.GetValue(page.Offset), ct)
                : await read.Tables(p.GetValue(schema), p.GetValue(page.Limit), p.GetValue(page.Offset), ct));
            command.Options.Add(schema);
            page.AddTo(command);
        }

        Command Add(string name, string description, Func<IDatabaseDiagnostics, ParseResult, CancellationToken, Task<object>> run)
        {
            var command = new Command(name, description);
            BindDatabaseRead(command, run);
            root.Subcommands.Add(command);
            return command;
        }
    }

    private void BindDatabaseRead(Command command, Func<IDatabaseDiagnostics, ParseResult, CancellationToken, Task<object>> run)
    {
        commandEffects.AddOrUpdate(command, new(false));
        command.SetAction(async (parse, ct) =>
        {
            try
            {
                if (parse.GetValue(connection) is not null)
                    throw new ArgumentException("Use ConnectionStrings__DerpMonitoring, not --connection.");
                var options = new DatabaseMonitoringOptions(Environment.GetEnvironmentVariable("ConnectionStrings__DerpMonitoring"),
                    Enabled("DatabaseAdministration__EnableQueryText"));
                await using var host = new ServiceCollection().AddSingleton(options)
                    .AddSingleton<IOperationAuthorizer>(new DatabaseCliOperator(Enabled("DERP_DATABASE_MONITOR_QUERY_TEXT_GRANTED")))
                    .AddDatabaseAdministration().BuildServiceProvider(validateScopes: true);
                await using var scope = host.CreateAsyncScope();
                var result = await run(scope.ServiceProvider.GetRequiredService<IDatabaseDiagnostics>(), parse, ct);
                // JSON-escape protected SQL (including terminal control characters) even in the human output.
                if (result is StatementDetails { StatementText: { } sql } details && !JsonOutput(parse))
                    result = details with { StatementText = JsonSerializer.Serialize(sql) };
                new CliOutput(output).Write(result, JsonOutput(parse));
                return 0;
            }
            catch (DatabaseUnavailableException e)
            {
                if (JsonOutput(parse))
                    error.WriteLine(JsonSerializer.Serialize(new { code = e.Code, error = "Database diagnostics are unavailable." }, CliOutput.JsonOptions));
                else error.WriteLine($"Error [{e.Code}]: Database diagnostics are unavailable.");
                return 5;
            }
            catch (DatabaseReadException e) { return Failure(parse, 5, e.Message); }
            catch (UnauthorizedAccessException) { return Failure(parse, 2, "Database diagnostic access denied."); }
            catch (ArgumentException e) { return Failure(parse, 2, e.Message); }
            catch (KeyNotFoundException) { return Failure(parse, 3, "The database diagnostic identity was not found."); }
            catch (OperationCanceledException) { return Failure(parse, 130, "Command cancelled."); }
        });
        static bool Enabled(string name) => bool.TryParse(Environment.GetEnvironmentVariable(name), out var enabled) && enabled;
    }

    private sealed record DatabaseCliOperator(bool QueryTextGranted) : IOperationAuthorizer
    {
        public Task<bool> IsAllowed(string operation, Guid resourceId, CancellationToken ct = default) =>
            Task.FromResult(DatabasePermissions.All.Contains(operation) && (operation != DatabasePermissions.QueryText || QueryTextGranted));
    }

    private sealed class DatabasePageOptions
    {
        public Option<int> Limit { get; } = new("--limit") { DefaultValueFactory = _ => 50 };
        public Option<int> Offset { get; } = new("--offset");
        public void AddTo(Command command) { command.Options.Add(Limit); command.Options.Add(Offset); }
    }
}
