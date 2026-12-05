using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DERP.Abstractions;
using DERP.Configuration;
using DERP.Data;
using DERP.Warehouse;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.OrderToCash;

public sealed record FreightSettingValue(string Value, string? SourceEnvironment);
public sealed record FreightWarehouseChoice(Guid Id, string Code, string Name, Guid Version, bool Ready, string AddressFingerprint);
public sealed record FreightSettingsSnapshot(string Version, FreightSettingValue Origin, FreightSettingValue Service,
    IReadOnlyList<FreightWarehouseChoice> Warehouses)
{
    public IReadOnlyList<FreightCarrier> Carriers { get; init; } = FreightCatalog.Defaults;
    public FreightSettingValue Catalog { get; init; } = new("", null);
    public string? CatalogError { get; init; }
    public FreightSettingValue ShipVia { get; init; } = new("", null);
    public FreightSettingValue DefaultShipVia { get; init; } = new(ShipViaCatalog.DefaultId, null);
}
public sealed record SaveShipViaCatalog(string ExpectedVersion, IReadOnlyList<ShipViaPolicy> Policies, string DefaultShipViaId);
public sealed record SaveFreightCatalog(string ExpectedVersion, IReadOnlyList<FreightCarrier> Carriers, string DefaultServiceId);
public sealed record SaveFreightSettings(string ExpectedVersion, Guid OriginWarehouseId, string ServiceId);

public sealed class FreightSettingsOperations(NpgsqlDataSource source, TimeProvider clock, ICurrentActor actor, IOperationAuthorizer authorizer)
{
    public Task<FreightSettingsSnapshot> Read(string environmentName, CancellationToken ct = default) => Run(environmentName, null, ct);
    public async Task Save(string environmentName, SaveFreightSettings request, CancellationToken ct = default) =>
        _ = await Run(environmentName, request, ct);

    public async Task SaveCatalog(string environmentName, SaveFreightCatalog request, CancellationToken ct = default) =>
        _ = await Run(environmentName, null, ct, request);

    public async Task SaveShipVia(string environmentName, SaveShipViaCatalog request, CancellationToken ct = default) =>
        _ = await Run(environmentName, null, ct, shipVia: request);

    private async Task<FreightSettingsSnapshot> Run(string environmentName, SaveFreightSettings? request, CancellationToken ct,
        SaveFreightCatalog? catalog = null, SaveShipViaCatalog? shipVia = null)
    {
        await Require("ReadConfiguration", Guid.Empty, ct);
        var writes = request is not null || catalog is not null || shipVia is not null;
        if (writes) await Require("WriteConfiguration", Guid.Empty, ct);
        if (catalog is not null) { FreightCatalog.Validate(catalog.Carriers); FreightCatalog.Service(catalog.Carriers, catalog.DefaultServiceId); }
        var environment = ConfigurationKeys.NormalizeEnvironmentName(environmentName);
        if (environment.Length > ConfigurationDataDefaults.EnvironmentNameMaxLength || environment.Any(char.IsControl))
            throw new ArgumentException("Invalid configuration scope.");
        if (writes && (string.IsNullOrWhiteSpace(actor.ActorId) || actor.ActorId.Length > 200))
            throw new ArgumentException("A valid audit actor is required.");
        var keys = FreightOptions.Keys.Select(ConfigurationKeys.NormalizeKey).ToArray();
        for (var attempt = 0; ; attempt++)
        {
            await using var connection = await source.OpenConnectionAsync(ct);
            await using var transaction = await connection.BeginTransactionAsync(!writes ? IsolationLevel.RepeatableRead : IsolationLevel.Serializable, ct);
            await using var db = new ConfigurationDbContext(new DbContextOptionsBuilder<ConfigurationDbContext>()
                .UseNpgsql(connection).AddInterceptors(new AuditingSaveChangesInterceptor(clock, actor)).Options);
            await using var warehouses = new WarehouseDbContext(new DbContextOptionsBuilder<WarehouseDbContext>().UseNpgsql(connection).Options);
            await db.Database.UseTransactionAsync(transaction, ct);
            await warehouses.Database.UseTransactionAsync(transaction, ct);
            try
            {
                var entries = await db.ConfigurationEntries.IgnoreQueryFilters().AsNoTracking()
                    .Where(e => keys.Contains(e.NormalizedKey) && (e.EnvironmentName == "" || e.EnvironmentName == environment)).ToListAsync(ct);
                var rows = !writes
                    ? await warehouses.Warehouses.AsNoTracking().OrderBy(l => l.Id).ToListAsync(ct)
                    : await warehouses.Warehouses.FromSqlRaw("SELECT * FROM warehouse.warehouses ORDER BY id FOR SHARE").AsNoTracking().ToListAsync(ct);
                foreach (var row in rows) await Require("ReadWarehouse", row.Id, ct);
                var choices = rows.OrderBy(l => l.Code).Select(l => new FreightWarehouseChoice(l.Id, l.Code, l.Name, l.Version, FreightOptions.Ready(l), Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(l.AddressJson ?? ""))))).ToArray();
                var target = new NpgsqlConnectionStringBuilder(source.ConnectionString);
                var version = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
                {
                    target.Host, target.Port, target.Database, environment,
                    Entries = entries.OrderBy(e => e.NormalizedKey).ThenBy(e => e.EnvironmentName)
                        .Select(e => new { e.Id, e.Version, e.NormalizedKey, e.EnvironmentName, e.Value, e.IsActive, e.IsDeleted }),
                    Warehouses = choices
                }))));
                FreightSettingValue Resolve(string key, string fallback)
                {
                    var row = entries.Where(e => e.NormalizedKey == ConfigurationKeys.NormalizeKey(key) && e.IsActive && !e.IsDeleted)
                        .OrderByDescending(e => e.EnvironmentName == environment).FirstOrDefault();
                    return new(row?.Value ?? fallback, row?.EnvironmentName);
                }
                var catalogValue = Resolve(FreightCatalog.Key, JsonSerializer.Serialize(FreightCatalog.Defaults, FreightCatalog.Json));
                IReadOnlyList<FreightCarrier> carriers = FreightCatalog.Defaults;
                string? catalogError = null;
                try { carriers = FreightCatalog.Parse(catalogValue.Value); }
                catch (ArgumentException ex) { catalogError = ex.Message; }
                var snapshot = new FreightSettingsSnapshot(version, Resolve(FreightOptions.OriginKey, ""),
                    Resolve(FreightOptions.ServiceKey, SimulatedFreightProvider.DefaultService), choices)
                { Carriers = carriers, Catalog = catalogValue, CatalogError = catalogError,
                    ShipVia = Resolve(ShipViaCatalog.Key, JsonSerializer.Serialize(ShipViaCatalog.Defaults, FreightCatalog.Json)),
                    DefaultShipVia = Resolve(ShipViaCatalog.DefaultKey, ShipViaCatalog.DefaultId) };
                if (writes)
                {
                    if ((request?.ExpectedVersion ?? catalog?.ExpectedVersion ?? shipVia!.ExpectedVersion) != version) throw new DbUpdateConcurrencyException("Freight setup changed. Reload before saving.");
                    var values = new Dictionary<string, string>();
                    if (shipVia is not null)
                    {
                        if (catalogError is not null) throw new ArgumentException("Correct the carrier catalog before configuring Ship Via.");
                        ShipViaCatalog.ValidateSetup(shipVia.Policies, carriers, shipVia.DefaultShipViaId);
                        values[ShipViaCatalog.Key] = JsonSerializer.Serialize(shipVia.Policies, FreightCatalog.Json);
                        values[ShipViaCatalog.DefaultKey] = shipVia.DefaultShipViaId;
                    }
                    else if (request is not null)
                    {
                        if (catalogError is not null) throw new ArgumentException("Saved carriers are invalid. Correct the carrier catalog before saving delivery defaults.");
                        var warehouse = rows.SingleOrDefault(l => l.Id == request.OriginWarehouseId)
                            ?? throw new ArgumentException("Choose an existing origin warehouse.");
                        FreightOptions.Validate(warehouse, request.ServiceId, carriers);
                        values[FreightOptions.OriginKey] = warehouse.Id.ToString();
                        values[FreightOptions.ServiceKey] = request.ServiceId;
                    }
                    else
                    {
                        // Once Ship Via is explicitly configured, carrier edits must preserve its eligible routes.
                        if (snapshot.ShipVia.SourceEnvironment is not null)
                            ShipViaCatalog.ValidateSetup(ShipViaCatalog.Parse(snapshot.ShipVia.Value), catalog!.Carriers, snapshot.DefaultShipVia.Value);
                        values[FreightCatalog.Key] = JsonSerializer.Serialize(catalog!.Carriers, FreightCatalog.Json);
                        values[FreightOptions.ServiceKey] = catalog.DefaultServiceId;
                    }
                    var changes = new List<DerpConfigurationValue>();
                    foreach (var (key, value) in values)
                    {
                        var old = entries.SingleOrDefault(e => e.NormalizedKey == ConfigurationKeys.NormalizeKey(key) && e.EnvironmentName == environment);
                        if (old is { IsActive: true, IsDeleted: false } && old.Value == value) continue;
                        changes.Add(new(key, value, environment, old?.ContentType ?? (key is FreightCatalog.Key or ShipViaCatalog.Key ? "application/json" : "text/plain"), old?.Description ?? "Simulated freight defaults"));
                    }
                    await new DerpConfigurationStore(db).SetManyAsync(changes, ct);
                }
                await transaction.CommitAsync(ct);
                return snapshot;
            }
            catch (Exception ex) when (writes && attempt < 3 && Retryable(ex)) { }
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
