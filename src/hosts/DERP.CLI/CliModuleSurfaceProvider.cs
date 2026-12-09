using System.CommandLine;
using DERP.Abstractions.Modules;
using DERP.ModuleManagement;

namespace DERP.CLI;

/// <summary>Describes actual registered commands; never invokes handlers or guesses a programmatic method binding.</summary>
internal sealed class CliModuleSurfaceProvider(RootCommand root, ModuleRegistry registry, Func<Command, string> effect) : IModuleSurfaceProvider
{
    public Task<ModuleSurfaceSet> GetSurfaces(ModuleDefinition module, CancellationToken ct = default)
    {
        var rows = new List<ModuleSurfaceContribution>();
        Walk(root, "", []);
        return Task.FromResult(new ModuleSurfaceSet(rows.AsReadOnly(), []));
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
                if (owner.Module?.AssemblyName == module.AssemblyName
                    && !registry.Surface(module.QualifiedKey).Surfaces.Any(s => s.Channel == "cli" && s.Invocation == path))
                    rows.Add(new(module.AssemblyName, effect(command) == "read" ? "query" : "command", "cli:" + path,
                        command.Description ?? path, "cli", path, true, [])
                    {
                        Origin = "transport", Effect = effect(command),
                        RequestContracts = command.Arguments.Select(a => new KeyValuePair<string, string>("argument:" + a.Name, a.ValueType.FullName ?? a.ValueType.Name))
                            .Concat(options.Select(o => new KeyValuePair<string, string>("option:" + o.Name, o.ValueType.FullName ?? o.ValueType.Name)))
                            .ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal).AsReadOnly()
                    });
            }
            foreach (var child in command.Subcommands) Walk(child, path, options);
        }
    }
}
