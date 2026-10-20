using Microsoft.EntityFrameworkCore;

namespace DERP.Configuration;

public sealed class DerpConfigurationStore(ConfigurationDbContext context) : IDerpConfigurationStore
{
    public async Task SetAsync(DerpConfigurationValue value, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(value);

        var key = RequireValue(value.Key, nameof(value.Key));
        var normalizedKey = ConfigurationKeys.NormalizeKey(key);
        var environmentName = ConfigurationKeys.NormalizeEnvironmentName(value.EnvironmentName);
        var contentType = RequireValue(value.ContentType, nameof(value.ContentType));

        var entry = await context.ConfigurationEntries
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(
                candidate => candidate.NormalizedKey == normalizedKey && candidate.EnvironmentName == environmentName,
                cancellationToken);

        if (entry is null)
        {
            entry = new ConfigurationEntry
            {
                Id = Guid.NewGuid(),
                Key = key,
                NormalizedKey = normalizedKey,
                EnvironmentName = environmentName,
            };

            context.ConfigurationEntries.Add(entry);
        }

        entry.Key = key;
        entry.NormalizedKey = normalizedKey;
        entry.EnvironmentName = environmentName;
        entry.Value = value.Value;
        entry.ContentType = contentType;
        entry.Description = value.Description;
        entry.IsActive = true;
        entry.IsDeleted = false;
        entry.DeletedAt = null;
        entry.DeletedBy = null;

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
