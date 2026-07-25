namespace DERP.Configuration;

public static class ConfigurationKeys
{
    public static string NormalizeKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new ArgumentException("Configuration key is required.", nameof(key));
        }

        return key.Trim().ToUpperInvariant();
    }

    public static string NormalizeEnvironmentName(string? environmentName) =>
        string.IsNullOrWhiteSpace(environmentName)
            ? ConfigurationDataDefaults.GlobalEnvironmentName
            : environmentName.Trim();
}
