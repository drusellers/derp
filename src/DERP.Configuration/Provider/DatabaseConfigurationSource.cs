using Microsoft.Extensions.Configuration;

namespace DERP.Configuration;

public sealed class DatabaseConfigurationSource : IConfigurationSource
{
    public string? ConnectionString { get; set; }

    public string ConnectionStringName { get; set; } = "Derp";

    public string? EnvironmentName { get; set; }

    /// <summary>
    /// When true, startup and reload tolerate a missing/unreachable configuration database and keep existing values.
    /// </summary>
    public bool Optional { get; set; } = true;

    public bool ReloadOnChange { get; set; } = true;

    public TimeSpan ReloadInterval { get; set; } = TimeSpan.FromSeconds(30);

    public IConfigurationProvider Build(IConfigurationBuilder builder)
    {
        if (string.IsNullOrWhiteSpace(ConnectionString))
        {
            var bootstrapConfiguration = BuildBootstrapConfiguration(builder);
            ConnectionString = bootstrapConfiguration.GetConnectionString(ConnectionStringName);
            EnvironmentName ??= bootstrapConfiguration["ASPNETCORE_ENVIRONMENT"] ?? bootstrapConfiguration["DOTNET_ENVIRONMENT"];
        }

        Validate();

        return new DatabaseConfigurationProvider(this);
    }

    private IConfigurationRoot BuildBootstrapConfiguration(IConfigurationBuilder builder)
    {
        var bootstrapBuilder = new ConfigurationBuilder();

        foreach (var existingSource in builder.Sources)
        {
            if (ReferenceEquals(existingSource, this))
            {
                break;
            }

            bootstrapBuilder.Add(existingSource);
        }

        return bootstrapBuilder.Build();
    }

    private void Validate()
    {
        if (string.IsNullOrWhiteSpace(ConnectionString) && !Optional)
        {
            throw new InvalidOperationException($"ConnectionStrings:{ConnectionStringName} must be configured before adding database-backed configuration.");
        }

        if (ReloadOnChange && ReloadInterval <= TimeSpan.Zero)
        {
            throw new InvalidOperationException("ReloadInterval must be greater than zero when ReloadOnChange is enabled.");
        }
    }
}
