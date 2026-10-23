using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DERP.Abstractions;
using DERP.Configuration;
using DERP.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.Llm;

public sealed record LlmSettingValue(string Value, string? SourceEnvironment);
public sealed record LlmSecretStatus(bool IsSet, string? SourceEnvironment);
public sealed record LlmProviderSnapshot(string Provider, LlmSettingValue Model, LlmSettingValue BaseUrl, LlmSecretStatus ApiKey);
public sealed record LlmSettingsSnapshot(string EnvironmentName, string Version,
    LlmSettingValue DefaultProvider, IReadOnlyList<LlmProviderSnapshot> Providers);

/// <summary>Authorized, audited configuration maintenance. Never returns credentials.</summary>
public sealed class LlmSettingsOperations(NpgsqlDataSource source, TimeProvider clock, ICurrentActor actor, IOperationAuthorizer authorizer)
{
    private static readonly string[] Keys = LlmOptions.Keys.Select(ConfigurationKeys.NormalizeKey).ToArray();

    public async Task<LlmSettingsSnapshot> Read(string environmentName, CancellationToken ct = default)
    {
        await Require("ReadConfiguration", ct);
        var environment = Scope(environmentName);
        await using var connection = await source.OpenConnectionAsync(ct);
        await using var db = Context(connection);
        var entries = await Entries(db, environment, ct);
        return Snapshot(environment, entries);
    }

    // Legacy compatibility: these fields never grant approval or establish a profile default.
    public Task Save(string environmentName, SaveLlmSettings request, CancellationToken ct = default) => SaveCore(environmentName, request, false, ct);

    public Task SaveConnections(string environmentName, SaveLlmConnections request, CancellationToken ct = default) =>
        SaveCore(environmentName, new SaveLlmSettings
        {
            ExpectedVersion = request.ExpectedVersion,
            Providers = request.Providers.Select(p => new LlmProviderEdit { Provider = p.Provider, BaseUrl = p.BaseUrl,
                ApiKey = p.ApiKey, ClearApiKey = p.ClearApiKey }).ToList()
        }, true, ct);

    private async Task SaveCore(string environmentName, SaveLlmSettings request, bool connectionsOnly, CancellationToken ct)
    {
        await Require("ReadConfiguration", ct);
        await Require("WriteConfiguration", ct);
        var environment = Scope(environmentName);
        LlmOptions.Validate(request.DefaultProvider, request.Providers);
        if (string.IsNullOrWhiteSpace(request.ExpectedVersion)) throw new DbUpdateConcurrencyException("Reload settings before saving.");
        if (string.IsNullOrWhiteSpace(actor.ActorId) || actor.ActorId.Length > 200)
            throw new ArgumentException("A valid audit actor is required.");

        for (var attempt = 0; ; attempt++)
        {
            await using var connection = await source.OpenConnectionAsync(ct);
            await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            await using var db = Context(connection);
            await db.Database.UseTransactionAsync(transaction, ct);
            try
            {
                var entries = await Entries(db, environment, ct);
                if (Snapshot(environment, entries).Version != request.ExpectedVersion)
                    throw new DbUpdateConcurrencyException("LLM settings changed. Reload before saving.");
                var values = new List<DerpConfigurationValue>();
                if (!connectionsOnly) Set(LlmOptions.DefaultProviderKey, request.DefaultProvider);
                foreach (var provider in request.Providers)
                {
                    if (!connectionsOnly) Set(LlmOptions.Key(provider.Provider, "Model"), provider.Model);
                    Set(LlmOptions.Key(provider.Provider, "BaseUrl"), provider.BaseUrl);
                    // Blank means keep, including inheritance. Explicit clear masks inherited credentials.
                    if (provider.ClearApiKey) Set(LlmOptions.Key(provider.Provider, "ApiKey"), "");
                    else if (!string.IsNullOrEmpty(provider.ApiKey)) Set(LlmOptions.Key(provider.Provider, "ApiKey"), provider.ApiKey);
                }
                await new DerpConfigurationStore(db).SetManyAsync(values, ct);
                await transaction.CommitAsync(ct);
                return;

                void Set(string key, string value)
                {
                    var old = entries.SingleOrDefault(e => e.NormalizedKey == ConfigurationKeys.NormalizeKey(key) && e.EnvironmentName == environment);
                    if (old is { IsActive: true, IsDeleted: false } && old.Value == value) return;
                    values.Add(new(key, value, environment, old?.ContentType ?? "text/plain", old?.Description ?? "LLM settings"));
                }
            }
            catch (Exception ex) when (attempt < 3 && Retryable(ex)) { }
        }
    }

    /// <summary>Tests only a fresh saved database snapshot. No writes, reload dependency or unsaved form credentials.</summary>
    public async Task<LlmTestResult> Test(string environmentName, string provider, string expectedVersion,
        LlmHealthCheck healthCheck, CancellationToken ct = default)
    {
        await Require("ReadConfiguration", ct);
        await Require("TestLlmConnection", ct);
        // Kept only as a fail-closed compatibility boundary for old clients.
        throw new ArgumentException("Legacy model tests are no longer supported. Reload LLM management and select an approved model.");
    }

    internal async Task<LlmSettingsSnapshot> ReadInTransaction(LlmDbContext db, string environment, CancellationToken ct)
    {
        await using var config = Context((NpgsqlConnection)db.Database.GetDbConnection());
        if (db.Database.CurrentTransaction is { } tx)
            await config.Database.UseTransactionAsync(Microsoft.EntityFrameworkCore.Storage.DbContextTransactionExtensions.GetDbTransaction(tx), ct);
        return Snapshot(environment, await Entries(config, environment, ct));
    }

    private ConfigurationDbContext Context(NpgsqlConnection connection) => new(new DbContextOptionsBuilder<ConfigurationDbContext>()
        .UseNpgsql(connection).AddInterceptors(new AuditingSaveChangesInterceptor(clock, actor)).Options);

    private static Task<List<ConfigurationEntry>> Entries(ConfigurationDbContext db, string environment, CancellationToken ct) =>
        db.ConfigurationEntries.IgnoreQueryFilters().AsNoTracking()
            .Where(e => Keys.Contains(e.NormalizedKey) && (e.EnvironmentName == "" || e.EnvironmentName == environment)).ToListAsync(ct);

    private LlmSettingsSnapshot Snapshot(string environment, IReadOnlyList<ConfigurationEntry> entries)
    {
        // Hash target/scope and the complete snapshot, including inactive/deleted rows and values.
        // Raw values never leave this boundary. Including values also detects writers without audit/version stamping.
        var target = new NpgsqlConnectionStringBuilder(source.ConnectionString);
        var json = JsonSerializer.Serialize(new
        {
            target.Host, target.Port, target.Database, Environment = environment,
            Entries = entries.OrderBy(e => e.NormalizedKey, StringComparer.Ordinal).ThenBy(e => e.EnvironmentName, StringComparer.Ordinal)
                .Select(e => new { e.Id, e.Version, e.NormalizedKey, e.EnvironmentName, e.Value, e.IsActive, e.IsDeleted })
        });
        var version = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
        return new(environment, version, Resolve(LlmOptions.DefaultProviderKey, "none"), LlmOptions.Providers.Select(p =>
        {
            var secret = Resolve(LlmOptions.Key(p, "ApiKey"), "");
            return new LlmProviderSnapshot(p, Resolve(LlmOptions.Key(p, "Model"), ""),
                Resolve(LlmOptions.Key(p, "BaseUrl"), LlmOptions.DefaultBaseUrl(p)),
                new(!string.IsNullOrEmpty(secret.Value), secret.SourceEnvironment));
        }).ToArray());

        LlmSettingValue Resolve(string key, string fallback)
        {
            var row = entries.Where(e => e.NormalizedKey == ConfigurationKeys.NormalizeKey(key) && e.IsActive && !e.IsDeleted)
                .OrderByDescending(e => e.EnvironmentName == environment).FirstOrDefault();
            return new(row?.Value ?? fallback, row?.EnvironmentName);
        }
    }

    private async Task Require(string permission, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed(permission, Guid.Empty, ct)) throw new UnauthorizedAccessException("LLM settings access denied.");
    }

    private static string Scope(string value)
    {
        var environment = ConfigurationKeys.NormalizeEnvironmentName(value);
        if (environment.Length > ConfigurationDataDefaults.EnvironmentNameMaxLength || environment.Any(char.IsControl))
            throw new ArgumentException("Invalid configuration scope.");
        return environment;
    }

    private static bool Retryable(Exception ex)
    {
        for (Exception? e = ex; e is not null; e = e.InnerException)
            if (e is PostgresException { SqlState: "40001" or "40P01" or "23505" }) return true;
        return false;
    }
}
