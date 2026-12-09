using System.CommandLine;
using System.CommandLine.Parsing;
using DERP.GL;
using Npgsql;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private Command Periods()
    {
        var group = new Command("period", "Calendar-month setup and audited posting locks. Closing does not change balances.");
        var year = new Option<int>("--year") { Required = true, Description = "Calendar year (1–9999)." };
        var list = new Command("list", "List the twelve configured months, including version tokens.") { year };
        BindPeriod(list, false, async (service, p, ct) => new(await service.List(p.GetValue(year), ct)), (result, _) =>
        {
            var rows = (IReadOnlyList<LedgerPeriod>)result.Value;
            if (rows.Count == 0) output.WriteLine("No accounting periods configured. Create the year before posting.");
            foreach (var row in rows)
                output.WriteLine($"{row.Label}: {row.Status} | {row.StartDate:yyyy-MM-dd}–{row.EndDate:yyyy-MM-dd} | ID {row.Id} | Version {row.Version}");
        });
        group.Subcommands.Add(list);

        var createYear = new Option<int>("--year") { Required = true };
        var createId = CallerId("--command-id");
        var create = new Command("create-year", "Create twelve Future monthly periods atomically; open each explicitly before posting.") { createYear, createId };
        BindPeriod(create, true, async (service, p, ct) => new(await service.CreateYear(p.GetValue(createId), p.GetValue(createYear), ct)));
        group.Subcommands.Add(create);

        foreach (var (name, operation) in new[] { ("open", "OpenPeriod"), ("restrict", "RestrictPeriod"), ("close", "ClosePeriod"), ("reopen", "ReopenPeriod"), ("permanently-close", "PermanentlyClosePeriod") })
        {
            var id = new Argument<Guid>("id");
            var commandId = CallerId("--command-id");
            var version = new Option<Guid>("--version") { Required = true, Description = "Expected period version from list/show." };
            var reason = Required("--reason", "Single-line reason (1–500 characters), retained in history.");
            var command = new Command(name, "Change the period posting lock with an audit reason.") { id, commandId, version, reason };
            BindPeriod(command, true, async (service, p, ct) => new(operation switch
            {
                "OpenPeriod" => await service.Open(p.GetValue(commandId), p.GetValue(id), p.GetValue(version), p.GetValue(reason)!, ct),
                "RestrictPeriod" => await service.Restrict(p.GetValue(commandId), p.GetValue(id), p.GetValue(version), p.GetValue(reason)!, ct),
                "ClosePeriod" => await service.Close(p.GetValue(commandId), p.GetValue(id), p.GetValue(version), p.GetValue(reason)!, ct),
                "ReopenPeriod" => await service.Reopen(p.GetValue(commandId), p.GetValue(id), p.GetValue(version), p.GetValue(reason)!, ct),
                _ => await service.PermanentlyClose(p.GetValue(commandId), p.GetValue(id), p.GetValue(version), p.GetValue(reason)!, ct)
            }));
            group.Subcommands.Add(command);
        }
        var showId = new Argument<Guid>("id");
        var show = new Command("show", "Inspect a month, its GL drafts and latest history.") { showId };
        BindPeriod(show, false, async (service, p, ct) => new(await service.Detail(p.GetValue(showId), ct)));
        group.Subcommands.Add(show);
        var historyYear = new Option<int>("--year") { Required = true };
        var limit = new Option<int>("--limit") { DefaultValueFactory = _ => 100 };
        var offset = new Option<int>("--offset") { DefaultValueFactory = _ => 0 };
        var history = new Command("history", "Read retained history, latest first (limit 1–200).") { historyYear, limit, offset };
        BindPeriod(history, false, async (service, p, ct) => new(await service.History(p.GetValue(historyYear), p.GetValue(limit), p.GetValue(offset), ct)));
        group.Subcommands.Add(history);
        return group;
    }

    private void BindPeriod(Command command, bool writes,
        Func<GlPeriodOperations, ParseResult, CancellationToken, Task<CommandResult>> action,
        Action<CommandResult, ParseResult>? renderHuman = null) =>
        BindHost(command, writes, async (connectionString, who, p, ct) =>
        {
            await using var source = NpgsqlDataSource.Create(connectionString);
            return await action(new GlPeriodOperations(source, TimeProvider.System, new CliActor(who), new TrustedLocalWorkflowAuthorizer()), p, ct);
        }, renderHuman);
}
