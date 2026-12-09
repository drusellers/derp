using DERP.Abstractions.Modules;
using DERP.Llm;

namespace DERP.ModuleDeclarations;

internal static class LlmSettings
{
    public static IReadOnlyList<ModuleSettingDefinition> All { get; } = LlmOptions.Providers.SelectMany(provider =>
        new ModuleSettingDefinition[]
        {
            new(LlmOptions.Key(provider, "BaseUrl"), provider + " API endpoint", "string (HTTPS URL)",
                "Provider connection endpoint. Saving a connection never approves a model or calls inference.",
                ModuleSettingKind.Configuration, "Global / environment", string.IsNullOrEmpty(LlmOptions.DefaultBaseUrl(provider)) ? "Not set" : LlmOptions.DefaultBaseUrl(provider),
                "HTTPS without credentials, query, fragment or whitespace; at most 2048 characters. Paid diagnostics additionally require a public endpoint.",
                "Setup → LLM management → Providers"),
            new(LlmOptions.Key(provider, "ApiKey"), provider + " API key", "string (secret)",
                "Credential used for explicitly authorized provider requests. Values are never exposed by module documentation.",
                ModuleSettingKind.Configuration, "Global / environment", "Not set",
                "At most 4096 characters; no whitespace/control characters. Blank input preserves the saved/inherited key; explicit clear masks inheritance.",
                "Setup → LLM management → Providers") { Sensitive = true },
            new(LlmOptions.Key(provider, "Model"), provider + " legacy model preference", "string",
                "Retained compatibility preference; does not approve a model or choose the default System One.",
                ModuleSettingKind.Configuration, "Global / environment", "Empty string",
                "Single line, at most 200 characters. Use approved models and profiles for current policy.",
                "Legacy configuration compatibility; use Setup → LLM management for current policy")
        }).Concat(new ModuleSettingDefinition[]
        {
            new(LlmOptions.DefaultProviderKey, "Legacy default provider", "string (provider)",
                "Retained compatibility preference; not the profile or System One default.",
                ModuleSettingKind.Configuration, "Global / environment", "none",
                "none, openai, kimi or jev. Does not grant approval or establish readiness.",
                "Legacy configuration compatibility; use Setup → LLM management → Profiles"),
            new("EnvironmentDefault." + nameof(EnvironmentDefault.ProfileId), "Default profile", "UUID (profile), nullable",
                "Environment's default profile supplies its default System One selection.",
                ModuleSettingKind.Record, "Per environment", "Not set",
                "Select a valid active profile in the same environment; no automatic backfill.",
                "Setup → LLM management → Profiles"),
            new("LlmProfile." + nameof(LlmProfile.IsActive), "Profile active", "boolean",
                "Controls whether a named profile can resolve for use.",
                ModuleSettingKind.Record, "Per profile / environment", "true on creation",
                "An active profile must pass approval and capability validation.",
                "Setup → LLM management → Profiles"),
            new("ProfileEntry." + nameof(ProfileEntry.ApprovedModelId), "Approved model", "UUID (approved model)",
                "Saved provider/model/endpoint policy used by a profile entry.",
                ModuleSettingKind.Record, "Per profile entry / environment", "Explicit selection required",
                "Choose an approved compatible model in the same environment; revoked models remain visible but invalid.",
                "Setup → LLM management → Profiles"),
            new("ProfileEntry." + nameof(ProfileEntry.Role), "System role", "string (role)",
                "Select whether the entry is System One or a named System Two.",
                ModuleSettingKind.Record, "Per profile entry / environment", "systemtwo",
                "systemone or systemtwo. Exactly one System One and up to 99 System Two entries per profile.",
                "Setup → LLM management → Profiles"),
            new("ProfileEntry." + nameof(ProfileEntry.Effort), "Reasoning effort", "string, nullable",
                "Explicit model-supported effort selection; omitted means provider default.",
                ModuleSettingKind.Record, "Per profile entry / environment", "Not set (provider default)",
                "Bounded single-line identifier up to 100 characters and compatible with approved model capabilities.",
                "Setup → LLM management → Profiles")
        }).ToArray();
}
