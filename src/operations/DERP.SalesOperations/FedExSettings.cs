namespace DERP.OrderToCash;

/// <summary>Staged sandbox credentials only; not an installed freight provider.</summary>
public static class FedExOptions
{
    public const string AccountNumberKey = "Freight:FedEx:Sandbox:AccountNumber";
    public const string ApiKeyKey = "Freight:FedEx:Sandbox:ApiKey";
    public const string ApiSecretKey = "Freight:FedEx:Sandbox:ApiSecret";
    public static IReadOnlyList<string> Keys { get; } = [AccountNumberKey, ApiKeyKey, ApiSecretKey];

    public static void Validate(SaveFedExSettings request)
    {
        Check(request.AccountNumber, request.ClearAccountNumber, 50);
        Check(request.ApiKey, request.ClearApiKey, 4096);
        Check(request.ApiSecret, request.ClearApiSecret, 4096);
        static void Check(string? value, bool clear, int max)
        {
            if (value is not null && (value.Length > max || value.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
                || clear && !string.IsNullOrEmpty(value))
                throw new ArgumentException("Use single-line credentials without spaces; do not supply and clear the same field.");
        }
    }
}

public sealed class SaveFedExSettings
{
    public string ExpectedVersion { get; set; } = "";
    public string? AccountNumber { get; set; }
    public string? ApiKey { get; set; }
    public string? ApiSecret { get; set; }
    public bool ClearAccountNumber { get; set; }
    public bool ClearApiKey { get; set; }
    public bool ClearApiSecret { get; set; }
}

public sealed record FedExCredentialStatus(bool IsSet, string? SourceEnvironment);
public sealed record FedExSettingsSnapshot(string EnvironmentName, string Version,
    FedExCredentialStatus AccountNumber, FedExCredentialStatus ApiKey, FedExCredentialStatus ApiSecret);
