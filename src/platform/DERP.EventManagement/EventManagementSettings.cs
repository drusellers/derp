using System.Globalization;
using DERP.Abstractions.Modules;
using DERP.EventManagement;

namespace DERP.ModuleDeclarations;

internal static class EventManagementSettings
{
    private static readonly EventWorkerOptions Defaults = new();
    public static IReadOnlyList<ModuleSettingDefinition> All { get; } =
    [
        new("Events:Worker:Enabled", "Legacy Web worker switch (retired)", "boolean",
            "Retained for historical FDD v1 interpretation only. Ignored by runtime activation; select the events role and explicit grants instead.",
            ModuleSettingKind.Deployment, "Per host / environment", "false",
            "true or false. Deployment changes require host restart.", "Deployment configuration"),
        new("Events:Worker:ActorId", "Worker audit identity", "string",
            "Audit label for the separate worker principal, not authentication or inherited user authority.",
            ModuleSettingKind.Deployment, "Per host / environment", Defaults.ActorId,
            "Nonblank, at most 200 characters, no control characters. DERP_EVENTS_WORKER_ACTOR overrides this field.",
            "Deployment configuration"),
        new("Events:Worker:AllowedOperations", "Worker operation allowlist", "string array",
            "Explicit grants for the worker principal. Empty means no execution authority.",
            ModuleSettingKind.Deployment, "Per host / environment", "[] (no grants)",
            "At most 32 nonblank operation names, each up to 200 characters. Indexed configuration keys; comma-separated DERP_EVENTS_WORKER_OPERATIONS overrides the list. Needs events.workers.run plus the consumer's exact grants.",
            "Deployment configuration; no automatic FDD grants"),
        new("Events:Worker:Concurrency", "Concurrent deliveries", "integer",
            "Maximum simultaneous delivery executions.",
            ModuleSettingKind.Deployment, "Per host / environment", Defaults.Concurrency.ToString(CultureInfo.InvariantCulture),
            "1–32.", "Deployment configuration"),
        new("Events:Worker:PollInterval", "Polling interval", "TimeSpan",
            "Delay between polling iterations.",
            ModuleSettingKind.Deployment, "Per host / environment", Defaults.PollInterval.ToString("c", CultureInfo.InvariantCulture),
            "10 milliseconds–1 minute.", "Deployment configuration"),
        new("Events:Worker:HandlerTimeout", "Handler timeout", "TimeSpan",
            "Maximum duration of one handler attempt before cancellation.",
            ModuleSettingKind.Deployment, "Per host / environment", Defaults.HandlerTimeout.ToString("c", CultureInfo.InvariantCulture),
            "1 second–30 minutes.", "Deployment configuration"),
        new("Events:Worker:RetryBaseDelay", "Base retry delay", "TimeSpan",
            "Base delay for exponential retry backoff with jitter.",
            ModuleSettingKind.Deployment, "Per host / environment", Defaults.RetryBaseDelay.ToString("c", CultureInfo.InvariantCulture),
            "At least 10 milliseconds and no greater than RetryMaxDelay.", "Deployment configuration"),
        new("Events:Worker:RetryMaxDelay", "Maximum retry delay", "TimeSpan",
            "Upper bound on retry backoff.",
            ModuleSettingKind.Deployment, "Per host / environment", Defaults.RetryMaxDelay.ToString("c", CultureInfo.InvariantCulture),
            "At least RetryBaseDelay and at most 1 day.", "Deployment configuration")
    ];
}
