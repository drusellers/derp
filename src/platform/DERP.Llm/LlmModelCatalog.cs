using System.Text.Json;

namespace DERP.Llm;

public sealed record LlmCatalogModel(string Id, string Name, string Metadata = "{}");
public sealed record LlmCatalogProvider(string Id, string? Api, IReadOnlyList<LlmCatalogModel> Models,
    string Name = "", string Metadata = "{}");
public sealed record LlmCatalogSnapshot(IReadOnlyList<LlmCatalogProvider> Providers, string? Notice = null)
{
    public IReadOnlyList<LlmCatalogModel> ModelsFor(string provider, string baseUrl)
    {
        var match = Providers.FirstOrDefault(p => p.Api is not null && LlmOptions.ValidBaseUrl(p.Api) &&
            LlmPolicy.Endpoint(p.Api) == LlmPolicy.Endpoint(baseUrl));
        match ??= provider == "openai" && baseUrl.TrimEnd('/') == LlmOptions.DefaultBaseUrl("openai")
            ? Providers.FirstOrDefault(p => p.Id == "openai") : null;
        return match?.Models.Where(m => ModelFacts.Parse(m.Metadata).TextOutput == true).ToArray() ?? [];
    }
}

/// <summary>Public source only. Publication and freshness belong to the durable catalog, not this client.</summary>
public sealed class LlmModelCatalog(HttpClient client, TimeProvider clock)
{
    public const string SourceUrl = "https://models.dev/api.json";
    public async Task<string> Download(CancellationToken ct = default)
    {
        _ = clock; // Shared constructor shape; freshness is recorded by the publisher.
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        using var response = await client.GetAsync(SourceUrl, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        response.EnsureSuccessStatusCode();
        await response.Content.LoadIntoBufferAsync(16 * 1024 * 1024, timeout.Token);
        return await response.Content.ReadAsStringAsync(timeout.Token);
    }

    public static LlmCatalogSnapshot Parse(string json)
    {
        if (json.Length > 16 * 1024 * 1024) throw new JsonException("Catalog exceeds size limit.");
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 64 });
        if (document.RootElement.ValueKind != JsonValueKind.Object) throw new JsonException("Catalog object required.");
        var providers = new List<LlmCatalogProvider>();
        foreach (var entry in document.RootElement.EnumerateObject())
        {
            var p = entry.Value;
            if (!LlmPolicy.Identifier(entry.Name, 200) || p.ValueKind != JsonValueKind.Object
                || !p.TryGetProperty("models", out var models) || models.ValueKind != JsonValueKind.Object) continue;
            var providerName = ModelFacts.String(p, "name") ?? entry.Name;
            var api = ModelFacts.String(p, "api");
            if (!LlmPolicy.Identifier(providerName, 300) || api?.Length > 2048)
                throw new JsonException("Invalid provider name or API root length.");
            var choices = new List<LlmCatalogModel>();
            foreach (var model in models.EnumerateObject())
            {
                var m = model.Value;
                if (m.ValueKind != JsonValueKind.Object) throw new JsonException("Invalid model object.");
                var id = ModelFacts.String(m, "id") ?? model.Name;
                var name = ModelFacts.String(m, "name") ?? id;
                if (!LlmPolicy.Identifier(id, 200) || !LlmPolicy.Identifier(name, 300)) continue;
                ModelFacts.Parse(m.GetRawText()); // Validate relevant typed fields before publication.
                choices.Add(new(id, name, m.GetRawText()));
            }
            if (choices.Select(m => m.Id).Distinct(StringComparer.Ordinal).Count() != choices.Count)
                throw new JsonException("Duplicate model IDs.");
            var metadata = JsonSerializer.Serialize(p.EnumerateObject().Where(x => x.Name != "models")
                .ToDictionary(x => x.Name, x => x.Value.Clone()));
            providers.Add(new(entry.Name, api, choices, providerName, metadata));
        }
        if (providers.Count == 0 || providers.Sum(p => p.Models.Count) == 0
            || providers.Select(p => p.Id).Distinct(StringComparer.Ordinal).Count() != providers.Count)
            throw new JsonException("No usable models or duplicate providers in catalog.");
        return new(providers);
    }
}

public sealed record ModelFacts
{
    public bool? TextOutput { get; init; }
    public bool? Reasoning { get; init; }
    public bool? ToolCall { get; init; }
    public bool? StructuredOutput { get; init; }
    public bool? Temperature { get; init; }
    public string[]? Efforts { get; init; }
    public long? ContextLimit { get; init; }
    public long? InputLimit { get; init; }
    public long? OutputLimit { get; init; }
    public decimal? InputPrice { get; init; }
    public decimal? OutputPrice { get; init; }
    public decimal? CacheReadPrice { get; init; }
    public decimal? CacheWritePrice { get; init; }
    public bool NonFlatPricing { get; init; }
    public string? Status { get; init; }
    public string Currency => "USD";
    public string PriceUnit => "per million tokens";
    public static string? String(JsonElement e, string key) => e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static bool? Flag(JsonElement e, string key) => e.TryGetProperty(key, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : null;
    private static decimal? Price(JsonElement cost, string key)
    {
        if (cost.ValueKind != JsonValueKind.Object || !cost.TryGetProperty(key, out var v) || v.ValueKind == JsonValueKind.Null) return null;
        if (!v.TryGetDecimal(out var value) || value < 0 || value > 99999999999999m) throw new JsonException("Invalid catalog price.");
        return value;
    }
    private static long? Limit(JsonElement limit, string key) => limit.ValueKind == JsonValueKind.Object
        && limit.TryGetProperty(key, out var v) && v.TryGetInt64(out var n) && n >= 0 ? n : null;
    public static ModelFacts Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var e = doc.RootElement;
        if (e.ValueKind != JsonValueKind.Object) throw new JsonException("Model metadata object required.");
        e.TryGetProperty("cost", out var cost);
        e.TryGetProperty("limit", out var limit);
        string[]? efforts = null;
        if (e.TryGetProperty("reasoning_options", out var options) && options.ValueKind == JsonValueKind.Array)
            efforts = options.EnumerateArray().Where(o => o.ValueKind == JsonValueKind.Object && String(o, "type") == "effort"
                && o.TryGetProperty("values", out var v) && v.ValueKind == JsonValueKind.Array)
                .SelectMany(o => o.GetProperty("values").EnumerateArray()).Where(v => v.ValueKind == JsonValueKind.String)
                .Select(v => v.GetString()!).Where(v => LlmPolicy.Identifier(v, 100)).Distinct(StringComparer.Ordinal).ToArray();
        bool? text = null;
        if (e.TryGetProperty("modalities", out var modes) && modes.ValueKind == JsonValueKind.Object
            && modes.TryGetProperty("output", out var output) && output.ValueKind == JsonValueKind.Array)
            text = output.EnumerateArray().Any(v => v.ValueKind == JsonValueKind.String && v.GetString() == "text");
        return new()
        {
            TextOutput = text, Reasoning = Flag(e, "reasoning"), ToolCall = Flag(e, "tool_call"),
            StructuredOutput = Flag(e, "structured_output"), Temperature = Flag(e, "temperature"), Efforts = efforts,
            ContextLimit = Limit(limit, "context"), InputLimit = Limit(limit, "input"), OutputLimit = Limit(limit, "output"),
            InputPrice = Price(cost, "input"), OutputPrice = Price(cost, "output"), CacheReadPrice = Price(cost, "cache_read"), CacheWritePrice = Price(cost, "cache_write"),
            NonFlatPricing = cost.ValueKind == JsonValueKind.Object && cost.EnumerateObject().Any(p => p.Name is not ("input" or "output" or "cache_read" or "cache_write"))
                || e.TryGetProperty("experimental", out _), Status = String(e, "status")
        };
    }
}
