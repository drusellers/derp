using System.CommandLine;
using System.Text.Json;
using DERP.ApplicationComposition;
using DERP.GL;
using Npgsql;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private Command Ledgers()
    {
        var group = new Command("ledger", "Explicit financial books setup. USD accrual; one active company per database.");
        var show = new Command("show", "Read configured books, or null when no setup exists.");
        BindHost(show, false, async (connection, who, _, ct) =>
        {
            await using var source = NpgsqlDataSource.Create(connection);
            return new(await new FinancialBooksOperations(source, TimeProvider.System, new CliActor(who),
                new TrustedLocalWorkflowAuthorizer(), new LocalFinancialCompanyBinding(source)).Get(ct));
        });
        group.Subcommands.Add(show);
        var company = new Command("database-company", "Read the optional persisted company UUID; this does not configure or rebind books.");
        BindHost(company, false, async (connection, _, _, ct) =>
        {
            await using var source = NpgsqlDataSource.Create(connection);
            return new(await new LocalFinancialCompanyBinding(source).GetCompanyId(ct));
        });
        group.Subcommands.Add(company);
        var file = Required("--file", "InitializeFinancialBooks JSON including stable command, company, ledger, chart and calendar UUIDs; '-' reads stdin.");
        var initialize = new Command("initialize", "Atomically initialize financial books, without creating accounts, periods or balances.") { file };
        BindHost(initialize, true, async (connection, who, parse, ct) =>
        {
            var path = parse.GetValue(file)!;
            var json = path == "-" ? await input.ReadToEndAsync(ct) : await File.ReadAllTextAsync(path, ct);
            var request = JsonSerializer.Deserialize<InitializeFinancialBooks>(json, CliOutput.JsonOptions)
                ?? throw new ArgumentException("A financial books request is required.");
            await using var source = NpgsqlDataSource.Create(connection);
            return new(await new FinancialBooksOperations(source, TimeProvider.System, new CliActor(who),
                new TrustedLocalWorkflowAuthorizer(), new LocalFinancialCompanyBinding(source)).Initialize(request, ct));
        });
        group.Subcommands.Add(initialize);
        return group;
    }
}
