namespace DERP.Abstractions.Runtime;

public sealed record RuntimeRoleDescription(string Key, string Name, string Responsibility);
public static class RuntimeRoles
{
    public static IReadOnlyList<RuntimeRoleDescription> All { get; } = Array.AsReadOnly<RuntimeRoleDescription>(
    [
        new("ui", "User interface", "Browser screens, widgets, workspaces and UI-specific AJAX."),
        new("api", "API", "Programmatic REST/OpenAPI and trusted-local development MCP."),
        new("scheduler", "Scheduling", "Durable Quartz scheduling and execution."),
        new("events", "Events", "Continuous native PostgreSQL event processing.")
    ]);
}
