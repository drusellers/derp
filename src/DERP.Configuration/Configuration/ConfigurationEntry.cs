using DERP.Data;

namespace DERP.Configuration;

/// <summary>
/// A database-backed configuration value using .NET configuration keys such as "Section:Name".
/// </summary>
public sealed class ConfigurationEntry : SoftDeletableEntity<Guid>
{
    public string Key { get; set; } = string.Empty;

    public string NormalizedKey { get; set; } = string.Empty;

    /// <summary>
    /// Empty string means global/default. Environment-specific values override global values when loaded.
    /// </summary>
    public string EnvironmentName { get; set; } = ConfigurationDataDefaults.GlobalEnvironmentName;

    public string Value { get; set; } = string.Empty;

    public string ContentType { get; set; } = ConfigurationDataDefaults.DefaultContentType;

    public bool IsActive { get; set; } = true;

    public string? Description { get; set; }
}
