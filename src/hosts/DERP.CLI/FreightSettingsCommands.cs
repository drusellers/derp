using System.CommandLine;
using DERP.OrderToCash;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private void AddFreightSettingsCommands(Command sales)
    {
        var settings = new Command("freight-settings", "Read/save demo carriers and service levels; preserves the origin warehouse.");
        foreach (var verb in new[] { "show", "save-catalog", "save-ship-via" })
        {
            var environment = new Option<string?>("--environment") { Description = "Exact scope; omitted means global." };
            var file = Required("--file", "SaveFreightCatalog or SaveShipViaCatalog JSON with expectedVersion; '-' for stdin.");
            var command = new Command(verb) { environment };
            if (verb != "show") command.Options.Add(file);
            BindHost(command, verb != "show", async (connection, actor, p, ct) =>
            {
                await using var source = Npgsql.NpgsqlDataSource.Create(connection);
                var operations = new FreightSettingsOperations(source, TimeProvider.System,
                    new CliActor(actor), new TrustedLocalWorkflowAuthorizer());
                var scope = ConfigurationScope(p.GetValue(environment));
                if (verb == "show") return new(await operations.Read(scope, ct));
                var path = p.GetValue(file)!;
                var json = path == "-" ? await input.ReadToEndAsync(ct) : await File.ReadAllTextAsync(path, ct);
                if (verb == "save-ship-via")
                {
                    var shipVia = System.Text.Json.JsonSerializer.Deserialize<SaveShipViaCatalog>(json, CliOutput.JsonOptions)
                        ?? throw new ArgumentException("A Ship Via request is required.");
                    await operations.SaveShipVia(scope, shipVia, ct);
                    return new(new { saved = true, environment = scope });
                }
                var request = System.Text.Json.JsonSerializer.Deserialize<SaveFreightCatalog>(json, CliOutput.JsonOptions)
                    ?? throw new ArgumentException("A freight catalog request is required.");
                await operations.SaveCatalog(scope, request, ct);
                return new(new { saved = true, environment = scope });
            });
            settings.Subcommands.Add(command);
        }
        sales.Subcommands.Add(settings);
    }
}
