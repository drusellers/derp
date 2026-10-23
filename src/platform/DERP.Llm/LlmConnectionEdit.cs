namespace DERP.Llm;

// Deliberately not records: diagnostics must not format supplied keys.
public sealed class LlmConnectionEdit
{
    public string Provider { get; set; } = "";
    [System.ComponentModel.DataAnnotations.DisplayFormat(ConvertEmptyStringToNull = false)]
    public string BaseUrl { get; set; } = "";
    public string? ApiKey { get; set; }
    public bool ClearApiKey { get; set; }
}
public sealed class SaveLlmConnections
{
    public string ExpectedVersion { get; set; } = "";
    public List<LlmConnectionEdit> Providers { get; set; } = [];
}
