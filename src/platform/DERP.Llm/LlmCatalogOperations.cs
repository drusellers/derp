using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.Llm;

public sealed record LlmCatalogStatus(DateTimeOffset? LastSuccess, DateTimeOffset? LastAttempt, string? LastFailure,
    string? ContentHash, int Providers, int Models);
public sealed record LlmRefreshResult(bool Success, bool Changed, string Message, LlmCatalogStatus Status);

public sealed class LlmCatalogOperations(LlmStore store, LlmModelCatalog download)
{
    public async Task<LlmCatalogStatus> Status(CancellationToken ct = default)
    {
        await store.Require("ReadLlm", false, ct);
        return await store.Transaction(async (db, token) => await Status(db, token), ct, System.Data.IsolationLevel.RepeatableRead);
    }
    private static async Task<LlmCatalogStatus> Status(LlmDbContext db, CancellationToken ct)
    {
        var state = await db.CatalogStates.AsNoTracking().SingleOrDefaultAsync(ct);
        return new(state?.LastSuccess, state?.LastAttempt, state?.LastFailure, state?.ContentHash,
            await db.CatalogProviders.CountAsync(p => p.Available, ct), await db.CatalogModels.CountAsync(m => m.Available, ct));
    }

    public async Task<LlmRefreshResult> Refresh(CancellationToken ct = default)
    {
        await store.Require("RefreshLlmCatalog", true, ct);
        // Session lock spans the fetch (outside any transaction) and publication. All hosts use this lock.
        await using var connection = await store.Open(ct);
        await using var acquire = new NpgsqlCommand("SELECT pg_advisory_lock(6752186301)", connection);
        await acquire.ExecuteNonQueryAsync(ct);
        try
        {
            var attempt = store.Clock.GetUtcNow();
            string? hash = null;
            LlmCatalogSnapshot? snapshot = null;
            string? failure = null;
            try
            {
                var json = await download.Download(ct);
                snapshot = LlmModelCatalog.Parse(json);
                hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException or ArgumentException
                || ex is OperationCanceledException && !ct.IsCancellationRequested)
            { failure = "Catalog download or validation failed; the last successful catalog is retained."; }
            ct.ThrowIfCancellationRequested();
            await using var tx = await connection.BeginTransactionAsync(ct);
            await using var db = store.Context(connection);
            await db.Database.UseTransactionAsync(tx, ct);
            var state = await db.CatalogStates.SingleOrDefaultAsync(ct);
            if (state is null) { state = new() { Id = Guid.NewGuid() }; db.CatalogStates.Add(state); }
            state.LastAttempt = attempt;
            state.LastFailure = failure;
            var changed = snapshot is not null && state.ContentHash != hash;
            if (snapshot is not null)
            {
                if (changed) await Publish(db, snapshot, ct);
                state.ContentHash = hash;
                state.LastSuccess = store.Clock.GetUtcNow();
            }
            await db.SaveChangesAsync(ct);
            var status = await Status(db, ct);
            await tx.CommitAsync(ct);
            return new(failure is null, changed, failure ?? (changed ? "Catalog refreshed." : "Catalog unchanged."), status);
        }
        finally
        {
            await using var release = new NpgsqlCommand("SELECT pg_advisory_unlock(6752186301)", connection);
            await release.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }

    private static async Task Publish(LlmDbContext db, LlmCatalogSnapshot snapshot, CancellationToken ct)
    {
        var providers = (await db.CatalogProviders.ToListAsync(ct)).ToDictionary(p => p.ProviderId, StringComparer.Ordinal);
        var models = (await db.CatalogModels.ToListAsync(ct)).ToDictionary(m => (m.ProviderId, m.ModelId));
        var seenProviders = new HashSet<string>(StringComparer.Ordinal);
        var seenModels = new HashSet<(string, string)>();
        foreach (var p in snapshot.Providers)
        {
            seenProviders.Add(p.Id);
            if (!providers.TryGetValue(p.Id, out var provider))
            { provider = new() { Id = Guid.NewGuid(), ProviderId = p.Id }; db.CatalogProviders.Add(provider); }
            provider.Name = p.Name;
            provider.Api = p.Api;
            // jsonb reorders keys. Compare structurally to keep no-op entity versions stable.
            if (!JsonEqual(provider.Metadata, p.Metadata)) provider.Metadata = p.Metadata;
            provider.Available = true;
            foreach (var m in p.Models)
            {
                seenModels.Add((p.Id, m.Id));
                if (!models.TryGetValue((p.Id, m.Id), out var model))
                { model = new() { Id = Guid.NewGuid(), ProviderId = p.Id, ModelId = m.Id }; db.CatalogModels.Add(model); }
                var facts = ModelFacts.Parse(m.Metadata);
                model.Name = m.Name;
                if (!JsonEqual(model.Metadata, m.Metadata)) model.Metadata = m.Metadata;
                model.TextOutput = facts.TextOutput == true;
                model.InputPrice = facts.InputPrice; model.OutputPrice = facts.OutputPrice;
                model.CacheReadPrice = facts.CacheReadPrice; model.CacheWritePrice = facts.CacheWritePrice;
                model.Available = true;
            }
        }
        foreach (var p in providers.Values.Where(p => !seenProviders.Contains(p.ProviderId))) p.Available = false;
        foreach (var m in models.Values.Where(m => !seenModels.Contains((m.ProviderId, m.ModelId)))) m.Available = false;
    }
    internal static bool JsonEqual(string a, string b)
    {
        using var x = JsonDocument.Parse(a); using var y = JsonDocument.Parse(b);
        return JsonElement.DeepEquals(x.RootElement, y.RootElement);
    }
}
