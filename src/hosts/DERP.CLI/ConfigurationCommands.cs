using System.CommandLine;
using System.CommandLine.Parsing;
using DERP.Configuration;
using Microsoft.EntityFrameworkCore;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private Command Configuration()
    {
        void BindCommand(Command command, bool writes,
            Func<ConfigurationDbContext, ParseResult, CancellationToken, Task<CommandResult>> action) =>
            Bind(command, writes, action, (services, configure) => services.AddDerpConfiguration(configure));

        var group = new Command("config", "Manage database configuration, not YAML, environment variables or secrets storage.");
        var environment = new Option<string?>("--environment")
        {
            Description = "Exact, case-sensitive environment name. Omitted/empty means global; never inferred from host environment.",
            Recursive = true
        };
        group.Options.Add(environment);

        var limit = new Option<int>("--limit") { DefaultValueFactory = _ => 100 };
        var offset = new Option<int>("--offset") { DefaultValueFactory = _ => 0 };
        var list = new Command("list", "List metadata in one exact scope, including inactive entries; values are omitted.") { limit, offset };
        BindCommand(list, false, async (db, p, ct) =>
        {
            var scope = ConfigurationScope(p.GetValue(environment));
            var pageSize = p.GetValue(limit);
            var skip = p.GetValue(offset);
            if (pageSize is < 1 or > 1000 || skip < 0)
                throw new ArgumentException("Limit must be 1–1000 and offset must be nonnegative.");
            return new(await db.ConfigurationEntries.AsNoTracking()
                .Where(e => e.EnvironmentName == scope)
                .OrderBy(e => e.NormalizedKey).ThenBy(e => e.Id).Skip(skip).Take(pageSize)
                .Select(e => new { e.Id, e.Key, e.EnvironmentName, e.ContentType, e.Description, e.IsActive, e.Version })
                .ToListAsync(ct));
        });
        group.Subcommands.Add(list);

        var getKey = new Argument<string>("key");
        var effective = new Option<bool>("--effective")
        {
            Description = "Resolve active database values: selected environment overrides global. Does not include other host providers."
        };
        var get = new Command("get", "Read a value and its source scope. Output may contain sensitive plaintext.") { getKey, effective };
        BindCommand(get, false, async (db, p, ct) =>
        {
            var key = ConfigurationKey(p.GetValue(getKey)!);
            var scope = ConfigurationScope(p.GetValue(environment));
            var query = db.ConfigurationEntries.AsNoTracking().Where(e => e.NormalizedKey == key);
            if (p.GetValue(effective))
                query = query.Where(e => e.IsActive && (e.EnvironmentName == scope || e.EnvironmentName == ""))
                    .OrderByDescending(e => e.EnvironmentName == scope);
            else
                query = query.Where(e => e.EnvironmentName == scope);
            var entry = await query.FirstOrDefaultAsync(ct)
                ?? throw new KeyNotFoundException("Configuration key was not found in the requested scope.");
            return new(new
            {
                entry.Id, entry.Key, entry.Value, entry.EnvironmentName, entry.ContentType, entry.Description,
                entry.IsActive, entry.CreatedAt, entry.CreatedBy, entry.ModifiedAt, entry.ModifiedBy, entry.Version
            });
        });
        group.Subcommands.Add(get);

        var setKey = new Argument<string>("key");
        var value = new Option<string?>("--value") { Description = "Literal string, including empty text. Prefer --stdin for sensitive values." };
        var stdin = new Option<bool>("--stdin") { Description = "Read the entire value from stdin, preserving whitespace and newlines." };
        var contentType = new Option<string?>("--content-type") { Description = "Metadata only; defaults to text/plain. No parsing or type validation." };
        var description = new Option<string?>("--description") { Description = "Replacement description; omitted clears it." };
        var set = new Command("set", "Create/replace one value; reactivates or restores it. Output omits the value.")
            { setKey, value, stdin, contentType, description };
        BindCommand(set, true, async (db, p, ct) =>
        {
            var key = ConfigurationKey(p.GetValue(setKey)!);
            var scope = ConfigurationScope(p.GetValue(environment));
            var literal = p.GetValue(value);
            if ((literal is not null) == p.GetValue(stdin))
                throw new ArgumentException("Supply exactly one of --value or --stdin.");
            var type = p.GetValue(contentType) ?? ConfigurationDataDefaults.DefaultContentType;
            if (string.IsNullOrWhiteSpace(type) || type.Trim().Length > ConfigurationDataDefaults.ContentTypeMaxLength)
                throw new ArgumentException("Content type must contain 1–100 characters.");
            var details = p.GetValue(description);
            if (details?.Length > ConfigurationDataDefaults.DescriptionMaxLength)
                throw new ArgumentException("Description must be at most 1000 characters.");
            var text = literal ?? await input.ReadToEndAsync(ct);
            await new DerpConfigurationStore(db).SetAsync(new DerpConfigurationValue(
                p.GetValue(setKey)!.Trim(), text, scope, type, details), ct);
            var entry = await db.ConfigurationEntries.AsNoTracking()
                .SingleAsync(e => e.NormalizedKey == key && e.EnvironmentName == scope, ct);
            return new(new { entry.Id, entry.Key, entry.EnvironmentName, entry.ContentType, entry.Description, entry.IsActive, entry.Version });
        });
        group.Subcommands.Add(set);

        var unsetKey = new Argument<string>("key");
        var unset = new Command("unset", "Soft-delete one exact scope; may expose global fallback. Missing keys are a successful no-op.") { unsetKey };
        BindCommand(unset, true, async (db, p, ct) =>
        {
            var key = ConfigurationKey(p.GetValue(unsetKey)!);
            var scope = ConfigurationScope(p.GetValue(environment));
            await new DerpConfigurationStore(db).DeleteAsync(key, scope, ct);
            return new(new { key, environmentName = scope, isSet = false });
        });
        group.Subcommands.Add(unset);
        return group;
    }

    private static string ConfigurationKey(string key)
    {
        var normalized = ConfigurationKeys.NormalizeKey(key);
        if (normalized.Length > ConfigurationDataDefaults.KeyMaxLength)
            throw new ArgumentException("Configuration keys must be at most 512 characters.");
        return normalized;
    }

    private static string ConfigurationScope(string? environment)
    {
        var normalized = ConfigurationKeys.NormalizeEnvironmentName(environment);
        if (normalized.Length > ConfigurationDataDefaults.EnvironmentNameMaxLength)
            throw new ArgumentException("Environment names must be at most 100 characters.");
        return normalized;
    }
}
