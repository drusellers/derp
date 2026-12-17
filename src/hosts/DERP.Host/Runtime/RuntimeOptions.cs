using System.Collections.Frozen;
using DERP.Abstractions.Runtime;

namespace DERP.Host.Runtime;

public sealed record RuntimeArguments(string[] ConfigurationArgs, string? Roles)
{
    public static RuntimeArguments Parse(string[] args)
    {
        var remaining = new List<string>();
        string? roles = null;
        for (var i = args.FirstOrDefault() == "run" ? 1 : 0; i < args.Length; i++)
        {
            var argument = args[i];
            if (argument == "--roles" || argument.StartsWith("--roles=", StringComparison.Ordinal))
            {
                if (roles is not null) throw new ArgumentException("Specify --roles only once.");
                roles = argument == "--roles"
                    ? ++i < args.Length ? args[i] : throw new ArgumentException("--roles requires a value.")
                    : argument["--roles=".Length..];
                if (string.IsNullOrWhiteSpace(roles) || roles.StartsWith('-'))
                    throw new ArgumentException("--roles requires a nonempty role list.");
            }
            else remaining.Add(argument);
        }
        return new(remaining.ToArray(), roles);
    }
}

public sealed record RuntimeOptions
{
    public static IReadOnlySet<string> KnownRoles { get; } =
        new[] { "ui", "api", "scheduler", "events" }.ToFrozenSet(StringComparer.Ordinal);
    public required IReadOnlySet<string> Roles { get; init; }
    public bool OperationalHttpEnabled { get; init; }
    public bool RazorRuntimeCompilationEnabled { get; init; }
    public bool RequiresHttp => Roles.Contains("ui") || Roles.Contains("api") || OperationalHttpEnabled;

    public static RuntimeOptions Read(IConfiguration configuration, string environment, string? cliRoles = null)
    {
        string[]? entries = cliRoles is null ? ReadConfiguredRoles(configuration) : cliRoles.Split(',');
        if (entries is null)
        {
            if (!string.Equals(environment, "Development", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Runtime:Roles must be configured outside Development.");
            entries = ["all"];
        }
        entries = entries.Select(r => r.Trim().ToLowerInvariant()).ToArray();
        if (entries.Length == 0 || entries.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException("Select at least one runtime role.");
        if (entries.Contains("all"))
        {
            if (entries.Length != 1) throw new ArgumentException("'all' cannot be combined with other roles.");
            entries = KnownRoles.ToArray();
        }
        if (entries.Any(r => !KnownRoles.Contains(r)))
            throw new ArgumentException("Unknown runtime role. Valid roles: ui, api, scheduler, events, all.");
        return new()
        {
            Roles = entries.ToFrozenSet(StringComparer.Ordinal),
            OperationalHttpEnabled = configuration.GetValue<bool>("Runtime:OperationalHttp:Enabled"),
            RazorRuntimeCompilationEnabled = string.Equals(environment, "Development", StringComparison.OrdinalIgnoreCase)
                && configuration.GetValue("Runtime:RazorRuntimeCompilation:Enabled", true)
        };
    }

    // Select the highest-precedence provider's complete list, not merged indexed arrays.
    private static string[]? ReadConfiguredRoles(IConfiguration configuration)
    {
        if (configuration is IConfigurationRoot root)
            foreach (var provider in root.Providers.Reverse())
            {
                var keys = provider.GetChildKeys([], "Runtime:Roles").Distinct().ToArray();
                if (keys.Length > 0)
                    return keys.Select(key => provider.TryGet("Runtime:Roles:" + key, out var value) ? value ?? "" : "").ToArray();
                if (provider.TryGet("Runtime:Roles", out var scalar))
                    return scalar is null ? [] : scalar.Split(',');
            }
        var section = configuration.GetSection("Runtime:Roles");
        return section.Value is { } value ? value.Split(',')
            : section.GetChildren().Any() ? section.GetChildren().Select(c => c.Value ?? "").ToArray() : null;
    }
}

public sealed class RuntimeContext(RuntimeOptions options) : IRuntimeContext
{
    public string InstanceId { get; } = Environment.MachineName + "-" + Guid.NewGuid().ToString("N");
    public IReadOnlySet<string> ActiveRoles { get; } = options.Roles.ToFrozenSet(StringComparer.Ordinal);
    public bool HasRole(string role) => ActiveRoles.Contains(role.ToLowerInvariant());
}
