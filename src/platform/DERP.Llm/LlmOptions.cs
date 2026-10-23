namespace DERP.Llm;

/// <summary>Connection configuration and retained legacy preferences. Approvals/profiles live in schema llm.</summary>
public static class LlmOptions
{
    // Legacy preference, not the profile/System One default.
    public const string DefaultProviderKey = "Llm:DefaultProvider";
    public static IReadOnlyList<string> Providers { get; } = Array.AsReadOnly(new[] { "openai", "kimi", "jev" });
    public static bool ValidProvider(string? value) => value == "none" || Providers.Contains(value);
    public static string Key(string provider, string field)
    {
        if (!Providers.Contains(provider) || field is not ("Model" or "BaseUrl" or "ApiKey"))
            throw new ArgumentException("Unknown LLM configuration target.");
        return $"Llm:Providers:{provider}:{field}";
    }
    public static string DefaultBaseUrl(string provider) => provider switch
    {
        "openai" => "https://api.openai.com/v1",
        "kimi" => "https://api.moonshot.ai/v1",
        _ => ""
    };
    public static IReadOnlyList<string> Keys => new[] { DefaultProviderKey }
        .Concat(Providers.SelectMany(p => new[] { Key(p, "Model"), Key(p, "BaseUrl"), Key(p, "ApiKey") })).ToArray();

    public static bool ValidModel(string? value) => value is not null && value.Length <= 200 && !value.Any(char.IsControl);
    public static bool ValidBaseUrl(string? value) => value == "" || value is { Length: <= 2048 }
        && !value.Any(char.IsWhiteSpace) && !value.Any(char.IsControl)
        && Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == "https"
        && !string.IsNullOrEmpty(uri.Host) && uri.UserInfo == "" && uri.Query == "" && uri.Fragment == "";
    public static void Validate(string? defaultProvider, IReadOnlyList<LlmProviderEdit>? providers)
    {
        if (!ValidProvider(defaultProvider)) throw new ArgumentException("Choose a supported LLM default provider.");
        if (providers is null || providers.Count != Providers.Count || providers.Any(p => p is null)
            || !providers.Select(p => p.Provider).Order().SequenceEqual(Providers.Order()))
            throw new ArgumentException("Supply each supported LLM provider exactly once.");
        foreach (var p in providers)
        {
            if (!ValidModel(p.Model)) throw new ArgumentException("Model names must be single-line and at most 200 characters.");
            if (!ValidBaseUrl(p.BaseUrl)) throw new ArgumentException("API base URLs must be HTTPS URLs without credentials, query or fragment (or blank).");
            if (p.ApiKey is { } key && (key.Length > 4096 || key.Any(char.IsWhiteSpace) || key.Any(char.IsControl)))
                throw new ArgumentException("API keys must contain at most 4096 characters and no whitespace.");
            if (p.ClearApiKey && !string.IsNullOrEmpty(p.ApiKey)) throw new ArgumentException("Choose either replacing or clearing an API key, not both.");
        }
    }
}

// Deliberately not records: diagnostic ToString must not reveal supplied credentials.
public sealed class LlmProviderEdit
{
    public string Provider { get; set; } = "";
    [System.ComponentModel.DataAnnotations.DisplayFormat(ConvertEmptyStringToNull = false)]
    public string Model { get; set; } = "";
    [System.ComponentModel.DataAnnotations.DisplayFormat(ConvertEmptyStringToNull = false)]
    public string BaseUrl { get; set; } = "";
    public string? ApiKey { get; set; }
    public bool ClearApiKey { get; set; }
}
public sealed class SaveLlmSettings
{
    public string ExpectedVersion { get; set; } = "";
    public string DefaultProvider { get; set; } = "none";
    public List<LlmProviderEdit> Providers { get; set; } = [];
}
