using Microsoft.EntityFrameworkCore;

namespace DERP.Configuration;

public sealed class DerpConfigurationStore(ConfigurationDbContext context) : IDerpConfigurationStore
{
    public Task SetAsync(DerpConfigurationValue value, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(value);
        return SetManyAsync([value], cancellationToken);
    }

    /// <summary>Batch upsert in the supplied context/transaction; one lookup, never one query per key.</summary>
    public async Task SetManyAsync(IReadOnlyList<DerpConfigurationValue> values, CancellationToken cancellationToken = default)
    {
        if (values.Count == 0) return;
        var prepared = values.Select(value => new
        {
            Value = value,
            Key = RequireValue(value.Key, nameof(value.Key)),
            Normalized = ConfigurationKeys.NormalizeKey(RequireValue(value.Key, nameof(value.Key))),
            Environment = ConfigurationKeys.NormalizeEnvironmentName(value.EnvironmentName),
            Type = RequireValue(value.ContentType, nameof(value.ContentType))
        }).ToArray();
        if (prepared.Select(v => (v.Normalized, v.Environment)).Distinct().Count() != prepared.Length)
            throw new ArgumentException("Configuration keys/scopes must be unique within a batch.");
        var keys = prepared.Select(v => v.Normalized).ToArray();
        var environments = prepared.Select(v => v.Environment).Distinct().ToArray();
        var entries = await context.ConfigurationEntries.IgnoreQueryFilters()
            .Where(e => keys.Contains(e.NormalizedKey) && environments.Contains(e.EnvironmentName)).ToListAsync(cancellationToken);
        var byKey = entries.ToDictionary(e => (e.NormalizedKey, e.EnvironmentName));
        foreach (var item in prepared)
        {
            if (!byKey.TryGetValue((item.Normalized, item.Environment), out var entry))
            {
                entry = new ConfigurationEntry { Id = Guid.NewGuid() };
                context.ConfigurationEntries.Add(entry);
            }
            entry.Key = item.Key;
            entry.NormalizedKey = item.Normalized;
            entry.EnvironmentName = item.Environment;
            entry.Value = item.Value.Value;
            entry.ContentType = item.Type;
            entry.Description = item.Value.Description;
            entry.IsActive = true;
            entry.IsDeleted = false;
            entry.DeletedAt = null;
            entry.DeletedBy = null;
        }
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(string key, string? environmentName = null, CancellationToken cancellationToken = default)
    {
        var normalizedKey = ConfigurationKeys.NormalizeKey(key);
        var normalizedEnvironmentName = ConfigurationKeys.NormalizeEnvironmentName(environmentName);

        var entry = await context.ConfigurationEntries
            .SingleOrDefaultAsync(
                candidate => candidate.NormalizedKey == normalizedKey && candidate.EnvironmentName == normalizedEnvironmentName,
                cancellationToken);

        if (entry is null)
        {
            return;
        }

        context.ConfigurationEntries.Remove(entry);
        await context.SaveChangesAsync(cancellationToken);
    }

    private static string RequireValue(string value, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException($"{parameterName} is required.", parameterName);
        }

        return value.Trim();
    }
}
