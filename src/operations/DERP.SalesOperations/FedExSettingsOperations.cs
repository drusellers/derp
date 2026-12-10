using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DERP.Abstractions;
using DERP.Configuration;
using DERP.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.OrderToCash;

/// <summary>Authorized, audited sandbox setup. Never returns credentials or calls FedEx.</summary>
public sealed class FedExSettingsOperations(NpgsqlDataSource source, TimeProvider clock, ICurrentActor actor, IOperationAuthorizer authorizer)
{
    private static readonly string[] Keys = FedExOptions.Keys.Select(ConfigurationKeys.NormalizeKey).ToArray();

    public async Task<FedExSettingsSnapshot> Read(string environmentName, CancellationToken ct = default)
    {
        await Require("ReadConfiguration", ct);
        var environment = Scope(environmentName);
        await using var connection = await source.OpenConnectionAsync(ct);
        await using var db = Context(connection);
        var entries = await Entries(db, environment, ct);
        return Snapshot(environment, entries);
    }

    public async Task Save(string environmentName, SaveFedExSettings request, CancellationToken ct = default)
    {
        await Require("ReadConfiguration", ct);
        await Require("WriteConfiguration", ct);
        var environment = Scope(environmentName);
        FedExOptions.Validate(request);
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
                    throw new DbUpdateConcurrencyException("FedEx settings changed. Reload before saving.");
                var values = new List<DerpConfigurationValue>();
                Credential(FedExOptions.AccountNumberKey, request.AccountNumber, request.ClearAccountNumber);
                Credential(FedExOptions.ApiKeyKey, request.ApiKey, request.ClearApiKey);
                Credential(FedExOptions.ApiSecretKey, request.ApiSecret, request.ClearApiSecret);
                await new DerpConfigurationStore(db).SetManyAsync(values, ct);
                await transaction.CommitAsync(ct);
                return;

                void Credential(string key, string? value, bool clear)
                {
                    if (clear) Set(key, "");
                    else if (!string.IsNullOrEmpty(value)) Set(key, value);
                }

                void Set(string key, string value)
                {
                    var old = entries.SingleOrDefault(e => e.NormalizedKey == ConfigurationKeys.NormalizeKey(key) && e.EnvironmentName == environment);
                    if (old is { IsActive: true, IsDeleted: false } && old.Value == value) return;
                    values.Add(new(key, value, environment, old?.ContentType ?? "text/plain", old?.Description ?? "FedEx settings"));
                }
            }
            catch (Exception ex) when (attempt < 3 && Retryable(ex)) { }
        }
    }

    private ConfigurationDbContext Context(NpgsqlConnection connection) => new(new DbContextOptionsBuilder<ConfigurationDbContext>()
        .UseNpgsql(connection).AddInterceptors(new AuditingSaveChangesInterceptor(clock, actor)).Options);

    private static Task<List<ConfigurationEntry>> Entries(ConfigurationDbContext db, string environment, CancellationToken ct) =>
        db.ConfigurationEntries.IgnoreQueryFilters().AsNoTracking()
            .Where(e => Keys.Contains(e.NormalizedKey) && (e.EnvironmentName == "" || e.EnvironmentName == environment)).ToListAsync(ct);

    private FedExSettingsSnapshot Snapshot(string environment, IReadOnlyList<ConfigurationEntry> entries)
    {
        // Bind to target database and scope as well as versions/values, including inactive/soft-deleted rows.
        var target = new NpgsqlConnectionStringBuilder(source.ConnectionString);
        var json = JsonSerializer.Serialize(new
        {
            target.Host, target.Port, target.Database, Environment = environment,
            Entries = entries.OrderBy(e => e.NormalizedKey, StringComparer.Ordinal).ThenBy(e => e.EnvironmentName, StringComparer.Ordinal)
                .Select(e => new { e.Id, e.Version, e.NormalizedKey, e.EnvironmentName, e.Value, e.IsActive, e.IsDeleted })
        });
        var version = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
        return new(environment, version, Resolve(FedExOptions.AccountNumberKey), Resolve(FedExOptions.ApiKeyKey), Resolve(FedExOptions.ApiSecretKey));

        FedExCredentialStatus Resolve(string key)
        {
            var row = entries.Where(e => e.NormalizedKey == ConfigurationKeys.NormalizeKey(key) && e.IsActive && !e.IsDeleted)
                .OrderByDescending(e => e.EnvironmentName == environment).FirstOrDefault();
            return new(!string.IsNullOrEmpty(row?.Value), row?.EnvironmentName);
        }
    }

    private async Task Require(string permission, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed(permission, Guid.Empty, ct)) throw new UnauthorizedAccessException("FedEx settings access denied.");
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
