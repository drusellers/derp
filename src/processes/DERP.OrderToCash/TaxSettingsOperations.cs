using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DERP.Abstractions;
using DERP.Configuration;
using DERP.Customers;
using DERP.Data;
using DERP.Tax;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.OrderToCash;

public sealed record TaxSettingValue(string Value, string? SourceEnvironment);
public sealed record TaxCustomerChoice(Guid Id, string Number, string Name, bool IsActive);
public sealed record TaxSettingsSnapshot(string Version, IReadOnlyDictionary<string, TaxSettingValue> Values,
    IReadOnlyList<TaxCustomerChoice> Customers)
{
    public string RatesVersion { get; init; } = "";
    public string ExemptionsVersion { get; init; } = "";
}
public sealed record SaveTaxRates(string ExpectedVersion, IReadOnlyList<StubTaxRate> Rates, bool ShippingTaxable);
public sealed record SaveTaxExemptions(string ExpectedVersion, IReadOnlyList<StubTaxExemption> Exemptions);
public sealed record SaveTaxSettings(string ExpectedVersion, IReadOnlyList<StubTaxRate> Rates, bool ShippingTaxable,
    IReadOnlyList<StubTaxExemption> Exemptions);

public sealed class TaxSettingsOperations(NpgsqlDataSource source, TimeProvider clock, ICurrentActor actor, IOperationAuthorizer authorizer)
{
    private static readonly string[] Keys = [StubTaxOptions.RatesKey, StubTaxOptions.ShippingKey, StubTaxOptions.ExemptionsKey];
    private static readonly string[] NormalizedKeys = Keys.Select(ConfigurationKeys.NormalizeKey).ToArray();

    public Task<TaxSettingsSnapshot> Read(string environmentName, CancellationToken ct = default) => Run(environmentName, null, ct);
    public async Task Save(string environmentName, SaveTaxSettings request, CancellationToken ct = default) =>
        _ = await Run(environmentName, request, ct);

    public async Task SaveRates(string environmentName, SaveTaxRates request, CancellationToken ct = default) =>
        _ = await Run(environmentName, new(request.ExpectedVersion, request.Rates, request.ShippingTaxable, []), ct, Section.Rates);
    public async Task SaveExemptions(string environmentName, SaveTaxExemptions request, CancellationToken ct = default) =>
        _ = await Run(environmentName, new(request.ExpectedVersion, [], false, request.Exemptions), ct, Section.Exemptions);

    private enum Section { All, Rates, Exemptions }
    private async Task<TaxSettingsSnapshot> Run(string environmentName, SaveTaxSettings? request, CancellationToken ct, Section section = Section.All)
    {
        await Require("ReadConfiguration", Guid.Empty, ct);
        if (request is not null) await Require("WriteConfiguration", Guid.Empty, ct);
        var environment = ConfigurationKeys.NormalizeEnvironmentName(environmentName);
        if (environment.Length > ConfigurationDataDefaults.EnvironmentNameMaxLength || environment.Any(char.IsControl))
            throw new ArgumentException("Invalid configuration scope.");
        if (request is not null)
        {
            if (section != Section.Exemptions) StubTaxOptions.ValidateRates(request.Rates);
            if (section != Section.Rates) StubTaxOptions.ValidateExemptions(request.Exemptions);
            if (string.IsNullOrWhiteSpace(actor.ActorId) || actor.ActorId.Length > 200) throw new ArgumentException("A valid audit actor is required.");
        }
        for (var attempt = 0; ; attempt++)
        {
            await using var connection = await source.OpenConnectionAsync(ct);
            await using var transaction = await connection.BeginTransactionAsync(request is null ? IsolationLevel.RepeatableRead : IsolationLevel.Serializable, ct);
            await using var db = new ConfigurationDbContext(new DbContextOptionsBuilder<ConfigurationDbContext>()
                .UseNpgsql(connection).AddInterceptors(new AuditingSaveChangesInterceptor(clock, actor)).Options);
            await using var customers = new CustomersDbContext(new DbContextOptionsBuilder<CustomersDbContext>().UseNpgsql(connection).Options);
            await db.Database.UseTransactionAsync(transaction, ct);
            await customers.Database.UseTransactionAsync(transaction, ct);
            try
            {
                var entries = await db.ConfigurationEntries.IgnoreQueryFilters().AsNoTracking()
                    .Where(e => NormalizedKeys.Contains(e.NormalizedKey) && (e.EnvironmentName == "" || e.EnvironmentName == environment)).ToListAsync(ct);
                var choices = await customers.Customers.AsNoTracking().OrderBy(c => c.Number)
                    .Select(c => new TaxCustomerChoice(c.Id, c.Number, c.Name, c.IsActive)).ToArrayAsync(ct);
                foreach (var customer in choices) await Require("ReadCustomer", customer.Id, ct);
                var target = new NpgsqlConnectionStringBuilder(source.ConnectionString);
                string Version(Section part) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
                {
                    target.Host, target.Port, target.Database, Environment = environment, Section = part,
                    Entries = entries.Where(e => part == Section.All ||
                            (e.NormalizedKey == ConfigurationKeys.NormalizeKey(StubTaxOptions.ExemptionsKey)) == (part == Section.Exemptions))
                        .OrderBy(e => e.NormalizedKey, StringComparer.Ordinal).ThenBy(e => e.EnvironmentName, StringComparer.Ordinal)
                        .Select(e => new { e.Id, e.Version, e.NormalizedKey, e.EnvironmentName, e.Value, e.IsActive, e.IsDeleted }),
                    Customers = part == Section.Rates ? [] : choices
                }))));
                TaxSettingValue Resolve(string key)
                {
                    var row = entries.Where(e => e.NormalizedKey == ConfigurationKeys.NormalizeKey(key) && e.IsActive && !e.IsDeleted)
                        .OrderByDescending(e => e.EnvironmentName == environment).FirstOrDefault();
                    return new(row?.Value ?? (key == StubTaxOptions.ShippingKey ? "true" : "[]"), row?.EnvironmentName);
                }
                var snapshot = new TaxSettingsSnapshot(Version(Section.All), Keys.ToDictionary(k => k, Resolve), choices)
                { RatesVersion = Version(Section.Rates), ExemptionsVersion = Version(Section.Exemptions) };
                if (request is not null)
                {
                    if (request.ExpectedVersion != Version(section)) throw new DbUpdateConcurrencyException("Tax settings changed. Reload before saving.");
                    if (section != Section.Rates && request.Exemptions.Any(e => !choices.Any(c => c.Id == e.CustomerId)))
                        throw new ArgumentException("Every exempt customer must exist. Maintain customers before configuring exemptions.");
                    var values = new Dictionary<string, string>();
                    if (section != Section.Exemptions)
                    {
                        values[StubTaxOptions.RatesKey] = JsonSerializer.Serialize(request.Rates);
                        values[StubTaxOptions.ShippingKey] = request.ShippingTaxable ? "true" : "false";
                    }
                    if (section != Section.Rates) values[StubTaxOptions.ExemptionsKey] = JsonSerializer.Serialize(request.Exemptions);
                    var changes = new List<DerpConfigurationValue>();
                    foreach (var (key, value) in values)
                    {
                        var old = entries.SingleOrDefault(e => e.NormalizedKey == ConfigurationKeys.NormalizeKey(key) && e.EnvironmentName == environment);
                        if (old is { IsActive: true, IsDeleted: false } && old.Value == value) continue;
                        changes.Add(new(key, value, environment, old?.ContentType ?? (key == StubTaxOptions.ShippingKey ? "text/plain" : "application/json"), old?.Description ?? "Simulated sales tax settings"));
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
        if (!await authorizer.IsAllowed(permission, id, ct)) throw new UnauthorizedAccessException("Tax settings access denied.");
    }
    private static bool Retryable(Exception ex)
    {
        for (Exception? e = ex; e is not null; e = e.InnerException)
            if (e is PostgresException { SqlState: "40001" or "40P01" or "23505" }) return true;
        return false;
    }
}
