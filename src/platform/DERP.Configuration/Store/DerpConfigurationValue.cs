
namespace DERP.Configuration;

public sealed record DerpConfigurationValue(
    string Key,
    string Value,
    string EnvironmentName = ConfigurationDataDefaults.GlobalEnvironmentName,
    string ContentType = ConfigurationDataDefaults.DefaultContentType,
    string? Description = null);
