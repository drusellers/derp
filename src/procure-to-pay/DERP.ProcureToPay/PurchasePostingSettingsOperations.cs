using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DERP.Abstractions;
using DERP.Configuration;
using DERP.Data;
using DERP.GL;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.ProcureToPay;

public sealed record PurchasePostingSetting(string Value, string? SourceEnvironment);
public sealed record PurchasePostingSettingsSnapshot(string Version, IReadOnlyDictionary<string, PurchasePostingSetting> Values,
    IReadOnlyList<PurchasePostingAccountChoice> Accounts);
public sealed record PurchasePostingAccountChoice(string Number, string Name, AccountType Type);
public sealed record SavePurchasePostingSettings(string ExpectedVersion, string Inventory, string ReceivedNotInvoiced, string Payables, string Cash,
    IReadOnlyDictionary<string, AccountCreation>? AccountsToCreate = null);

public sealed class PurchasePostingSettingsOperations(NpgsqlDataSource source, TimeProvider clock, ICurrentActor actor,
    IOperationAuthorizer authorizer)
{
    private static readonly string[] Keys = PurchasePostingPolicy.Roles.Select(r => ConfigurationKeys.NormalizeKey(r.Key))
        .Append(ConfigurationKeys.NormalizeKey("Sales:Accounts:Cash")).ToArray();

    public Task<PurchasePostingSettingsSnapshot> Read(string environmentName, CancellationToken ct = default) =>
        Run(environmentName, null, ct);

    public async Task Save(string environmentName, SavePurchasePostingSettings request, CancellationToken ct = default) =>
        _ = await Run(environmentName, request, ct);

    private async Task<PurchasePostingSettingsSnapshot> Run(string environmentName, SavePurchasePostingSettings? request, CancellationToken ct)
    {
        await Require("ReadConfiguration", Guid.Empty, ct);
        if (request is not null) await Require("WriteConfiguration", Guid.Empty, ct);
        var environment = ConfigurationKeys.NormalizeEnvironmentName(environmentName);
        if (environment.Length > ConfigurationDataDefaults.EnvironmentNameMaxLength || environment.Any(char.IsControl))
            throw new ArgumentException("Invalid configuration scope.");
        if (request is not null && (string.IsNullOrWhiteSpace(actor.ActorId) || actor.ActorId.Length > 200))
            throw new ArgumentException("A valid audit actor is required.");
        for (var attempt = 0; ; attempt++)
        {
            await using var connection = await source.OpenConnectionAsync(ct);
            await using var transaction = await connection.BeginTransactionAsync(request is null ? IsolationLevel.RepeatableRead : IsolationLevel.Serializable, ct);
            var audit = new AuditingSaveChangesInterceptor(clock, actor);
            await using var db = new ConfigurationDbContext(new DbContextOptionsBuilder<ConfigurationDbContext>()
                .UseNpgsql(connection).AddInterceptors(audit).Options);
            await using var gl = new GlDbContext(new DbContextOptionsBuilder<GlDbContext>().UseNpgsql(connection).AddInterceptors(audit).Options);
            await db.Database.UseTransactionAsync(transaction, ct);
            await gl.Database.UseTransactionAsync(transaction, ct);
            try
            {
                var entries = await db.ConfigurationEntries.IgnoreQueryFilters().AsNoTracking()
                    .Where(e => Keys.Contains(e.NormalizedKey) && (e.EnvironmentName == "" || e.EnvironmentName == environment)).ToListAsync(ct);
                var accounts = await gl.Accounts.AsNoTracking().OrderBy(a => a.Number).ToListAsync(ct);
                foreach (var account in accounts) await Require("ReadAccount", account.Id, ct);
                var target = new NpgsqlConnectionStringBuilder(source.ConnectionString);
                var version = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
                {
                    target.Host, target.Port, target.Database, Environment = environment,
                    Entries = entries.OrderBy(e => e.NormalizedKey).ThenBy(e => e.EnvironmentName)
                        .Select(e => new { e.Id, e.Version, e.Value, e.EnvironmentName, e.NormalizedKey, e.IsActive, e.IsDeleted }),
                    Accounts = accounts.Select(a => new { a.Id, a.Version, a.Number, a.Type, a.IsActive })
                }))));
                PurchasePostingSetting Resolve(string key)
                {
                    var row = entries.Where(e => e.NormalizedKey == ConfigurationKeys.NormalizeKey(key) && e.IsActive && !e.IsDeleted)
                        .OrderByDescending(e => e.EnvironmentName == environment).FirstOrDefault();
                    return new(row?.Value.Trim() ?? "", row?.EnvironmentName);
                }
                var snapshot = new PurchasePostingSettingsSnapshot(version,
                    PurchasePostingPolicy.Roles.ToDictionary(r => r.Key, r => Resolve(r.Key)),
                    accounts.Where(a => a.IsActive).Select(a => new PurchasePostingAccountChoice(a.Number, a.Name, a.Type)).ToArray());
                if (request is not null)
                {
                    if (request.ExpectedVersion != version)
                        throw new DbUpdateConcurrencyException("Purchasing posting settings or accounts changed. Reload before saving.");
                    var values = new Dictionary<string, string>
                    {
                        ["Purchasing:Accounts:Inventory"] = request.Inventory?.Trim() ?? "",
                        ["Purchasing:Accounts:ReceivedNotInvoiced"] = request.ReceivedNotInvoiced?.Trim() ?? "",
                        ["Purchasing:Accounts:Cash"] = request.Cash?.Trim() ?? "",
                        ["Purchasing:Accounts:Payables"] = request.Payables?.Trim() ?? ""
                    };
                    foreach (var (key, creation) in request.AccountsToCreate ?? new Dictionary<string, AccountCreation>())
                    {
                        var role = PurchasePostingPolicy.Roles.SingleOrDefault(r => r.Key == key)
                            ?? throw new ArgumentException("Unknown posting account role.");
                        var account = new Account(creation.Number, creation.Name, role.Type);
                        await Require("CreateAccount", account.Id, ct);
                        gl.Add(account);
                        accounts.Add(account);
                        values[key] = account.Number;
                    }
                    foreach (var role in PurchasePostingPolicy.Roles.Where(r => r.Required))
                        if (values[role.Key].Length == 0) throw new ArgumentException($"Select {role.Label}.");
                    var usedControls = new Dictionary<string, IReadOnlyList<string>>();
                    foreach (var role in PurchasePostingPolicy.Roles.Where(r => r.Key != "Purchasing:Accounts:Cash"))
                    {
                        var retained = entries.Where(e => e.NormalizedKey == ConfigurationKeys.NormalizeKey(role.Key))
                            .Select(e => e.Value.Trim()).ToArray();
                        var ids = accounts.Where(a => retained.Contains(a.Number)).Select(a => a.Id).ToArray();
                        var used = await gl.Postings.Where(p => ids.Contains(p.AccountId)
                            && gl.JournalEntries.Any(j => j.Id == p.JournalEntryId && j.Status == JournalEntryStatus.Posted))
                            .Select(p => p.AccountId).Distinct().ToArrayAsync(ct);
                        usedControls[role.Key] = accounts.Where(a => used.Contains(a.Id)).Select(a => a.Number).ToArray();
                    }
                    var errors = PurchasePostingPolicy.Errors(values,
                        accounts.Select(a => new PurchasePostingAccount(a.Number, a.IsActive, a.Type)).ToArray(),
                        Resolve("Sales:Accounts:Cash").Value, usedControls);
                    if (errors.Count > 0) throw new ArgumentException(string.Join(" ", errors));
                    var changes = new List<DerpConfigurationValue>();
                    foreach (var (key, value) in values)
                    {
                        var old = entries.SingleOrDefault(e => e.NormalizedKey == ConfigurationKeys.NormalizeKey(key) && e.EnvironmentName == environment);
                        if (old is { IsActive: true, IsDeleted: false } && old.Value == value) continue;
                        changes.Add(new(key, value, environment, old?.ContentType ?? "text/plain", old?.Description ?? "Purchasing posting settings"));
                    }
                    await gl.SaveChangesAsync(ct);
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
        if (!await authorizer.IsAllowed(permission, id, ct)) throw new UnauthorizedAccessException("Purchasing posting settings access denied.");
    }

    private static bool Retryable(Exception ex)
    {
        for (Exception? e = ex; e is not null; e = e.InnerException)
            if (e is PostgresException { SqlState: "40001" or "40P01" or "23505" }) return true;
        return false;
    }
}
