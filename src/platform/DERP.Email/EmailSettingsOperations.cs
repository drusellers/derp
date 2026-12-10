using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DERP.Abstractions;
using DERP.Configuration;
using DERP.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace DERP.Email;

public sealed record EmailSettingValue(string Value, string? SourceEnvironment);
public sealed record EmailSettingsSnapshot(string EnvironmentName, string Version,
    EmailSettingValue Provider, EmailSettingValue Directory)
{
    public SmtpOptions Smtp { get; init; } = new(); // Password is always empty in public snapshots.
    public bool PasswordConfigured { get; init; }
    public string? PasswordSourceEnvironment { get; init; }
    public IReadOnlyDictionary<string, EmailSettingValue> SmtpSources { get; init; } = new Dictionary<string, EmailSettingValue>();
}
public sealed record SaveEmailSettings(string ExpectedVersion, string Provider, string? Directory,
    SmtpOptions? Smtp = null, bool ClearPassword = false);

/// <summary>
/// Typed settings maintenance, not an FDD interview or a delivery check. Shared validation is owned by
/// EmailOptions; all writes use DerpConfigurationStore, just like FDD application.
/// </summary>
public sealed class EmailSettingsOperations(NpgsqlDataSource source, TimeProvider clock, ICurrentActor actor, IOperationAuthorizer authorizer)
{
    public static readonly string[] SettingKeys = [EmailOptions.ProviderKey, EmailOptions.DirectoryKey, .. SmtpOptions.Fields.Select(SmtpOptions.Key)];
    private static readonly string[] Keys = SettingKeys.Select(ConfigurationKeys.NormalizeKey).ToArray();

    public async Task<EmailSettingsSnapshot> Read(string environmentName, CancellationToken ct = default)
    {
        await Require("ReadConfiguration", ct);
        var environment = Scope(environmentName);
        await using var connection = await source.OpenConnectionAsync(ct);
        await using var db = Context(connection);
        var entries = await Entries(db, environment, ct);
        return Snapshot(environment, entries);
    }

    public async Task Save(string environmentName, SaveEmailSettings request, CancellationToken ct = default)
    {
        await Require("ReadConfiguration", ct);
        await Require("WriteConfiguration", ct);
        var environment = Scope(environmentName);
        if (request.Provider != "smtp") new EmailOptions { Provider = request.Provider, Directory = request.Directory }.Validate();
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
                    throw new DbUpdateConcurrencyException("Email settings changed. Reload before saving.");
                var values = new List<DerpConfigurationValue>();
                if (request.Provider == "smtp")
                {
                    var smtp = request.Smtp ?? throw new InvalidOperationException("Email:Smtp settings are required.");
                    var password = request.ClearPassword ? "" : !string.IsNullOrEmpty(smtp.Password) ? smtp.Password
                        : Resolve(entries, environment, SmtpOptions.Key("Password"), "").Value;
                    var candidate = SmtpValues(smtp);
                    candidate[SmtpOptions.Key("Password")] = password;
                    var bound = new ConfigurationBuilder().AddInMemoryCollection(candidate).Build();
                    var validated = new SmtpOptions();
                    bound.GetSection("Email:Smtp").Bind(validated);
                    validated.Validate();
                    foreach (var pair in candidate)
                    {
                        // Blank input preserves inheritance rather than copying the inherited secret into a new scope.
                        if (pair.Key == SmtpOptions.Key("Password") && !request.ClearPassword && string.IsNullOrEmpty(smtp.Password)) continue;
                        Set(pair.Key, pair.Value!);
                    }
                }
                Set(EmailOptions.ProviderKey, request.Provider);
                // A disabled transport preserves the existing path; submitted inactive values are ignored.
                if (request.Provider == "filesystem") Set(EmailOptions.DirectoryKey, request.Directory!);
                await new DerpConfigurationStore(db).SetManyAsync(values, ct);
                await transaction.CommitAsync(ct);
                return;

                void Set(string key, string value)
                {
                    var old = entries.SingleOrDefault(e => e.NormalizedKey == ConfigurationKeys.NormalizeKey(key) && e.EnvironmentName == environment);
                    if (old is { IsActive: true, IsDeleted: false } && old.Value == value) return;
                    values.Add(new(key, value, environment, old?.ContentType ?? "text/plain", old?.Description ?? "Email settings"));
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

    private EmailSettingsSnapshot Snapshot(string environment, IReadOnlyList<ConfigurationEntry> entries)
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
        string Value(string field, string fallback = "") => Resolve(entries, environment, SmtpOptions.Key(field), fallback).Value;
        var smtp = new SmtpOptions
        {
            Host = Value("Host"), Port = int.TryParse(Value("Port", "587"), out var port) ? port : 0,
            Security = Value("Security", "starttls"), Authentication = Value("Authentication", "none"),
            UserName = Value("UserName"), From = Value("From"),
            TimeoutSeconds = int.TryParse(Value("TimeoutSeconds", "30"), out var timeout) ? timeout : 0
        };
        var password = Resolve(entries, environment, SmtpOptions.Key("Password"), "");
        return new(environment, version, Resolve(entries, environment, EmailOptions.ProviderKey, "null"), Resolve(entries, environment, EmailOptions.DirectoryKey, ""))
        {
            Smtp = smtp, PasswordConfigured = password.Value.Length > 0, PasswordSourceEnvironment = password.SourceEnvironment,
            SmtpSources = SmtpOptions.Fields.Where(f => f != "Password").ToDictionary(f => f,
                f => Resolve(entries, environment, SmtpOptions.Key(f), ""))
        };
    }

    private static EmailSettingValue Resolve(IReadOnlyList<ConfigurationEntry> entries, string environment, string key, string fallback)
    {
        var row = entries.Where(e => e.NormalizedKey == ConfigurationKeys.NormalizeKey(key) && e.IsActive && !e.IsDeleted)
            .OrderByDescending(e => e.EnvironmentName == environment).FirstOrDefault();
        return new(row?.Value ?? fallback, row?.EnvironmentName);
    }

    private static Dictionary<string, string?> SmtpValues(SmtpOptions smtp) => new()
    {
        [SmtpOptions.Key("Host")] = smtp.Host, [SmtpOptions.Key("Port")] = smtp.Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
        [SmtpOptions.Key("Security")] = smtp.Security, [SmtpOptions.Key("Authentication")] = smtp.Authentication,
        [SmtpOptions.Key("UserName")] = smtp.UserName ?? "", [SmtpOptions.Key("Password")] = smtp.Password ?? "",
        [SmtpOptions.Key("From")] = smtp.From, [SmtpOptions.Key("TimeoutSeconds")] = smtp.TimeoutSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture)
    };

    /// <summary>Fresh saved configuration plus later deployment overrides; no cached options or retryable transaction.</summary>
    public async Task SendTest(string environmentName, string expectedVersion, string recipient, IConfiguration configuration, CancellationToken ct = default)
    {
        await Require("ReadConfiguration", ct);
        await Require("WriteConfiguration", ct);
        if (!SmtpOptions.ValidMailbox(recipient)) throw new ArgumentException("Supply one valid test recipient.");
        var environment = Scope(environmentName);
        await using var connection = await source.OpenConnectionAsync(ct);
        await using var db = Context(connection);
        var entries = await Entries(db, environment, ct);
        if (Snapshot(environment, entries).Version != expectedVersion)
            throw new DbUpdateConcurrencyException("Email settings changed. Reload before testing.");
        var values = SettingKeys.ToDictionary(k => k, k => (string?)Resolve(entries, environment, k, null!).Value);
        if (configuration is IConfigurationRoot root)
        {
            var providers = root.Providers.ToArray();
            var database = Array.FindLastIndex(providers, p => p is DatabaseConfigurationProvider);
            if (database >= 0)
                foreach (var provider in providers.Skip(database + 1))
                    foreach (var key in SettingKeys)
                        if (provider.TryGet(key, out var value)) values[key] = value;
        }
        var fresh = new ConfigurationBuilder().AddInMemoryCollection(values.Where(pair => pair.Value is not null)).Build();
        var options = new EmailOptions();
        fresh.GetSection("Email").Bind(options);
        if (options.Provider != "smtp") throw new InvalidOperationException("Save/select SMTP before sending a network test email.");
        options.Validate();
        await new SmtpEmailSender(options.Smtp, clock).SendAsync(new(options.Smtp.From, [recipient],
            "DERP SMTP test", "This is an explicitly requested DERP email configuration test."), ct);
    }

    private async Task Require(string permission, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed(permission, Guid.Empty, ct)) throw new UnauthorizedAccessException("Email settings access denied.");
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
