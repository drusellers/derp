using System.CommandLine;
using System.CommandLine.Parsing;
using DERP.Abstractions.Modules;
using DERP.ApplicationComposition;
using DERP.ModuleManagement;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private Command Modules(RootCommand root)
    {
        var modules = new Command("modules", "Inspect owner-contributed module definitions; metadata never grants execution.");
        var category = new Option<string?>("--category");
        var subsystem = new Option<string?>("--subsystem");
        var search = new Option<string?>("--search");
        var limit = new Option<int>("--limit") { DefaultValueFactory = _ => 50 };
        var offset = new Option<int>("--offset");
        var list = new Command("list", "List module metadata without opening a database.") { category, subsystem, search, limit, offset };
        var key = new Argument<string>("key") { Description = "Qualified module key, stable short key or assembly alias." };
        var show = new Command("show", "Inspect one module and this host's registered adapters.") { key };
        var schemaKey = new Argument<string>("key");
        var operationId = new Argument<string>("operation-id");
        var schemas = new Command("schemas", "Inspect registered operation request/result JSON Schemas.") { schemaKey, operationId };
        var definitions = DerpModules.CreateRegistry(
        [
            Adapter(list, "modules.list"), Adapter(show, "modules.surface"), Adapter(schemas, "modules.schemas")
        ]);
        var queries = new ModuleQueries(definitions, new TrustedLocalWorkflowAuthorizer(),
            [new CliModuleSurfaceProvider(root, definitions, command => commandEffects.TryGetValue(command, out var entry)
                ? entry.Writes ? "write" : "read" : "unknown")]);
        BindMetadata(list, async (parse, ct) => await queries.ListModules(new(parse.GetValue(category), parse.GetValue(subsystem),
            parse.GetValue(search), parse.GetValue(limit), parse.GetValue(offset)), ct));
        BindMetadata(show, async (parse, ct) => await queries.GetModuleSurface(parse.GetValue(key)!, ct));
        BindMetadata(schemas, async (parse, ct) => await queries.GetOperationSchemas(new(parse.GetValue(schemaKey)!, parse.GetValue(operationId)!), ct));
        modules.Subcommands.Add(list); modules.Subcommands.Add(show); modules.Subcommands.Add(schemas);
        return modules;

        ModuleSurfaceContribution Adapter(Command command, string operation) => new("DERP.ModuleManagement", "operation",
            operation + ":cli", command.Description ?? command.Name, "cli", modules.Name + " " + command.Name, true, [ModuleQueries.ReadPermission], operation);

        void BindMetadata(Command command, Func<ParseResult, CancellationToken, Task<object>> action)
        {
            commandEffects.AddOrUpdate(command, new(false));
            command.SetAction(async (parse, ct) =>
            {
                try
                {
                    new CliOutput(output).Write(await action(parse, ct), parse.GetValue(json));
                    return 0;
                }
                catch (KeyNotFoundException ex) { return Failure(parse, 3, ex.Message); }
                catch (ArgumentException ex) { return Failure(parse, 2, ex.Message); }
                catch (OperationCanceledException) { return Failure(parse, 130, "Command cancelled."); }
            });
        }
    }
}
