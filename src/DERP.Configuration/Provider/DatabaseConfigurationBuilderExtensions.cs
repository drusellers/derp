using Microsoft.Extensions.Configuration;

namespace DERP.Configuration;

public static class DatabaseConfigurationBuilderExtensions
{
    /// <summary>
    /// Adds DERP database-backed configuration to the configuration pipeline.
    /// Add this after YAML/bootstrap sources and before environment variables/command-line sources.
    /// </summary>
    public static IConfigurationBuilder AddDerpDatabaseConfiguration(
        this IConfigurationBuilder builder,
        Action<DatabaseConfigurationSource>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var source = new DatabaseConfigurationSource();
        configure?.Invoke(source);

        builder.Add(source);
        return builder;
    }
}
