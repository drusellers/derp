namespace DERP.Data;

/// <summary>
/// PostgreSQL connection settings used to configure EF Core for DERP modules.
/// </summary>
public sealed class DerpDataOptions
{
    public string ConnectionString { get; set; } = string.Empty;

    public string? MigrationsAssembly { get; set; }

    public int? CommandTimeoutSeconds { get; set; }

    public bool EnableRetryOnFailure { get; set; } = true;

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(ConnectionString))
        {
            throw new InvalidOperationException("A DERP database connection string must be specified.");
        }

        if (CommandTimeoutSeconds is <= 0)
        {
            throw new InvalidOperationException("CommandTimeoutSeconds must be greater than zero when specified.");
        }
    }
}
