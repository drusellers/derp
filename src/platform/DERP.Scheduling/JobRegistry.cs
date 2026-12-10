using System.Collections.Frozen;
using System.Text.Json;
using System.Text.RegularExpressions;
using DERP.Abstractions.Modules;
using DERP.Abstractions.Scheduling;
using DERP.ModuleManagement;

namespace DERP.Scheduling;

public sealed class JobRegistry
{
    private readonly FrozenDictionary<string, ScheduledJobContribution> jobs;
    public IReadOnlyList<JobDefinition> Definitions { get; }

    public JobRegistry(IEnumerable<ModuleDefinition> modules)
    {
        var definitions = modules.ToArray();
        var contributions = new List<ScheduledJobContribution>();
        foreach (var module in definitions)
        foreach (var contribution in module.ScheduledJobs)
        {
            var definition = Freeze(contribution.Definition);
            if (definition.Module != module.QualifiedKey || contribution.JobType.Assembly.GetName().Name != module.AssemblyName
                || !typeof(IScheduledJob).IsAssignableFrom(contribution.JobType) || contribution.JobType.IsAbstract
                || contribution.JobType.IsInterface || contribution.JobType.ContainsGenericParameters)
                throw new ArgumentException("Job implementation must belong to its contributing module.");
            ValidateDefinition(definition);
            contributions.Add(contribution with { Definition = definition });
        }
        if (contributions.Select(j => j.Definition.Key).Distinct(StringComparer.Ordinal).Count() != contributions.Count)
            throw new ArgumentException("Scheduled job keys must be unique.");
        jobs = contributions.ToFrozenDictionary(j => j.Definition.Key, StringComparer.Ordinal);
        Definitions = Array.AsReadOnly(jobs.Values.Select(j => j.Definition).OrderBy(d => d.Key, StringComparer.Ordinal).ToArray());
    }

    public ScheduledJobContribution Get(string key) => jobs.GetValueOrDefault(key)
        ?? throw new KeyNotFoundException("Job definition was not found.");
    public JsonElement ParameterSchema(string key) => ModuleSchemas.Export(Get(key).Definition.ParameterType);
    public void ValidateParameters(string key, JsonElement parameters)
    {
        JobParameters.RequireObject(parameters);
        Get(key).Definition.ValidateParameters(parameters);
    }

    public static JobDefinition Freeze(JobDefinition definition) => definition with
    {
        RequiredOperations = Array.AsReadOnly(definition.RequiredOperations.ToArray()),
        RequiredFeatures = Array.AsReadOnly(definition.RequiredFeatures.ToArray())
    };

    public static void ValidateDefinition(JobDefinition definition)
    {
        if (!Regex.IsMatch(definition.Key, "^[a-z][a-z0-9-]*(?:\\.[a-z][a-z0-9-]*)+$")
            || definition.Key.Length > 200 || string.IsNullOrWhiteSpace(definition.Name) || definition.Name.Length > 200
            || string.IsNullOrWhiteSpace(definition.Description) || definition.Description.Length > 2000
            || !Enum.IsDefined(definition.RecoveryPolicy) || definition.ParameterType.IsAbstract
            || definition.ParameterType.IsInterface || definition.ParameterType.ContainsGenericParameters
            || definition.ParameterType == typeof(object) || definition.ParameterType == typeof(JsonElement)
            || JobParameters.Json.GetTypeInfo(definition.ParameterType).Kind != System.Text.Json.Serialization.Metadata.JsonTypeInfoKind.Object
            || definition.ValidateParameters is null)
            throw new ArgumentException("Invalid job definition.");
        foreach (var values in new[] { definition.RequiredOperations, definition.RequiredFeatures })
            if (values.Count > 32 || values.Any(v => string.IsNullOrWhiteSpace(v) || v.Length > 200 || v.Any(char.IsControl))
                || values.Distinct(StringComparer.Ordinal).Count() != values.Count)
                throw new ArgumentException("Job prerequisites must be bounded, explicit and unique.");
        if (definition.DefaultCron is { } cron) ScheduleValidation.Validate(cron, "UTC", JobMisfirePolicy.Skip);
        _ = ModuleSchemas.Export(definition.ParameterType);
    }
}

public static class ScheduleValidation
{
    public static void Validate(string cron, string timeZone, JobMisfirePolicy misfire)
    {
        if (string.IsNullOrWhiteSpace(cron) || cron.Length > 200 || !Quartz.CronExpression.IsValidExpression(cron)
            || !Enum.IsDefined(misfire)) throw new ArgumentException("Invalid cron expression or misfire policy.");
        try { _ = TimeZoneInfo.FindSystemTimeZoneById(timeZone); }
        catch (Exception error) when (error is TimeZoneNotFoundException or InvalidTimeZoneException or ArgumentException)
        { throw new ArgumentException("Unknown or invalid time zone."); }
    }
}
