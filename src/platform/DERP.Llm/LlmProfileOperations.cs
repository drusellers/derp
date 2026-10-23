using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace DERP.Llm;

public sealed class LlmProfileEdit
{
    public Guid? Id { get; set; }
    public Guid? ExpectedVersion { get; set; }
    public string Name { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public List<LlmEntryEdit> Entries { get; set; } = [];
}
public sealed class LlmEntryEdit
{
    public string Alias { get; set; } = "";
    public string Role { get; set; } = "systemtwo";
    public Guid ApprovedModelId { get; set; }
    public string? Effort { get; set; }
}
public sealed record LlmProblem(string Code, string Message, string? Entry = null);
public sealed record ResolvedLlmEntry(string Alias, string Provider, string ModelId, string Endpoint, string? Effort,
    Guid ApprovalId, Guid ApprovalVersion, bool CredentialsPresent, EffectiveModel Metadata);
public sealed record LlmResolution(Guid? ProfileId, string? ProfileName, string? PolicyVersion, ResolvedLlmEntry? SystemOne,
    IReadOnlyList<ResolvedLlmEntry> SystemTwo, IReadOnlyList<LlmProblem> Problems)
{
    public bool IsValid => Problems.Count == 0;
    public bool CredentialsPresent => SystemOne?.CredentialsPresent == true && SystemTwo.All(e => e.CredentialsPresent);
}
public sealed record LlmProfileView(LlmProfile Profile, IReadOnlyList<ProfileEntry> Entries, LlmResolution Resolution);
public sealed record LlmProfileList(IReadOnlyList<LlmProfileView> Profiles, Guid? DefaultProfileId, Guid? DefaultVersion);

public sealed class LlmProfileOperations(LlmStore store, IConfiguration configuration)
{
    public async Task<LlmProfileList> List(string environment, CancellationToken ct = default)
    {
        await store.Require("ReadLlm", false, ct);
        var scope = LlmPolicy.Scope(environment);
        return await store.Transaction(async (db, token) =>
        {
            var profiles = await db.Profiles.AsNoTracking().Where(p => p.EnvironmentName == scope).OrderBy(p => p.NormalizedName).ToListAsync(token);
            var entries = await db.ProfileEntries.AsNoTracking().Where(e => e.EnvironmentName == scope).OrderBy(e => e.Alias).ToListAsync(token);
            var current = await db.EnvironmentDefaults.AsNoTracking().SingleOrDefaultAsync(d => d.EnvironmentName == scope, token);
            var views = new List<LlmProfileView>();
            var data = await LoadResolutionData(db, scope, entries, token);
            foreach (var p in profiles)
            {
                var ownEntries = entries.Where(e => e.ProfileId == p.Id).ToArray();
                var result = await ResolveEntries(db, scope, p, ownEntries, token, data);
                views.Add(new(p, ownEntries, WithActiveState(p, result)));
            }
            return new LlmProfileList(views, current?.ProfileId, current?.Version);
        }, ct, IsolationLevel.RepeatableRead);
    }

    public async Task<Guid> Save(string environment, LlmProfileEdit request, CancellationToken ct = default)
    {
        await store.Require("ReadLlm", false, ct);
        await store.Require("ManageLlm", true, ct);
        var scope = LlmPolicy.Scope(environment);
        var name = LlmPolicy.Name(request.Name);
        if (request.Entries is null || request.Entries.Count is < 1 or > 100 || request.Entries.Any(e => e is null)
            || request.Entries.Count(e => e.Role == "systemone") != 1 || request.Entries.Any(e => e.Role is not ("systemone" or "systemtwo")))
            throw new ArgumentException("Supply exactly one System One and up to 99 System Two entries.");
        foreach (var e in request.Entries)
        {
            if (LlmPolicy.Name(e.Alias) != e.Alias || e.Effort is not null && !LlmPolicy.Identifier(e.Effort, 100))
                throw new ArgumentException("Entry aliases and explicit efforts must be bounded, single-line labels; omit effort for provider default.");
        }
        if (request.Entries.Select(e => e.Alias).Distinct(StringComparer.OrdinalIgnoreCase).Count() != request.Entries.Count)
            throw new ArgumentException("Entry aliases must be distinct.");
        return await store.Transaction(async (db, token) =>
        {
            var profile = request.Id is { } id ? await db.Profiles.SingleOrDefaultAsync(p => p.Id == id && p.EnvironmentName == scope, token)
                ?? throw new KeyNotFoundException("Profile not found.") : null;
            if (profile is not null && profile.Version != request.ExpectedVersion) throw new DbUpdateConcurrencyException("Profile changed; reload before saving.");
            var normalized = name.ToUpperInvariant();
            if (await db.Profiles.AnyAsync(p => p.EnvironmentName == scope && p.NormalizedName == normalized && (profile == null || p.Id != profile.Id), token))
                throw new ArgumentException("A profile with this name already exists.");
            profile ??= new() { Id = Guid.NewGuid(), EnvironmentName = scope };
            var entries = request.Entries.Select(e => new ProfileEntry { Id = Guid.NewGuid(), ProfileId = profile.Id,
                EnvironmentName = scope, Alias = e.Alias, Role = e.Role, ApprovedModelId = e.ApprovedModelId, Effort = e.Effort }).ToArray();
            if (request.IsActive)
            {
                var check = await ResolveEntries(db, scope, profile, entries, token);
                if (check.Problems.Count > 0) throw new ArgumentException(string.Join(" ", check.Problems.Select(p => p.Message)));
            }
            var old = await db.ProfileEntries.Where(e => e.ProfileId == profile.Id).OrderBy(e => e.Alias).ToListAsync(token);
            var changedEntries = !old.Select(Signature).SequenceEqual(entries.OrderBy(e => e.Alias).Select(Signature));
            var isNew = request.Id is null;
            if (isNew) db.Profiles.Add(profile);
            profile.Name = name; profile.NormalizedName = normalized; profile.IsActive = request.IsActive;
            if (changedEntries)
            {
                db.ProfileEntries.RemoveRange(old);
                // Flush removals before reusing aliases (one atomic transaction; deferred invariant).
                await db.SaveChangesAsync(token);
                db.ProfileEntries.AddRange(entries);
                if (!isNew) db.Entry(profile).Property(p => p.Name).IsModified = true; // Touch parent version for entry edits.
            }
            await db.SaveChangesAsync(token);
            return profile.Id;
        }, ct);
    }
    private static string Signature(ProfileEntry e) => JsonSerializer.Serialize(new { e.Alias, e.Role, e.ApprovedModelId, e.Effort });

    public async Task SetDefault(string environment, Guid? profileId, Guid? expectedVersion, CancellationToken ct = default)
    {
        await store.Require("ReadLlm", false, ct);
        await store.Require("ManageLlm", true, ct);
        var scope = LlmPolicy.Scope(environment);
        await store.Transaction(async (db, token) =>
        {
            var row = await db.EnvironmentDefaults.SingleOrDefaultAsync(d => d.EnvironmentName == scope, token);
            if (row?.Version != expectedVersion) throw new DbUpdateConcurrencyException("Default changed; reload before saving.");
            if (profileId is { } id)
            {
                var p = await db.Profiles.SingleOrDefaultAsync(p => p.Id == id && p.EnvironmentName == scope, token)
                    ?? throw new ArgumentException("Choose a profile in this environment.");
                var resolution = await ResolveProfile(db, scope, p, token);
                if (!resolution.IsValid) throw new ArgumentException("Fix the profile before making it the default.");
            }
            if (row is null) { row = new() { Id = Guid.NewGuid(), EnvironmentName = scope }; db.EnvironmentDefaults.Add(row); }
            row.ProfileId = profileId;
            await db.SaveChangesAsync(token);
            return true;
        }, ct);
    }

    public async Task<LlmResolution> Resolve(string environment, string? profileName = null, CancellationToken ct = default)
    {
        await store.Require("ReadLlm", false, ct);
        var scope = LlmPolicy.Scope(environment);
        var name = profileName is null ? null : LlmPolicy.Name(profileName).ToUpperInvariant();
        return await store.Transaction(async (db, token) =>
        {
            LlmProfile? p;
            if (name is null)
            {
                var id = await db.EnvironmentDefaults.Where(d => d.EnvironmentName == scope).Select(d => d.ProfileId).SingleOrDefaultAsync(token);
                p = await db.Profiles.AsNoTracking().SingleOrDefaultAsync(p => p.EnvironmentName == scope && p.Id == id, token);
            }
            else p = await db.Profiles.AsNoTracking().SingleOrDefaultAsync(p => p.EnvironmentName == scope && p.NormalizedName == name, token);
            return p is null ? new LlmResolution(null, null, null, null, [], [new("missing-profile", "Choose an existing profile or configure an environment default.")])
                : await ResolveProfile(db, scope, p, token);
        }, ct, IsolationLevel.RepeatableRead);
    }

    private async Task<LlmResolution> ResolveProfile(LlmDbContext db, string scope, LlmProfile profile, CancellationToken ct)
    {
        var entries = await db.ProfileEntries.AsNoTracking().Where(e => e.ProfileId == profile.Id && e.EnvironmentName == scope).OrderBy(e => e.Alias).ToListAsync(ct);
        var result = await ResolveEntries(db, scope, profile, entries, ct);
        return WithActiveState(profile, result);
    }

    private static LlmResolution WithActiveState(LlmProfile profile, LlmResolution result) => profile.IsActive ? result
        : result with { Problems = result.Problems.Append(new LlmProblem("inactive-profile", "Activate this profile before using it.")).ToArray() };

    private sealed record ResolutionData(Dictionary<Guid, ApprovedModel> Approvals, IReadOnlyList<CatalogModel> Catalog,
        Dictionary<string, CatalogProvider> CatalogProviders, Dictionary<string, SavedLlmConnection> Connections);

    private static async Task<ResolutionData> LoadResolutionData(LlmDbContext db, string scope, IReadOnlyList<ProfileEntry> entries, CancellationToken ct)
    {
        var ids = entries.Select(e => e.ApprovedModelId).ToArray();
        var approvals = await db.ApprovedModels.AsNoTracking().Where(a => a.EnvironmentName == scope && ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
        var modelIds = approvals.Values.Select(a => a.ModelId).ToArray();
        var providerIds = approvals.Values.Select(a => a.CatalogProviderId).Where(p => p is not null).ToArray();
        var catalog = await db.CatalogModels.AsNoTracking().Where(m => modelIds.Contains(m.ModelId) && providerIds.Contains(m.ProviderId)).ToListAsync(ct);
        var catalogProviders = await db.CatalogProviders.AsNoTracking().Where(p => providerIds.Contains(p.ProviderId)).ToDictionaryAsync(p => p.ProviderId, ct);
        var connections = new Dictionary<string, SavedLlmConnection>();
        foreach (var provider in approvals.Values.Select(a => a.Provider).Distinct(StringComparer.Ordinal))
            connections[provider] = await LlmConnections.Read(db, scope, provider, ct);
        return new(approvals, catalog, catalogProviders, connections);
    }

    private async Task<LlmResolution> ResolveEntries(LlmDbContext db, string scope, LlmProfile profile, IReadOnlyList<ProfileEntry> entries,
        CancellationToken ct, ResolutionData? data = null)
    {
        var problems = new List<LlmProblem>();
        if (entries.Count(e => e.Role == "systemone") != 1) problems.Add(new("system-one", "Exactly one System One is required."));
        data ??= await LoadResolutionData(db, scope, entries, ct);
        var (approvals, catalog, catalogProviders, connections) = data;
        var resolved = new List<(string Role, ResolvedLlmEntry Entry)>();
        foreach (var entry in entries)
        {
            if (!approvals.TryGetValue(entry.ApprovedModelId, out var a)) { problems.Add(new("missing-approval", "Select an approved model in this environment.", entry.Alias)); continue; }
            if (!a.IsApproved) problems.Add(new("revoked", "Model approval was revoked; replace or reapprove it.", entry.Alias));
            var connection = connections[a.Provider];
            var runtimeEndpoint = configuration[LlmOptions.Key(a.Provider, "BaseUrl")] ?? connection.BaseUrl;
            try
            {
                if (LlmPolicy.Endpoint(connection.BaseUrl) != a.Endpoint || LlmPolicy.Endpoint(runtimeEndpoint) != a.Endpoint)
                    problems.Add(new("endpoint-changed", "Saved or effective API root differs from the approved endpoint; review the connection and approval.", entry.Alias));
            }
            catch (ArgumentException) { problems.Add(new("endpoint-invalid", "Correct the saved/effective HTTPS API root.", entry.Alias)); }
            if (a.CatalogProviderId is { } catalogId && catalogProviders.TryGetValue(catalogId, out var catalogProvider))
            {
                try
                {
                    if (!LlmApprovalOperations.CatalogMatches(a.Provider, a.Endpoint, catalogProvider))
                        problems.Add(new("catalog-endpoint-changed", "Catalog serving endpoint changed; review the catalog mapping or declare custom metadata.", entry.Alias));
                }
                catch (ArgumentException) { problems.Add(new("catalog-endpoint-changed", "Catalog serving endpoint is incompatible; review this mapping.", entry.Alias)); }
            }
            var metadata = LlmApprovalOperations.Effective(a, catalog.SingleOrDefault(m => m.ProviderId == a.CatalogProviderId && m.ModelId == a.ModelId));
            if (metadata.Facts.TextOutput != true) problems.Add(new("text-output", "Explicit text output support is required.", entry.Alias));
            if (entry.Effort is not null && (metadata.Facts.Reasoning != true || metadata.Facts.Efforts?.Contains(entry.Effort, StringComparer.Ordinal) != true))
                problems.Add(new("unsupported-effort", "Requested effort is not in this model's declared effort allowlist.", entry.Alias));
            var keyPresent = !string.IsNullOrEmpty(configuration[LlmOptions.Key(a.Provider, "ApiKey")] ?? connection.Key);
            resolved.Add((entry.Role, new(entry.Alias, a.Provider, a.ModelId, a.Endpoint, entry.Effort, a.Id, a.Version, keyPresent, metadata)));
        }
        var policy = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { profile.Version, Entries = entries.Select(Signature), Models = resolved.Select(r => new { r.Role, r.Entry }) }))));
        return new(profile.Id, profile.Name, policy, resolved.FirstOrDefault(e => e.Role == "systemone").Entry,
            resolved.Where(e => e.Role == "systemtwo").Select(e => e.Entry).ToArray(), problems);
    }
}
