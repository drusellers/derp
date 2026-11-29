using System.CommandLine;
using System.CommandLine.Parsing;
using System.Text.Json;
using DERP.DataLoader;
using Npgsql;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private Command DataLoad()
    {
        var group = new Command("data-load", "Validate, preview and atomically load a version-1 data directory; never creates or migrates a database.");
        foreach (var verb in new[] { "validate", "preview", "run" })
        {
            var directory = new Argument<string>("directory") { DefaultValueFactory = _ => "data", Description = "Directory containing manifest.json; defaults to ./data." };
            var command = new Command(verb, verb switch
            {
                "validate" => "Offline dataset validation; no database or actor required.",
                "preview" => "Read-only advisory database change plan; execution rechecks current state.",
                _ => "Atomic load; default upsert. Requires a migrated target and explicit audit actor."
            }) { directory };
            if (verb == "validate")
            {
                command.SetAction(async (p, ct) =>
                {
                    try
                    {
                        var data = await new DataDirectoryReader().ReadAsync(p.GetValue(directory)!, ct);
                        if (p.GetValue(json)) new CliOutput(output).Write(new
                        {
                            valid = true, formatVersion = 1, data.Company,
                            counts = new { customers = data.Customers.Length, vendors = data.Vendors.Length, items = data.Items.Length,
                                warehouses = data.Warehouses.Length, accounts = data.Accounts.Length,
                                postingAccounts = data.PostingAccounts.Length, supplierItems = data.SupplierItems.Length }
                        }, true);
                        else new DataLoadOutput(output).Validation(data, p.GetValue(directory)!);
                        return 0;
                    }
                    catch (DataLoadException ex) { return DataLoadFailure(p, ex); }
                    catch (OperationCanceledException) { return Failure(p, 130, "Command cancelled."); }
                    catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
                    { return Failure(p, 2, "Cannot read the selected data directory: " + ex.Message); }
                });
            }
            else
            {
                var mode = new Option<string>("--mode") { DefaultValueFactory = _ => "upsert", Description = "insert-only skips existing; update-only skips missing; upsert creates/updates." };
                mode.AcceptOnlyFromAmong("insert-only", "update-only", "upsert");
                var environment = new Option<string?>("--environment") { Description = "Exact configuration scope; omitted means global, never inferred from the host environment." };
                command.Options.Add(mode); command.Options.Add(environment);
                var detailed = new Option<bool>("--detailed") { Description = "Show individual record actions and skip reasons in the human-readable report." };
                command.Options.Add(detailed);
                BindHost(command, verb == "run", async (connectionString, actorId, p, ct) =>
                {
                    await using var source = NpgsqlDataSource.Create(connectionString);
                    var loader = new DERP.DataLoader.DataLoader(source, TimeProvider.System, new CliActor(actorId), new TrustedLocalWorkflowAuthorizer());
                    var options = new LoadOptions(p.GetValue(mode) switch
                    {
                        "insert-only" => LoadMode.InsertOnly, "update-only" => LoadMode.UpdateOnly, _ => LoadMode.Upsert
                    }, ConfigurationScope(p.GetValue(environment)));
                    return new(verb == "preview"
                        ? await loader.PreviewAsync(p.GetValue(directory)!, options, ct)
                        : await loader.LoadAsync(p.GetValue(directory)!, options, ct));
                }, renderHuman: (result, p) => new DataLoadOutput(output)
                    .Result((LoadResult)result.Value, p.GetValue(directory)!, p.GetValue(detailed)));
            }
            group.Subcommands.Add(command);
        }
        return group;
    }

    private int DataLoadFailure(ParseResult parse, DataLoadException exception)
    {
        if (parse.GetValue(json))
            error.WriteLine(JsonSerializer.Serialize(new { code = 2, error = "Dataset validation failed; no changes committed.", diagnostics = exception.Diagnostics }, CliOutput.JsonOptions));
        else new DataLoadOutput(error).Failure(exception);
        return 2;
    }
}
