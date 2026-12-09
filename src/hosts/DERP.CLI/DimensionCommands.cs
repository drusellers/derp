using System.CommandLine;
using System.Text.Json;
using DERP.GL;
using Npgsql;
namespace DERP.CLI;
public sealed partial class CliApp
{
    private Command Dimensions()
    {
        var group = new Command("dimension", "Optional owned classifications and immutable canonical sets.");
        foreach (var verb in new[] { "list", "create", "create-value", "set", "activate", "activate-value" })
        {
            var file = new Option<string?>("--file") { Description = "Typed JSON request path, or '-' for stdin." };
            var command = new Command(verb) { file };
            BindHost(command, verb != "list", async (connection, who, p, ct) =>
            {
                await using var source = NpgsqlDataSource.Create(connection);
                var service = new DimensionOperations(source, new TrustedLocalWorkflowAuthorizer(), new CliActor(who), TimeProvider.System);
                if (verb == "list") return new CommandResult(await service.List(ct));
                var path = p.GetValue(file) ?? throw new ArgumentException("--file is required.");
                var body = path == "-" ? await input.ReadToEndAsync(ct) : await File.ReadAllTextAsync(path, ct);
                T Read<T>() => JsonSerializer.Deserialize<T>(body, CliOutput.JsonOptions) ?? throw new ArgumentException("A request is required.");
                return new CommandResult(verb switch
                {
                    "create" => (object)await service.Create(Read<CreateDimension>(), ct),
                    "create-value" => await service.CreateValue(Read<CreateDimensionValue>(), ct),
                    "set" => await service.Resolve(Read<ResolveDimensionSet>(), ct),
                    "activate" => await service.Activate(Read<SetDimensionActivation>(), ct),
                    _ => await service.ActivateValue(Read<SetDimensionActivation>(), ct)
                });
            });
            group.Subcommands.Add(command);
        }
        return group;
    }
}
