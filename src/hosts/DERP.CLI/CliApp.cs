using System.CommandLine;
using System.CommandLine.Parsing;
using System.Globalization;
using System.Text.Json;
using DERP.Abstractions;
using DERP.Abstractions.Runtime;
using DERP.Abstractions.Modules;
using DERP.ModuleDeclarations;
using DERP.GL;
using DERP.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DERP.CLI;

/// <summary>Trusted local administration host. Database credentials confer access; actor is an audit label, not authentication.</summary>
public sealed partial class CliApp(TextReader input, TextWriter output, TextWriter error)
{
    private sealed record CommandEffect(bool Writes);
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Command, CommandEffect> commandEffects = new();
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Command, ModuleOperationAdapterMetadata> operationBindings = new();
    private void DescribeOperation(Command command, string owner, string operationId, string? coverageLimit = null) =>
        operationBindings.Add(command, new(owner, operationId) { CoverageLimit = coverageLimit });

    private readonly Option<bool> json = new("--json") { Description = "Write structured JSON results.", Recursive = true };
    private readonly Option<string?> connection = new("--connection")
    {
        Description = "Explicit PostgreSQL connection string; otherwise ConnectionStrings__Derp or a selected dedicated development database.", Recursive = true
    };
    private readonly Option<string?> actor = new("--actor")
    {
        Description = "Audit actor for writes; otherwise DERP_ACTOR. This is not authentication.", Recursive = true
    };

    public async Task<int> RunAsync(string[] args, CancellationToken cancellationToken = default)
    {
        using var execution = OperationExecution.BeginOrigin(OperationInterface.Cli, OperationHost.Cli);
        var root = CreateRoot();
        return await root.Parse(args).InvokeAsync(new InvocationConfiguration
        {
            Output = output, Error = error, EnableDefaultExceptionHandler = false
        }, cancellationToken);
    }

    private RootCommand CreateRoot()
    {
        var root = new RootCommand("DERP administration CLI");
        root.Options.Add(json);
        root.Options.Add(connection);
        root.Options.Add(actor);
        var gl = new Command("gl", "General Ledger accounts, journals and posted-only inquiry.");
        root.Subcommands.Add(gl);
        root.Subcommands.Add(Modules(root));
        var reference = new Command("reference", "Export registered command reference as JSON without opening a database.");
        reference.SetAction(_ => output.WriteLine(GetReferenceJson()));
        root.Subcommands.Add(reference);
        root.Subcommands.Add(Events());
        root.Subcommands.Add(Runtime());
        root.Subcommands.Add(Database());
        root.Subcommands.Add(Development());
        root.Subcommands.Add(Jobs());
        root.Subcommands.Add(Customers());
        root.Subcommands.Add(Vendors());
        root.Subcommands.Add(Items());
        root.Subcommands.Add(Warehouses());
        root.Subcommands.Add(WarehouseWork());
        root.Subcommands.Add(Configuration());
        root.Subcommands.Add(Llm());
        root.Subcommands.Add(Purchasing());
        root.Subcommands.Add(Planning());
        root.Subcommands.Add(DataLoad());
        root.Subcommands.Add(FunctionalDesign());
        root.Subcommands.Add(Payables());
        root.Subcommands.Add(Sales());
        root.Subcommands.Add(PaymentTerms());
        root.Subcommands.Add(Receivables());
        root.Subcommands.Add(Stock());
        root.Subcommands.Add(Edi());
        gl.Subcommands.Add(Accounts());
        gl.Subcommands.Add(Ledgers());
        gl.Subcommands.Add(Journals());
        gl.Subcommands.Add(Periods());
        gl.Subcommands.Add(Dimensions());
        gl.Subcommands.Add(FinancialInquiries());
        var asOf = Required("--as-of", "Inclusive accounting date (yyyy-MM-dd).");
        var dimensionSet = new Option<Guid?>("--dimension-set");
        var trial = new Command("trial-balance", "Posted account balances, including inactive and zero-balance accounts.") { asOf, dimensionSet };
        Bind(trial, false, async (db, parse, ct) =>
            new(await new GlReports(db).TrialBalanceAsync(Date(parse.GetValue(asOf)!), ct, parse.GetValue(dimensionSet))));
        DescribeOperation(trial, "DERP.GL", GLPublicSurface.TrialBalanceOperationId);
        gl.Subcommands.Add(trial);
        return root;
    }

    private void Bind(Command command, bool writes,
        Func<GlDbContext, ParseResult, CancellationToken, Task<CommandResult>> action)
        => Bind(command, writes, action, (services, configure) => services.AddDerpGl(configure));

    private void Bind<TContext>(Command command, bool writes,
        Func<TContext, ParseResult, CancellationToken, Task<CommandResult>> action,
        Action<IServiceCollection, Action<DerpDataOptions>> register) where TContext : DbContext
    {
        BindHost(command, writes, async (connectionString, actorId, parse, ct) =>
        {
            var services = new ServiceCollection();
            services.AddSingleton<ICurrentActor>(new CliActor(actorId));
            services.AddSingleton<IOperationAuthorizer>(new TrustedLocalWorkflowAuthorizer());
            services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
            DERP.ApplicationComposition.ApplicationServiceRegistration.AddDerpApplicationServices(services);
            register(services, options =>
            {
                options.ConnectionString = connectionString;
                // Explicit report transactions and non-idempotent writes must not be replayed automatically.
                options.EnableRetryOnFailure = false;
            });
            await using var provider = services.BuildServiceProvider(validateScopes: true);
            await using var scope = provider.CreateAsyncScope();
            return await action(scope.ServiceProvider.GetRequiredService<TContext>(), parse, ct);
        });
    }

    private void BindHost(Command command, bool writes,
        Func<string, string, ParseResult, CancellationToken, Task<CommandResult>> action,
        Action<CommandResult, ParseResult>? renderHuman = null)
    {
        commandEffects.AddOrUpdate(command, new(writes));
        command.SetAction(async (parse, ct) =>
        {
            try
            {
                var connectionString = parse.GetValue(connection) ?? Environment.GetEnvironmentVariable("ConnectionStrings__Derp");
                connectionString ??= SelectedDevelopmentConnection();
                if (string.IsNullOrWhiteSpace(connectionString))
                    throw new ArgumentException("Set --connection or ConnectionStrings__Derp explicitly. The CLI never creates or migrates databases.");
                var actorId = parse.GetValue(actor) ?? Environment.GetEnvironmentVariable("DERP_ACTOR");
                if (writes && (string.IsNullOrWhiteSpace(actorId) || actorId.Length > 200))
                    throw new ArgumentException("Writes require --actor or DERP_ACTOR (1–200 characters).");
                var tagged = PostgresApplicationName.Apply(connectionString, "derp/cli", preserveTestLabel: true);
                var result = await action(tagged, actorId ?? "cli-read-only", parse, ct);
                if (!JsonOutput(parse) && renderHuman is not null) renderHuman(result, parse);
                else new CliOutput(output).Write(result.Value, JsonOutput(parse));
                return result.ExitCode;
            }
            catch (DERP.DataLoader.DataLoadOutcomeUnknownException exception) { return Failure(parse, 5, exception.Message); }
            catch (DERP.DataLoader.DataLoadException exception) { return DataLoadFailure(parse, exception); }
            catch (OperationCanceledException) { return Failure(parse, 130, "Command cancelled."); }
            catch (KeyNotFoundException exception) { return Failure(parse, 3, exception.Message); }
            catch (DERP.Abstractions.OperationBlockedException exception)
            {
                new CliOutput(output).Write(new { exception.Message, exception.Evaluation }, parse.GetValue(json));
                return 2;
            }
            catch (DERP.Stock.StockBlockedException exception)
            {
                new CliOutput(output).Write(new { exception.Message, exception.Evaluation }, parse.GetValue(json));
                return 2;
            }
            catch (DERP.Tax.TaxProviderException) { return Failure(parse, 5, "Tax provider failed; no new tax calculation was applied. Check provider configuration before retrying."); }
            catch (DecisionEvaluationException) { return Failure(parse, 5, "Decision evaluation failed due to a dependency error; no business acceptance/rejection was recorded."); }
            catch (UnauthorizedAccessException) { return Failure(parse, 2, "Operation denied."); }
            catch (DERP.EdiIntegration.EdiProcessingException exception)
            {
                error.WriteLine(JsonOutput(parse)
                    ? JsonSerializer.Serialize(new { code = exception.Code, error = exception.Message, reference = exception.Reference }, CliOutput.JsonOptions)
                    : $"Error [{exception.Code}]: {exception.Message}");
                return exception.Code is "transient-processing-failure" or "processing-outcome-unknown" ? 5 : 2;
            }
            catch (DbUpdateConcurrencyException) { return Failure(parse, 4, "The document changed. Reload it before retrying."); }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or FormatException or JsonException or IOException or OverflowException)
            { return Failure(parse, 2, exception.Message); }
            catch (DbUpdateException) { return Failure(parse, 5, "Database write failed. Check references, unique keys and constraints; no automatic retry was attempted."); }
            catch (NpgsqlException) { return Failure(parse, 5, "Database operation failed. Check the connection, permissions and applied migrations."); }
        });
    }

    private int Failure(ParseResult parse, int code, string message)
    {
        error.WriteLine(JsonOutput(parse)
            ? JsonSerializer.Serialize(new { code, error = message }, CliOutput.JsonOptions)
            : $"Error: {message}");
        return code;
    }

    private static Option<string> Required(string name, string description) => new(name) { Required = true, Description = description };
    private static DateOnly Date(string value) => DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture,
        DateTimeStyles.None, out var date) && date != default
        ? date : throw new ArgumentException("Dates must use yyyy-MM-dd and be nonzero.");
    private static decimal Amount(string? value) => value is null ? 0 : decimal.Parse(value,
        NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
    private static Task<Account> AccountAsync(GlDbContext db, string number, CancellationToken ct) =>
        AccountMasters(db).GetByNumber(number, ct);
    private static async Task<JournalEntry> JournalAsync(GlDbContext db, Guid id, CancellationToken ct) =>
        await db.JournalEntries.Include(j => j.Postings).SingleOrDefaultAsync(j => j.Id == id, ct)
            ?? throw new KeyNotFoundException($"Journal '{id}' was not found.");
    private sealed record CliActor(string ActorId) : ICurrentActor;
    private sealed record CommandResult(object Value, int ExitCode = 0);
}
