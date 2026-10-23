using System.Text.Json;
using DERP.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace DERP.Llm;

public sealed record ModelOverrides
{
    public bool? TextOutput { get; init; }
    public bool? Reasoning { get; init; }
    public bool? ToolCall { get; init; }
    public bool? StructuredOutput { get; init; }
    public bool? Temperature { get; init; }
    public string[]? Efforts { get; init; }
    public decimal? InputPrice { get; init; }
    public decimal? OutputPrice { get; init; }
    public decimal? CacheReadPrice { get; init; }
    public decimal? CacheWritePrice { get; init; }

    public void Validate()
    {
        if (new[] { InputPrice, OutputPrice, CacheReadPrice, CacheWritePrice }.Any(p => p < 0 || p > 99999999999999m))
            throw new ArgumentException("Prices must be nonnegative USD rates per million tokens.");
        if (Efforts is { } efforts && (efforts.Length > 30 || efforts.Any(e => !LlmPolicy.Identifier(e, 100))
            || efforts.Distinct(StringComparer.Ordinal).Count() != efforts.Length))
            throw new ArgumentException("Efforts must be distinct single-line labels (at most 30).");
        if (Reasoning == false && Efforts is { Length: > 0 }) throw new ArgumentException("Efforts require reasoning support.");
    }
}

public sealed record EffectiveModel(ModelFacts Facts, IReadOnlyDictionary<string, string> Provenance, string[] Warnings);
public sealed record ApprovalView(ApprovedModel Approval, EffectiveModel Model);
public sealed class SaveModelApproval
{
    public Guid? Id { get; set; }
    public Guid? ExpectedVersion { get; set; }
    public string ExpectedConnectionVersion { get; set; } = "";
    public string Provider { get; set; } = "";
    public string ModelId { get; set; } = "";
    public string? CatalogProviderId { get; set; }
    public bool IsApproved { get; set; } = true;
    public ModelOverrides Overrides { get; set; } = new();
}

public sealed class LlmApprovalOperations(LlmStore store, LlmSettingsOperations settings)
{
    public async Task<IReadOnlyList<ApprovalView>> List(string environment, CancellationToken ct = default)
    {
        await store.Require("ReadLlm", false, ct);
        var scope = LlmPolicy.Scope(environment);
        return await store.Transaction<IReadOnlyList<ApprovalView>>(async (db, token) =>
        {
            var rows = await db.ApprovedModels.AsNoTracking().Where(a => a.EnvironmentName == scope).OrderBy(a => a.Provider).ThenBy(a => a.ModelId).ToListAsync(token);
            var providerIds = rows.Select(a => a.CatalogProviderId).Where(p => p is not null).ToArray();
            var modelIds = rows.Select(a => a.ModelId).ToArray();
            var catalog = await db.CatalogModels.AsNoTracking().Where(m => providerIds.Contains(m.ProviderId) && modelIds.Contains(m.ModelId)).ToListAsync(token);
            return rows.Select(a => new ApprovalView(a, Effective(a, catalog.SingleOrDefault(m => m.ProviderId == a.CatalogProviderId && m.ModelId == a.ModelId)))).ToArray();
        }, ct, System.Data.IsolationLevel.RepeatableRead);
    }

    public async Task<Guid> Save(string environment, SaveModelApproval request, CancellationToken ct = default)
    {
        await store.Require("ReadLlm", false, ct);
        await store.Require("ManageLlm", true, ct);
        var scope = LlmPolicy.Scope(environment);
        if (!LlmOptions.Providers.Contains(request.Provider) || !LlmPolicy.Identifier(request.ModelId, 200))
            throw new ArgumentException("Choose a supported connection and an exact model ID.");
        request.Overrides.Validate();
        // This version additionally protects against a concurrent connection-editor change.
        var connectionSnapshot = await settings.Read(scope, ct);
        if (connectionSnapshot.Version != request.ExpectedConnectionVersion) throw new DbUpdateConcurrencyException("Connection changed; reload before approving.");
        return await store.Transaction(async (db, token) =>
        {
            if ((await settings.ReadInTransaction(db, scope, token)).Version != request.ExpectedConnectionVersion)
                throw new DbUpdateConcurrencyException("Connection changed; reload before approving.");
            var savedConnection = await LlmConnections.Read(db, scope, request.Provider, token);
            var expectedEndpoint = connectionSnapshot.Providers.Single(p => p.Provider == request.Provider).BaseUrl.Value;
            if (LlmPolicy.Endpoint(savedConnection.BaseUrl) != LlmPolicy.Endpoint(expectedEndpoint))
                throw new DbUpdateConcurrencyException("Connection changed; reload before approving.");
            var endpoint = LlmPolicy.Endpoint(savedConnection.BaseUrl);
            if (endpoint == "") throw new ArgumentException("Save a provider API root before approving models.");
            var row = request.Id is { } id
                ? await db.ApprovedModels.SingleOrDefaultAsync(a => a.Id == id && a.EnvironmentName == scope, token)
                    ?? throw new KeyNotFoundException("Approved model not found.")
                : null;
            if (row is not null && row.Version != request.ExpectedVersion) throw new DbUpdateConcurrencyException("Model changed; reload before saving.");
            if (row is not null && (row.Provider != request.Provider || row.ModelId != request.ModelId))
                throw new ArgumentException("Provider and model identity cannot be changed. Create another approval.");
            if (row is null && await db.ApprovedModels.AnyAsync(a => a.EnvironmentName == scope && a.Provider == request.Provider && a.Endpoint == endpoint && a.ModelId == request.ModelId, token))
                throw new ArgumentException("This approval already exists. Edit or restore it.");
            CatalogModel? catalog = null;
            if (!string.IsNullOrEmpty(request.CatalogProviderId))
            {
                catalog = await db.CatalogModels.SingleOrDefaultAsync(m => m.ProviderId == request.CatalogProviderId && m.ModelId == request.ModelId, token)
                    ?? throw new ArgumentException("Catalog model not found.");
                var provider = await db.CatalogProviders.SingleAsync(p => p.ProviderId == request.CatalogProviderId, token);
                if (!CatalogMatches(request.Provider, endpoint, provider))
                    throw new ArgumentException("Catalog provider does not match this connection endpoint. Declare a custom model instead.");
            }
            var overrides = JsonSerializer.Serialize(request.Overrides);
            var candidate = row ?? new ApprovedModel { Id = Guid.NewGuid(), EnvironmentName = scope, Provider = request.Provider, ModelId = request.ModelId };
            // Validate before changing the tracked record.
            var effective = Effective(new ApprovedModel { Overrides = overrides, CatalogProviderId = request.CatalogProviderId }, catalog);
            if (request.IsApproved && effective.Facts.TextOutput != true) throw new ArgumentException("Explicit text output capability is required for approval.");
            if (request.IsApproved && effective.Facts.Efforts is { Length: > 0 } && effective.Facts.Reasoning != true)
                throw new ArgumentException("Explicit effort choices require reasoning support.");
            candidate.Endpoint = endpoint; candidate.CatalogProviderId = string.IsNullOrEmpty(request.CatalogProviderId) ? null : request.CatalogProviderId;
            if (!LlmCatalogOperations.JsonEqual(candidate.Overrides, overrides)) candidate.Overrides = overrides;
            candidate.IsApproved = request.IsApproved;
            if (row is null) db.ApprovedModels.Add(candidate);
            await db.SaveChangesAsync(token);
            return candidate.Id;
        }, ct);
    }

    public async Task<LlmTestResult> Test(string environment, Guid approvalId, Guid expectedApprovalVersion,
        string expectedConnectionVersion, LlmHealthCheck healthCheck, CancellationToken ct = default)
    {
        await store.Require("ReadLlm", false, ct);
        await store.Require("ReadConfiguration", false, ct);
        await store.Require("TestLlmConnection", false, ct);
        var scope = LlmPolicy.Scope(environment);
        var target = await store.Transaction(async (db, token) =>
        {
            var snapshot = await settings.ReadInTransaction(db, scope, token);
            if (snapshot.Version != expectedConnectionVersion) throw new DbUpdateConcurrencyException("Connection changed; reload before testing.");
            var approval = await db.ApprovedModels.AsNoTracking().SingleOrDefaultAsync(a => a.Id == approvalId && a.EnvironmentName == scope, token)
                ?? throw new KeyNotFoundException("Approved model not found.");
            if (approval.Version != expectedApprovalVersion) throw new DbUpdateConcurrencyException("Approval changed; reload before testing.");
            if (!approval.IsApproved) throw new ArgumentException("Reapprove this model before testing.");
            var saved = await LlmConnections.Read(db, scope, approval.Provider, token);
            if (LlmPolicy.Endpoint(saved.BaseUrl) != approval.Endpoint) throw new ArgumentException("Endpoint changed; review this approval before testing.");
            return (approval.Provider, approval.ModelId, Saved: saved);
        }, ct, System.Data.IsolationLevel.RepeatableRead);
        // No database connection or transaction survives into the one explicit paid call.
        return await healthCheck.Test(target.Provider, target.ModelId, target.Saved.BaseUrl, target.Saved.Key, ct);
    }

    public static bool CatalogMatches(string provider, string endpoint, CatalogProvider catalog) =>
        catalog.Api is { Length: > 0 } api ? LlmPolicy.Endpoint(api) == endpoint
        : provider == "openai" && catalog.ProviderId == "openai" && endpoint == LlmPolicy.Endpoint(LlmOptions.DefaultBaseUrl("openai"));

    public static EffectiveModel Effective(ApprovedModel approval, CatalogModel? catalog)
    {
        var original = catalog is null ? new ModelFacts() : ModelFacts.Parse(catalog.Metadata);
        var o = JsonSerializer.Deserialize<ModelOverrides>(approval.Overrides) ?? new();
        var facts = original with
        {
            TextOutput = o.TextOutput ?? original.TextOutput, Reasoning = o.Reasoning ?? original.Reasoning,
            ToolCall = o.ToolCall ?? original.ToolCall, StructuredOutput = o.StructuredOutput ?? original.StructuredOutput,
            Temperature = o.Temperature ?? original.Temperature, Efforts = o.Efforts ?? original.Efforts,
            InputPrice = o.InputPrice ?? original.InputPrice, OutputPrice = o.OutputPrice ?? original.OutputPrice,
            CacheReadPrice = o.CacheReadPrice ?? original.CacheReadPrice, CacheWritePrice = o.CacheWritePrice ?? original.CacheWritePrice
        };
        var provenance = typeof(ModelOverrides).GetProperties().ToDictionary(p => p.Name,
            p => p.GetValue(o) is not null ? "manual override" : typeof(ModelFacts).GetProperty(p.Name)!.GetValue(original) is not null ? "catalog" : "unknown");
        var warnings = new List<string>();
        if (catalog is { Available: false }) warnings.Add("No longer present in the downloaded catalog; local approval is retained.");
        if (original.Status == "deprecated") warnings.Add("Catalog marks this model deprecated.");
        if (catalog is null) warnings.Add("Custom metadata is an operator declaration, not verified provider support.");
        if (facts.NonFlatPricing) warnings.Add("Additional/tiered pricing applies; base rates are not the complete price.");
        return new(facts, provenance, warnings.ToArray());
    }
}

// Never serialized or returned through management DTOs; only the diagnostic boundary may use Key.
internal sealed class SavedLlmConnection
{
    public string BaseUrl { get; init; } = "";
    public string Key { get; init; } = "";
}
internal static class LlmConnections
{
    public static async Task<SavedLlmConnection> Read(LlmDbContext db, string scope, string provider, CancellationToken ct)
    {
        await using var config = new ConfigurationDbContext(new DbContextOptionsBuilder<ConfigurationDbContext>()
            .UseNpgsql(db.Database.GetDbConnection()).Options);
        if (db.Database.CurrentTransaction is { } tx) await config.Database.UseTransactionAsync(tx.GetDbTransaction(), ct);
        var baseKey = ConfigurationKeys.NormalizeKey(LlmOptions.Key(provider, "BaseUrl"));
        var secretKey = ConfigurationKeys.NormalizeKey(LlmOptions.Key(provider, "ApiKey"));
        var rows = await config.ConfigurationEntries.AsNoTracking().Where(e => e.IsActive && !e.IsDeleted
            && (e.EnvironmentName == scope || e.EnvironmentName == "") && (e.NormalizedKey == baseKey || e.NormalizedKey == secretKey)).ToListAsync(ct);
        string? Resolve(string key) => rows.Where(e => e.NormalizedKey == key).OrderByDescending(e => e.EnvironmentName == scope).Select(e => e.Value).FirstOrDefault();
        return new() { BaseUrl = Resolve(baseKey) ?? LlmOptions.DefaultBaseUrl(provider), Key = Resolve(secretKey) ?? "" };
    }
}
