using System.CommandLine;
using DERP.Abstractions.Modules;
using DERP.ModuleManagement;

namespace DERP.CLI;

/// <summary>Describes actual registered commands; never invokes handlers or guesses a programmatic method binding.</summary>
internal sealed class CliModuleSurfaceProvider(RootCommand root, ModuleRegistry registry, Func<Command, string> effect,
    Func<Command, ModuleOperationAdapterMetadata?> bindingFor) : IModuleSurfaceProvider
{
    public Task<ModuleSurfaceSet> GetSurfaces(ModuleDefinition module, CancellationToken ct = default)
    {
        var rows = new List<ModuleSurfaceContribution>();
        Walk(root, "", []);
        return Task.FromResult(new ModuleSurfaceSet(rows.AsReadOnly(), []) { AssessedInterfaces = [ModuleInterface.Cli] });
        void Walk(Command command, string prefix, IReadOnlyList<Option> inherited)
        {
            ct.ThrowIfCancellationRequested();
            var path = command == root ? "" : (prefix.Length == 0 ? command.Name : prefix + " " + command.Name);
            var options = inherited.Concat(command.Options).GroupBy(o => o.Name, StringComparer.Ordinal).Select(g => g.Last()).ToArray();
            if (command.Action is not null && path.Length > 0)
            {
                var owner = registry.All.SelectMany(m => m.CliRoots.Select(r => (Module: m, Root: r)))
                    .Where(r => path == r.Root || path.StartsWith(r.Root + " ", StringComparison.Ordinal))
                    .OrderByDescending(r => r.Root.Length).FirstOrDefault();
                var binding = bindingFor(command);
                if (binding is not null && binding.Owner != owner.Module?.AssemblyName)
                    throw new InvalidOperationException("CLI operation binding does not match its registered module root.");
                if (owner.Module?.AssemblyName == module.AssemblyName)
                {
                    var operation = binding is null ? null : (module.Operations.SingleOrDefault(o => o.Id == binding.OperationId)
                        ?? throw new InvalidOperationException("CLI command references an undeclared module operation."));
                    var commandEffect = effect(command);
                    var metadataCommand = operation is not null && module.Key == "module-management";
                    var id = metadataCommand ? operation!.Id + ":cli" : "cli:" + path;
                    rows.Add(new(module.AssemblyName, metadataCommand ? "operation" : commandEffect == "read" ? "query" : "command",
                        id, command.Description ?? path, "cli", path, true, operation?.Permissions ?? [], operation?.Id)
                    {
                        Origin = "transport", Effect = commandEffect, BindingVerified = operation is not null,
                        CoverageLimit = binding?.CoverageLimit,
                        RequestContracts = command.Arguments.Select(a => new KeyValuePair<string, string>("argument:" + a.Name, a.ValueType.FullName ?? a.ValueType.Name))
                            .Concat(options.Select(o => new KeyValuePair<string, string>("option:" + o.Name, o.ValueType.FullName ?? o.ValueType.Name)))
                            .ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal).AsReadOnly()
                    });
                }
            }
            foreach (var child in command.Subcommands) Walk(child, path, options);
        }
    }
}
