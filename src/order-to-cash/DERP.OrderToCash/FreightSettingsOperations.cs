using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DERP.Abstractions;
using DERP.Configuration;
using DERP.Data;
using DERP.Locations;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.OrderToCash;

public sealed record FreightSettingValue(string Value, string? SourceEnvironment);
public sealed record FreightLocationChoice(Guid Id, string Code, string Name, Guid Version, bool Ready, string AddressFingerprint);
public sealed record FreightSettingsSnapshot(string Version, FreightSettingValue Origin, FreightSettingValue Service,
    IReadOnlyList<FreightLocationChoice> Locations);
public sealed record SaveFreightSettings(string ExpectedVersion, Guid OriginLocationId, string ServiceId);

public sealed class FreightSettingsOperations(NpgsqlDataSource source, TimeProvider clock, ICurrentActor actor, IOperationAuthorizer authorizer)
{
    public Task<FreightSettingsSnapshot> Read(string environmentName, CancellationToken ct = default) => Run(environmentName, null, ct);
    public async Task Save(string environmentName, SaveFreightSettings request, CancellationToken ct = default) =>
        _ = await Run(environmentName, request, ct);

    private async Task<FreightSettingsSnapshot> Run(string environmentName, SaveFreightSettings? request, CancellationToken ct)
    {
        await Require("ReadConfiguration", Guid.Empty, ct);
        if (request is not null) await Require("WriteConfiguration", Guid.Empty, ct);
        var environment = ConfigurationKeys.NormalizeEnvironmentName(environmentName);
        if (environment.Length > ConfigurationDataDefaults.EnvironmentNameMaxLength || environment.Any(char.IsControl))
            throw new ArgumentException("Invalid configuration scope.");
        if (request is not null && (string.IsNullOrWhiteSpace(actor.ActorId) || actor.ActorId.Length > 200))
            throw new ArgumentException("A valid audit actor is required.");
        var keys = FreightOptions.Keys.Select(ConfigurationKeys.NormalizeKey).ToArray();
        for (var attempt = 0; ; attempt++)
        {
            await using var connection = await source.OpenConnectionAsync(ct);
            await using var transaction = await connection.BeginTransactionAsync(request is null ? IsolationLevel.RepeatableRead : IsolationLevel.Serializable, ct);
            await using var db = new ConfigurationDbContext(new DbContextOptionsBuilder<ConfigurationDbContext>()
                .UseNpgsql(connection).AddInterceptors(new AuditingSaveChangesInterceptor(clock, actor)).Options);
            await using var locations = new LocationsDbContext(new DbContextOptionsBuilder<LocationsDbContext>().UseNpgsql(connection).Options);
            await db.Database.UseTransactionAsync(transaction, ct);
            await locations.Database.UseTransactionAsync(transaction, ct);
            try
            {
                var entries = await db.ConfigurationEntries.IgnoreQueryFilters().AsNoTracking()
                    .Where(e => keys.Contains(e.NormalizedKey) && (e.EnvironmentName == "" || e.EnvironmentName == environment)).ToListAsync(ct);
                var rows = request is null
                    ? await locations.Locations.AsNoTracking().OrderBy(l => l.Id).ToListAsync(ct)
                    : await locations.Locations.FromSqlRaw("SELECT * FROM locations.locations ORDER BY id FOR SHARE").AsNoTracking().ToListAsync(ct);
                foreach (var row in rows) await Require("ReadLocation", row.Id, ct);
                var choices = rows.OrderBy(l => l.Code).Select(l => new FreightLocationChoice(l.Id, l.Code, l.Name, l.Version, FreightOptions.Ready(l), Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(l.AddressJson ?? ""))))).ToArray();
                var target = new NpgsqlConnectionStringBuilder(source.ConnectionString);
                var version = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
                {
                    target.Host, target.Port, target.Database, environment,
                    Entries = entries.OrderBy(e => e.NormalizedKey).ThenBy(e => e.EnvironmentName)
                        .Select(e => new { e.Id, e.Version, e.NormalizedKey, e.EnvironmentName, e.Value, e.IsActive, e.IsDeleted }),
                    Locations = choices
                }))));
                FreightSettingValue Resolve(string key, string fallback)
                {
                    var row = entries.Where(e => e.NormalizedKey == ConfigurationKeys.NormalizeKey(key) && e.IsActive && !e.IsDeleted)
                        .OrderByDescending(e => e.EnvironmentName == environment).FirstOrDefault();
                    return new(row?.Value ?? fallback, row?.EnvironmentName);
                }
                var snapshot = new FreightSettingsSnapshot(version, Resolve(FreightOptions.OriginKey, ""),
                    Resolve(FreightOptions.ServiceKey, SimulatedFreightProvider.DefaultService), choices);
                if (request is not null)
                {
                    if (request.ExpectedVersion != version) throw new DbUpdateConcurrencyException("Freight setup changed. Reload before saving.");
                    var location = rows.SingleOrDefault(l => l.Id == request.OriginLocationId)
                        ?? throw new ArgumentException("Choose an existing origin location.");
                    FreightOptions.Validate(location, request.ServiceId);
                    var values = new Dictionary<string, string>
                    {
                        [FreightOptions.OriginKey] = location.Id.ToString(),
                        [FreightOptions.ServiceKey] = request.ServiceId
                    };
                    var changes = new List<DerpConfigurationValue>();
                    foreach (var (key, value) in values)
                    {
                        var old = entries.SingleOrDefault(e => e.NormalizedKey == ConfigurationKeys.NormalizeKey(key) && e.EnvironmentName == environment);
                        if (old is { IsActive: true, IsDeleted: false } && old.Value == value) continue;
                        changes.Add(new(key, value, environment, old?.ContentType ?? "text/plain", old?.Description ?? "Simulated freight defaults"));
                    }
                    await new DerpConfigurationStore(db).SetManyAsync(changes, ct);
                }
                await transaction.CommitAsync(ct);
                return snapshot;
            }
            catch (Exception ex) when (request is not null && attempt < 3 && Retryable(ex)) { }
        }
    }
    private async Task Require(string permission, Guid id, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed(permission, id, ct)) throw new UnauthorizedAccessException("Freight setup access denied.");
    }
    private static bool Retryable(Exception ex)
    {
        for (Exception? e = ex; e is not null; e = e.InnerException)
            if (e is PostgresException { SqlState: "40001" or "40P01" or "23505" }) return true;
        return false;
    }
}
