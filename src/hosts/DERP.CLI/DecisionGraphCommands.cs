using System.CommandLine;
using System.CommandLine.Parsing;
using DERP.Abstractions;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private void AddDecisionDiscovery(Command group, IReadOnlyList<ProcessOperation> operations,
        Func<string, int?, DecisionGraph> resolve)
    {
        var list = new Command("operations", "Offline discovery of domain operations and their current graph versions; not a list of executable CLI verbs.");
        BindOffline(list, p => new(p.GetValue(json)
            ? operations.Select(o => new
            {
                o.Verb, o.Source, o.Target, o.Effect, GraphId = o.Graph?.Id, Version = o.Graph?.Version
            }).ToArray()
            : string.Join("\n\n", operations.Select(o =>
                $"{o.Verb} [{o.Graph?.Id} v{o.Graph?.Version}]\n  {o.Source} -> {o.Target}\n  {o.Effect}"))));
        group.Subcommands.Add(list);

        var operation = new Argument<string>("operation") { Description = "Exact domain operation name (or stock graph ID) from operations, not the CLI verb." };
        var version = new Option<int?>("--version") { Description = "Retained graph version; omitted means current. Unknown versions fail." };
        var graph = new Command("graph", "Offline executable graph definition: raw Mermaid by default, structured definition with --json.") { operation, version };
        BindOffline(graph, p =>
        {
            var definition = resolve(p.GetValue(operation)!, p.GetValue(version));
            return new(p.GetValue(json) ? definition : definition.ToMermaid());
        });
        group.Subcommands.Add(graph);
    }

    private void BindOffline(Command command, Func<ParseResult, CommandResult> action)
    {
        command.SetAction((parse, ct) =>
        {
            try
            {
                ct.ThrowIfCancellationRequested();
                var result = action(parse);
                // Graph exports must not pass through terminal layout: wrapping changes Mermaid source.
                if (!parse.GetValue(json) && result.Value is string raw) output.WriteLine(raw);
                else new CliOutput(output).Write(result.Value, parse.GetValue(json));
                return Task.FromResult(result.ExitCode);
            }
            catch (OperationCanceledException) { return Task.FromResult(Failure(parse, 130, "Command cancelled.")); }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
            { return Task.FromResult(Failure(parse, 2, exception.Message)); }
        });
    }
}
