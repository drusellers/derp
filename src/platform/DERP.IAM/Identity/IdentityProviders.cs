namespace DERP.IAM;

public static class IdentityProviders
{
    /// <summary>
    /// Local DERP-managed identity store.
    /// </summary>
    public const string Local = "local";

    /// <summary>
    /// Placeholder provider key for future Microsoft Entra ID integration.
    /// </summary>
    public const string EntraId = "entra-id";
}
