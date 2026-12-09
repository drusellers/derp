using System.CommandLine;
using System.Text.Json;

namespace DERP.CLI;

public sealed partial class CliApp
{
    /// <summary>Offline metadata only. Constructing the command tree never invokes a handler.</summary>
    public string GetReferenceJson()
    {
        var root = CreateRoot();
        var commands = new List<object>();
        Walk(root, "", []);
        return JsonSerializer.Serialize(new
        {
            GlobalOptions = root.Options.Select(option => new
            {
                option.Name, Kind = "Option", option.Description, Type = option.ValueType.Name, option.Required
            }),
            Commands = commands
        }, new JsonSerializerOptions { WriteIndented = true });

        void Walk(Command command, string prefix, IReadOnlyList<Option> inherited)
        {
            var path = command == root ? "" : prefix.Length == 0 ? command.Name : prefix + " " + command.Name;
            var options = inherited.Concat(command.Options).Where(option => !root.Options.Contains(option))
                .DistinctBy(option => option.Name).ToArray();
            if (command.Action is not null && path.Length > 0)
                commands.Add(new
                {
                    Path = path,
                    command.Description,
                    Parameters = command.Arguments.Select(argument => new
                    {
                        argument.Name, Kind = "Argument", argument.Description,
                        Type = argument.ValueType.Name, Required = argument.Arity.MinimumNumberOfValues > 0
                    }).Concat(options.Select(option => new
                    {
                        option.Name, Kind = "Option", option.Description,
                        Type = option.ValueType.Name, option.Required
                    })).ToArray()
                });
            foreach (var child in command.Subcommands.OrderBy(child => child.Name, StringComparer.Ordinal))
                Walk(child, path, options.Where(option => option.Recursive).ToArray());
        }
    }
}
