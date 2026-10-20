namespace DERP.Configuration;

public static class ConfigurationDataDefaults
{
    /// <summary>
    /// PostgreSQL schema used by the database-backed configuration module.
    /// </summary>
    public const string Schema = "configuration";

    public const int KeyMaxLength = 512;
    public const int EnvironmentNameMaxLength = 100;
    public const int ContentTypeMaxLength = 100;
    public const int DescriptionMaxLength = 1000;

    public const string DefaultContentType = "text/plain";
    public const string GlobalEnvironmentName = "";
}
