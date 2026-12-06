namespace DERP.Web.Operations;

// Structured recovery information for the web host; never embed HTML in errors.
public sealed class PostingAccountSetupException(string configurationKey, string message) : ArgumentException(message)
{
    public string ConfigurationKey { get; } = configurationKey;
}
